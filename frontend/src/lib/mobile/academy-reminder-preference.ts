export const ACADEMY_REMINDER_PREFERENCE='/api/mobile/hub/training-delivery/reminder-preference';
export const ACADEMY_REMINDER_DISABLE='/api/mobile/hub/training-delivery/reminder-preference/disable';

export type AcademyReminderPreferenceAccess=Readonly<{
  isCurrent:()=>boolean;
  preference:(signal:AbortSignal)=>Promise<boolean|null>;
  disableReminder:(signal:AbortSignal)=>Promise<boolean>;
}>;

export async function readAcademyReminderPreference(reply:Response,signal:AbortSignal,live:()=>boolean):Promise<boolean|null> {
  const valid=()=>!signal.aborted&&live();
  const control=(reply.headers.get('Cache-Control')??'').toLowerCase().split(',').map(d=>d.trim());
  const type=(reply.headers.get('Content-Type')??'').split(';',1)[0].trim().toLowerCase();
  const cancel=(body:ReadableStream<Uint8Array>|ReadableStreamDefaultReader<Uint8Array>)=>{
    try{void body.cancel().catch(()=>{});}catch{/* closed */}
  };
  if(!reply.body)return null;
  if(!valid()||reply.status!==200||reply.redirected||type!=='application/json'||
    !control.includes('private')||!control.includes('no-store')||control.includes('public')){
    cancel(reply.body);return null;
  }
  const reader=reply.body.getReader(),data=new Uint8Array(64),stopped=Symbol('stopped');
  let done=false,offset=0;
  try{
    while(valid()){
      let abort!:()=>void;
      const cancellation=new Promise<typeof stopped>(resolve=>{abort=()=>resolve(stopped);});
      signal.addEventListener('abort',abort,{once:true});
      try{
        if(!valid())return null;
        const part=await Promise.race([reader.read(),cancellation]);
        if(part===stopped||!valid())return null;
        if(part.done){done=true;break;}
        if(part.value.length>data.length-offset)return null;
        data.set(part.value,offset);offset+=part.value.length;
      }finally{signal.removeEventListener('abort',abort);}
    }
    if(!done||!valid())return null;
    const raw=new TextDecoder('utf-8',{fatal:true,ignoreBOM:true}).decode(data.subarray(0,offset));
    const exact=/^[ \t\r\n]*\{[ \t\r\n]*"enabled"[ \t\r\n]*:[ \t\r\n]*(true|false)[ \t\r\n]*\}[ \t\r\n]*$/u.exec(raw)?.[1];
    return exact==='true'?true:exact==='false'?false:null;
  }finally{if(!done)cancel(reader);reader.releaseLock();}
}
