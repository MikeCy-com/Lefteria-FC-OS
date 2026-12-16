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

export function footballStrideLength(pace:number):number{return 1.18+clamp(pace,0,1)*1.35;}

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
  const moving=distance>.00001,speed=moving?distance/delta:0;
  const pace=clamp(speed/5.5,0,1),blend=1-Math.exp(-delta*20);
  const stride=previous.stride+((moving?1:0)-previous.stride)*blend;
  const displayedPace=previous.pace+(pace-previous.pace)*blend;
  const acceleration=clamp((pace-previous.pace)/delta,-5,5);
  const lean=previous.lean+(displayedPace*.1+acceleration*.007-previous.lean)*blend;
  const turnTarget=Number.isFinite(headingChange)?clamp(headingChange/delta*.035,-.16,.16)*displayedPace:0;
  return {phase:phase+distance/footballStrideLength(displayedPace)*tau,
    stride:stride<.001?0:stride,pace:displayedPace<.001?0:displayedPace,
    lean:Math.abs(lean)<.0001?0:lean,turn:previous.turn+(turnTarget-previous.turn)*blend};
}

/** The stance foot travels back at the same rate as the body travels forward. */
export function footballFootstep(phase:number,pace:number,stride:number):{forward:number;lift:number;toe:number}{
  const value=cycle(phase),amount=clamp(stride,0,1),speed=clamp(pace,0,1);
  if(amount===0)return {forward:0,lift:0,toe:0};
  const stance=.56-speed*.27,step=footballStrideLength(speed)*stance/2;
  if(value<stance)return {forward:step*(1-2*value/stance)*amount,lift:0,toe:0};
  const progress=(value-stance)/(1-stance),swing=Math.sin(progress*Math.PI);
  return {forward:-step*Math.cos(Math.PI*progress)*amount,
    lift:swing*(.075+speed*.115)*amount,toe:swing*.18*amount};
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
  return {kick:kicking?1-progress:0,follow:kicking?Math.sin(progress*Math.PI)*(1-progress):0,
    receive:receiving?1-smooth(receiveAge/FOOTBALL_RECEIVE_MS):0};
}
