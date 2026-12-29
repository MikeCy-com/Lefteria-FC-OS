import {readLessons, type Lesson, type Theme} from './reading.ts';

export const positions=['goalkeeper','defender','midfielder','forward'] as const;
export type Position=typeof positions[number];
export type Step={
  topic:string; revision:number; version:number; attempts:number;
  priority:'due'|'new'|'retry'|'practice'; core:boolean;
  reason:string; observe:string; question:string; challenge:string; video_prompt:string;
};
export type Track={position:Position; title:string; focus:string; steps:Step[]};
export type Guided={lessons:Lesson[];plan:{tracks:Track[]}};

function shape(value:unknown,keys:string):value is Record<string,unknown>{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const fields=keys.split(' ');
  return Object.keys(value).length===fields.length&&fields.every(k=>Object.hasOwn(value,k));
}
const sentence=(value:unknown)=>typeof value==='string'&&value.trim().length>0&&value.length<=512;
export function priorityFor(lesson:Lesson){
  return lesson.review_due?'due':!lesson.attempts?'new':lesson.last_correct?'practice':'retry';
}

// Do not mix stale progress, another topic, or a previous edition with live coaching.
export function readGuided(value:unknown):Guided|null{
  if(!shape(value,'lessons plan')||!shape(value.plan,'tracks')||!Array.isArray(value.plan.tracks)||
    value.plan.tracks.length!==positions.length)return null;
  const lessons=readLessons({lessons:value.lessons});
  if(!lessons)return null;
  const byTopic=new Map(lessons.map(l=>[l.topic,l]));
  for(const [index,track] of value.plan.tracks.entries()){
    if(!shape(track,'position title focus steps')||track.position!==positions[index]||
      !sentence(track.title)||!sentence(track.focus)||!Array.isArray(track.steps)||
      track.steps.length!==lessons.length)return null;
    const seen=new Set<string>();
    for(const step of track.steps){
      if(!shape(step,'topic revision version attempts priority core reason observe question challenge video_prompt')||
        typeof step.topic!=='string'||seen.has(step.topic))return null;
      const lesson=byTopic.get(step.topic);
      if(!lesson||step.attempts!==lesson.attempts||step.revision!==lesson.revision||
        step.version!==lesson.version||step.priority!==priorityFor(lesson)||typeof step.core!=='boolean'||
        ![step.reason,step.observe,step.question,step.challenge,step.video_prompt].every(sentence))return null;
      seen.add(step.topic);
    }
  }
  return value as Guided;
}

export function orderedLessons(track:Track|undefined,lessons:Lesson[]){
  if(!track)return [];
  const byTopic=new Map(lessons.map(s=>[s.topic,s]));
  return track.steps.map(step=>byTopic.get(step.topic)).filter((s):s is Lesson=>!!s);
}
export function matchesLesson(scene:Lesson,other:Pick<Lesson,'topic'|'version'|'revision'|'attempts'>|undefined,attempts=scene.attempts){
  return !!other&&scene.topic===other.topic&&scene.version===other.version&&scene.revision===other.revision&&other.attempts===attempts;
}
export function focusFor(lessons:Lesson[],track:Track):Theme|undefined{
  const misses=new Map<Theme,number>();
  for(const lesson of orderedLessons(track,lessons)){
    if(lesson.last_correct===false)misses.set(lesson.category,(misses.get(lesson.category)??0)+1);
  }
  return Array.from(misses.entries()).sort((a,b)=>b[1]-a[1])[0]?.[0];
}
