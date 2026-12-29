import {footballDribbleTouch} from '../football/motion.ts';
import {BALL_RADIUS} from '../football/ball-size.ts';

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

export type Owner={angle:number;stride:number;phase:number;moving:boolean;pace?:number;turn?:number};

/** The centre of the ball is a boot length, ankle lead and one radius
 * ahead of the hip. The push peaks just before the right foot lands. */
export function bootOffset<T>(out:{set:(x:number,y:number,z:number)=>T},owner:Owner,moving:boolean,pressure=0,pressureSide=0){
  const stride=moving?owner.stride:0;
  const touch=footballDribbleTouch(owner.phase+.66*Math.PI,stride);
  // The right boot meets the ball just before phase 0.5. Let the ball
  // run out in front after the touch, then let the runner catch it. This
  // opens up a longer stride at speed, without changing the contact point.
  const time=((owner.phase/(2*Math.PI)-.45)%1+1)%1;
  const u=Math.min(1,time/.70);
  const drive=(owner.pace??0)*stride*u*u*(1-u)**3/.03456;
  const open=touch.forward+.12+.125*stride+.32*drive;
  // With less room use both insteps. The advancing ankle reaches the ball
  // just before each foot lands. Send the next touch across the body and
  // keep it on the far side of the challenge. Side is already pressure weighted.
  const cut=Math.max(-1,Math.min(1,(owner.turn??0)/.16));
  const tight=pressure+(1-pressure)*cut*cut;
  const instep=Math.cos(owner.phase-.94*Math.PI);
  const close=.43+(.174+.126*instep*instep)*stride;
  const forward=open+(close-open)*tight;
  const side=touch.side+stride*(tight*(.109*instep-touch.side)+.063*cut-.119*pressureSide);
  const sin=Math.sin(owner.angle),cos=Math.cos(owner.angle);
  return out.set(sin*forward+cos*side,BALL_RADIUS+.014*drive*(1-tight),cos*forward-sin*side);
}

