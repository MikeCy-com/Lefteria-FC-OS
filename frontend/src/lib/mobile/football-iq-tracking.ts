/** Pose-space tracking only. Inputs are metres, radians and presentation time. */
import * as THREE from 'three';
import {FOOTBALL_RADIUS,rollFootballBall} from '../football/equipment.ts';
import {footballDribbleTouch,footballSegmentProgress,FOOTBALL_KICK_MS,FOOTBALL_SEGMENT_MS} from '../football/motion.ts';
import type {FootballPlayer} from '../football/players.ts';

/** Diagonal stick intent is encoded as alternating cardinal commands. Look
 * along the two steps together instead of whipping 90 degrees on every tick.
 * A reversal, a stop or a new direction after a break has no old momentum. */
export function travelHeading(dx:number,dz:number,priorX:number,priorZ:number){
  const length=Math.hypot(dx,dz),before=Math.hypot(priorX,priorZ);
  if(before>.005&&length>.005&&Math.abs(dx*priorX+dz*priorZ)<.05*length*before){
    return Math.atan2(dx/length+priorX/before,dz/length+priorZ/before);
  }
  return Math.atan2(dx,dz);
}

/** Shortest turn with a bounded angular speed and exponential finish. Solve
 * both portions of the turn if the speed limit ends inside a render frame. */
export function turnFootballer(heading:number,target:number,seconds:number){
  const gap=Math.atan2(Math.sin(target-heading),Math.cos(target-heading));
  const rate=17,limit=12,threshold=limit/rate;
  const linear=Math.min(Math.max(0,seconds),Math.max(0,(Math.abs(gap)-threshold)/limit));
  const remaining=(Math.abs(gap)-limit*linear)*Math.exp(-rate*Math.max(0,seconds-linear));
  return heading+Math.sign(gap)*(Math.abs(gap)-remaining);
}

/** A diagonal button hold is sent as X, Z, X, Z. Consecutive midpoints
 * describe its straight centre line, even at unequal display rates. Only
 * shorten a segment when both steps are confirmed. If commands stop between
 * ticks, finish the outstanding half-step without predicting another one. */
export function createRunningLine(){
  const start=new THREE.Vector3(),end=new THREE.Vector3(),confirmed=new THREE.Vector3();
  let dx=0,dz=0,rounded=false,brake=false;
  const settleMs=70;
  function sample(out:THREE.Vector3,elapsed:number,settled=false){
    if(settled){
      start.copy(confirmed);end.copy(confirmed);dx=dz=0;rounded=brake=false;
      return out.copy(confirmed);
    }
    if(brake||rounded&&elapsed>FOOTBALL_SEGMENT_MS){
      const t=THREE.MathUtils.clamp((elapsed-(brake?0:FOOTBALL_SEGMENT_MS))/settleMs,0,1);
      return out.lerpVectors(brake?start:end,confirmed,t*(1+t*(1-t)));
    }
    return out.lerpVectors(start,end,footballSegmentProgress(elapsed));
  }
  function step(next:THREE.Vector3,elapsed:number,continuous:boolean){
    // Sample analytically, including a frame that was never drawn.
    if(continuous)sample(start,elapsed);
    else start.copy(next);
    const x=continuous?next.x-confirmed.x:0,z=continuous?next.z-confirmed.z:0;
    const corner=(dx!==0&&dz===0&&x===0&&z!==0)||(dz!==0&&dx===0&&z===0&&x!==0);
    brake=continuous&&rounded&&x===0&&z===0;
    rounded=corner&&elapsed<FOOTBALL_SEGMENT_MS+settleMs;
    const heading=travelHeading(x,z,rounded?dx:0,rounded?dz:0);
    end.copy(next);
    if(rounded)end.lerp(confirmed,.5);
    confirmed.copy(next);dx=x;dz=z;
    return heading;
  }
  return {step,sample};
}

/** Average the last 60 ms of confirmed travel. On a straight segment the
 * integral is just half a window behind the centre line. At a junction,
 * the outgoing speed replaces the incoming speed gradually over the window.
 * The sample is analytic, including when a display misses a whole command. */
