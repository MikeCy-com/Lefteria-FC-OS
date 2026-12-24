import type {Point} from './match-analysis.ts';

/** Per-frozen-frame manual planar calibration. Coordinates are normalized,
 * not metres. Never reuse across camera motion or infer a player's location. */
export type PitchPickMode='corner'|'origin'|'target';
export type PitchMappingDraft={corners:Point[];origin:Point|null;target:Point|null};
export type PitchCalibration={corners:Point[];matrix:number[]};
export const pitchCornerNames=['Πάνω αριστερά','Πάνω δεξιά','Κάτω δεξιά','Κάτω αριστερά'] as const;
export const emptyPitchMapping=():PitchMappingDraft=>({corners:[],origin:null,target:null});
const canonical:readonly Point[]=[{x:0,y:0},{x:1,y:0},{x:1,y:1},{x:0,y:1}];
const valid=(p:Point)=>!!p&&Number.isFinite(p.x)&&Number.isFinite(p.y)&&p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1;
const copy=(p:Point):Point=>({x:p.x,y:p.y});
const cross=(a:Point,b:Point,c:Point)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
const distance=(a:Point,b:Point)=>Math.hypot(a.x-b.x,a.y-b.y);
function solve(rows:number[][]):number[]|null{
  for(let col=0;col<8;col++){
    let best=col;
    for(let i=col+1;i<8;i++)if(Math.abs(rows[i][col])>Math.abs(rows[best][col]))best=i;
    [rows[best],rows[col]]=[rows[col],rows[best]];
    const pivot=rows[col][col];if(!Number.isFinite(pivot)||Math.abs(pivot)<1e-10)return null;
    rows[col]=rows[col].map(v=>v/pivot);
    for(let i=0;i<8;i++)if(i!==col){
      const factor=rows[i][col];rows[i]=rows[i].map((v,j)=>v-factor*rows[col][j]);
    }
  }
  const result=rows.map(row=>row[8]);
  return result.every(Number.isFinite)?result:null;
}
function rawProjection(matrix:readonly number[],point:Point):Point|null{
  const [a,b,c,d,e,f,g,h]=matrix;
  const w=g*point.x+h*point.y+1;
  if(!Number.isFinite(w)||Math.abs(w)<1e-10)return null;
  const x=(a*point.x+b*point.y+c)/w,y=(d*point.x+e*point.y+f)/w;
  return Number.isFinite(x)&&Number.isFinite(y)?{x,y}:null;
}
/** Four visible corners of the same flat rectangular pitch, in canonical
 * orientation order. Reject crossings, tiny/collinear shapes and unstable
 * projective transforms. No auto-correction or outside extrapolation. */
export function calibratePitch(corners:readonly Point[]):PitchCalibration|null{
  if(corners.length!==4||!Array.from(corners).every(valid))return null;
  const turns=corners.map((a,i)=>cross(a,corners[(i+1)%4],corners[(i+2)%4]));
  if(turns.some(t=>Math.abs(t)<1e-5||Math.sign(t)!==Math.sign(turns[0])))return null;
  if(corners.some((a,i)=>distance(a,corners[(i+1)%4])<.02))return null;
  const area=Math.abs(corners.reduce((sum,a,i)=>{const b=corners[(i+1)%4];return sum+a.x*b.y-b.x*a.y;},0))/2;
  if(area<.005)return null;
  const rows=corners.flatMap(({x,y},i)=>{
    const {x:u,y:v}=canonical[i];
    return [[x,y,1,0,0,0,-u*x,-u*y,u],[0,0,0,x,y,1,-v*x,-v*y,v]];
  });
  const matrix=solve(rows);if(!matrix)return null;
  const weights=corners.map(p=>matrix[6]*p.x+matrix[7]*p.y+1);
  if(weights.some(w=>!Number.isFinite(w)||Math.sign(w)!==Math.sign(weights[0]))||
     Math.min(...weights.map(Math.abs))<.02*Math.max(...weights.map(Math.abs)))return null;
  if(corners.some((p,i)=>{const q=rawProjection(matrix,p);return !q||distance(q,canonical[i])>1e-6;}))return null;
  return {corners:corners.map(copy),matrix};
}
export function projectPitchPoint(calibration:PitchCalibration,point:Point):Point|null{
  if(!valid(point))return null;
  const {corners,matrix}=calibration,sign=Math.sign(cross(corners[0],corners[1],corners[2]));
  if(corners.some((a,i)=>cross(a,corners[(i+1)%4],point)*sign< -1e-8))return null;
  const q=rawProjection(matrix,point);
  if(!q||q.x< -1e-6||q.x>1+1e-6||q.y< -1e-6||q.y>1+1e-6)return null;
  return {x:Math.max(0,Math.min(1,q.x)),y:Math.max(0,Math.min(1,q.y))};
}
export function applyPitchPick(draft:PitchMappingDraft,mode:PitchPickMode,point:Point):PitchMappingDraft|null{
  if(!valid(point))return null;
  if(mode==='corner'){
    if(draft.corners.length>=4||draft.corners.some(p=>distance(p,point)<.02))return null;
    const corners=[...draft.corners.map(copy),copy(point)];
    if(corners.length===4&&!calibratePitch(corners))return null;
    return {corners,origin:null,target:null};
  }
  const calibration=calibratePitch(draft.corners);
  if(!calibration||!projectPitchPoint(calibration,point))return null;
  if(mode==='origin')return {...draft,origin:copy(point),target:null};
  if(mode==='target'&&draft.origin)return {...draft,target:copy(point)};
  return null;
}
export function mappedPitchEvent(draft:PitchMappingDraft):{origin:Point;target:Point|null}|null{
  const calibration=calibratePitch(draft.corners);
  if(!calibration||!draft.origin)return null;
  const origin=projectPitchPoint(calibration,draft.origin);
  const target=draft.target?projectPitchPoint(calibration,draft.target):null;
  if(!origin||(draft.target&&!target))return null;
  return {origin,target};
}
