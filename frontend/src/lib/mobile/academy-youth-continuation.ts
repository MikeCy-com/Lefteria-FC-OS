const CONTINUE = '/api/mobile/hub/training-delivery/lesson-continue' as const;
export const ACADEMY_YOUTH_CONTINUATION_ROUTES = {
  state: `${CONTINUE}/state`,
  read: CONTINUE,
  finish: `${CONTINUE}/finish`,
} as const;

export const ACADEMY_YOUTH_CONTINUATION_LOCALE_HEADER = 'X-Lefteria-Lesson-Continuation' as const;
export const ACADEMY_YOUTH_CONTINUATION_LOCALE_VERSION = '2' as const;

type Route = typeof ACADEMY_YOUTH_CONTINUATION_ROUTES[keyof typeof ACADEMY_YOUTH_CONTINUATION_ROUTES];
export type ContinuationPair = Readonly<{ assignment_id:string; unit_version_id:string }>;
export type ContinuationState = { status:'no_continuation' } | ({ status:'can_continue' } & ContinuationPair);
export type ContinuationLesson = { title:string; body:string; revision_id:string; locale:'el'|'en' };
export type ContinuationFinish = 'confirmed' | 'denied' | 'uncertain';

// Must be confirmed by the owning view's fresh server-authorized adult
// Academy pathway and exact tracked Player session, not a local role or DOB.
// subscribe invalidates on role, identity, generation, route or capability loss.
export type AcademyYouthContinuationAccess = Readonly<{
  isCurrent: () => boolean;
  subscribe: (invalidate: () => void) => () => void;
  request: (path:Route, init:RequestInit) => Promise<Response>;
}>;

const stop=Symbol('continuation stopped');
const uid=/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/u;
function id(value:unknown):value is string {
  return typeof value==='string'&&value.length===36&&uid.test(value)&&value!=='00000000-0000-0000-0000-000000000000';
}
function record(value:unknown):Record<string,unknown>|null {
  return typeof value==='object'&&value!==null&&!Array.isArray(value)?value as Record<string,unknown>:null;
}
function has(item:Record<string,unknown>,keys:string[]):boolean {
  return Object.keys(item).length===keys.length&&keys.every(key=>Object.hasOwn(item,key));
}
function pair(value:Record<string,unknown>):ContinuationPair|null {
  return id(value.assignment_id)&&id(value.unit_version_id)?
    {assignment_id:value.assignment_id,unit_version_id:value.unit_version_id}:null;
}
function text(value:unknown,max:number):value is string {
  if(typeof value!=='string'||value.length>max*2||value.trim().length===0||
    /\p{Cc}/u.test(value.replaceAll('\n','').replaceAll('\r','').replaceAll('\t','')))return false;
  let length=0;
  for(const char of value){
    const cp=char.codePointAt(0)!;
    if(++length>max||(cp>=0xd800&&cp<=0xdfff))return false;
  }
  return true;
}
export function parseContinuationState(value:unknown):ContinuationState|null {
  const item=record(value);
  if(!item)return null;
  if(item.status==='no_continuation'&&has(item,['status']))return {status:item.status};
  const exact=pair(item);
  return item.status==='can_continue'&&exact&&has(item,['status','assignment_id','unit_version_id'])?
    {status:item.status,...exact}:null;
}
export function parseContinuationLesson(value:unknown,expected:ContinuationPair):ContinuationLesson|null {
  const item=record(value);
  if(!item||!has(item,['assignment_id','unit_version_id','lesson'])||
    item.assignment_id!==expected.assignment_id||item.unit_version_id!==expected.unit_version_id)return null;
  const lesson=record(item.lesson);
  if(!lesson||!has(lesson,['title','body','revision_id','locale'])||!text(lesson.title,180)||!text(lesson.body,20000)||
    !id(lesson.revision_id)||(lesson.locale!=='el'&&lesson.locale!=='en'))return null;
  return {title:lesson.title,body:lesson.body,revision_id:lesson.revision_id,locale:lesson.locale};
}

function cancel(body:ReadableStream<Uint8Array>|ReadableStreamDefaultReader<Uint8Array>):void {
  try{void body.cancel().catch(()=>{});}catch{/* intended best effort */}
}
async function wait<T>(operation:()=>Promise<T>, current:()=>boolean, signal:AbortSignal):Promise<T|typeof stop> {
  if(!current())return stop;
  let onAbort!:()=>void;
  const interrupted=new Promise<typeof stop>(resolve=>{onAbort=()=>resolve(stop);});
  signal.addEventListener('abort',onAbort,{once:true});
  try {
    if(!current())return stop;
    const value=await Promise.race([operation(),interrupted]);
    return current()?value:stop;
  } finally {signal.removeEventListener('abort',onAbort);}
}
function privateResponse(value:Response):boolean {
  const policy=(value.headers.get('Cache-Control')??'').toLowerCase().split(',').map(d=>d.trim());
  return !value.redirected&&policy.includes('private')&&policy.includes('no-store')&&!policy.includes('public');
}
function isJson(value:Response):boolean {
  return (value.headers.get('Content-Type')??'').split(';',1)[0].trim().toLowerCase()==='application/json';
}