export function createMatchRun(){
  const centre=createRunningLine(),start=new THREE.Vector3(),end=new THREE.Vector3();
  const confirmed=new THREE.Vector3(),offset=new THREE.Vector3(),tailOffset=new THREE.Vector3(),last=new THREE.Vector3();
  const windowMs=60,tailMs=70,duration=FOOTBALL_SEGMENT_MS;
  const displacement={dx:0,dz:0};
  function integrate(out:THREE.Vector3,a:THREE.Vector3,b:THREE.Vector3,span:number,ms:number,lag:THREE.Vector3){
    const t=Math.max(0,ms),left=Math.max(0,1-t/windowMs);
    // The part before the corner still on the old line, then a short
    // coast past the last command until all of the window is at rest.
    const coast=THREE.MathUtils.clamp((t-span)/windowMs,0,1);
    const distance=Math.min(span,t)-windowMs*.5*((1-coast)**2-left*left);
    return out.lerpVectors(a,b,distance/span).addScaledVector(lag,left*left);
  }
  function sample(out:THREE.Vector3,elapsed:number,settled=false){
    if(settled){
      start.copy(confirmed);end.copy(confirmed);offset.setScalar(0);
      return centre.sample(out,elapsed,true);
    }
    if(elapsed<=duration||end.equals(confirmed))return integrate(out,start,end,duration,elapsed,offset);
    // Complete a diagonal's last half-step if another command never arrives.
    return integrate(out,end,confirmed,tailMs,elapsed-duration,tailOffset);
  }
  function step(next:THREE.Vector3,elapsed:number,continuous:boolean){
    if(continuous)sample(last,elapsed);
    const heading=centre.step(next,elapsed,continuous);
    centre.sample(start,0);centre.sample(end,duration);
    tailOffset.subVectors(start,end).multiplyScalar(windowMs/(2*duration));
    confirmed.copy(next);
    if(continuous)offset.subVectors(last,start);
    else offset.setScalar(0);
    return heading;
  }
  function place(position:THREE.Vector3,elapsed:number,settled:boolean){
    const {x,z}=position;
    sample(position,elapsed,settled);
    displacement.dx=position.x-x;displacement.dz=position.z-z;
  }
  return {step,sample,place,displacement};
}

/** Feet make contact on the command. The shoulders and arms keep moving
 * from the last drawn pose, arriving before maximum leg extension at 96 ms.
 * The legs have separate roots, so this cannot move a planted foot. */
export function createPassBlend(player:FootballPlayer){
  const {body,leftArm:left,rightArm:right}=player;
  const joints=[body,left.root,left.joint,left.end,right.root,right.joint,right.end];
  const from=joints.map(joint=>joint.quaternion.clone());
  const local=new THREE.Vector3(),ankle=new THREE.Vector3();
  const support=new THREE.Vector3();
  const boot={sign:1,reach:.115,width:.115,plantX:-.157,plantZ:.045};
  let release=-Infinity;
  let anchored=false;
  function begin(now:number,ball?:THREE.Vector3){
    release=now;anchored=!!ball;
    for(let i=0;i<joints.length;i++)from[i].copy(joints[i].quaternion);
    if(!ball)return;
    // Sample the previous pose, before the next heading moves the feet.
    // Prefer the advancing instep over a high heel still in recovery.
    player.group.worldToLocal(local.copy(ball));
    const l=player.leftLeg.end.getWorldPosition(ankle).distanceTo(ball);
    const r=player.rightLeg.end.getWorldPosition(ankle).distanceTo(ball);
    boot.sign=l<r&&local.x<.125?-1:1;
    boot.reach=THREE.MathUtils.clamp(local.z-.315,.095,.395);
    boot.width=THREE.MathUtils.clamp(boot.sign*local.x-.05,.062,.22);
    // Step into the pass. There can still be part of a stride between the
    // hips and the confirmed stopping point when the ball is played.
    player.group.worldToLocal(local.copy(player.destination));
    const advance=THREE.MathUtils.clamp(local.z,-.12,.26);
    player.group.localToWorld(support.set(-boot.sign*.157,0,.045+advance));
  }
  function strikeFoot(now:number){
    if(!anchored||now-release>=FOOTBALL_KICK_MS||release!==player.kickAt)return;
    // Keep the loaded ankle on one patch of grass as the hips travel and
    // turn. A large gap after a dropped frame must stay within leg reach.
    player.group.worldToLocal(local.copy(support));
    const scale=.43/Math.max(.43,Math.hypot(local.x,local.z));
    boot.plantX=local.x*scale;boot.plantZ=local.z*scale;
    return boot;
  }
  function apply(now:number,active:boolean){
    if(!active||release!==player.kickAt)release=-Infinity;
    const t=(now-release)/72;
    if(t<0||t>=1)return;
    const keep=1-t*t*(3-2*t);
    for(let i=0;i<joints.length;i++)joints[i].quaternion.slerp(from[i],keep);
  }
  return {begin,apply,strikeFoot};
}

/** A driven pass skids at first. Integrate the increasing roll fraction
 * over distance, so splitting the path over more frames adds no extra spin.
 * Walking-speed taps roll without skidding. */
export function passRollDistance(distance:number,speed:number){
  if(speed<=6)return distance;
  const initial=6/speed;
  const slide=speed*(speed-6)/26;
  const s=Math.min(slide,distance);
  return initial*s+(1-initial)*s*s/(2*slide)+Math.max(0,distance-slide);
}

