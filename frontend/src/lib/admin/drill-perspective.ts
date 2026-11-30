import type {Position} from './drill-animation.ts';
export type TacticalCamera='sideline'|'diagonal';
export type Point3={x:number;y:number;z:number};
export type Projected={x:number;y:number;depth:number;scale:number};
// World coordinates are normalized pitch percentages and height in metres.
// The camera rotates horizontally, tilts toward the pitch, then projects
// through a pinhole. This is display-only; stored keyframes remain unchanged.
export function projectPitch(point:Point3,camera:TacticalCamera):Projected{
 const yaw=camera==='diagonal'?Math.PI/6:0,tilt=Math.PI/3;
 const x=(point.x-50)*6,y=(point.y-50)*4,z=point.z*12;
 const horizontal=x*Math.cos(yaw)-y*Math.sin(yaw);
 const forward=x*Math.sin(yaw)+y*Math.cos(yaw);
 const depth=forward*Math.cos(tilt)+z*Math.sin(tilt);
 const scale=650/(900-depth);
 return {x:300+horizontal*scale,y:210+(forward*Math.sin(tilt)-z*Math.cos(tilt))*scale,depth,scale};
}
export function cameraObjects(positions:readonly Position[],camera:TacticalCamera){
 return positions.map((p,index)=>({index,position:p,ground:projectPitch({...p,z:0},camera)}))
  .sort((a,b)=>a.ground.depth-b.ground.depth||a.index-b.index);
}
export function pitchLine(points:readonly Point3[],camera:TacticalCamera):string{
 return points.map(p=>{const q=projectPitch(p,camera);return q.x.toFixed(2)+','+q.y.toFixed(2);}).join(' ');
}
export function groundCircle(x:number,y:number,r:number):Point3[]{
 return Array.from({length:33},(_,i)=>({x:x+Math.cos(i*Math.PI/16)*r,y:y+Math.sin(i*Math.PI/16)*r*1.5,z:0}));
}
