/**
 * Local training ground. Reuse the renderer’s pitch/position units, never the
 * assessed command stream, run identifiers, evidence or score. One step is
 * one sample of simulation time regardless of display or playback speed.
 */
import {validPassingScenario,type PassingFrame,type PassingScenario,type Point} from './football-iq-engine.ts';
import {footballGoal} from '../football/pitch-goal.ts';
import {BALL_RADIUS as radius} from '../football/ball-size.ts';

export const PRACTICE_STEP_MS=50;
export type PracticeGait='walk'|'jog'|'run'|'sprint';
export type PracticeAction='pass'|'cross'|'shoot'|'call'|'switch';
export type PracticeEvent='pass'|'cross'|'shot'|'goal'|'miss'|'receive'|'first-touch'|'intercept'|'switch';
export type PracticeInput={
  /** Pitch-space direction. Holding this while a pass arrives directs the first touch. */
  move?:Point;gait?:PracticeGait;close?:boolean;
  action?:PracticeAction;target?:number;aim?:Point;power?:number;
};
export type PracticeFrame=PassingFrame&{
  practice:{
    controlled:number;gait:PracticeGait;close:boolean;
    /** Metres to ball centre, including the radius. Positions are in centimetres. */
    height:number;event:PracticeEvent|null;target:number|null;from:number|null;direction:Point|null;
  };
};

export function practiceScenario():PassingScenario{
  return {
    rule_version:1,width:3200,height:2100,tick_limit:1200,move_speed:50,pressure_speed:30,
    ball_speed:200,contact_radius:40,initial_carrier:9,
    actors:[
      {id:9,attacker:true,start:{x:1550,y:1050}},
      {id:11,attacker:true,start:{x:2370,y:580}},
      {id:7,attacker:true,start:{x:2260,y:1580}},
      {id:10,attacker:true,start:{x:990,y:1270}},
      {id:2,attacker:false,start:{x:1910,y:360}},
      {id:4,attacker:false,start:{x:2690,y:1390}},
      {id:5,attacker:false,start:{x:1190,y:470}}
    ]
  };
}

type Player={id:number;attacker:boolean;home:Point;position:Point;velocity:Point};
type Flight={
  kind:'pass'|'cross'|'shot';from:number;target:Player|null;
  start:Point;end:Point;release:number;steps:number;rise:number;runner?:Point;
};
// Private to free play. The flight refers to an ID, never a Player from a
// different run. Frames carry the physical ball before the renderer offsets it.
export type PracticeSnapshot={
  frame:PracticeFrame;
  velocities:Point[];
  flight:(Omit<Flight,'target'>&{target:number|null})|null;
};
const dt=PRACTICE_STEP_MS/1000;
// Planar velocities in cm/s. A change of pace accelerates through the
// intermediate speeds instead of changing the step length on one frame.
const speed:Record<PracticeGait,number>={walk:155,jog:315,run:510,sprint:750};
const zero=()=>({x:0,y:0});
const clamp=(value:number,lo:number,hi:number)=>Math.max(lo,Math.min(hi,value));
const distance=(a:Point,b:Point)=>Math.hypot(a.x-b.x,a.y-b.y);
const between=(a:Point,b:Point,t:number)=>({x:a.x+(b.x-a.x)*t,y:a.y+(b.y-a.y)*t});
function unit(vector?:Point):Point|null{
  if(!vector)return null;
  const length=Math.hypot(vector.x,vector.y);
  return Number.isFinite(length)&&length>.001?{x:vector.x/length,y:vector.y/length}:null;
}

function position(flight:Flight,u:number){
  // A ground pass loses speed approaching the receiver. An aerial release
  // has almost uniform horizontal travel and a ballistic vertical arc.
  const drag=flight.kind==='pass'?.19:.035;
  return between(flight.start,flight.end,u+drag*u*(1-u));
}
function altitude(flight:Flight,u:number){
  if(flight.kind==='pass')return radius;
  const seconds=flight.steps*dt;
  return radius+flight.rise*u+4.905*seconds*seconds*u*(1-u);
}

/** Test the whole step relative to the moving defender. A fast shot can
 * travel further than the entire reach of a player in a single sample. */
function closestApproach(a:Point,b:Point,old:Point,current:Point){
  const px=a.x-old.x,py=a.y-old.y;
  const dx=b.x-current.x-px,dy=b.y-current.y-py;
  const squared=dx*dx+dy*dy;
  const t=squared?clamp(-(px*dx+py*dy)/squared,0,1):0;
  return {t,distance:Math.hypot(px+t*dx,py+t*dy)};
}

