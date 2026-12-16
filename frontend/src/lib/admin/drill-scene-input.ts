import type {Position} from './drill-animation.ts';
import type {TacticalCamera} from './drill-perspective.ts';

/** Display dimensions only. Saved drill coordinates remain integer percentages. */
export const DRILL_PITCH={width:3000,height:2000} as const;
export type DrillWorldPoint={x:number;z:number};
type Rectangle={left:number;top:number;width:number;height:number};
const clamp=(value:number,min:number,max:number)=>Math.max(min,Math.min(max,value));

export function drillPointToWorld(point:Position):DrillWorldPoint{
  return {x:(point.x-50)*DRILL_PITCH.width/10000,z:(point.y-50)*DRILL_PITCH.height/10000};
}

/** Reject an off-pitch tap; a captured drag may clamp to the pitch boundary. */
export function drillWorldToPoint(point:DrillWorldPoint,clamped=false):Position|null{
  if(!Number.isFinite(point.x)||!Number.isFinite(point.z))return null;
  const x=point.x*10000/DRILL_PITCH.width+50,y=point.z*10000/DRILL_PITCH.height+50;
  if(!clamped&&(x<0||x>100||y<0||y>100))return null;
  return {x:Math.round(clamp(x,0,100)),y:Math.round(clamp(y,0,100))};
}

/** Capture can move beyond the canvas; normal taps must stay in its bounds. */
export function drillPointerNdc(clientX:number,clientY:number,rect:Rectangle,captured=false):Position|null{
  if(![clientX,clientY,rect.left,rect.top,rect.width,rect.height].every(Number.isFinite)||rect.width<=0||rect.height<=0)return null;
  const x=(clientX-rect.left)/rect.width,y=(clientY-rect.top)/rect.height;
  if(!captured&&(x<0||x>1||y<0||y>1))return null;
  return {x:x*2-1,y:1-y*2};
}

/** A distant player is still a usable touch target; ties keep object order. */
export function nearestDrillTouchTarget(pointer:Position,targets:readonly {index:number;x:number;y:number;depth:number}[],radius=22):number|null{
  if(![pointer.x,pointer.y,radius].every(Number.isFinite)||radius<=0)return null;
  let closest:number|null=null,distance=radius*radius;
  for(const target of targets){
    if(![target.x,target.y,target.depth].every(Number.isFinite)||target.depth<=-1||target.depth>=1)continue;
    const squared=(pointer.x-target.x)**2+(pointer.y-target.y)**2;
    if(squared<=distance&&(closest===null||squared<distance)){closest=target.index;distance=squared;}
  }
  return closest;
}

/** Keep the initial grip offset, so grabbing a shoulder cannot jump the feet. */
export function drillDragPosition(start:Position,groundAtStart:DrillWorldPoint,groundNow:DrillWorldPoint):Position|null{
  if(![start.x,start.y,groundAtStart.x,groundAtStart.z,groundNow.x,groundNow.z].every(Number.isFinite))return null;
  const origin=drillPointToWorld(start);
  return drillWorldToPoint({x:origin.x+groundNow.x-groundAtStart.x,z:origin.z+groundNow.z-groundAtStart.z},true);
}

/** New objects start in visible free space; existing authored positions never move. */
export function drillInsertionPoint(positions:readonly Position[]):Position{
  const candidates:Position[]=[];
  for(const x of [50,60,40,70,30,80,20,90,10])for(const y of [50,65,35,80,20,95,5])candidates.push({x,y});
  candidates.sort((a,b)=>Math.hypot((a.x-50)*.3,(a.y-50)*.2)-Math.hypot((b.x-50)*.3,(b.y-50)*.2));
  return candidates.find(candidate=>positions.every(point=>Math.hypot((candidate.x-point.x)*.3,(candidate.y-point.y)*.2)>=1.8))??{x:50,y:50};
}

export function drillCameraPose(view:TacticalCamera,focus:Position,aspect:number,focused:boolean,zoom=1){
  const ratio=Number.isFinite(aspect)&&aspect>0?aspect:1;
  const magnification=Number.isFinite(zoom)?clamp(zoom,.65,2):1;
  const centre=drillPointToWorld(focus),fov=44;
  const target=focused?{x:centre.x,y:.75,z:centre.z}:{x:0,y:.25,z:0};
  const halfAngle=Math.atan(Math.tan(fov*Math.PI/360)*Math.min(ratio,1));
  const radius=Math.hypot(DRILL_PITCH.width,DRILL_PITCH.height)/200+1.6;
  const distance=focused?8.2/Math.min(1,Math.sqrt(ratio))/magnification:radius/Math.sin(halfAngle)*1.02;
  const elevation=focused?.38:.78,horizontal=distance*Math.sqrt(1-elevation*elevation);
  const direction=view==='sideline'?{x:0,z:1}:{x:-.64,z:.7683749085};
  return {fov,target,position:{x:target.x+direction.x*horizontal,y:target.y+distance*elevation,z:target.z+direction.z*horizontal}};
}
