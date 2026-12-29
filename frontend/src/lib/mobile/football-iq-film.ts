/** Source-time samples for the player-controlled pitch and recorded Rule V1 attempts.
 * No wall clock or mutable engine data is read during a seek. Units are cm for
 * scenario points and metres for body displacement, rotation and ball height. */
import {nextFootballMotion,type FootballMotion} from '../football/motion.ts';
import {BALL_RADIUS} from '../football/ball-size.ts';
import type {FootballFootwork} from '../football/player-footwork.ts';
import {scenarioToWorld} from './football-iq-input.ts';
import type {PassingFrame,PassingScenario,Point} from './football-iq-engine.ts';
import type {PracticeFrame} from './football-iq-practice.ts';
import {createFootballPressure} from './football-iq-pressure.ts';
import {bootOffset,travelHeading,turnFootballer} from './football-iq-stride.ts';

type Strike='pass'|'cross'|'shot';
type Plant={x:number;z:number;sign:number;reach:number;width:number};
export type PlayerSample=FootballMotion&{
  id:number;speed:number;angle:number;work:FootballFootwork;kickAt:number;receiveAt:number;plant?:Plant
};
export type FilmFrame={
  at:number;frame:PassingFrame;poses:PlayerSample[];focus:number;
  height:number;roll:number;spin:Rotation;controlled:number|null
};
type Rotation={x:number;y:number;z:number;w:number};
// Integrate no-slip rotation about the horizontal axis normal to travel.
// Absolute orientations keep even backwards seeks independent of render FPS.
function rotate(q:Rotation,from:Point,to:Point,radians:number):Rotation{
  const dx=to.x-from.x,dz=to.y-from.y,length=Math.hypot(dx,dz);
  if(!length||!radians)return q;
  const scale=Math.sin(radians/2)/length,x=dz*scale,z=-dx*scale,w=Math.cos(radians/2);
  return {x:w*q.x+x*q.w-z*q.y,y:w*q.y+z*q.x-x*q.z,z:w*q.z+z*q.w+x*q.y,w:w*q.w-x*q.x-z*q.z};
}
const mix=(a:number,b:number,t:number)=>a+(b-a)*t;
const blend=(a:Point,b:Point,t:number)=>({x:mix(a.x,b.x,t),y:mix(a.y,b.y,t)});
const unit=(n:number)=>Math.min(1,Math.max(0,n));
const offset={set:(x:number,y:number,z:number)=>({x,y,z})};
const distance=(a:Point,b:Point)=>Math.hypot(a.x-b.x,a.y-b.y);
const details=(frame:PassingFrame)=>'practice' in frame?(frame as PracticeFrame).practice:undefined;

function poseBetween(a:PlayerSample,b:PlayerSample,t:number):PlayerSample{
  const x=a.work,y=b.work;
  return {...a,speed:mix(a.speed,b.speed,t),angle:mix(a.angle,b.angle,t),phase:mix(a.phase,b.phase,t),pace:mix(a.pace,b.pace,t),
    stride:mix(a.stride,b.stride,t),turn:mix(a.turn,b.turn,t),lean:mix(a.lean,b.lean,t),
    receiveAt:b.receiveAt> a.receiveAt?b.receiveAt:a.receiveAt,
    work:{...x,dx:mix(x.dx,y.dx,t),dz:mix(x.dz,y.dz,t),pressure:mix(x.pressure,y.pressure,t),
      load:mix(x.load??0,y.load??0,t),scan:mix(x.scan??0,y.scan??0,t),
      ready:mix(x.ready,y.ready,t),pressureSide:mix(x.pressureSide??0,y.pressureSide??0,t),
      backswing:mix(x.backswing??0,y.backswing??0,t),
      receiveBoot:x.receiveBoot??y.receiveBoot,firstTouchSide:y.firstTouchSide??x.firstTouchSide}};
}