// Detect duplicate JSON object keys after JSON.parse validates the grammar.
// Only exact small objects are allowed; strings may contain escaped quotes,
// keys, braces or line breaks in their text.
function noDuplicateKeys(raw:string):boolean {
  const tokens=/"(?:\\[\s\S]|[^"\\])*"\s*:?|[{}\[\]]/gu;
  const stack:(Set<string>|null)[]=[];
  for(const found of raw.matchAll(tokens)){
    const token=found[0];
    if(token==='{')stack.push(new Set());
    else if(token==='[')stack.push(null);
    else if(token==='}'||token===']')stack.pop();
    else if(token.endsWith(':')){
      const keys=stack[stack.length-1];
      if(!keys)return false;
      const key=JSON.parse(token.slice(0,-1).trimEnd()) as string;
      if(keys.has(key))return false;
      keys.add(key);
    }
  }
  return true;
}
async function json(response:Response,limit:number,current:()=>boolean,signal:AbortSignal):Promise<unknown> {
  if(!response.body)return null;
  const reader=response.body.getReader(), decoder=new TextDecoder('utf-8',{fatal:true});
  let raw='',bytes=0,finished=false;
  try {
    for(;;){
      const part=await wait(()=>reader.read(),current,signal);
      if(part===stop||!current())return null;
      if(part.done){finished=true;break;}
      bytes+=part.value.byteLength;
      if(bytes>limit)return null;
      raw+=decoder.decode(part.value,{stream:true});
    }
    raw+=decoder.decode();
    if(!current())return null;
    const value:unknown=JSON.parse(raw);
    return noDuplicateKeys(raw)?value:null;
  } finally {
    raw='';
    if(!finished)cancel(reader);
    reader.releaseLock();
  }
}

async function request(access:AcademyYouthContinuationAccess,path:Route,signal:AbortSignal,
    current:()=>boolean,expected?:ContinuationPair):Promise<Response|typeof stop> {
  const checking=path===ACADEMY_YOUTH_CONTINUATION_ROUTES.state;
  if(checking?expected!==undefined:(!expected||!id(expected.assignment_id)||!id(expected.unit_version_id)))return stop;
  let received:Response|undefined;
  const result=await wait(async()=>{
    const response=received=await access.request(path,{
      method:checking?'GET':'POST',cache:'no-store',credentials:'omit',redirect:'error',signal,
      headers:{Accept:'application/json',...(checking?{}:{'Content-Type':'application/json'}),
        ...(path===ACADEMY_YOUTH_CONTINUATION_ROUTES.read?
          {[ACADEMY_YOUTH_CONTINUATION_LOCALE_HEADER]:ACADEMY_YOUTH_CONTINUATION_LOCALE_VERSION}:{})},
      ...(expected?{body:JSON.stringify({assignment_id:expected.assignment_id,unit_version_id:expected.unit_version_id})}:{})
    });
    if(!current()&&response.body)cancel(response.body);
    return response;
  },current,signal);
  if(result===stop&&received?.body)cancel(received.body);
  return result;
}
function okJson(response:Response):boolean {
  return response.status===200&&privateResponse(response)&&isJson(response);
}
function guard(access:AcademyYouthContinuationAccess,signal:AbortSignal,live:()=>boolean):()=>boolean {
  return ()=>!signal.aborted&&live()&&access.isCurrent();
}
export async function inspectYouthContinuation(access:AcademyYouthContinuationAccess,signal:AbortSignal,
  live:()=>boolean):Promise<ContinuationState|null> {
  const current=guard(access,signal,live);
  const response=await request(access,ACADEMY_YOUTH_CONTINUATION_ROUTES.state,signal,current);
  if(response===stop)return null;
  if(!current()||!okJson(response)){if(response.body)cancel(response.body);return null;}
  const value=await json(response,512,current,signal);
  return current()?parseContinuationState(value):null;
}
export async function readYouthContinuation(access:AcademyYouthContinuationAccess,expected:ContinuationPair,
  signal:AbortSignal,live:()=>boolean):Promise<ContinuationLesson|null> {
  const current=guard(access,signal,live);
  const response=await request(access,ACADEMY_YOUTH_CONTINUATION_ROUTES.read,signal,current,expected);
  if(response===stop)return null;
  if(!current()||!okJson(response)){if(response.body)cancel(response.body);return null;}
  // DB bounds old lesson text to 20k Unicode characters; bound even JSON escaping on the wire.
  const value=await json(response,250000,current,signal);
  return current()?parseContinuationLesson(value,expected):null;
}
export async function finishYouthContinuation(access:AcademyYouthContinuationAccess,expected:ContinuationPair,
  signal:AbortSignal,live:()=>boolean):Promise<ContinuationFinish> {
  const current=guard(access,signal,live);
  const response=await request(access,ACADEMY_YOUTH_CONTINUATION_ROUTES.finish,signal,current,expected);
  if(response===stop)return 'denied';
  const contentLength=response.headers.get('Content-Length');
  if(current()&&privateResponse(response)&&response.status===204&&(contentLength===null||contentLength==='0')){
    if(!response.body)return 'confirmed';
    // Some intermediaries/browser transports represent no content as an
    // empty stream rather than null. Confirm EOF without accepting any bytes.
    const reader=response.body.getReader();
    let finished=false;
    try{
      for(;;){
        const part=await wait(()=>reader.read(),current,signal);
        if(part===stop||!current())return 'denied';
        if(part.done){finished=true;return 'confirmed';}
        if(part.value.byteLength>0)return 'denied';
      }
    }finally{
      if(!finished)cancel(reader);
      reader.releaseLock();
    }
  }
  if(response.body)cancel(response.body);
  if(!current()||!privateResponse(response))return 'denied';
  return response.status===408||response.status===429||response.status>=500 ? 'uncertain':'denied';
}
