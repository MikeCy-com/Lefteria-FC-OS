import {footballGoal} from '../football/pitch-goal.ts';
import type {PassingScenario,Point} from './football-iq-engine.ts';
import type {PracticeHit} from './football-iq-gesture.ts';

type Pitch=Pick<PassingScenario,'width'|'height'>;

// A swipe spans the same angle in CSS pixels at every device pixel ratio.
// Positive yaw turns from +X towards +Z, the player's right.
export function lookDelta(dx:number,width:number){
  if(!Number.isFinite(dx)||!Number.isFinite(width)||width<=0)return 0;
  return dx*Math.PI*1.6/Math.max(200,Math.min(width,880));
}

export function turnYaw(yaw:number,delta:number){
  const next=yaw+delta;
  return Number.isFinite(next)?Math.atan2(Math.sin(next),Math.cos(next)):yaw;
}

export function faceGoal(point:Point,pitch:Pitch){
  const goal=footballGoal(pitch.width/100,pitch.height/100);
  return Math.atan2(pitch.height/2-point.y,Math.max(1,pitch.width/2+goal.line*100-point.x));
}

// The map keeps the attacking end on the right, even when looking back.
// Its padded goal target spans the usable goal mouth.
export function radarHit(key:string,y:number,rect:{top:number;height:number},pitch:Pitch):PracticeHit|null{
  if(key!=='goal'){
    const id=Number(key);
    return Number.isSafeInteger(id)&&id>0?{kind:'player',id}:null;
  }
  if(!(rect.height>0)||!Number.isFinite(y-rect.top))return null;
  const goal=footballGoal(pitch.width/100,pitch.height/100);
  const fraction=Math.max(0,Math.min(1,(y-rect.top)/rect.height));
  return {kind:'goal',y:pitch.height/2+(fraction-.5)*(goal.width*100-40)};
}
