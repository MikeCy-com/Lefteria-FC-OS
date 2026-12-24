/** Temporary, local-only analyst observations; never official match statistics. */
export const eventKinds=['goal','shot','pass','press','transition','defence','set_piece','other'] as const;
export type EventKind=typeof eventKinds[number];
export const eventLabels:Record<EventKind,string>={goal:'Γκολ',shot:'Σουτ',pass:'Πάσα',press:'Πίεση',transition:'Μετάβαση',defence:'Άμυνα',set_piece:'Στατική φάση',other:'Άλλο'};
export const markKinds=['arrow','line','circle','zone'] as const;
export type MarkKind=typeof markKinds[number];
export type Quality='neutral'|'positive'|'review';
export type Point={x:number;y:number};
export type Mark={kind:MarkKind;from:Point;to:Point};
export type AnalysisEvent={id:number;timeMs:number;kind:EventKind;quality:Quality;favorite:boolean;note:string;marks:Mark[]};
export const maximumEvents=500,maximumMarks=16,maximumDurationMs=10800000,maximumVideoBytes=2000000000;
const finite=(n:unknown):n is number=>typeof n==='number'&&Number.isFinite(n);
export function validVideoFile(file:{type:string;size:number}):boolean{
  return ['video/mp4','video/webm','video/quicktime','video/ogg'].includes(file.type)&&Number.isSafeInteger(file.size)&&file.size>0&&file.size<=maximumVideoBytes;
}
export function durationMs(seconds:number):number|null{
  const ms=Math.round(seconds*1000);
  return finite(seconds)&&seconds>0&&ms>0&&ms<=maximumDurationMs?ms:null;
}
export function videoTimeMs(seconds:number,duration:number):number|null{
  if(!finite(seconds)||seconds<0||!Number.isSafeInteger(duration)||duration<1||duration>maximumDurationMs)return null;
  const ms=Math.round(seconds*1000);
  return ms<=duration?ms:null;
}
export function createEvent(id:number,timeMs:number,duration:number,kind:EventKind):AnalysisEvent|null{
  if(!Number.isSafeInteger(id)||id<1||!Number.isSafeInteger(timeMs)||timeMs<0||
    !Number.isSafeInteger(duration)||duration<1||duration>maximumDurationMs||timeMs>duration||!eventKinds.includes(kind))return null;
  return {id,timeMs,kind,quality:'neutral',favorite:false,note:'',marks:[]};
}
export function clipWindow(event:Pick<AnalysisEvent,'timeMs'>,duration:number):{startMs:number;endMs:number}|null{
  if(!Number.isSafeInteger(event.timeMs)||event.timeMs<0||!Number.isSafeInteger(duration)||duration<1||duration>maximumDurationMs||event.timeMs>duration)return null;
  return {startMs:Math.max(0,event.timeMs-5000),endMs:Math.min(duration,event.timeMs+5000)};
}
export function clockText(ms:number):string{
  const seconds=Math.floor(Math.max(0,ms)/1000);
  return String(Math.floor(seconds/60)).padStart(2,'0')+':'+String(seconds%60).padStart(2,'0')+'.'+Math.floor(Math.max(0,ms)%1000/100);
}
export function normalizedPoint(x:number,y:number,width:number,height:number):Point|null{
  if(![x,y,width,height].every(finite)||width<=0||height<=0||x<0||y<0||x>width||y>height)return null;
  return {x:x/width,y:y/height};
}
const validPoint=(p:Point)=>!!p&&finite(p.x)&&finite(p.y)&&p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1;
export function createMark(kind:MarkKind,from:Point,to:Point):Mark|null{
  if(!markKinds.includes(kind)||!validPoint(from)||!validPoint(to)||Math.hypot(to.x-from.x,to.y-from.y)<.005)return null;
  if((kind==='zone'||kind==='circle')&&(Math.abs(to.x-from.x)<.005||Math.abs(to.y-from.y)<.005))return null;
  return {kind,from:{...from},to:{...to}};
}
export function filterEvents(events:readonly AnalysisEvent[],kind:EventKind|'all',quality:Quality|'all',favorites:boolean){
  return events.filter(e=>(kind==='all'||e.kind===kind)&&(quality==='all'||e.quality===quality)&&(!favorites||e.favorite))
    .sort((a,b)=>a.timeMs-b.timeMs||a.id-b.id);
}

/** Clip windows reference the original local video; they do not create or export media. */
export type ClipRange={startMs:number;endMs:number};
export const maximumClipMs=120000;
export function validateClipRange(event:Pick<AnalysisEvent,'timeMs'>,duration:number,startMs:number,endMs:number):ClipRange|null{
  if(!clipWindow(event,duration)||!Number.isSafeInteger(startMs)||!Number.isSafeInteger(endMs)||
    startMs<0||endMs>duration||startMs>=endMs||endMs-startMs>maximumClipMs||
    startMs>event.timeMs||endMs<event.timeMs)return null;
  return {startMs,endMs};
}
export function eventClipRange(event:Pick<AnalysisEvent,'timeMs'>,duration:number,custom?:ClipRange):ClipRange|null{
  return custom===undefined?clipWindow(event,duration):validateClipRange(event,duration,custom.startMs,custom.endMs);
}
export function playlistEvents(events:readonly AnalysisEvent[],ids:readonly number[]):AnalysisEvent[]{
  const indexed=new Map(events.map(event=>[event.id,event])),seen=new Set<number>(),result:AnalysisEvent[]=[];
  for(const id of ids){const event=indexed.get(id);if(event&&!seen.has(id)){seen.add(id);result.push(event);}}
  return result;
}
export function movePlaylistEntry(ids:readonly number[],id:number,direction:-1|1):number[]{
  const result=[...ids],index=result.indexOf(id),next=index+direction;
  if((direction!==-1&&direction!==1)||index<0||next<0||next>=result.length)return result;
  [result[index],result[next]]=[result[next],result[index]];
  return result;
}
export function summarizeTags(events:readonly AnalysisEvent[]){
  const byKind=Object.fromEntries(eventKinds.map(kind=>[kind,0])) as Record<EventKind,number>;
  let positive=0,review=0,favorites=0;
  for(const event of events){byKind[event.kind]++;if(event.quality==='positive')positive++;if(event.quality==='review')review++;if(event.favorite)favorites++;}
  return {total:events.length,byKind,positive,review,favorites};
}