/** Time is absolute even when the rolling buffer has discarded its first frames. */
export function sampleFilm(keys:readonly FilmFrame[],at:number):FilmFrame{
  if(!keys.length)throw Error('Missing football frames');
  const first=keys[0],last=keys[keys.length-1];
  if(!Number.isFinite(at)||at<=first.at)return first;
  if(at>=last.at)return last;
  let lo=0,hi=keys.length-1;
  while(hi-lo>1){const mid=(lo+hi)>>1;if(keys[mid].at<=at)lo=mid;else hi=mid;}
  const a=keys[lo],b=keys[hi],t=(at-a.at)/(b.at-a.at);
  if(!t)return a;
  const frame={...a.frame,actors:a.frame.actors.map(({id,position},i)=>({id,position:blend(position,b.frame.actors[i].position,t)})),
    ball:blend(a.frame.ball,b.frame.ball,t)};
  // A kick leaves the boot at the *start* of the first free interval.
  if(a.controlled===null&&a.frame.carrier!==null&&b.frame.carrier!==a.frame.carrier)frame.carrier=null;
  return {...a,at,frame,height:mix(a.height,b.height,t),roll:mix(a.roll,b.roll,t),
    spin:rotate(a.spin,a.frame.ball,frame.ball,t*(b.roll-a.roll)),poses:a.poses.map((pose,i)=>poseBetween(pose,b.poses[i],t))};
}

function contactCoordinates(ball:Point,origin:Point,angle:number){
  const dx=(ball.x-origin.x)/100,dz=(ball.y-origin.y)/100;
  const c=Math.cos(angle),s=Math.sin(angle);
  return {side:dx*c-dz*s,forward:dx*s+dz*c};
}