export function createFootballPractice(scenario:PassingScenario=practiceScenario()){
  if(!validPassingScenario(scenario))throw new Error('Invalid practice pitch');
  const {width,height,contact_radius:margin,initial_carrier}=scenario;
  const goal=footballGoal(width/100,height/100);
  const line=width/2+goal.line*100;
  const center=height/2;
  const lineup=scenario.actors.map(actor=>({...actor,start:{...actor.start}}));
  const teammates=lineup.filter(a=>a.attacker).map(a=>a.id);
  const players:Player[]=[];
  let tick=0,controlled=initial_carrier,carrier:number|null=initial_carrier;
  let gait:PracticeGait='jog',close=false,ball=zero(),elevation=radius;
  let flight:Flight|null=null,finished=false;
  let event:PracticeEvent|null=null,from:number|null=null,target:number|null=null,direction:Point|null=null;

  function frame():PracticeFrame{
    return {
      tick,carrier,ball:{...ball},finished,
      actors:players.map(p=>({id:p.id,position:{...p.position}})),
      practice:{controlled,gait,close,height:elevation,event,from,target,direction:direction&&{...direction}}
    };
  }
  function actor(id:number){return players.find(p=>p.id===id)!;}
  function reset(){
    players.length=0;
    for(const a of lineup)players.push({id:a.id,attacker:a.attacker,home:a.start,position:{...a.start},velocity:zero()});
    tick=0;carrier=controlled=initial_carrier;gait='jog';close=finished=false;
    flight=null;event=null;target=from=null;direction=null;
    ball={...actor(initial_carrier).position};elevation=radius;
    return frame();
  }
  function move(player:Player,heading:Point|null,maximum:number){
    const p=player.position,v=player.velocity;
    const desired=heading?{x:heading.x*maximum,y:heading.y*maximum}:zero();

    const braking=v.x*(desired.x-v.x)+v.y*(desired.y-v.y)<0;
    // Load the outside leg before driving away at a sharp angle.
    const momentum=Math.hypot(v.x,v.y);
    const align=heading&&momentum>0?(v.x*heading.x+v.y*heading.y)/momentum:1;
    const turn=clamp((.72-align)*1.45,0,1)*clamp((momentum-240)/300,0,1);
    const cut=1-.56*turn;
    desired.x*=cut;desired.y*=cut;
    const acceleration=braking?1350:player.attacker?810:590;
    const change=distance(v,desired);
    const next=between(v,desired,change?Math.min(1,acceleration*dt/change):1);
    const x=clamp(p.x+dt*next.x,margin,width-margin);
    const y=clamp(p.y+dt*next.y,margin,height-margin);
    // Keep an occupied lane closed while still permitting a slide along it.
    function clear(x:number,y:number){
      return players.every(other=>other===player||Math.hypot(other.position.x-x,other.position.y-y)>=2*margin);
    }
    const dest=clear(x,y)?{x,y}:clear(x,p.y)?{x,y:p.y}:clear(p.x,y)?{x:p.x,y}:p;
    player.velocity={x:(dest.x-p.x)/dt,y:(dest.y-p.y)/dt};
    player.position=dest;
  }

  // Read the current ball, not a future replay frame. The near-side outlet
  // checks towards it, the far-side runner moves inside, and a marked player
  // looks for space away from opponents. Stop once the lane is available.
  function reposition(player:Player,previous:Point[]){
    const anchor=actor(initial_carrier).home;
    const advance=clamp(ball.x-anchor.x,-950,950);
    const lateral=clamp(ball.y-anchor.y,-700,700);
    const activity=clamp(Math.hypot(advance,lateral)/210,0,1);
    const {home,position}=player;
    let x=home.x,y=home.y;
    if(player.attacker){
      const wing=Math.sign(home.y-anchor.y);
      const sameSide=wing*lateral;
      x+=.43*advance-.23*sameSide;
      y+=.31*lateral+.09*wing*advance;
      for(const [i,other] of players.entries()){
        if(other===player)continue;
        const p=previous[i],gap=distance(position,p);
        const space=other.attacker?230:340;
        const away=activity*Math.max(0,1-gap/space)*145/Math.max(1,gap);
        x+=(position.x-p.x)*away;y+=(position.y-p.y)*away;
      }
    }else{
      // Cover across the pitch as a unit without sending every defender
      // after the ball or closing the beginner's starting lane on a timer.
      x+=.17*advance;
      y+=.42*lateral;
    }
    const gap=Math.hypot(x-position.x,y-position.y);
    move(player,gap>6?unit({x:x-position.x,y:y-position.y}):null,Math.min(player.attacker?285:190,gap*2.7));
  }

  function release(input:PracticeInput){
    if(carrier===null||flight)return;
    const action=input.action,calling=action==='call';
    if(calling?carrier===controlled:carrier!==controlled)return;
    const kind=calling?'pass':action==='shoot'?'shot':action;
    if(kind!=='pass'&&kind!=='cross'&&kind!=='shot')return;
    const owner=actor(carrier),start={...owner.position};
    const power=Number.isFinite(input.power)?clamp(input.power!,0,1):.6;
    let receiver:Player|null=null,end:Point,runner:Point|undefined;
    if(kind==='shot'){
      // The centre must finish one radius beyond the far goal line. A pitch
      // tap sets the lateral aim, not a second destination for the player.
      const aim=input.aim?.y;
      end={x:line+100*radius,y:Number.isFinite(aim)?clamp(aim!,0,height):center-goal.width*17};
    }else{
      const id=calling?controlled:input.target??teammates.find(id=>id!==carrier);
      if(id===undefined||id===carrier||!teammates.includes(id))return;
      receiver=actor(id);
      // The receiver sets for the pass. The stick now chooses which way to
      // take it, without bending an already released ball towards a runner.
      end={...receiver.position};controlled=id;
      // Play a call into the runner's path. Fix the point at release and
      // verify that both the run and its endpoint are clear before leading.
      const speed=Math.hypot(receiver.velocity.x,receiver.velocity.y);
      if(calling&&speed>90){
        const seconds=Math.min(.48,distance(start,end)/(800+900*power)*.72,245/speed);
        const point={x:clamp(end.x+receiver.velocity.x*seconds,margin,width-margin),
          y:clamp(end.y+receiver.velocity.y*seconds,margin,height-margin)};
        if(players.every(p=>p===receiver||closestApproach(end,point,p.position,p.position).distance>margin*2+30)){
          runner=end;end=point;
        }
      }
      if(!runner)receiver.velocity=zero();
    }
    const metres=distance(start,end)/100;
    const duration=kind==='pass'?metres/(8+9*power):kind==='shot'?metres/(16+13*power):
      clamp(.77+metres/(12+power*7),Math.min(1.35,metres*.3),2.6);
    const steps=Math.max(2,Math.round(duration/dt));
    from=carrier;target=receiver?.id??null;event=kind;
    direction=unit({x:end.x-start.x,y:end.y-start.y});
    flight={kind,from,target:receiver,start,end,runner,release:tick,steps,rise:kind==='shot'?.28+power*1.35:0};
    ball=start;carrier=null;
  }
  function intercept(defender:Player){
    event='intercept';finished=true;flight=null;
    from??=carrier;carrier=defender.id;
    ball={...defender.position};elevation=radius;
  }
  function advanceBall(intent:Point|null,previous:Point[]){
    if(!flight)return;
    const f=flight,elapsed=tick-f.release,u=elapsed/f.steps;
    const next=position(f,u);
    let first=Infinity,blocked:Player|undefined;
    for(const [i,p] of players.entries()){
      if(p.attacker)continue;
      const hit=closestApproach(ball,next,previous[i],p.position);
      const h=altitude(f,(elapsed-1+hit.t)/f.steps);
      if(hit.t<first&&hit.distance<=margin+100*radius&&h<=1.7){
        first=hit.t;blocked=p;
      }
    }
    if(blocked){intercept(blocked);return;}
    ball=next;elevation=altitude(f,u);
    if(elapsed<f.steps)return;
    flight=null;
    if(!f.target){
      const clearance=100*(radius+.045);
      const inside=Math.abs(next.y-center)+clearance<goal.width*50&&elevation+clearance/100<goal.height;
      event=inside?'goal':'miss';finished=true;
      return;
    }
    const receiver=f.target;
    if(f.runner&&distance(receiver.position,next)>margin){
      // A runner can be crowded out after release. Never teleport a player.
      const nearest=players.filter(p=>!p.attacker).sort((a,b)=>distance(a.position,next)-distance(b.position,next))[0];
      if(nearest&&distance(nearest.position,next)<=2*margin+100*radius){intercept(nearest);return;}
      event='miss';finished=true;return;
    }
    carrier=receiver.id;ball={...receiver.position};elevation=radius;
    direction=intent;event=direction?'first-touch':'receive';
    if(direction){
      const push=close?158:305;
      receiver.velocity={x:direction.x*push,y:direction.y*push};
    }
  }

  function step(input:PracticeInput={}):PracticeFrame{
    if(finished)return frame();
    tick++;event=null;direction=null;
    if(input.gait&&Object.hasOwn(speed,input.gait))gait=input.gait;
    if(typeof input.close==='boolean')close=input.close;
    const intent=unit(input.move);
    if(!flight){
      target=from=null;
      if(input.action==='switch'){
        const id=input.target??teammates[(teammates.indexOf(controlled)+1)%teammates.length];
        if(teammates.includes(id)&&id!==controlled){controlled=id;event='switch';}
      }else release(input);
    }
    // A defender only closes a nearby lane. The opening shape gives a
    // beginner time to look around without losing possession on a timer.
    const previous=players.map(p=>p.position);
    // Close more cautiously on a set receiver than a runner at full pace.
    const velocity=carrier===null?null:actor(carrier).velocity;
    const closingSpeed=velocity?Math.min(238,108+.36*Math.hypot(velocity.x,velocity.y)):238;
    let pressing:Player|undefined,nearest=460;
    for(const player of players){
      if(player.attacker)continue;
      const gap=distance(player.position,ball);
      if(gap<nearest){nearest=gap;pressing=player;}
    }
    for(const player of players){
      if(player===flight?.target){
        if(flight.runner&&tick>flight.release){
          const u=(tick-flight.release)/flight.steps;
          const destination=between(flight.runner,flight.end,u*(1+.25*(1-u)));
          const delta={x:destination.x-player.position.x,y:destination.y-player.position.y};
          const step=Math.hypot(delta.x,delta.y);
          if(step<=speed.sprint*dt&&players.every(p=>p===player||distance(p.position,destination)>=2*margin)){
            player.position=destination;
            player.velocity={x:delta.x/dt,y:delta.y/dt};
          }else player.velocity=zero();
        }
        continue;
      }
      if(player.id===flight?.from){
        move(player,null,0);
      }else if(player.id===controlled||player.id===carrier){
        const tight=close&&player.id===carrier;
        const selected=player.id===controlled;
        move(player,selected?intent:null,tight?Math.min(430,speed[gait]*.77):speed[gait]);
      }else if(player===pressing){
        move(player,unit({x:ball.x-player.position.x,y:ball.y-player.position.y}),closingSpeed);
      }else reposition(player,previous);
    }
    if(flight){
      if(tick!==flight.release)advanceBall(intent,previous);
    }else if(carrier!==null){
      const owner=actor(carrier);
      ball={...owner.position};elevation=radius;
      const exposed=close?2:12+Math.hypot(owner.velocity.x,owner.velocity.y)*.019;
      const challenge=players.find(p=>!p.attacker&&distance(p.position,ball)<=2*margin+exposed);
      if(challenge)intercept(challenge);
    }
    return frame();
  }
  function snapshot():PracticeSnapshot{
    return {frame:frame(),velocities:players.map(p=>({...p.velocity})),
      flight:flight?{...flight,target:flight.target?.id??null,start:{...flight.start},end:{...flight.end},
        runner:flight.runner&&{...flight.runner}}:null};
  }
  function restore(saved:PracticeSnapshot){
    const {frame:f,velocities,flight:arc}=saved;
    if(f.finished||f.actors.length!==players.length||f.actors.some((a,i)=>a.id!==players[i].id)||
       velocities.length!==players.length||!!arc!==(f.carrier===null)||
       arc&&arc.target!==null&&!teammates.includes(arc.target))throw Error('Invalid practice snapshot');
    for(const [i,p] of players.entries()){
      p.position={...f.actors[i].position};p.velocity={...velocities[i]};
    }
    tick=f.tick;carrier=f.carrier;ball={...f.ball};finished=false;
    ({controlled,gait,close,event,from,target,height:elevation}=f.practice);
    direction=f.practice.direction&&{...f.practice.direction};
    flight=arc?{...arc,target:arc.target===null?null:actor(arc.target)}:null;
    return frame();
  }
  return {initial:reset(),step,reset,snapshot,restore};
}
