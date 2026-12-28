/** Presentation measurements only. None of these values enter Rule V1. */
export const FOOTBALL_SEGMENT_MS=100;
export const FOOTBALL_KICK_MS=240;
export const FOOTBALL_RECEIVE_MS=220;
const tau=Math.PI*2;
const clamp=(value:number,min:number,max:number)=>Math.max(min,Math.min(max,value));
const smooth=(value:number)=>value*value*(3-2*value);
const cycle=(phase:number)=>((phase/tau)%1+1)%1;

export type FootballMotion={phase:number;stride:number;pace:number;lean:number;turn:number};

/** A segment never predicts beyond the latest canonical endpoint. */
export function footballSegmentProgress(elapsedMs:number,settled=false):number{
  if(settled)return 1;
  return Number.isFinite(elapsedMs)?clamp(elapsedMs/FOOTBALL_SEGMENT_MS,0,1):1;
}

// One full cycle of the same leg, in metres. Together with the stance duration
// this keeps the planted ankle within 38 cm of the hip at every speed.
export function footballStrideLength(pace:number):number{return 1.18+clamp(pace,0,1)*1.2;}

const paceRate=14,poseRate=18;

/**
 * Phase comes from metres actually travelled, not a running clock. Blending
 * only settles the pose: it cannot move the player or advance another step.
 */
export function nextFootballMotion(previous:FootballMotion,metres:number,seconds:number,
  headingChange:number,active=true):FootballMotion{
  const phase=Number.isFinite(previous.phase)?previous.phase:0;
  if(!active)return {phase,stride:0,pace:0,lean:0,turn:0};
  const delta=Number.isFinite(seconds)?clamp(seconds,0,.05):0;
  const distance=Number.isFinite(metres)?Math.max(0,metres):0;
  if(delta===0)return {phase,stride:previous.stride,pace:previous.pace,lean:previous.lean,turn:previous.turn};
  const speed=distance/delta,target=clamp(speed/5.5,0,1);
  const paceDecay=Math.exp(-paceRate*delta),poseDecay=Math.exp(-poseRate*delta);
  const difference=previous.pace-target,pace=target+difference*paceDecay;
  // Integrate speed / stride length over the whole frame. Stride length is
  // linear in the exponentially eased pace, so the integral has a closed form.
  // Sampling just the end of the frame made the first strides depend on FPS.
  const lengthRatio=footballStrideLength(pace)/footballStrideLength(previous.pace);
  const cycles=distance/footballStrideLength(target)*(1+Math.log(lengthRatio)/(paceRate*delta));

  // Track the same changing pace with a second filter. The acceleration term
  // briefly tips the torso ahead of the hips on launch and back when braking.
  const transient=difference*poseRate*(paceDecay-poseDecay)/(poseRate-paceRate);
  const load=target*(1-poseDecay)+transient;
  const lean=previous.lean*poseDecay+.1*load-.026*paceRate*transient;
  const bank=Number.isFinite(headingChange)?clamp(headingChange/delta*.035,-.16,.16):0;
  const turn=previous.turn*poseDecay+bank*load;
  // Ease down to a small weight shift for tiny corrections near a destination.
  const stride=previous.stride*poseDecay+smooth(clamp(speed/.65,0,1))*(1-poseDecay);
  return {phase:phase+cycles*tau,
    stride:!distance&&stride<.001?0:stride,pace:!distance&&pace<.001?0:pace,
    lean:!distance&&Math.abs(lean)<.0001?0:lean,turn:!distance&&Math.abs(turn)<.0001?0:turn};
}

// Integral of 1 - smoothstep(t). The foot leaves and meets the turf moving
// backwards at body speed. Reverse it gradually just outside support.
const releaseDistance=(t:number)=>t-t*t*t*(1-.5*t);

/** The stance foot travels back at the same rate as the body travels forward. */
export function footballFootstep(phase:number,pace:number,stride:number):{forward:number;lift:number;toe:number}{
  const value=cycle(phase),amount=clamp(stride,0,1),speed=clamp(pace,0,1);
  if(amount===0)return {forward:0,lift:0,toe:0};
  const length=footballStrideLength(speed),stance=.56-speed*.27,step=length*stance/2;
  if(value<stance)return {forward:step*(1-2*value/stance)*amount,lift:0,toe:0};
  const progress=(value-stance)/(1-stance),edge=Math.min(progress,1-progress);
  const reversal=.042,travel=length*(1-stance)*reversal;
  let forward:number;
  if(edge<reversal){
    forward=(progress<.5?-1:1)*(step+travel*releaseDistance(edge/reversal));
  }else{
    // Let the knee fold with the heel still tucked behind the runner before
    // driving the thigh through. Both ends retain a zero slope and curvature.
    const u=(progress-reversal)/(1-2*reversal);
    const t=u-speed*.83*u*u*(1-u)*(1-u);
    const sweep=t*t*t*(10+t*(6*t-15));
    forward=(step+travel*.5)*(2*sweep-1);
  }
  // The heel rises earlier in recovery. The toe lifts before touchdown,
  // with zero vertical and angular velocity at both ends of the swing.
  const swing=Math.sin(progress*Math.PI),roll=Math.sin(progress*tau);
  const recovery=progress+(.036+.048*speed)*swing*swing;
  const heel=Math.sin(recovery*Math.PI);
  return {forward:forward*amount,lift:heel*heel*amount*(.075+speed*.111),
    toe:swing*swing*amount*(.074+speed*.014+.2*roll)};
}

/** A short push and recovery at the right boot; never a separate ball simulation. */
export function footballDribbleTouch(phase:number,stride:number,enabled=true):{forward:number;side:number;height:number}{
  if(!enabled)return {forward:.31,side:.105,height:.116};
  const amount=clamp(stride,0,1),value=(cycle(phase+Math.PI)-.06+1)%1,contact=.2;
  const push=value<contact?smooth(value/contact):1-smooth((value-contact)/(1-contact));
  return {forward:.31+push*.17*amount,side:.105+Math.sin(value*tau)*.022*amount,height:.116};
}

/** The first pass frame is contact/follow-through, never an added wind-up delay. */
export function footballContactPose(kickAge:number,receiveAge:number,enabled=true):{kick:number;follow:number;receive:number}{
  if(!enabled)return {kick:0,follow:0,receive:0};
  const kicking=kickAge>=0&&kickAge<FOOTBALL_KICK_MS,receiving=receiveAge>=0&&receiveAge<FOOTBALL_RECEIVE_MS;
  const progress=kicking?kickAge/FOOTBALL_KICK_MS:1;
  const recovery=1-progress;
  // A short, smooth follow-through peaks 40% into the kick window.
  return {kick:kicking?1-smooth(progress):0,follow:.6*(progress/.4)**2*(recovery/.6)**3,
    receive:receiving?1-smooth(receiveAge/FOOTBALL_RECEIVE_MS):0};
}
