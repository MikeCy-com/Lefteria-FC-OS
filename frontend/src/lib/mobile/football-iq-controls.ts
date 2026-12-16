import type {PassingCommand,PassingFrame,PassingScenario,Point} from './football-iq-engine.ts';
import type {FootballViewBasis} from './football-iq-scene-types.ts';

const deadZone=.16;
const finite=(point:Point)=>Number.isFinite(point.x)&&Number.isFinite(point.y);
const length=(point:Point)=>Math.hypot(point.x,point.y);
const clamp=(value:number,min:number,max:number)=>Math.max(min,Math.min(max,value));

export type HeldControlState={pace:number;x:number;y:number;direction:Point|null};
export type HeldControlCommand=Pick<PassingCommand,'action'|'x'|'y'|'target'>;
export type HeldControlTick={state:HeldControlState;command:HeldControlCommand};

/** A fresh physical input responds immediately; subsequent ticks keep its pace. */
export function newHeldControlState():HeldControlState{return {pace:1,x:0,y:0,direction:null};}

/** Captured pointers may leave the control; clamp their intent to its outer ring. */
export function footballStickVector(clientX:number,clientY:number,
  rect:{left:number;top:number;width:number;height:number}):Point|null{
  if(![clientX,clientY,rect.left,rect.top,rect.width,rect.height].every(Number.isFinite)||rect.width<=0||rect.height<=0)return null;
  const radius=Math.min(rect.width,rect.height)*.36;
  const point={x:(clientX-rect.left-rect.width/2)/radius,y:(clientY-rect.top-rect.height/2)/radius};
  const magnitude=length(point);
  if(magnitude<=deadZone)return {x:0,y:0};
  return magnitude>1?{x:point.x/magnitude,y:point.y/magnitude}:point;
}

/** Physical WASD keys remain useful when the player's typing language is Greek. */
export function footballMovementKey(event:{key:string;code?:string}):'up'|'down'|'left'|'right'|null{
  if(event.key==='ArrowUp'||event.code==='KeyW'||event.key.toLowerCase()==='w')return 'up';
  if(event.key==='ArrowDown'||event.code==='KeyS'||event.key.toLowerCase()==='s')return 'down';
  if(event.key==='ArrowLeft'||event.code==='KeyA'||event.key.toLowerCase()==='a')return 'left';
  if(event.key==='ArrowRight'||event.code==='KeyD'||event.key.toLowerCase()==='d')return 'right';
  return null;
}

export function footballKeyboardVector(keys:readonly string[]):Point{
  const x=Number(keys.includes('right'))-Number(keys.includes('left'));
  const y=Number(keys.includes('down'))-Number(keys.includes('up'));
  const magnitude=Math.hypot(x,y);
  return magnitude>0?{x:x/magnitude,y:y/magnitude}:{x:0,y:0};
}

/** Screen up follows the actual camera's ground heading, including look drags. */
export function footballControlDirection(vector:Point,basis:FootballViewBasis):Point|null{
  if(!finite(vector)||!basis||!finite(basis.right)||!finite(basis.forward))return null;
  const magnitude=length(vector),rightLength=length(basis.right),forwardLength=length(basis.forward);
  if(magnitude<=deadZone||rightLength<.1||forwardLength<.1)return null;
  const right={x:basis.right.x/rightLength,y:basis.right.y/rightLength};
  const forward={x:basis.forward.x/forwardLength,y:basis.forward.y/forwardLength};
  if(Math.abs(right.x*forward.x+right.y*forward.y)>.05)return null;
  return {x:(right.x*vector.x-forward.x*vector.y)/magnitude,
    y:(right.y*vector.x-forward.y*vector.y)/magnitude};
}

/**
 * One held-input sample produces at most ONE existing Rule V1 command.
 * Diagonals alternate cardinal axes. A light stick uses wait/move density,
 * never a faster timer, diagonal command, speed override, or new server rule.
 */
export function nextHeldControl(vector:Point,basis:FootballViewBasis,previous:HeldControlState):HeldControlTick|null{
  const direction=footballControlDirection(vector,basis);
  if(!direction)return null;
  const strength=clamp((Math.min(1,length(vector))-deadZone)/(1-deadZone),0,1);
  const validPrevious=[previous.pace,previous.x,previous.y].every(Number.isFinite)&&
    previous.pace>=0&&previous.pace<=1&&Math.abs(previous.x)<=1&&Math.abs(previous.y)<=1;
  const prior=validPrevious?previous:newHeldControlState();
  const changed=!prior.direction||!finite(prior.direction)||
    direction.x*prior.direction.x+direction.y*prior.direction.y<.985;
  const state:HeldControlState={pace:Math.min(1,prior.pace)+strength,
    x:changed?0:prior.x,y:changed?0:prior.y,direction:{...direction}};
  if(state.pace<1)return {state,command:{action:'wait',x:0,y:0,target:0}};
  state.pace=Math.min(1,state.pace-1);
  const ax=Math.abs(direction.x),ay=Math.abs(direction.y),total=ax+ay;
  if(ax<.00001){state.x=0;state.y=0;return {state,command:{action:'move',x:0,y:direction.y>0?1:-1,target:0}};}
  if(ay<.00001){state.x=0;state.y=0;return {state,command:{action:'move',x:direction.x>0?1:-1,y:0,target:0}};}
  state.x+=ax/total;state.y+=ay/total;
  if(state.x>=state.y){state.x-=1;return {state,command:{action:'move',x:direction.x>0?1:-1,y:0,target:0}};}
  state.y-=1;return {state,command:{action:'move',x:0,y:direction.y>0?1:-1,target:0}};
}

/** Target selection is explicit assistance, not a lane/score recommendation. */
export function footballPassTargets(scenario:PassingScenario,frame:PassingFrame):number[]{
  if(frame.carrier===null||frame.finished||!scenario.actors.some(actor=>actor.id===frame.carrier&&actor.attacker))return [];
  return scenario.actors.filter(actor=>actor.attacker&&actor.id!==frame.carrier&&frame.actors.some(current=>current.id===actor.id))
    .map(actor=>actor.id).sort((a,b)=>a-b);
}

export function footballPassTarget(scenario:PassingScenario,frame:PassingFrame,preferred:number|null):number|null{
  const targets=footballPassTargets(scenario,frame);
  if(preferred!==null&&targets.includes(preferred))return preferred;
  return targets.sort((a,b)=>{
    const first=frame.actors.find(actor=>actor.id===a)!.position,second=frame.actors.find(actor=>actor.id===b)!.position;
    return Math.hypot(first.x-frame.ball.x,first.y-frame.ball.y)-Math.hypot(second.x-frame.ball.x,second.y-frame.ball.y)||a-b;
  })[0]??null;
}

export function cycleFootballPassTarget(targets:readonly number[],current:number|null,direction:1|-1):number|null{
  if(targets.length===0)return null;
  const index=current===null?-1:targets.indexOf(current);
  return targets[(index+(index<0&&direction<0?0:direction)+targets.length)%targets.length]??null;
}
