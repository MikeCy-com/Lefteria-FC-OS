export const maxBytes=100*1024*1024;
export const maxSeconds=180;
export const phases=['Πριν','Απόφαση','Μετά'] as const;
export type Point={x:number;y:number};
export type Freeze=Point&{time:number};

export async function allowedClip(blob:Blob){
  if(blob.type!=='video/mp4'||blob.size<16||blob.size>maxBytes)return false;
  const header=new Uint8Array(await blob.slice(0,12).arrayBuffer());
  return String.fromCharCode(...header.slice(4,8))==='ftyp';
}
export const playable=(duration:number,width:number,height:number)=>
  Number.isFinite(duration)&&duration>0&&duration<=maxSeconds&&width>0&&height>0;
export const clamp=(n:number,limit:number)=>Math.max(0,Math.min(limit,n));
export function clock(seconds:number){
  const tenths=Math.floor((Math.max(0,seconds)+1e-6)*10);
  return [Math.floor(tenths/600),Math.floor(tenths/10)%60].map(n=>String(n).padStart(2,'0')).join(':')+'.'+tenths%10;
}
export function locate(x:number,y:number):Point{
  return {x:Math.min(97,Math.max(3,x)),y:Math.min(97,Math.max(3,y))};
}
// Three manually chosen moments. Never silently move a neighbouring point.
export function setFreeze(frames:Freeze[],index:number,frame:Freeze,duration:number):Freeze[]|null{
  if(!Number.isInteger(index)||index<0||index>=phases.length||index>frames.length||
    !Number.isFinite(duration)||duration>maxSeconds||duration<=0||
    ![frame.x,frame.y,frame.time].every(Number.isFinite)||frame.time<0||frame.time>duration||
    (index>0&&frame.time-frames[index-1].time<.099)||
    (frames[index+1]&&frames[index+1].time-frame.time<.099))return null;
  const copy=frames.slice();
  copy[index]={time:frame.time,...locate(frame.x,frame.y)};
  return copy;
}
