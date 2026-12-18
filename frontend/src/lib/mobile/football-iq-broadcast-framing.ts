import {footballCameraPose,scenarioToWorld,type FootballCameraPose} from './football-iq-input.ts';
import type {Point} from './football-iq-engine.ts';

type WorldPoint={x:number;y:number;z:number};
type Pitch={width:number;height:number};
type Ball={position:Point;heightMeters:number};
export type BroadcastFramingInput={
  pitch:Pitch;aspect:number;distanceBudgetMeters:number;
  receiver?:Point;
}&({carrier:Point;flightBall?:never}|{carrier?:never;flightBall:Ball});
export type BroadcastFramingResult={kind:'invalid'}|
  {kind:'primary-unfit';requiredDistanceMeters:number}|
  {kind:'framed';pose:FootballCameraPose;distanceMeters:number;receiver:'absent'|'visible'|'offscreen'};

export const BROADCAST_SAFE_NDC=.82;
const MIN_DEPTH_METERS=.2;
const PREFERRED_RECEIVER_BLEND=.35;
// Used only to reproject the rounded pose at frustum tangency, never for distance.
const PROJECTION_EPSILON=1e-10;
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
 * Supply exactly one primary anchor: carrier in possession or ball in flight.
 * Omission and undefined mean absent; null and dual anchors are invalid.
 * A shared target may move only along the primary-to-receiver centre segment;
 * this is not a search over arbitrary camera positions.
 */
export function solveBroadcastFraming(input:BroadcastFramingInput):BroadcastFramingResult{
  const {pitch,aspect,distanceBudgetMeters:budget,carrier,flightBall,receiver}=input;
  if(carrier===null||flightBall===null||(carrier===undefined)===(flightBall===undefined)){
    return {kind:'invalid'};
  }
  const anchor=carrier??flightBall?.position;
  if(!legalPitch(pitch)||!positive(aspect)||!positive(budget)||
    !anchor||!inPitch(anchor,pitch)||(receiver&&!inPitch(receiver,pitch))||
    (flightBall&&(!Number.isFinite(flightBall.heightMeters)||flightBall.heightMeters<0))){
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
  const centre=world(anchor,.7,pitch);
  const primaryPoints=flightBall
    ?envelope(centre,.12,Math.max(0,flightBall.heightMeters-.12),flightBall.heightMeters+.12)
    :playerEnvelope(centre);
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
  const fitsPose=(result:Extract<BroadcastFramingResult,{kind:'framed'}>,points:readonly WorldPoint[])=>{
    const {position,target}=result.pose;
    const axis=scale(sub(position,target),1/result.distanceMeters);
    const across=cross({x:0,y:1,z:0},axis),r=scale(across,1/length(across)),u=cross(axis,r);
    return points.every(point=>{
      const v=sub(point,position),depth=-dot(v,axis);
      return depth>=MIN_DEPTH_METERS-PROJECTION_EPSILON&&
        Math.abs(dot(v,r))/depth<=halfHorizontal*(1+PROJECTION_EPSILON)&&
        Math.abs(dot(v,u))/depth<=halfVertical*(1+PROJECTION_EPSILON);
    });
  };
  const primary=frame(centre,minimum,'absent');
  if(primary.kind!=='framed'||!fitsPose(primary,primaryPoints))return {kind:'invalid'};
  if(!receiver)return primary;
  const receiverCentre=world(receiver,.7,pitch),receiverPoints=playerEnvelope(receiverCentre);
  const allPoints=[...primaryPoints,...receiverPoints];
  function shared(blend:number){
    const target=mix(centre,receiverCentre,blend),distance=required(target,allPoints);
    if(!Number.isFinite(distance)||distance>budget)return null;
    const pose=frame(target,distance,'visible');
    return pose.kind==='framed'&&fitsPose(pose,allPoints)?pose:null;
  }
  const preferredShared=shared(PREFERRED_RECEIVER_BLEND);
  if(preferredShared)return preferredShared;

  // At the capped distance, minimum depth and the four signed frustum planes
  // are affine inequalities in the centre blend t. Their intersection on [0,1]
  // can be empty, a single tangent point or a closed interval.
  const shift=sub(centre,receiverCentre);
  const constraints=(v:WorldPoint,depthFloor:number)=>{
    const a=dot(v,back),r=dot(v,right)/halfHorizontal,u=dot(v,up)/halfVertical;
    return [a+depthFloor,a+r,a-r,a+u,a-u];
  };
  const slopes=constraints(shift,0);
  let lower=0,upper=1,feasible=slopes.every(Number.isFinite);
  for(const point of allPoints){
    if(!feasible)break;
    const limits=constraints(sub(point,centre),MIN_DEPTH_METERS);
    for(let i=0;i<limits.length;i++){
      const intercept=limits[i],slope=slopes[i];
      if(!Number.isFinite(intercept)){feasible=false;break;}
      if(slope===0){if(intercept>budget){feasible=false;break;}continue;}
      const boundary=(budget-intercept)/slope;
      if(slope<0)lower=Math.max(lower,boundary);
      else upper=Math.min(upper,boundary);
      if(lower>upper){feasible=false;break;}
    }
  }
  if(feasible){
    const nearest=Math.max(lower,Math.min(upper,PREFERRED_RECEIVER_BLEND));
    const middle=lower+(upper-lower)/2;
    // At a rounded boundary the exact distance recheck can still fail. Try
    // an inward representable target, then the interval's midpoint witness.
    const pose=shared(nearest)??shared(nearest+(middle-nearest)*1e-9)??shared(middle);
    if(pose)return pose;
  }
  return {...primary,receiver:fitsPose(primary,receiverPoints)?'visible':'offscreen'};
}