/** The engine announces possession a whole tick before the rendered catch.
 * Stay with the ball until it is within playing distance. At the boot,
 * bias toward the hips to keep individual touches from shaking the view. */
export function touchlineFocus(out:THREE.Vector3,ball:THREE.Vector3,owner?:THREE.Vector3){
  out.copy(ball);
  if(owner){
    const gap=Math.hypot(owner.x-ball.x,owner.z-ball.z);
    const weight=.74*(1-THREE.MathUtils.smoothstep(gap,.50,2));
    out.lerp(owner,weight);
  }
  return out;
}

/** Pan the final eased view just enough for the ball, without changing its
 * yaw, pitch or zoom. The bottom and side frustum planes intersect the
 * ball-height plane at different distances as the user orbits. Reserve a
 * full radius in screen space and depth, including on phone rotation. */
export function guardTouchline(position:THREE.Vector3,look:THREE.Vector3,ball:THREE.Vector3,aspect:number,fov:number){
  const x=position.x-look.x,y=position.y-look.y,z=position.z-look.z;
  const horizontal=Math.hypot(x,z),distance=Math.hypot(horizontal,y);
  if(horizontal<1e-6||!(aspect>0))return;
  const ax=x/horizontal,az=z/horizontal,sin=y/distance,cos=horizontal/distance;
  const dx=ball.x-look.x,dz=ball.z-look.z,drop=look.y-ball.y;
  const toward=ax*dx+az*dz,side=az*dx-ax*dz,r=FOOTBALL_RADIUS;
  const slope=.92*Math.tan(fov*Math.PI/360);
  const near=distance+drop*sin-r;
  const maxToward=(slope*near-drop*cos-r)/(sin+slope*cos);
  const forward=Math.max(0,toward-maxToward);
  const limit=Math.max(0,slope*aspect*(near-(toward-forward)*cos)-r);
  const across=side-THREE.MathUtils.clamp(side,-limit,limit);
  const shiftX=ax*forward+az*across,shiftZ=az*forward-ax*across;
  position.x+=shiftX;position.z+=shiftZ;look.x+=shiftX;look.z+=shiftZ;
}

type Owner=Pick<FootballPlayer,'group'|'angle'|'stride'|'phase'|'moving'>&Partial<Pick<FootballPlayer,'pace'|'turn'>>;

/** The centre of the ball is a boot length, ankle lead and one radius
 * ahead of the hip. The push peaks just before the right foot lands. */
export function bootOffset(out:THREE.Vector3,owner:Owner,moving:boolean,pressure=0,pressureSide=0){
  const stride=moving?owner.stride:0;
  const touch=footballDribbleTouch(owner.phase+.66*Math.PI,stride);
  // The right boot meets the ball just before phase 0.5. Let the ball
  // run out in front after the touch, then let the runner catch it. This
  // opens up a longer stride at speed, without changing the contact point.
  const time=THREE.MathUtils.euclideanModulo(owner.phase/(2*Math.PI)-.45,1);
  const u=Math.min(1,time/.70);
  const drive=(owner.pace??0)*stride*u*u*(1-u)**3/.03456;
  const open=touch.forward+.12+.125*stride+.32*drive;
  // With less room use both insteps. The advancing ankle reaches the ball
  // just before each foot lands. Send the next touch across the body and
  // keep it on the far side of the challenge. Side is already pressure weighted.
  const cut=THREE.MathUtils.clamp((owner.turn??0)/.16,-1,1);
  const tight=pressure+(1-pressure)*cut*cut;
  const instep=Math.cos(owner.phase-.94*Math.PI);
  const close=.43+(.174+.126*instep*instep)*stride;
  const forward=open+(close-open)*tight;
  const side=touch.side+stride*(tight*(.109*instep-touch.side)+.063*cut-.119*pressureSide);
  const sin=Math.sin(owner.angle),cos=Math.cos(owner.angle);
  return out.set(sin*forward+cos*side,FOOTBALL_RADIUS+.014*drive*(1-tight),cos*forward-sin*side);
}

/** Keep one continuous rendered path through release, free travel, trapping
 * and dribbling. The scorer always owns possession and all endpoints. */
