import {footballCameraPose,scenarioToWorld,type FootballCameraPose} from './football-iq-input.ts';
import type {Point} from './football-iq-engine.ts';

type WorldPoint={x:number;y:number;z:number};
type Pitch={width:number;height:number};
type Ball={position:Point;heightMeters:number};
export type BroadcastFramingInput={
  pitch:Pitch;aspect:number;distanceBudgetMeters:number;
  carrier?:Point;flightBall?:Ball;receiver?:Point;
};
export type BroadcastFramingResult={kind:'invalid'}|
  {kind:'primary-unfit';requiredDistanceMeters:number}|
  {kind:'framed';pose:FootballCameraPose;distanceMeters:number;receiver:'absent'|'visible'|'offscreen'};

export const BROADCAST_SAFE_NDC=.82;
const MIN_DEPTH_METERS=.2;
const sub=(a:WorldPoint,b:WorldPoint):WorldPoint=>({x:a.x-b.x,y:a.y-b.y,z:a.z-b.z});
const dot=(a:WorldPoint,b:WorldPoint)=>a.x*b.x+a.y*b.y+a.z*b.z;
const cross=(a:WorldPoint,b:WorldPoint):WorldPoint=>({
  x:a.y*b.z-a.z*b.y,y:a.z*b.x-a.x*b.z,z:a.x*b.y-a.y*b.x
});
const scale=(v:WorldPoint,n:number):WorldPoint=>({x:v.x*n,y:v.y*n,z:v.z*n});
const length=(v:WorldPoint)=>Math.hypot(v.x,v.y,v.z);
const mix=(a:WorldPoint,b:WorldPoint,t:number):WorldPoint=>({x:a.x+(b.x-a.x)*t,y:a.y+(b.y-a.y)*t,z:a.z+(b.z-a.z)*t});
const positive=(n:number)=>Number.isFinite(n)&&n>0;
const legalPitch=({width,height}:Pitch)=>Number.isInteger(width)&&width>=1200&&width<=6000&&
  Number.isInteger(height)&&height>=800&&height<=4000;
const inPitch=(p:Point,pitch:Pitch)=>Number.isFinite(p.x)&&Number.isFinite(p.y)&&p.x>=0&&p.y>=0&&p.x<=pitch.width&&p.y<=pitch.height;
const world=(p:Point,y:number,pitch:Pitch):WorldPoint=>({...scenarioToWorld(p,pitch),y});

function envelope(p:WorldPoint,halfWidth:number,low:number,high:number):WorldPoint[]{
  const points:WorldPoint[]=[];
  for(const x of [p.x-halfWidth,p.x+halfWidth])for(const z of [p.z-halfWidth,p.z+halfWidth]){
    points.push({x,y:low,z},{x,y:high,z});
  }
  return points;
}
const playerEnvelope=(p:WorldPoint)=>envelope(p,.3,0,1.8);

/**
 * Pure projection geometry for a future broadcast view; no runtime caller.
 * Keep the existing broadcast direction and FOV. The caller supplies an
 * absolute distance budget in metres, independent of the legacy camera fit.
 */
export function solveBroadcastFraming(input:BroadcastFramingInput):BroadcastFramingResult{
  const {pitch,aspect,distanceBudgetMeters:budget,carrier,flightBall,receiver}=input;
  const anchor=carrier??flightBall?.position;
  if(!legalPitch(pitch)||!positive(aspect)||!positive(budget)||
    !anchor||!inPitch(anchor,pitch)||(receiver&&!inPitch(receiver,pitch))||
    (flightBall&&(!inPitch(flightBall.position,pitch)||!Number.isFinite(flightBall.heightMeters)||flightBall.heightMeters<0))){
    return {kind:'invalid'};
  }

  const legacy=footballCameraPose('broadcast',pitch,anchor,aspect);
  const offset=sub(legacy.position,legacy.target),legacyDistance=length(offset);
  const halfVertical=Math.tan(legacy.fov*Math.PI/360)*BROADCAST_SAFE_NDC;
  const halfHorizontal=halfVertical*aspect;
  if(!positive(legacyDistance)||!positive(halfHorizontal))return {kind:'invalid'};
  const back=scale(offset,1/legacyDistance);
  const lateral=cross({x:0,y:1,z:0},back),right=scale(lateral,1/length(lateral)),up=cross(back,right);
  const required=(target:WorldPoint,points:readonly WorldPoint[])=>Math.max(...points.map(point=>{
    const v=sub(point,target),along=dot(v,back);
    return along+Math.max(MIN_DEPTH_METERS,Math.abs(dot(v,right))/halfHorizontal,Math.abs(dot(v,up))/halfVertical);
  }));
  const ball=flightBall?world(flightBall.position,flightBall.heightMeters,pitch):null;
  const player=carrier?world(carrier,.7,pitch):null;
  const primaryPoints=[
    ...(player?playerEnvelope(player):[]),
    ...(ball?envelope(ball,.12,Math.max(0,ball.y-.12),ball.y+.12):[])
  ];
  const centre=player&&ball?mix(player,ball,.35):world(anchor,.7,pitch);
  const minimum=required(centre,primaryPoints);
  if(!Number.isFinite(minimum))return {kind:'invalid'};
  if(minimum>budget)return {kind:'primary-unfit',requiredDistanceMeters:minimum};
  const preferred=Math.min(legacyDistance*.72,budget);
  const frame=(target:WorldPoint,minimumDistance:number,visibility:'absent'|'visible'|'offscreen'):BroadcastFramingResult=>{
    const place=(d:number)=>({x:target.x+back.x*d,y:target.y+back.y*d,z:target.z+back.z*d});
    let requested=Math.max(preferred,minimumDistance),position=place(requested);
    let distanceMeters=length(sub(position,target));
    // Rounding Cartesian coordinates can put the achieved distance an ULP
    // above the scalar cap. Pull it inward; never use projection tolerance
    // to decide whether the actual camera position is within budget.
    for(let i=0;i<4&&distanceMeters>budget;i++){
      requested-=2*Math.max(distanceMeters-budget,requested*Number.EPSILON);
      position=place(requested);distanceMeters=length(sub(position,target));
    }
    if(!positive(distanceMeters)||distanceMeters>budget)return {kind:'invalid'};
    return {kind:'framed',distanceMeters,receiver:visibility,pose:{fov:legacy.fov,target,position}};
  };
  if(!receiver)return frame(centre,minimum,'absent');
  const receiverCentre=world(receiver,.7,pitch),receiverPoints=playerEnvelope(receiverCentre);
  const sharedCentre=mix(centre,receiverCentre,.35);
  const sharedMinimum=required(sharedCentre,[...primaryPoints,...receiverPoints]);
  if(Number.isFinite(sharedMinimum)&&sharedMinimum<=budget)return frame(sharedCentre,sharedMinimum,'visible');
  const inPrimary=required(centre,receiverPoints)<=Math.max(preferred,minimum);
  return frame(centre,minimum,inPrimary?'visible':'offscreen');
}
