import type { AcademyReminderPreferenceAccess } from './academy-reminder-preference.ts';
import type { AcademyAdultPathwayAccess } from './academy-adult-pathway.ts';
import type { AcademyYouthContinuationAccess } from './academy-youth-continuation.ts';

import type {AcademyYouthLessonAccess} from './academy-youth-lesson.ts';

export const ACADEMY_AGE_PATHWAY = '/api/mobile/hub/training-delivery/age-pathway';
export type AcademyAgeSelection = {status:'youth';access:AcademyYouthLessonAccess} | {status:'adult';access:AcademyAdultPathwayAccess;continuation:AcademyYouthContinuationAccess;reminderPreference:AcademyReminderPreferenceAccess};
export type AcademyAgeSession = Readonly<{
  isCurrent: () => boolean;
  read: (signal:AbortSignal,liveView:()=>boolean) => Promise<AcademyAgeSelection|null>;
}>;

export async function readAcademyPathwayStatus(reply:Response, signal:AbortSignal,
  liveView:()=>boolean):Promise<'youth'|'adult'|null> {
  const valid=()=>!signal.aborted&&liveView();
  const control=(reply.headers.get('Cache-Control')??'').toLowerCase().split(',').map(d=>d.trim());
  const type=(reply.headers.get('Content-Type')??'').split(';',1)[0].trim().toLowerCase();
  const cancel=(body:ReadableStream<Uint8Array>|ReadableStreamDefaultReader<Uint8Array>)=>{
    try{void body.cancel().catch(()=>{});}catch{/* already closed */}
  };
  if(!reply.body)return null;
  if(!valid()||reply.status!==200||reply.redirected||type!=='application/json'||
    !control.includes('private')||!control.includes('no-store')||control.includes('public')){
    cancel(reply.body);return null;
  }
  const reader=reply.body.getReader(), data=new Uint8Array(128);
  const stopped=Symbol('stopped');
  let done=false,offset=0;
  try {
    while(valid()){
      let abort!:()=>void;
      const canceled=new Promise<typeof stopped>(resolve=>{abort=()=>resolve(stopped);});
      signal.addEventListener('abort',abort,{once:true});
      try{
        if(!valid())return null;
        const part=await Promise.race([reader.read(),canceled]);
        if(part===stopped||!valid())return null;
        if(part.done){done=true;break;}
        if(part.value.length>data.length-offset)return null;
        data.set(part.value,offset);offset+=part.value.length;
      }finally{signal.removeEventListener('abort',abort);}
    }
    if(!done||!valid())return null;
    // The native route emits this single scalar property. This also rejects
    // duplicate keys, numeric coercion and extra fields in the wire encoding.
    const wire=new TextDecoder('utf-8',{fatal:true}).decode(data.subarray(0,offset));
    const exact=/^[ \t\r\n]*\{[ \t\r\n]*"status"[ \t\r\n]*:[ \t\r\n]*"(youth|adult)"[ \t\r\n]*\}[ \t\r\n]*$/u.exec(wire)?.[1];
    return exact==='youth'||exact==='adult'?exact:null;
  }finally{if(!done)cancel(reader);reader.releaseLock();}
}
