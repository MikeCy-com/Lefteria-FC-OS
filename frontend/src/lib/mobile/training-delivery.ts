export type TrainingAnswer={question_id:string;selected_index:number};
export type TrainingDeliveryRequest=
  | {operation:'read'}
  | {operation:'set_reminders';reminders_enabled:boolean}
  | {operation:'release';locale:'el'|'en'}
  | {operation:'complete'|'assessment'|'advance';assignment_id:string;unit_version_id:string}
  | {operation:'submit';assignment_id:string;unit_version_id:string;answers:TrainingAnswer[]};
export type TrainingGrade={score:number;total:number;submitted_at:string};
export type TrainingAssessmentFeedback={question_id:string;sequence:number;correct:boolean;explanation:string};
export type TrainingQuestion={id:string;sequence:number;prompt:string;choices:string[]};
export type TrainingUnit={status:'released';assignment_id:string;unit_version_id:string;unit_number:number;released_at:string;
  locale:'el'|'en';objective:string;estimated_minutes:number;lesson:{title:string;body:string;revision_id:string};
  lesson_completed_at:string|null;assessment:TrainingGrade|null;lesson_ready_notice?:boolean;quiz_ready_notice?:boolean;quiz_reminder?:boolean;quiz_reminders_enabled?:boolean;
  clock:{practice_at:string;quiz_at:string;next_at:string;quiz_ready:boolean;next_ready:boolean}};
const holds=['not_released','no_approved_unit','legacy_transition_required','classification_review_required','unit_review_required','locked','no_approved_next_unit'] as const;
export type TrainingHold=typeof holds[number];
export type TrainingDelivery=TrainingUnit|{status:TrainingHold;quiz_reminders_enabled?:boolean}|
  {status:'ready';assignment_id:string;unit_version_id:string;questions:TrainingQuestion[]}|
  ({status:'assessed';assignment_id:string;unit_version_id:string;feedback?:TrainingAssessmentFeedback[]}&TrainingGrade);
