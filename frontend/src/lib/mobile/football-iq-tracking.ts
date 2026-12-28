/** Pose-space tracking only. Inputs are metres, radians and presentation time. */
import * as THREE from 'three';
import {FOOTBALL_RADIUS,rollFootballBall} from '../football/equipment.ts';
import {footballDribbleTouch,footballSegmentProgress,FOOTBALL_SEGMENT_MS} from '../football/motion.ts';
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

type Owner=Pick<FootballPlayer,'group'|'angle'|'stride'|'phase'|'moving'>;

/** The centre of the ball is a boot length, ankle lead and one radius
 * ahead of the hip. The push peaks just before the right foot lands. */
export function bootOffset(out:THREE.Vector3,owner:Owner,moving:boolean){
  const stride=moving?owner.stride:0;
  const touch=footballDribbleTouch(owner.phase+.66*Math.PI,stride);
  const forward=touch.forward+.12+.125*stride;
  const sin=Math.sin(owner.angle),cos=Math.cos(owner.angle);
  return out.set(sin*forward+cos*touch.side,FOOTBALL_RADIUS,cos*forward-sin*touch.side);
}

/** Keep one continuous rendered path through release, free travel, trapping
 * and dribbling. The scorer always owns possession and all endpoints. */
export function createBallTrack(ball:THREE.Group){
  const origin=new THREE.Vector3(),end=new THREE.Vector3(),touch=new THREE.Vector3();
  const prior=new THREE.Vector3(),target=new THREE.Vector3();
  const parked=new THREE.Vector3();
  let receiving=false,attached=false,arrivalAt=-Infinity,restarting=false,rolling=false;
  function start(now:number,previousStart:number,x:number,z:number,wasFree:boolean,receiver:Owner|undefined,continuous:boolean){
    // A render can fall just before a tick. Sample the old segment at the
    // boundary so a pass at 30 Hz covers the same distance as one at 120 Hz.
    if(continuous&&wasFree)origin.lerp(end,footballSegmentProgress(now-previousStart));
    else if(continuous&&receiving&&now>=arrivalAt)origin.copy(target);
    else origin.copy(ball.position);
    end.set(x,FOOTBALL_RADIUS,z);
    receiving=continuous&&!!receiver;
    arrivalAt=receiving?now+FOOTBALL_SEGMENT_MS:-Infinity;
    restarting=false;
    if(!continuous||wasFree||receiver)attached=false;
    // Prime the catch for an immediate return pass even if the whole tick is
    // undrawn. bootOffset already includes the ball's height above the grass.
    if(receiver)target.set(x,0,z).add(bootOffset(touch,receiver,false));
  }
  function draw(owner:Owner|undefined,amount:number,active:boolean){
    prior.copy(ball.position);
    if(!owner){
      ball.position.lerpVectors(origin,end,amount);attached=false;rolling=false;
    }else{
      // Keep a stopped touch fixed while the leg and torso settle. Move
      // towards the receiver's boot during the final tick, including passes
      // that start and finish in the very same command.
      const carrying=active&&!receiving&&owner.moving;
      if(attached&&!rolling&&carrying){
        parked.copy(touch);restarting=true;
      }
      if(!attached||!active||owner.moving||receiving){
        bootOffset(touch,owner,carrying);
        if(restarting&&carrying){
          const t=Math.min(1,amount*1.6);
          touch.lerp(parked,1-t*t*(3-2*t));
        }
        attached=true;
      }
      if(amount>0||!active)rolling=carrying;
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
    if(active)rollFootballBall(ball,ball.position.x-prior.x,ball.position.z-prior.z);
  }
  return {start,draw};
}
