import {footballFootstep,footballStrideLength} from './motion.ts';
import type {FootballPlayer} from './players.ts';

/** World displacement since the last draw, in metres. The scene owns the
 * heading and position. Pressure and readiness are presentation weights. */
export type FootballFootwork={
  dx:number;dz:number;pressure:number;ready:number;carrying:boolean;pressureSide?:number;
  strikeFoot?:{sign:number;reach:number;width:number;plantX:number;plantZ:number};
};
type Step=ReturnType<typeof footballFootstep>;
const unit=(x:number)=>Math.max(0,Math.min(1,x));
const cadence=1.75;
const directions=new WeakMap<FootballPlayer,{side:number;forward:number}>();

// A running player can still be looking at the ball on the previous line.
// Resolve movement in the facing frame, easing direction but never position.
function direction(model:FootballPlayer,input:FootballFootwork,seconds:number){
  const {dx,dz}=input,distance=Math.hypot(dx,dz);
  let current=directions.get(model);
  if(distance>.00001){
    const c=Math.cos(model.angle),s=Math.sin(model.angle);
    const side=(dx*c-dz*s)/distance,forward=(dx*s+dz*c)/distance;
    if(!current){
      current={side,forward};
      directions.set(model,current);
    }else{
      const t=1-Math.exp(-26*Math.min(.05,Math.max(0,seconds)));
      current.side+=t*(side-current.side);
      current.forward+=t*(forward-current.forward);
    }
  }else if(!model.stride){
    directions.delete(model);
    current=undefined;
  }
  return current;
}

// A jockey step travels a shorter distance in a quicker cycle. During the
// plant its lateral speed cancels the observed displacement. Use the same
// distance clock, even across a missed draw or a frame-rate change.
function sideStep(step:Step,shufflePhase:number,pace:number,stride:number,side:number,forward:number){
  const shuffle=side*side,back=Math.max(0,-forward);
  step.forward*=forward;
  step.lift*=1-.57*back;
  step.toe*=1-.88*back;
  if(shuffle<.00001)return 0;
  const short=footballFootstep(shufflePhase,1,stride);
  const travel=short.forward*footballStrideLength(pace)/(footballStrideLength(1)*cadence);
  // At sprint speeds the trailing foot starts to peel off the ground before
  // reaching the end of the lateral arc. Keep full speed under the hips.
  const edge=Math.max(0,Math.abs(travel)-.09);
  const reach=travel-Math.sign(travel)*(edge-.056*Math.tanh(edge/.056));
  step.forward+=shuffle*(forward*reach-step.forward);
  // Blending two step clocks naively leaves both feet hanging above the
  // turf. Transfer support through the lower foot during the transition.
  const lift=short.lift*.32+.024*unit(edge/.11)**2;
  const grounded=Math.min(lift,step.lift);
  const primary=shuffle>.5?lift:step.lift;
  step.lift=grounded+Math.abs(1-2*shuffle)*(primary-grounded);
  step.toe=(step.toe+shuffle*(short.toe*.25-step.toe))*unit(step.lift/.04);
  return side*reach;
}

// Fold the heel behind the hips and drive the knee through. Leave the low
// part of the swing unchanged where either instep could touch the ball.
function recovery(step:Step,drive:number){
  const high=unit((step.lift-.04)/.144);
  const bend=high*high*(3-2*high)*drive;
  step.lift+=.096*bend;
  step.toe+=.31*bend*unit(.55-step.forward*2);
}

export function prepareFootwork(model:FootballPlayer,input:FootballFootwork|undefined,seconds:number,
  left:Step,right:Step,free:number){
  if(!input||model.identity.kit==='keeper'||!Number.isFinite(input.dx+input.dz+input.ready+
    input.pressure+(input.pressureSide??0)+model.angle+seconds)){
    directions.delete(model);
    return;
  }
  const {phase,stride,pace,lean,turn}=model;
  const {side=0,forward=1}=direction(model,input,seconds)??{};
  const ready=unit(input.ready)*free,pressure=unit(input.pressure)*free;
  const defence=input.carrying?0:pressure,shield=input.carrying?pressure:0;
  const lead=model.identity.id%2===0?-1:1;
  const opening=lead*ready*(1-stride);
  const slide=input.carrying?0:Math.abs(side);
  const retreat=input.carrying?0:Math.max(0,-forward);
  const check=Math.max(slide,retreat)*stride*free;
  const start=unit((lean-.10*pace)*7)*stride*free;
  const brake=unit((.10*pace-lean)*6)*free;
  const bank=Math.max(-1,Math.min(1,turn/.16))*stride*free;
  const load=Math.abs(bank);
  const threat=Math.max(-1,Math.min(1,input.pressureSide??0));
  const drive=(.82*pace+.18*start)*Math.max(0,forward)*(1-.66*defence);

  let lx=0,rx=0;
  if(!input.carrying){
    lx=sideStep(left,phase*cadence,pace,stride,side,forward);
    rx=sideStep(right,phase*cadence+Math.PI,pace,stride,side,forward);
  }else{
    // Gather the trailing leg under the hips while pivoting on the ball.
    // The advancing boot keeps its original travel and touch phase.
    const gather=.64*unit(1-forward);
    left.forward*=1-gather*unit(-left.forward/.18);
    right.forward*=1-gather*unit(-right.forward/.18);
  }
  recovery(left,drive);recovery(right,drive);

  // The outside leg provides the base for a cut. Widen it most as the hips
  // pass over the boot, leaving either advancing toe on the dribble line.
  const space=1-.82*slide*stride;
  const base=(.104+.051*pace)*slide*stride+space*(.047*defence+.024*ready+.035*retreat*stride);
  lx-=base+.133*space*Math.max(0,bank)*unit(1-left.forward*5);
  rx+=base+.133*space*Math.max(0,-bank)*unit(1-right.forward*5);
  const shieldLeft=shield*(.22+.78*Math.max(0,-threat));
  const shieldRight=shield*(.22+.78*Math.max(0,threat));
  return {
    lx:lx*free,rx:rx*free,
    lateral:slide*slide*stride*free,reverse:retreat*free,
    stagger:.109*opening-.092*Math.abs(opening)+.048*check*lead,
    open:.13*defence+.081*ready+.072*check,
    shift:-.038*bank-.035*threat*shield+.043*opening+.021*side*check,
    drop:.034*start+.022*brake+.033*load+.054*defence+.025*check+.011*shield,
    pitch:.106*start-.051*brake+.058*defence-.085*retreat*stride*free+.042*shield,
    twist:.152*bank+.16*opening+.113*check*side-.16*threat*shield,
    roll:-.118*bank-.075*side*check+.058*threat*shield,
    balance:unit(.69*defence+.34*ready+.46*check+.36*load+.16*brake),
    shieldLeft,shieldRight
  };
}

export function balanceArm(arm:FootballPlayer['leftArm'],sign:number,balance:number,shield:number){
  // Lengthen the arm on the side of pressure, without ever reaching into
  // another actor's transform or using it to decide the result of a tackle.
  const spread=unit(balance*.7+shield);
  arm.root.rotation.x+=(-.12-arm.root.rotation.x)*spread;
  arm.root.rotation.z+=(sign*(.86+.44*shield)-arm.root.rotation.z)*spread;
  arm.joint.rotation.x+=(-.64+.29*shield-arm.joint.rotation.x)*spread;
  arm.end.rotation.z-=sign*.17*spread;
}