export type TrainingAutoReleasePreference={status:'auto_release_preferences';available:boolean;enabled:boolean};
type Obj=Record<string,unknown>;
const obj=(x:unknown):x is Obj=>!!x&&typeof x==='object'&&!Array.isArray(x);
const shape=(x:unknown,keys:string[]):x is Obj=>obj(x)&&Object.keys(x).length===keys.length&&keys.every(k=>Object.hasOwn(x,k));
export function validTrainingAutoRelease(x:unknown,wanted?:boolean):x is TrainingAutoReleasePreference{
  return shape(x,['status','available','enabled'])&&x.status==='auto_release_preferences'&&
    typeof x.available==='boolean'&&typeof x.enabled==='boolean'&&(wanted===undefined||x.enabled===wanted);
}
const id=(x:unknown):x is string=>typeof x==='string'&&/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(x)&&x!=='00000000-0000-0000-0000-000000000000';
const text=(x:unknown,max:number):x is string=>typeof x==='string'&&x.length>0&&x.length<=max;
const number=(x:unknown,min:number,max:number):x is number=>typeof x==='number'&&Number.isInteger(x)&&x>=min&&x<=max;
const time=(x:unknown):x is string=>typeof x==='string'&&/^\d{4}-\d{2}-\d{2}T.*(?:Z|[+-]\d{2}:\d{2})$/.test(x)&&Number.isFinite(Date.parse(x));
const grade=(x:Obj)=>number(x.total,3,20)&&number(x.score,0,x.total)&&time(x.submitted_at);
export function validTrainingDelivery(x:unknown,request:TrainingDeliveryRequest):x is TrainingDelivery{
  if(!obj(x)||typeof x.status!=='string')return false;
  const hasPreference=Object.hasOwn(x,'quiz_reminders_enabled');
  if(hasPreference&&(typeof x.quiz_reminders_enabled!=='boolean'||request.operation==='assessment'||request.operation==='submit'))return false;
  if(request.operation==='set_reminders'&&(!hasPreference||x.quiz_reminders_enabled!==request.reminders_enabled))return false;
  if(holds.includes(x.status as TrainingHold))return shape(x,hasPreference?['status','quiz_reminders_enabled']:['status']);
  const matched=()=>('assignment_id' in request&&x.assignment_id===request.assignment_id&&x.unit_version_id===request.unit_version_id);
  if(x.status==='released'){
    const keys=['status','assignment_id','unit_version_id','unit_number','released_at','locale','objective','estimated_minutes','lesson','lesson_completed_at','assessment','clock'];
    const hasNotice=Object.hasOwn(x,'lesson_ready_notice'),hasQuizNotice=Object.hasOwn(x,'quiz_ready_notice');
    if(hasNotice)keys.push('lesson_ready_notice');
    if(hasQuizNotice)keys.push('quiz_ready_notice');
    if(hasPreference)keys.push('quiz_reminders_enabled','quiz_reminder');
    if(request.operation==='assessment'||request.operation==='submit'||!shape(x,keys)||
      (hasNotice&&(typeof x.lesson_ready_notice!=='boolean'||(x.lesson_ready_notice&&x.lesson_completed_at!==null)))||
      !id(x.assignment_id)||!id(x.unit_version_id)||!number(x.unit_number,1,520)||!time(x.released_at)||(x.locale!=='el'&&x.locale!=='en')||
      !text(x.objective,500)||!number(x.estimated_minutes,1,30)||(request.operation==='complete'&&!matched())||
      (request.operation==='release'&&x.locale!==request.locale))return false;
    const l=x.lesson,c=x.clock,g=x.assessment;
    return shape(l,['title','body','revision_id'])&&text(l.title,180)&&text(l.body,20000)&&id(l.revision_id)&&
      (x.lesson_completed_at===null||time(x.lesson_completed_at))&&(g===null||(shape(g,['score','total','submitted_at'])&&grade(g)))&&
      shape(c,['practice_at','quiz_at','next_at','quiz_ready','next_ready'])&&time(c.practice_at)&&time(c.quiz_at)&&time(c.next_at)&&
      typeof c.quiz_ready==='boolean'&&typeof c.next_ready==='boolean'&&
      (!hasPreference||(typeof x.quiz_reminder==='boolean'&&(!x.quiz_reminder||(x.quiz_reminders_enabled===true&&g===null))))&&
      (!hasQuizNotice||(typeof x.quiz_ready_notice==='boolean'&&(!x.quiz_ready_notice||c.quiz_ready)));
  }
  if(request.operation!=='assessment'&&request.operation!=='submit')return false;
  if(!matched()||!id(x.assignment_id)||!id(x.unit_version_id))return false;
  if(x.status==='assessed'){
    const keys=['status','assignment_id','unit_version_id','score','total','submitted_at'];
    if(!Object.hasOwn(x,'feedback'))return shape(x,keys)&&grade(x);
    if(request.operation!=='submit'||!shape(x,[...keys,'feedback'])||!grade(x)||
      !Array.isArray(x.feedback)||x.feedback.length!==x.total||x.feedback.length!==request.answers.length)return false;
    const remaining=new Set(request.answers.map(a=>a.question_id));
    let correct=0;
    for(const [index,item] of x.feedback.entries()){
      if(!shape(item,['question_id','sequence','correct','explanation'])||!id(item.question_id)||
        !remaining.delete(item.question_id)||item.sequence!==index+1||typeof item.correct!=='boolean'||
        typeof item.explanation!=='string'||item.explanation.length>4000)return false;
      if(item.correct)correct++;
    }
    return remaining.size===0&&correct===x.score;
  }
  if(x.status!=='ready'||request.operation!=='assessment'||!shape(x,['status','assignment_id','unit_version_id','questions'])||
    !Array.isArray(x.questions)||x.questions.length<3||x.questions.length>20)return false;
  const seen=new Set<string>();
  return x.questions.every((q,i)=>{
    if(!shape(q,['id','sequence','prompt','choices'])||!id(q.id)||seen.has(q.id)||q.sequence!==i+1||
      !text(q.prompt,500)||!Array.isArray(q.choices)||q.choices.length!==4||!q.choices.every(c=>text(c,500)))return false;
    seen.add(q.id);return true;
  });
}
