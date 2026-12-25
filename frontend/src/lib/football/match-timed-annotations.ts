import {createMark,maximumDurationMs,type ClipRange,type Mark,type Point} from './match-analysis.ts';

/** Explicitly authored image-space keyframes. This is interpolation between
 * two operator drawings, never player detection, identity or tracking. */
export type AnnotationKeyframe={timeMs:number;mark:Mark};
export type TimedAnnotation={start:AnnotationKeyframe;end:AnnotationKeyframe};
export const maximumTimedAnnotations=8,maximumTimedSpanMs=10000;
const validTime=(time:number)=>Number.isSafeInteger(time)&&time>=0&&time<=maximumDurationMs;
function validClip(clip:ClipRange){return !!clip&&validTime(clip.startMs)&&validTime(clip.endMs)&&clip.startMs<clip.endMs;}
function copyKeyframe(frame:AnnotationKeyframe,clip:ClipRange):AnnotationKeyframe|null{
  if(!frame||!frame.mark||!validClip(clip)||!validTime(frame.timeMs)||frame.timeMs<clip.startMs||frame.timeMs>clip.endMs)return null;
  const mark=createMark(frame.mark.kind,frame.mark.from,frame.mark.to);
  return mark?{timeMs:frame.timeMs,mark}:null;
}
export function annotationKeyframe(timeMs:number,mark:Mark,clip:ClipRange):AnnotationKeyframe|null{
  return copyKeyframe({timeMs,mark},clip);
}
export function createTimedAnnotation(start:AnnotationKeyframe,end:AnnotationKeyframe,clip:ClipRange):TimedAnnotation|null{
  const a=copyKeyframe(start,clip),b=copyKeyframe(end,clip);
  if(!a||!b||a.mark.kind!==b.mark.kind||b.timeMs<=a.timeMs||b.timeMs-a.timeMs>maximumTimedSpanMs)return null;
  return {start:a,end:b};
}
export function annotationWithinClip(track:TimedAnnotation,clip:ClipRange):boolean{
  return !!track&&createTimedAnnotation(track.start,track.end,clip)!==null;
}
const mix=(a:Point,b:Point,t:number):Point=>({x:a.x+(b.x-a.x)*t,y:a.y+(b.y-a.y)*t});
/** Never extrapolate, hold beyond a keyframe, or show an invalid geometry. */
export function timedMarkAt(track:TimedAnnotation,timeMs:number,clip:ClipRange):Mark|null{
  if(!validTime(timeMs)||!track||!annotationWithinClip(track,clip))return null;
  const {start,end}=track;
  if(timeMs<start.timeMs||timeMs>end.timeMs)return null;
  if(timeMs===start.timeMs)return createMark(start.mark.kind,start.mark.from,start.mark.to);
  if(timeMs===end.timeMs)return createMark(end.mark.kind,end.mark.from,end.mark.to);
  const t=(timeMs-start.timeMs)/(end.timeMs-start.timeMs);
  return createMark(start.mark.kind,mix(start.mark.from,end.mark.from,t),mix(start.mark.to,end.mark.to,t));
}
export function activeTimedMarks(tracks:readonly TimedAnnotation[],timeMs:number,clip:ClipRange):Mark[]{
  return tracks.slice(0,maximumTimedAnnotations).flatMap(track=>{const mark=timedMarkAt(track,timeMs,clip);return mark?[mark]:[];});
}