export function createFootballFilm(scenario:PassingScenario,stepMs:number,capacity=2500){
  const frames:FilmFrame[]=[];
  const players=new Map(scenario.actors.map(actor=>[actor.id,{actor,angle:Math.PI/2,targetAngle:Math.PI/2,
    group:{position:scenarioToWorld(actor.start,scenario)},kickAt:-Infinity,receiveAt:-Infinity}]));
  const contact=createFootballPressure(players);
  const {pressure}=contact;
  const seconds=stepMs/1000;
  let previous:PassingFrame|undefined;
  let flight:{origin:Point;offset:Point;to?:Point}|undefined;
  let reception:{id:number;at:number;offset:Point;guide:Point|null}|undefined;
  function append(source:PassingFrame){
    const prev=frames.at(-1),meta=details(source),at=source.tick*stepMs;
    if(prev&&at!==prev.at+stepMs)throw Error('Expected consecutive football frames');
    const ball=scenarioToWorld(source.ball,scenario);
    for(const actor of source.actors)players.get(actor.id)!.group.position=scenarioToWorld(actor.position,scenario);
    const changed=!!previous&&source.carrier!==previous.carrier;
    const event=meta?.event;
    const strike:Strike|undefined=meta?(event==='pass'||event==='cross'||event==='shot'?event:undefined):
      changed&&previous?.carrier!=null?'pass':undefined;
    const kicker=strike?meta?.from??previous?.carrier:null;
    const poses:PlayerSample[]=source.actors.map(({id,position},i)=>{
      const actor=players.get(id)!,here=actor.group.position;
      const before=prev?.poses[i],origin=prev?.frame.actors[i].position??position;
      const dx=(position.x-origin.x)/100,dz=(position.y-origin.y)/100;
      const dist=Math.hypot(dx,dz),angle=actor.angle,owns=source.carrier===id;
      if(id===kicker&&prev&&before){
        actor.kickAt=meta?at:prev.at;
        const sx=(prev.frame.ball.x-origin.x)/100,sz=(prev.frame.ball.y-origin.y)/100;
        const sin=Math.sin(angle),cos=Math.cos(angle);
        const side=sx*cos-sz*sin,sign=side<0?-1:1;
        const lead=Math.max(-.12,Math.min(.26,dx*sin+dz*cos))+.045;
        const plant={x:origin.x/100-sign*.157*cos+lead*sin,z:origin.y/100+sign*.157*sin+lead*cos,sign,
          width:Math.max(.062,Math.min(.22,Math.abs(side)-.05)),reach:Math.max(.095,Math.min(.395,sx*sin+sz*cos-.315))};
        // Complete the release boundary without modifying an issued engine frame.
        if(!meta)prev.poses[i]={...before,kickAt:actor.kickAt,plant,work:{...before.work,strike}};
        actor.targetAngle=meta?.direction?Math.atan2(meta.direction.x,meta.direction.y):Math.atan2(ball.x-here.x,ball.z-here.z);
      }else if(changed&&owns&&prev){
        actor.receiveAt=at;
        const incoming=prev.frame.ball;
        actor.targetAngle=Math.atan2(incoming.x-position.x,incoming.y-position.y);
      }else if(at-actor.kickAt<240&&!owns){
        // Finish the swing facing the release. Residual momentum can be sideways.
      }else if(dist>.00001){
        actor.targetAngle=meta?Math.atan2(dx,dz):travelHeading(dx,dz,before?.work.dx??0,before?.work.dz??0);
      }else if(!owns&&at-actor.kickAt>=240)actor.targetAngle=Math.atan2(ball.x-here.x,ball.z-here.z);
      const {heading,footwork}=pressure(actor,ball,source.carrier,dx,dz,at,seconds,true);
      actor.angle=prev?turnFootballer(angle,heading,seconds):heading;
      const motion=before??{phase:id*.71,stride:0,turn:0,pace:0,lean:0};
      const n=Math.max(1,Math.ceil(stepMs/50));
      let state:FootballMotion=motion;
      for(let j=0;j<n;j++)state=nextFootballMotion(state,dist/n,seconds/n,(actor.angle-angle)/n);
      const plant=prev?.poses[i].plant;
      const work:FootballFootwork={...footwork,exactDirection:true,control:!!meta?.close&&owns,
        strike:id===kicker?strike:prev?.poses[i].work.strike};
      if(meta){
        work.practice=true;
        const last=before?.speed??0;
        const brake=unit((last-dist/seconds)/.68);
        const bend=unit(Math.abs(state.turn)/.16);
        work.load=unit(.62*brake+.58*bend*state.stride);
        // Keep a shoulder open to the ball on supporting runs and check
        // over it periodically. This clock is sampled, never wall time.
        const check=(1+Math.cos(at*.0046+id*1.73))/2;
        work.scan=!owns&&actor.actor.attacker&&at-actor.kickAt>400&&at-actor.receiveAt>300
          ?Math.sign(dx*(ball.z-here.z)-dz*(ball.x-here.x)||1)*check**6*state.stride:0;
      }
      if(owns&&meta?.direction)work.firstTouchSide=meta.direction.x*Math.cos(actor.angle)-meta.direction.y*Math.sin(actor.angle);
      else if(at-actor.receiveAt<220)work.firstTouchSide=before?.work.firstTouchSide;
      return {...state,id,speed:dist/seconds,angle:actor.angle,kickAt:actor.kickAt,receiveAt:actor.receiveAt,work,plant};
    });
    let point=source.ball,height=meta?.height??BALL_RADIUS;
    const owner=poses.find(p=>p.id===source.carrier);
    if(owner){
      const onMove=owner.stride>.03&&at-owner.receiveAt>=stepMs;
      const touch=bootOffset(offset,{...owner,moving:onMove},onMove,owner.work.control?1:owner.work.pressure,owner.work.pressureSide);
      point={x:point.x+100*touch.x,y:point.y+100*touch.z};
      height=touch.y;
      // Meet the incoming ball, cushion it, then roll it out into the
      // chosen lane. Everything is baked into the same source-time frame.
      if(meta&&changed&&prev&&(event==='first-touch'||event==='receive')){
        const dx=prev.frame.ball.x-source.ball.x,dy=prev.frame.ball.y-source.ball.y;
        const scale=43/Math.max(1,Math.hypot(dx,dy));
        reception={id:owner.id,at,offset:{x:dx*scale,y:dy*scale},guide:meta.direction};
      }
      if(reception&&owner.id===reception.id&&at-reception.at<300){
        const t=unit((at-reception.at)/300),weight=t*t*(3-2*t);
        const depth=1-.24*Math.sin(Math.PI*t);
        const lead=4*t*(1-t)*(meta?.close?9:25);
        const steer=reception.guide;
        point=blend({x:source.ball.x+depth*reception.offset.x,y:source.ball.y+depth*reception.offset.y},point,weight);
        point.x+=lead*(steer?.x??0);point.y+=lead*(steer?.y??0);
      }
    }
    // A practice release is sampled at the striker's root. Keep the
    // displayed ball on the last instep until flight actually begins.
    if(meta&&strike&&prev){
      reception=undefined;
      point=prev.frame.ball;
      flight={origin:source.ball,offset:{x:point.x-source.ball.x,y:point.y-source.ball.y},
        to:source.actors.find(a=>a.id===meta.target)?.position};
    }else if(meta&&flight&&!owner&&!source.finished){
      const travelled=distance(flight.origin,point),to=flight.to;
      const weight=1-unit(travelled/(to?distance(flight.origin,to)||1:330));
      point={x:point.x+flight.offset.x*weight,y:point.y+flight.offset.y*weight};
      // Bring the ball to the receiving instep, ahead of the player's centre.
      if(to){
        const scale=(1-weight)*Math.min(.4,40/Math.max(1,distance(flight.origin,to)));
        point.x+=(flight.origin.x-to.x)*scale;point.y+=(flight.origin.y-to.y)*scale;
      }
    }else flight=undefined;
    // Fit to the rendered contact in the *current* body frame. A sprint or a
    // cut can carry the hip a boot length past the previous sampled position.
    // Replace only our private presentation samples, never an issued rule frame.
    if(meta&&prev){
      if(strike&&kicker!=null){
        const i=poses.findIndex(p=>p.id===kicker),pose=poses[i];
        const origin=source.actors[i].position;
        const local=contactCoordinates(point,origin,pose.angle);
        const sign=Math.sign(local.side)||1;
        const toe=strike==='shot'?.09:strike==='cross'?.53:.32;
        const reach=Math.max(.012,Math.min(.4,local.forward-.128-.191*Math.cos(toe)));
        const width=Math.max(.055,Math.min(.245,Math.abs(local.side)-.158*Math.sin(toe)));
        // Plant the other foot beside the strike. The anchor stays on one
        // patch of turf throughout the swing, including a change of heading.
        const lateral=-sign*.161,forward=Math.min(.226,reach*.63+.058);
        const c=Math.cos(pose.angle),s=Math.sin(pose.angle);
        const plant={x:origin.x/100+c*lateral+s*forward,z:origin.y/100-s*lateral+c*forward,sign,width,reach};
        pose.plant=plant;
        for(let j=frames.length-1;j>=0;j--){
          const key=frames[j],age=at-key.at;
          if(age>200||key.frame.carrier!==kicker)break;
          const actor=key.poses[i];
          if(age>stepMs&&(key.at-actor.receiveAt<185||key.at-actor.kickAt<240))break;
          const wave=j===0?0:Math.sin(Math.PI*age/200);
          const posesAt=key.poses.slice();
          posesAt[i]={...actor,kickAt:at,plant,work:{...actor.work,strike,backswing:wave*wave}};
          frames[j]={...key,poses:posesAt};
        }
      }else if(owner&&changed&&(event==='first-touch'||event==='receive')){
        const i=poses.indexOf(owner),origin=source.actors[i].position;
        const local=contactCoordinates(point,origin,owner.angle);
        const sign=Math.abs(local.side)>.025?Math.sign(local.side):Math.sign(owner.work.firstTouchSide??1)||1;
        const receiveBoot={sign,reach:Math.max(.055,Math.min(.235,local.forward-.205)),
          width:Math.max(.102,Math.min(.226,Math.abs(local.side)+.041)),drop:unit((prev.height-BALL_RADIUS)/.27)};
        owner.work.receiveBoot=receiveBoot;
        // Give the receiver the full two samples to open the instep.
        for(let j=frames.length-1;j>=0;j--){
          const key=frames[j];
          if(at-key.at>100||key.frame.carrier!==null)break;
          const actor=key.poses[i],posesAt=key.poses.slice();
          posesAt[i]={...actor,receiveAt:at,work:{...actor.work,receiveBoot}};
          frames[j]={...key,poses:posesAt};
        }
      }else if(owner&&at-owner.receiveAt<220){
        owner.work.receiveBoot=prev.poses[poses.indexOf(owner)].work.receiveBoot;
      }
    }
    const metres=prev?distance(point,prev.frame.ball)/100:0;
    const rolling=height>BALL_RADIUS+.04||prev&&prev.height>BALL_RADIUS+.04;
    const roll=(prev?.roll??0)+(rolling?Math.min(metres*.28,seconds*1.6):Math.min(metres,seconds*6))/BALL_RADIUS;
    const focus=meta?.controlled??(owner&&players.get(owner.id)?.actor.attacker?owner.id:prev?.focus??scenario.initial_carrier);
    const spin=prev?rotate(prev.spin,prev.frame.ball,point,roll-prev.roll):{x:0,y:0,z:0,w:1};
    const result={at,spin,frame:{...source,ball:point},poses,focus,controlled:meta?.controlled??null,height,roll};
    frames.push(result);previous=source;
    if(frames.length>capacity)frames.shift();
    return result;
  }
  // Only free practice asks for checkpoints. Save the as-issued sample:
  // a later kick can replace the last four film keys with a wind-up which
  // would be wrong on an alternate run. The raw and displayed balls differ.
  function checkpoint(){
    const sample=frames.at(-1);
    if(!sample||!previous||!details(previous))throw Error('Free practice required');
    return {sample,previous,flight,reception,pressure:contact.snapshot(),
      headings:Array.from(players,([id,p])=>({id,targetAngle:p.targetAngle}))};
  }
  function resume(saved:ReturnType<typeof checkpoint>){
    if(frames.length||!details(saved.previous)||!details(saved.sample.frame))throw Error('Invalid practice film');
    previous=saved.previous;flight=saved.flight;reception=saved.reception;
    for(const [i,pose] of saved.sample.poses.entries()){
      const actor=players.get(pose.id)!;
      actor.angle=pose.angle;actor.targetAngle=saved.headings[i].targetAngle;
      actor.kickAt=pose.kickAt;actor.receiveAt=pose.receiveAt;
    }
    contact.restore(saved.pressure);
    frames.push(saved.sample);
  }
  return {frames,append,checkpoint,resume};
}

export function filmPlant(pose:PlayerSample,position:Point,at:number){
  const plant=pose.plant;
  if(!plant||at<pose.kickAt-(pose.work.practice?200:50)||at-pose.kickAt>=240)return;
  const dx=plant.x-position.x/100,dz=plant.z-position.y/100;
  const sin=Math.sin(pose.angle),cos=Math.cos(pose.angle);
  const scale=Math.min(1,.43/Math.max(.001,Math.hypot(dx,dz)));
  return {sign:plant.sign,reach:plant.reach,width:plant.width,plantX:(dx*cos-dz*sin)*scale,plantZ:(dx*sin+dz*cos)*scale};
}

/** Broadcast lead-in, a slower boot-level cut and a reverse view of the finish. */
export function highlight(at:number,contact:number,shot:boolean,cutAt=320){
  const age=at-contact;
  const ramp=unit((age+450)/300)*unit((850-age)/400);
  const speed=1-.75*ramp*ramp*(3-2*ramp);
  const camera=age< -470?'broadcast':age<cutAt?'touchline':shot?'goal':'follow';
  return {camera,speed} as const;
}
