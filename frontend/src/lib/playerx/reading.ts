// The server owns lesson eligibility, scoring, publication and the review clock.
export const themes={
  scan:'Πριν την υποδοχή',support:'Κίνηση χωρίς μπάλα',
  switch:'Αλλαγή παιχνιδιού',transition:'Μετάβαση'
} as const;
export type Theme=keyof typeof themes;
export const kinds={self:'Εσύ',teammate:'Συμπαίκτης',opponent:'Αντίπαλος',space:'Χώρος'} as const;
export type Marker={number:number,kind:keyof typeof kinds,x:number,y:number,label:string,cue:string};
export type Choice={id:'a'|'b'|'c',label:string};
export type Lesson={
  topic:string,category:Theme,title:string,position:string,objective:string,scene:string,question:string,
  term:string,definition:string,ball:number,markers:Marker[],choices:Choice[],attempts:number,review_at:string|null,
  review_due:boolean,reminder:string|null,last_correct:boolean|null,revision:number,version:number
};
type Coaching={correct:boolean,explanation:string,reminder:string,reflection:string,target:number};
export type Feedback=Coaching & {topic:string,attempts:number,review_at:string,review_due:boolean};
export type Topic={topic:string,title:string,objective:string,enabled:boolean,revision:number,learners:number|null,
  attempts:number|null,preview:Lesson,outcomes:(Choice & Coaching)[]};
const plain=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);
const exact=(v:unknown,keys:string):v is Record<string,unknown>=>{
  if(!plain(v))return false;
  const fields=keys.split(' ');
  return Object.keys(v).length===fields.length&&fields.every(key=>Object.hasOwn(v,key));
};
const count=(n:unknown,min=0,max=Number.MAX_SAFE_INTEGER):n is number=>
  typeof n==='number'&&Number.isSafeInteger(n)&&n>=min&&n<=max;
