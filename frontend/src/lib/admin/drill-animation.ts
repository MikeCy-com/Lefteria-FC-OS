export const objectKinds=['player','opponent','keeper','ball','cone','mannequin','goal'] as const;
export type ObjectKind=typeof objectKinds[number];
export type Position={x:number;y:number};
export type AnimationFrame={seconds:number;positions:Position[]};
export type DrillAnimation={version:1;objects:ObjectKind[];frames:AnimationFrame[]};
const plain=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);
const integer=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isInteger(v)&&v>=min&&v<=max;
export function validDrillAnimation(v:unknown):v is DrillAnimation{
 if(!plain(v)||Object.keys(v).length!==3||v.version!==1||!Array.isArray(v.objects)||v.objects.length<1||v.objects.length>16||
  !v.objects.every(k=>objectKinds.some(x=>x===k))||!Array.isArray(v.frames)||v.frames.length<1||v.frames.length>12)return false;
 const count=v.objects.length;
 return v.frames.every(f=>plain(f)&&Object.keys(f).length===2&&integer(f.seconds,1,10)&&Array.isArray(f.positions)&&f.positions.length===count&&
  f.positions.every(p=>plain(p)&&Object.keys(p).length===2&&integer(p.x,0,100)&&integer(p.y,0,100)));
}
export const emptyAnimation=():DrillAnimation=>({version:1,objects:['player'],frames:[{seconds:3,positions:[{x:50,y:50}]}]});
export function addObject(a:DrillAnimation,kind:ObjectKind,p:Position):DrillAnimation{
 if(a.objects.length>=16||!objectKinds.includes(kind)||!integer(p.x,0,100)||!integer(p.y,0,100))return a;
 return {...a,objects:[...a.objects,kind],frames:a.frames.map(f=>({...f,positions:[...f.positions,{...p}]}))};
}
export function removeObject(a:DrillAnimation,index:number):DrillAnimation{
 if(!integer(index,0,a.objects.length-1)||a.objects.length<=1)return a;
 return {...a,objects:a.objects.filter((_,i)=>i!==index),frames:a.frames.map(f=>({...f,positions:f.positions.filter((_,i)=>i!==index)}))};
}
export function addFrame(a:DrillAnimation,index:number):DrillAnimation{
 if(a.frames.length>=12||!integer(index,0,a.frames.length-1))return a;
 const f=a.frames[index];return {...a,frames:[...a.frames.slice(0,index+1),{seconds:f.seconds,positions:f.positions.map(p=>({...p}))},...a.frames.slice(index+1)]};
}
export function moveObject(a:DrillAnimation,frame:number,index:number,p:Position):DrillAnimation{
 if(!integer(frame,0,a.frames.length-1)||!integer(index,0,a.objects.length-1)||!integer(p.x,0,100)||!integer(p.y,0,100))return a;
 return {...a,frames:a.frames.map((f,i)=>i===frame?{...f,positions:f.positions.map((old,j)=>j===index?{...p}:old)}:f)};
}
// A frame's duration controls the transition to the following frame; the final frame holds.
export const animationSeconds=(a:DrillAnimation)=>a.frames.reduce((sum,f)=>sum+f.seconds,0);
export function animationAt(a:DrillAnimation,seconds:number):Position[]{
 let t=Math.max(0,Number.isFinite(seconds)?seconds:0);
 for(let i=0;i<a.frames.length;i++){
  const f=a.frames[i],next=a.frames[i+1];
  if(t<f.seconds||!next){const ratio=next?Math.min(1,t/f.seconds):0;return f.positions.map((p,j)=>({x:p.x+(next?next.positions[j].x-p.x:0)*ratio,y:p.y+(next?next.positions[j].y-p.y:0)*ratio}));}
  t-=f.seconds;
 }
 return [];
}
export function normalizeAnimation(a:DrillAnimation):DrillAnimation{
 return {version:1,objects:[...a.objects],frames:a.frames.map(f=>({seconds:f.seconds,positions:f.positions.map(p=>({x:p.x,y:p.y}))}))};
}
