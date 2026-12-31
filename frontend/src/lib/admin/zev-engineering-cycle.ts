import {engineeringRepairAllowed,engineeringRepairCommand,engineeringRepairDraft,engineeringPatchBundle,
  type EngineeringInspection,type EngineeringPull,type EngineeringFailure,type EngineeringLocation,type EngineeringRepairDraft} from './zev-engineering.ts';

export const cycleStates={queued:'Στην ουρά',drafting:'Δημιουργία πρότασης',awaiting_build:'Αναμονή δοκιμής από διαχειριστή',
  inconclusive:'Ανεπαρκές πλαίσιο',failed:'Αποτυχία / μη επιβεβαιωμένο αποτέλεσμα',cancelled:'Ακυρώθηκε'} as const;
export type EngineeringCycle={
  id:string;inspection_id:string;pull_number:number;head_sha:string;check_id:string;location_index:number;
  location:EngineeringLocation;priority:0|1;state:keyof typeof cycleStates;revision:number;attempts:number;
  created_at:string;updated_at:string;lease_until:string|null;bundle_sha256:string|null;
};
export type CycleBoard={enabled:boolean;cycles:EngineeringCycle[]};
export type CycleEnqueue={request_id:string;inspection_id:string;pull_number:number;check_id:string;location_index:number;priority:0|1};
export type CycleSelection=Omit<CycleEnqueue,'priority'>&{path:string;head_sha:string;start_line:number};
export type CycleDispatchCommand={request_id:string;id:string;expected_revision:number;consent:true};
export type CycleControl={id:string;expected_revision:number;action:'cancel'|'retry'};
export type CycleDispatch={claimed:boolean;cycle:EngineeringCycle|null;draft:EngineeringRepairDraft|null;bundle_json:string|null};

const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const guid=(v:unknown):v is string=>typeof v==='string'&&v.length===36&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const hex=(v:unknown,n:number):v is string=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const checkId=(v:unknown):v is string=>typeof v==='string'&&v.length>=1&&v.length<=19&&v[0]!=='0'&&!/[^0-9]/.test(v)&&(v.length<19||v<='9223372036854775807');
const date=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v));
export function engineeringCycle(v:unknown):EngineeringCycle|null{
  if(!rec(v,['id','inspection_id','pull_number','head_sha','check_id','location_index','location','priority','state','revision','attempts','created_at','updated_at','lease_until','bundle_sha256'])||
    !guid(v.id)||!guid(v.inspection_id)||!number(v.pull_number,1,2147483647)||!hex(v.head_sha,40)||!checkId(v.check_id)||
    !number(v.location_index,0,4)||!rec(v.location,['path','start_line','end_line','level'])||
    !engineeringRepairAllowed(v.location as unknown as EngineeringLocation)||!number(v.priority,0,1)||typeof v.state!=='string'||
    !Object.hasOwn(cycleStates,v.state)||!number(v.revision,0,6)||!number(v.attempts,0,2)||v.revision<v.attempts||
    !date(v.created_at)||!date(v.updated_at)||Date.parse(v.updated_at)<Date.parse(v.created_at))return null;
  if(v.state==='drafting'){
    if(v.attempts===0||!date(v.lease_until)||Date.parse(v.lease_until)<=Date.parse(v.updated_at))return null;
  }else if(v.lease_until!==null)return null;
  if(v.state==='awaiting_build'){
    if(v.attempts===0||!hex(v.bundle_sha256,64))return null;
  }else if(v.bundle_sha256!==null)return null;
  if(v.state==='queued'?v.attempts>=2:v.state!=='cancelled'&&v.attempts===0)return null;
  return v as unknown as EngineeringCycle;
}
export function engineeringCycleBoard(v:unknown):CycleBoard|null{
  if(!rec(v,['enabled','cycles'])||typeof v.enabled!=='boolean'||!Array.isArray(v.cycles)||v.cycles.length>50||
    !v.cycles.every(c=>engineeringCycle(c)!==null)||new Set(v.cycles.map(c=>c.id)).size!==v.cycles.length)return null;
  return v as unknown as CycleBoard;
}
export function cycleSelection(inspection:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number,requestId:string):CycleSelection|null{
  const c=engineeringRepairCommand(inspection,pull,failure,index,true);
  const l=inspection.pulls.find(p=>p.number===pull.number&&p.head_sha===pull.head_sha)?.checks?.failure_details
    ?.find(f=>f.check_id===failure.check_id&&f.conclusion==='failure')?.locations?.[index];
  return c&&l&&guid(requestId)?{request_id:requestId,inspection_id:c.inspection_id,pull_number:c.pull_number,
    check_id:c.check_id,location_index:c.location_index,path:l.path,head_sha:pull.head_sha,start_line:l.start_line}:null;
}
export function cycleNext(board:CycleBoard|null):EngineeringCycle|null{
  // SQL and UI use the same priority/age ordering. The server requires the
  // selected ID and revision to match before dispatch.
  if(!board?.enabled||board.cycles.some(c=>c.state==='drafting'))return null;
  return board.cycles.find(c=>c.state==='queued')??null;
}
export function cycleCanCancel(c:EngineeringCycle):boolean{return ['queued','drafting','awaiting_build'].includes(c.state);}
export function cycleCanRetry(c:EngineeringCycle):boolean{return c.attempts<2&&['failed','inconclusive','awaiting_build'].includes(c.state);}
export async function engineeringCycleDispatch(v:unknown,input:CycleDispatchCommand):Promise<CycleDispatch|null>{
  if(!rec(v,['claimed','cycle','draft','bundle_json'])||typeof v.claimed!=='boolean')return null;
  const cycle=engineeringCycle(v.cycle);
  if(!cycle||cycle.id!==input.id||cycle.revision<input.expected_revision||v.claimed&&cycle.state==='drafting')return null;
  if(v.draft===null&&v.bundle_json===null){
    if(v.claimed&&cycle.state==='awaiting_build'&&cycle.revision===input.expected_revision+2)return null;
    return v as unknown as CycleDispatch;
  }
  if(!v.claimed||cycle.state!=='awaiting_build'||cycle.revision!==input.expected_revision+2||
    typeof v.bundle_json!=='string'||!cycle.bundle_sha256)return null;
  const failure:EngineeringFailure={check_id:cycle.check_id,name:null,conclusion:'failure',locations:[cycle.location]};
  const draft=engineeringRepairDraft(v.draft,cycle.head_sha,failure,cycle.location);
  if(!draft||draft.state!=='proposal')return null;
  const expected=engineeringPatchBundle(draft,cycle.head_sha,failure,cycle.location);
  if(!expected)return null;
  const bytes=new TextEncoder().encode(v.bundle_json);
  if(bytes.length>32768)return null;
  try{
    const parsed:unknown=JSON.parse(v.bundle_json);
    const keys=Object.keys(expected);
    if(!rec(parsed,keys)||keys.some(key=>JSON.stringify(parsed[key])!==JSON.stringify(expected[key as keyof typeof expected])))return null;
    const hash=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes))).map(b=>b.toString(16).padStart(2,'0')).join('');
    return hash===cycle.bundle_sha256?v as unknown as CycleDispatch:null;
  }catch{return null;}
}