const line=(s:unknown):s is string=>typeof s==='string'&&s.trim().length>0&&s.length<=512;
const date=(v:unknown)=>line(v)&&/^\d{4}-\d\d-\d\dT/.test(v)&&Number.isFinite(Date.parse(v));
function marker(v:unknown):v is Marker{
  return exact(v,'number kind x y label cue')&&count(v.number,1,22)&&line(v.kind)&&Object.hasOwn(kinds,v.kind)&&
    count(v.x,0,100)&&count(v.y,0,100)&&line(v.label)&&line(v.cue);
}
function choice(v:unknown):v is Choice{
  return exact(v,'id label')&&line(v.label)&&['a','b','c'].includes(String(v.id))&&typeof v.id==='string';
}
function lesson(v:unknown,preview=false):v is Lesson{
  if(!exact(v,'topic category title position objective scene question term definition ball markers choices attempts review_at review_due reminder last_correct revision version')||
    !line(v.topic)||!/^[a-z][a-z_]{0,39}$/.test(v.topic)||!line(v.category)||!Object.hasOwn(themes,v.category)||
    ![v.title,v.position,v.objective,v.scene,v.question,v.term,v.definition].every(line)||
    !count(v.revision,preview?0:1)||!count(v.version,1)||!count(v.attempts)||
    !Array.isArray(v.markers)||v.markers.length<5||v.markers.length>7||!v.markers.every(marker)||
    new Set(v.markers.map(m=>m.number)).size!==v.markers.length||v.markers.filter(m=>m.kind==='self').length!==1||
    !v.markers.some(m=>m.number===v.ball&&m.kind!=='space')||
    !Array.isArray(v.choices)||v.choices.length!==3||!v.choices.every(choice)||new Set(v.choices.map(c=>c.id)).size!==3)return false;
  if(!v.attempts)return v.last_correct===null&&v.reminder===null&&v.review_at===null&&v.review_due===false;
  return !preview&&date(v.review_at)&&typeof v.last_correct==='boolean'&&line(v.reminder)&&typeof v.review_due==='boolean';
}
export function readLessons(value:unknown):Lesson[]|null{
  if(!exact(value,'lessons')||!Array.isArray(value.lessons)||value.lessons.length>100||
    !value.lessons.every(v=>lesson(v))||new Set(value.lessons.map(v=>v.topic)).size!==value.lessons.length)return null;
  return value.lessons;
}
function coaching(v:Record<string,unknown>,scene:Lesson){
  return typeof v.correct==='boolean'&&[v.explanation,v.reflection,v.reminder].every(line)&&
    scene.markers.some(m=>m.number===v.target);
}
export function readFeedback(v:unknown,scene:Lesson):Feedback|null{
  if(!exact(v,'topic correct explanation reminder reflection target attempts review_at review_due')||
    !coaching(v,scene)||v.topic!==scene.topic||v.attempts!==scene.attempts+1||!date(v.review_at)||v.review_due!==false)return null;
  return v as Feedback;
}
export function answerFor(scene:Lesson,id:string){
  if(!scene.choices.some(c=>c.id===id))throw Error('Unknown answer');
  return {topic:scene.topic,version:scene.version,revision:scene.revision,expected_attempts:scene.attempts,choice_id:id};
}
export function afterAnswer(scene:Lesson,f:Feedback):Lesson{
  return {...scene,attempts:f.attempts,last_correct:f.correct,review_due:f.review_due,review_at:f.review_at,reminder:f.reminder};
}
export function readBoard(v:unknown,owner:string):Topic[]|null{
  if(!exact(v,'organization_id topics')||v.organization_id!==owner||!Array.isArray(v.topics)||v.topics.length>100)return null;
  const seen=new Set<string>();
  for(const item of v.topics){
    if(!exact(item,'topic title objective enabled revision learners attempts preview outcomes')||!lesson(item.preview,true))return null;
    const scene=item.preview;
    if(item.topic!==scene.topic||item.title!==scene.title||item.objective!==scene.objective||seen.has(scene.topic)||
      item.revision!==scene.revision||typeof item.enabled!=='boolean'||(item.enabled&&item.revision===0)||
      !(item.learners===null&&item.attempts===null||count(item.learners,5)&&count(item.attempts,item.learners))||
      !Array.isArray(item.outcomes)||item.outcomes.length!==3||
      !item.outcomes.every(o=>exact(o,'id label correct explanation reminder reflection target')&&
        scene.choices.some(c=>c.id===o.id&&c.label===o.label)&&coaching(o,scene))||
      new Set(item.outcomes.map(o=>o.id)).size!==3||item.outcomes.filter(o=>o.correct).length!==1)return null;
    seen.add(scene.topic);
  }
  return v.topics as Topic[];
}
// Earlier review comes first. Otherwise alternate themes before repeating one.
export function nextLesson(lessons:Lesson[],previous?:Lesson):Lesson|undefined{
  const candidates=lessons.filter(s=>s.topic!==previous?.topic);
  const due=candidates.filter(l=>l.review_due);
  const byTime=(a:Lesson,b:Lesson)=>Date.parse(a.review_at!)-Date.parse(b.review_at!);
  return due.sort(byTime)[0]??candidates.find(l=>!l.attempts&&l.category!==previous?.category)??
    candidates.find(l=>!l.attempts)??candidates.sort(byTime)[0];
}
const displayDate=new Intl.DateTimeFormat('el-CY',{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit',timeZone:'Asia/Nicosia'});
export const reviewDate=(iso:string)=>displayDate.format(new Date(iso));
export function lessonState(s:Lesson){
  if(s.review_due)return 'Ώρα για επανάληψη';
  if(!s.attempts)return 'Νέα φάση';
  return s.last_correct?'Σωστή επιλογή':'Θέλει εξάσκηση';
}
export function scanOrder(scene:Lesson){
  const self=scene.markers.find(m=>m.kind==='self')!;
  return [self,...scene.markers.filter(m=>m.number===scene.ball&&m!==self),
    ...scene.markers.filter(m=>m.number!==scene.ball&&m!==self)];
}
