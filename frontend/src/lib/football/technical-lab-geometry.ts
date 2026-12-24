/**
 * Technical Lab geometry foundation. Pure, provider-independent and not wired
 * to capture, uploads, player identity, persistence, scores or publication.
 * Coordinates MUST be in the same image-pixel coordinate space (not mixed
 * normalized axes). This measures projected 2D geometry only, not biomechanics.
 */
export type ImageLandmark={x:number;y:number;confidence:number};
export function projectedJointAngle(a:ImageLandmark,b:ImageLandmark,c:ImageLandmark,minConfidence:number):number|null{
  if(!Number.isFinite(minConfidence)||minConfidence<0||minConfidence>1)return null;
  if([a,b,c].some(p=>!p||![p.x,p.y,p.confidence].every(Number.isFinite)||p.confidence<minConfidence||p.confidence>1||p.confidence<0))return null;
  const ux=a.x-b.x,uy=a.y-b.y,vx=c.x-b.x,vy=c.y-b.y;
  const u=Math.hypot(ux,uy),v=Math.hypot(vx,vy);
  if(!Number.isFinite(u)||!Number.isFinite(v)||u<1||v<1)return null;
  const cosine=(ux/u)*(vx/v)+(uy/u)*(vy/v);
  const angle=Math.acos(Math.max(-1,Math.min(1,cosine)))*180/Math.PI;
  return Number.isFinite(angle)?angle:null;
}
export type ProjectedObservation={timestampMs:number;angle:number|null};
/** Median of usable observations, with explicit sample coverage. No ratings
 * or advice thresholds: a coach-reviewed protocol must supply them later. */
export function summarizeProjectedAngles(samples:readonly ProjectedObservation[],minimumSamples:number,minimumCoverage:number):{medianDegrees:number;usable:number;total:number}|null{
  if(!Number.isInteger(minimumSamples)||minimumSamples<1||!Number.isFinite(minimumCoverage)||minimumCoverage<=0||minimumCoverage>1||
    !samples.length||samples.length>10000)return null;
  let previous=-1;
  const values:number[]=[];
  for(const sample of samples){
    if(!Number.isFinite(sample.timestampMs)||sample.timestampMs<0||sample.timestampMs<=previous)return null;
    previous=sample.timestampMs;
    if(sample.angle===null)continue;
    if(!Number.isFinite(sample.angle)||sample.angle<0||sample.angle>180)return null;
    values.push(sample.angle);
  }
  if(values.length<minimumSamples||values.length/samples.length<minimumCoverage)return null;
  values.sort((a,b)=>a-b);
  const middle=Math.floor(values.length/2);
  return {medianDegrees:values.length%2?values[middle]:(values[middle-1]+values[middle])/2,usable:values.length,total:samples.length};
}
