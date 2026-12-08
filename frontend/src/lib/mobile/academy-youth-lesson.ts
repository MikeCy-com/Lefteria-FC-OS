import {validTrainingDelivery,type TrainingUnit,type TrainingDelivery,type TrainingDeliveryRequest} from './training-delivery.ts';

export const ACADEMY_YOUTH_LESSON_STATE='/api/mobile/hub/training-delivery/lesson-state';
export const ACADEMY_YOUTH_LESSON_START='/api/mobile/hub/training-delivery/lesson-start';
export const ACADEMY_YOUTH_LESSON_READ='/api/mobile/hub/training-delivery';
export const ACADEMY_YOUTH_EXACT_REMINDERS='/api/mobile/hub/training-delivery/lesson-reminders';
export const ACADEMY_REMINDER_PREFERENCE='/api/mobile/hub/training-delivery/reminder-preference';
export const ACADEMY_REMINDER_DISABLE='/api/mobile/hub/training-delivery/reminder-preference/disable';

export type AcademyYouthLessonPair={assignment_id:string;unit_version_id:string};
export type AcademyYouthLessonState={status:'no_current_unit'} |
  ({status:'released';started:boolean}&AcademyYouthLessonPair);
export type AcademyYouthQuietAction=Extract<TrainingDeliveryRequest,
  {operation:'read'|'release'|'complete'|'assessment'|'advance'}>;
export type AcademyReminderPreferenceAccess=Readonly<{
  isCurrent:()=>boolean;
  preference:(signal:AbortSignal)=>Promise<boolean|null>;
  disableReminder:(signal:AbortSignal)=>Promise<boolean>;
}>;
export type AcademyYouthLessonAccess=AcademyReminderPreferenceAccess&Readonly<{
  isCurrent:()=>boolean;
  state:(signal:AbortSignal)=>Promise<AcademyYouthLessonState|null>;
  quietDelivery:(action:AcademyYouthQuietAction,signal:AbortSignal)=>Promise<TrainingDelivery|null>;
  start:(pair:AcademyYouthLessonPair,signal:AbortSignal)=>Promise<boolean>;
  reminders:(pair:AcademyYouthLessonPair,signal:AbortSignal,wanted?:boolean)=>Promise<TrainingUnit|null>;
}>;

const uuid='[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}';
const validId=new RegExp('^'+uuid+'$','u');
const zero='00000000-0000-0000-0000-000000000000';
export const validYouthLessonId=(value:string)=>validId.test(value)&&value!==zero;
export function sameYouthLesson(first:AcademyYouthLessonPair,second:AcademyYouthLessonPair){
  return first.assignment_id===second.assignment_id&&first.unit_version_id===second.unit_version_id;
}

export function privateYouthResponse(response:Response){
  const flags=(response.headers.get('Cache-Control')??'').toLowerCase().split(',').map(d=>d.trim());
  return !response.redirected&&flags.includes('private')&&flags.includes('no-store')&&!flags.includes('public');
}

function cancel(reader:ReadableStream<Uint8Array>|ReadableStreamDefaultReader<Uint8Array>){
  try{void reader.cancel().catch(()=>{});}catch{/* closed */}
}
export async function boundedYouthJSON(response:Response,signal:AbortSignal,current:()=>boolean,limit:number){
  if(response.status!==200||!privateYouthResponse(response)||
    (response.headers.get('Content-Type')??'').split(';',1)[0].trim().toLowerCase()!=='application/json'){
    if(response.body)cancel(response.body);
    return null;
  }
  return response.body?boundedYouthText(response.body,signal,current,limit):null;
}
export async function confirmYouthStart(response:Response,signal:AbortSignal,current:()=>boolean){
  if(response.status!==204||!privateYouthResponse(response)||signal.aborted||!current()){
    if(response.body)cancel(response.body);
    return false;
  }
  // HTTP 204 normally exposes no stream; some browser adapters expose an
  // immediately ending empty stream. Read at most zero bytes in that case.
  return !response.body||(await boundedYouthText(response.body,signal,current,0))==='';
}
async function boundedYouthText(body:ReadableStream<Uint8Array>,signal:AbortSignal,current:()=>boolean,limit:number){
  const live=()=>!signal.aborted&&current();
  if(!live()){cancel(body);return null;}
  const reader=body.getReader(),data=new Uint8Array(limit);
  const stopped=Symbol('stopped');
  let done=false,offset=0;
  try{
    while(live()){
      let abort!:()=>void;
      const canceled=new Promise<typeof stopped>(resolve=>{abort=()=>resolve(stopped);});
      signal.addEventListener('abort',abort,{once:true});
      try{
        if(!live())return null;
        const part=await Promise.race([reader.read(),canceled]);
        if(part===stopped||!live())return null;
        if(part.done){done=true;break;}
        if(part.value.length>data.length-offset)return null;
        data.set(part.value,offset);offset+=part.value.length;
      }finally{signal.removeEventListener('abort',abort);}
    }
    return done&&live()?new TextDecoder('utf-8',{fatal:true}).decode(data.subarray(0,offset)):null;
  }finally{if(!done)cancel(reader);reader.releaseLock();}
}

const w='[ \\t\\r\\n]*';
// These are the only two exact forms emitted by the fixed native projection.
// Reject duplicates, widening, casing changes and max-length violations.
const none=new RegExp('^'+w+'\\{'+w+'"status"'+w+':'+w+'"no_current_unit"'+w+'\\}'+w+'$','u');
const released=new RegExp('^'+w+'\\{'+w+'"status"'+w+':'+w+'"released"'+w+','+w+
  '"assignment_id"'+w+':'+w+'"('+uuid+')"'+w+','+w+'"unit_version_id"'+w+':'+w+'"('+uuid+')"'+w+','+w+
  '"started"'+w+':'+w+'(true|false)'+w+'\\}'+w+'$','u');
export function youthLessonState(wire:string):AcademyYouthLessonState|null {
  if(none.test(wire))return {status:'no_current_unit'};
  const m=released.exec(wire);
  if(!m||!validYouthLessonId(m[1])||!validYouthLessonId(m[2]))return null;
  return {status:'released',assignment_id:m[1],unit_version_id:m[2],started:m[3]==='true'};
}

const preference=new RegExp('^'+w+'\\{'+w+'"enabled"'+w+':'+w+'(true|false)'+w+'\\}'+w+'$','u');
export function academyReminderPreference(wire:string):boolean|null{
  const match=preference.exec(wire);
  return match?match[1]==='true':null;
}

export function youthExactReminderUnit(wire:string,pair:AcademyYouthLessonPair,wanted?:boolean):TrainingUnit|null{
  const value:unknown=JSON.parse(wire);
  const op=wanted===undefined?{operation:'read'} as const:{operation:'set_reminders',reminders_enabled:wanted} as const;
  if(!validTrainingDelivery(value,op)||value.status!=='released'||!sameYouthLesson(value,pair))return null;
  return value;
}
