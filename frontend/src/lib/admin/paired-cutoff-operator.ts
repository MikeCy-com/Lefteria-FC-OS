export const ADULT_LEARNER_RELEASE = '/api/admin/hub/training-adult-learner-release';
export const ACADEMY_PAIRED_CUTOFF = '/api/admin/hub/training-academy-paired-cutoff';
export const MAX_SEQUENCE = 2147483647;
const DIGEST = /^[0-9a-f]{64}$/u;
const REFERENCE = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/u;
const ZERO = '00000000-0000-0000-0000-000000000000';
const MAX_RESPONSE_BYTES = 2048;

export type Edition = {sequence:number;revision:number;digest:string};
export type AdultRelease = {
  sequence:number;
  publication:(Edition & {state:'published'|'withdrawn'})|null;
  release:(Edition & {enabled:boolean})|null;
};
export type Preparation = {
  status:'unavailable'|'mixed'|'inconsistent'|'unprepared'|'prepared';
  lesson_start_enabled:boolean;
  continuation_finish_enabled:boolean;
  youth_cutoff_enabled:boolean;
};

export function isDecisionReference(value:string):boolean {
  return value.length===36 && value!==ZERO && REFERENCE.test(value);
}
function exact(value:unknown,keys:string[]):Record<string,unknown>|null {
  if(typeof value!=='object'||value===null||Array.isArray(value))return null;
  const item=value as Record<string,unknown>;
  return Object.keys(item).length===keys.length&&keys.every(key=>Object.hasOwn(item,key))?item:null;
}
function sequence(value:unknown,minimum=0):value is number {
  return typeof value==='number'&&Number.isInteger(value)&&value>=minimum&&value<=MAX_SEQUENCE;
}
function edition(item:Record<string,unknown>):Edition|null {
  return sequence(item.sequence,1)&&sequence(item.revision,1)&&typeof item.digest==='string'&&
    item.digest.length===64&&DIGEST.test(item.digest)?{sequence:item.sequence,revision:item.revision,digest:item.digest}:null;
}
export function sameEdition(a:Edition,b:Edition):boolean {
  return a.sequence===b.sequence&&a.revision===b.revision&&a.digest===b.digest;
}
export function parseAdultRelease(value:unknown):AdultRelease|null {
  const item=exact(value,['sequence','publication','release']);
  if(!item||!sequence(item.sequence))return null;
  let publication:AdultRelease['publication']=null, release:AdultRelease['release']=null;
  if(item.publication!==null){
    const row=exact(item.publication,['state','sequence','revision','digest']);
    if(!row||(row.state!=='published'&&row.state!=='withdrawn'))return null;
    const metadata=edition(row);if(!metadata)return null;
    publication={state:row.state,...metadata};
  }
  if(item.release!==null){
    const row=exact(item.release,['enabled','sequence','revision','digest']);
    if(!row||typeof row.enabled!=='boolean'||!publication)return null;
    const metadata=edition(row);
    if(!metadata||metadata.sequence>publication.sequence||
      (metadata.sequence===publication.sequence&&(publication.state!=='published'||!sameEdition(metadata,publication))))return null;
    release={enabled:row.enabled,...metadata};
  }
  if((item.sequence===0)!==(release===null))return null;
  return {sequence:item.sequence,publication,release};
}
export function parsePreparation(value:unknown):Preparation|null {
  const item=exact(value,['status','lesson_start_enabled','continuation_finish_enabled','youth_cutoff_enabled']);
  if(!item)return null;
  const {status,lesson_start_enabled:start,continuation_finish_enabled:finish,youth_cutoff_enabled:cutoff}=item;
  if(typeof start!=='boolean'||typeof finish!=='boolean'||typeof cutoff!=='boolean')return null;
  if(status!=='unavailable'&&status!=='mixed'&&status!=='inconsistent'&&status!=='unprepared'&&status!=='prepared')return null;
  if((status==='unavailable'&&(start||finish||cutoff))||
    (status==='mixed'&&start===finish)||(status==='inconsistent'&&start!==finish)||
    (status==='unprepared'&&(start||finish))||(status==='prepared'&&(!start||!finish)))return null;
  return {status,lesson_start_enabled:start,continuation_finish_enabled:finish,youth_cutoff_enabled:cutoff};
}
export function isRecordedCutoff(value:unknown):boolean {
  const item=exact(value,['status','recorded']);
  return item?.status==='enabled'&&item.recorded===true;
}
export class OperatorRequestError extends Error {
  constructor(readonly status:number){super('Private Academy operator request failed');}
}

export async function postOperator(path:typeof ADULT_LEARNER_RELEASE|typeof ACADEMY_PAIRED_CUTOFF,
  body:Record<string,unknown>,signal:AbortSignal):Promise<unknown>{
  const response=await fetch(path,{method:'POST',credentials:'same-origin',cache:'no-store',redirect:'error',signal,
    headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)});
  if(!response.ok)throw new OperatorRequestError(response.status);
  if(!response.headers.get('cache-control')?.split(',').some(value=>value.trim().toLowerCase()==='no-store')||
    response.headers.get('content-type')?.split(';')[0]?.trim().toLowerCase()!=='application/json'||!response.body)throw new Error();
  const reader=response.body.getReader(), chunks=new Uint8Array(MAX_RESPONSE_BYTES);
  let length=0;
  try{
    while(true){
      const {done,value}=await reader.read();if(done)break;
      if(signal.aborted||value.length>MAX_RESPONSE_BYTES-length)throw new Error();
      chunks.set(value,length);length+=value.length;
    }
  }finally{
    try{void reader.cancel().catch(()=>{});}catch{/* Aborted streams are already closed. */}
  }
  return JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(chunks.subarray(0,length))) as unknown;
}