export function createBallTrack(ball:THREE.Group){
  const origin=new THREE.Vector3(),end=new THREE.Vector3(),touch=new THREE.Vector3();
  const prior=new THREE.Vector3(),target=new THREE.Vector3();
  const parked=new THREE.Vector3(),cushion=new THREE.Vector3();
  let passSpeed=0,passDistance=0,touchAngle=0,parkedAngle=0;
  let receiving=false,attached=false,arrivalAt=-Infinity,restarting=false,rolling=false,controlAt=-Infinity;
  let catcher:Owner|undefined;
  function control(receiver:Owner){
    controlAt=arrivalAt;
    const yieldDistance=Math.min(.062,passSpeed*.004);
    cushion.set(Math.sin(receiver.angle)*yieldDistance,0,Math.cos(receiver.angle)*yieldDistance);
    bootOffset(parked,receiver,false);
    touchAngle=receiver.angle;
    touch.copy(parked);attached=true;rolling=false;
  }
  function start(now:number,previousStart:number,x:number,z:number,wasFree:boolean,receiver:Owner|undefined,continuous:boolean){
    // A render can fall just before a tick. Sample the old segment at the
    // boundary so a pass at 30 Hz covers the same distance as one at 120 Hz.
    if(continuous&&wasFree)origin.lerp(end,footballSegmentProgress(now-previousStart));
    else if(continuous&&receiving&&catcher&&now>=arrivalAt){
      // The next command can precede the last paint of the catch.
      control(catcher);origin.copy(catcher.group.position).add(touch);
    }
    else origin.copy(ball.position);
    end.set(x,FOOTBALL_RADIUS,z);
    receiving=continuous&&!!receiver;
    catcher=receiver;
    arrivalAt=receiving?now+FOOTBALL_SEGMENT_MS:-Infinity;
    if(!continuous||wasFree||receiver)controlAt=-Infinity;
    restarting=false;
    if(!continuous||wasFree||receiver)attached=false;
    // Prime the catch for an immediate return pass even if the whole tick is
    // undrawn. bootOffset already includes the ball's height above the grass.
    if(receiver)target.set(x,0,z).add(bootOffset(touch,receiver,false));
    if(!continuous||!wasFree){
      passDistance=0;
      passSpeed=continuous?origin.distanceTo(receiver?target:end)*1000/FOOTBALL_SEGMENT_MS:0;
    }
  }
  function draw(owner:Owner|undefined,amount:number,active:boolean,pressure=0,pressureSide=0,now?:number){
    prior.copy(ball.position);
    if(owner&&!receiving)passSpeed=0;
    if(!owner){
      ball.position.lerpVectors(origin,end,amount);attached=false;rolling=false;controlAt=-Infinity;
    }else{
      // Keep a stopped touch fixed while the leg and torso settle. Move
      // towards the receiver's boot during the final tick, including passes
      // that start and finish in the very same command.
      const carrying=active&&!receiving&&owner.moving;
      if(!active||carrying)controlAt=-Infinity;
      if(attached&&!rolling&&carrying){
        parked.copy(touch);parkedAngle=touchAngle;restarting=true;
      }
      if(!attached||!active||owner.moving||receiving){
        bootOffset(touch,owner,carrying,pressure,pressureSide);
        if(restarting&&carrying){
          // On a half-turn, roll around the planted leg. Blending straight
          // through the hips produces a late burst of sideways velocity.
          const angle=owner.angle-parkedAngle;
          const c=Math.cos(angle),s=Math.sin(angle);
          const weight=1-THREE.MathUtils.smoothstep(amount,0,1);
          touch.x+=weight*(c*parked.x+s*parked.z-touch.x);
          touch.z+=weight*(c*parked.z-s*parked.x-touch.z);
          touch.y+=weight*(parked.y-touch.y);
        }
        attached=true;
      }
      touchAngle=owner.angle;
      // The receiving foot yields into the path of a driven ball. Finish
      // at maximum give, leaving the ball parked as the boot opens again.
      if(receiving&&active&&amount>=1&&now!==undefined)control(owner);
      if(controlAt!==-Infinity&&now!==undefined){
        const t=THREE.MathUtils.smoothstep(now-controlAt,0,110);
        touch.copy(parked).addScaledVector(cushion,-t);
        if(t===1)controlAt=-Infinity;
      }
      if(amount>0||!active)rolling=carrying;
      if(!carrying)touch.y=FOOTBALL_RADIUS;
      target.copy(owner.group.position).add(touch);
      if(receiving&&active&&amount<1){
        // Unit incoming velocity, a short coast and zero speed at control.
        const t=Math.max(0,(amount-.5)*2);
        ball.position.lerpVectors(origin,target,amount+.5*t*t*(1-t));
      }else{
        ball.position.copy(target);
        receiving=false;
      }
    }
    if(active){
      const dx=ball.position.x-prior.x,dz=ball.position.z-prior.z;
      const distance=Math.hypot(dx,dz);
      let scale=1;
      if(passSpeed>6&&distance>1e-8){
        const next=passDistance+distance;
        scale=(passRollDistance(next,passSpeed)-passRollDistance(passDistance,passSpeed))/distance;
        passDistance=next;
      }
      rollFootballBall(ball,dx*scale,dz*scale);
    }
    if(owner&&!receiving)passSpeed=0;
  }
  return {start,draw};
}
