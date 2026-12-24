import {projectedJointAngle,summarizeProjectedAngles,type ProjectedObservation} from './technical-lab-geometry.ts';

/**
 * D1 synthetic-fixture contract only. This module has no browser camera,
 * uploads, storage, identity, network, model loading or learner UI. The
 * source tag is a fixture convention, NOT an authentication/consent boundary.
 * Real detector adapters and coach/safeguarding-approved protocols must
 * precede any user-data use. Landmark order follows the common 33-point
 * pose layout; coordinates are normalized in the supplied image dimensions.
 */
export const technicalLabFixtureProtocol=Object.freeze({
  id:'synthetic-side-view-v1',landmarkCount:33,minimumConfidence:.8,
  minimumSamples:5,minimumCoverage:.7,minimumDurationMs:500,maximumDurationMs:15000,
  maximumGapMs:250,maximumFrames:751
});
const joints=Object.freeze({
  leftKnee:[23,25,27],rightKnee:[24,26,28],
  leftHip:[11,23,25],rightHip:[12,24,26]
} as const);
export type FixtureJoint=keyof typeof joints;
type Point={x:number;y:number;visibility:number;presence:number};
type Obj=Record<string,unknown>;
type AngleSummary=NonNullable<ReturnType<typeof summarizeProjectedAngles>>;
export type TechnicalFixtureResult=
  {status:'invalid_fixture'|'multiple_detections'|'insufficient_evidence'}|
  {status:'measured';frames:number;durationMs:number;measurements:Record<FixtureJoint,AngleSummary>};

const object=(value:unknown):value is Obj=>!!value&&typeof value==='object'&&!Array.isArray(value);
const finite=(value:unknown):value is number=>typeof value==='number'&&Number.isFinite(value);
const integer=(value:unknown,min:number,max:number):value is number=>finite(value)&&Number.isInteger(value)&&value>=min&&value<=max;
const probability=(value:unknown):value is number=>finite(value)&&value>=0&&value<=1;
function validPoint(value:unknown):value is Point{
  return object(value)&&finite(value.x)&&finite(value.y)&&Math.abs(value.x)<=4&&Math.abs(value.y)<=4&&
    probability(value.visibility)&&probability(value.presence);
}
function pixelPoint(p:Point,width:number,height:number){
  return {x:p.x*width,y:p.y*height,confidence:p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1?Math.min(p.visibility,p.presence):0};
}
const keys=Object.keys(joints) as FixtureJoint[];
const bad=():TechnicalFixtureResult=>({status:'invalid_fixture'});

/** Reject ambiguous detections, malformed timestamps and sparse evidence.
 * Missing or off-screen landmarks are unknown, never imputed. Output is
 * projected image geometry, not anatomical flexion, technique ratings or
 * a player assessment. The detector must later be evaluated for its own
 * ability to report multiple people; a one-person cap is not proof of one.
 */
export function measureTechnicalFixture(value:unknown):TechnicalFixtureResult{
  const p=technicalLabFixtureProtocol;
  if(!object(value)||value.source!=='synthetic-fixture'||value.protocol!==p.id||
    !integer(value.width,320,4096)||!integer(value.height,320,4096)||!Array.isArray(value.frames)||
    value.frames.length<p.minimumSamples||value.frames.length>p.maximumFrames)return bad();
  const width=value.width,height=value.height;
  const samples:Record<FixtureJoint,ProjectedObservation[]>={leftKnee:[],rightKnee:[],leftHip:[],rightHip:[]};
  let previous=-1,ambiguous=false;
  for(const frame of value.frames){
    if(!object(frame)||!integer(frame.timestampMs,0,p.maximumDurationMs)||!Array.isArray(frame.detections)||
      (previous<0?frame.timestampMs!==0:frame.timestampMs<=previous||frame.timestampMs-previous>p.maximumGapMs))return bad();
    previous=frame.timestampMs;
    if(frame.detections.length>1){
      // Never pick the largest or most confident person from an ambiguous frame.
      ambiguous=true;continue;
    }
    const pose:unknown=frame.detections[0];
    if(frame.detections.length===1&&(!Array.isArray(pose)||pose.length!==p.landmarkCount||!Array.from(pose).every(validPoint)))return bad();
    for(const key of keys){
      let angle:number|null=null;
      if(frame.detections.length===1&&Array.isArray(pose)){
        const [a,b,c]=joints[key].map(index=>pixelPoint(pose[index] as Point,width,height));
        angle=projectedJointAngle(a,b,c,p.minimumConfidence);
      }
      samples[key].push({timestampMs:previous,angle});
    }
  }
  if(ambiguous)return {status:'multiple_detections'};
  if(previous<p.minimumDurationMs)return {status:'insufficient_evidence'};
  const measurements={} as Record<FixtureJoint,AngleSummary>;
  for(const key of keys){
    const result=summarizeProjectedAngles(samples[key],p.minimumSamples,p.minimumCoverage);
    if(!result)return {status:'insufficient_evidence'};
    measurements[key]=result;
  }
  return {status:'measured',frames:value.frames.length,durationMs:previous,measurements};
}
