import {engineeringRepairAllowed,engineeringRepairCommand,engineeringRepairDraft,engineeringPatchBundle,repairBoard,type RepairProvider,
  type EngineeringInspection,type EngineeringPull,type EngineeringFailure,type EngineeringLocation,type EngineeringRepairDraft} from './zev-engineering.ts';

export const cycleStates={queued:'Στην ουρά',drafting:'Δημιουργία πρότασης',awaiting_build:'Αναμονή δοκιμής από διαχειριστή',
  inconclusive:'Ανεπαρκές πλαίσιο',failed:'Αποτυχία / μη επιβεβαιωμένο αποτέλεσμα',cancelled:'Ακυρώθηκε'} as const;
export type EngineeringCycle={
  id:string;inspection_id:string;pull_number:number;head_sha:string;check_id:string;location_index:number;
  location:EngineeringLocation;priority:0|1;state:keyof typeof cycleStates;revision:number;attempts:number;
  created_at:string;updated_at:string;lease_until:string|null;bundle_sha256:string|null;
};
export type CycleBoard={enabled:boolean;cycles:EngineeringCycle[];repair_provider?:RepairProvider};
export type CycleEnqueue={request_id:string;inspection_id:string;pull_number:number;check_id:string;location_index:number;priority:0|1};
export type CycleSelection=Omit<CycleEnqueue,'priority'>&{path:string;head_sha:string;start_line:number};
export type CycleDispatchCommand={request_id:string;id:string;expected_revision:number;consent:true;auto_build:boolean};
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
  if(!repairBoard(v,['enabled','cycles'])||typeof v.enabled!=='boolean'||!Array.isArray(v.cycles)||v.cycles.length>50||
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

export type CycleBuildCommand={payload:string;signature:string};
export type CycleBuildResult={cycle_id:string;revision:number;bundle_sha256:string;state:'profile_passed'|'profile_failed'|'timed_out'|'unconfirmed';
  exit_code:number|null;profile:'backend'|'frontend';image_id:string;candidate_blob_sha:string;patch_sha256:string;receipt_sha256:string;
  signer_sha256:string;attestation_sha256:string;finished_at:string;recorded_at:string};
export type BuildDispatchStatus={cycle_id:string;revision:number;bundle_sha256:string;state:'queued'|'leased'|'submitted'|'verified'|'rejected'|'failed'|'expired'|'cancelled';
  queued_at:string;updated_at:string;lease_until:string|null};
export type CycleBuildBoard={enabled:boolean;builds:CycleBuildResult[];dispatch_enabled:boolean;dispatches:BuildDispatchStatus[]};
export const dispatchStates={queued:'Στην κρυπτογραφημένη ουρά runner',leased:'Παραλήφθηκε από τον runner',
  submitted:'Αναμονή ανεξάρτητης επαλήθευσης',verified:'Υπογεγραμμένη αναφορά επαληθευμένη',
  rejected:'Η αναφορά απορρίφθηκε',failed:'Ο runner δεν παρήγαγε αναφορά',expired:'Έληξε η κράτηση ή η αναμονή',cancelled:'Η αποστολή ακυρώθηκε'} as const;
export function engineeringBuildDispatch(v:unknown):BuildDispatchStatus|null{
  if(!rec(v,['cycle_id','revision','bundle_sha256','state','queued_at','updated_at','lease_until'])||
    !guid(v.cycle_id)||(v.revision!==2&&v.revision!==5)||!hex(v.bundle_sha256,64)||typeof v.state!=='string'||
    !Object.hasOwn(dispatchStates,v.state)||!date(v.queued_at)||!date(v.updated_at)||Date.parse(v.updated_at)<Date.parse(v.queued_at))return null;
  if(v.state==='leased'?(!date(v.lease_until)||Date.parse(v.lease_until)<=Date.parse(v.updated_at)):v.lease_until!==null)return null;
  return v as unknown as BuildDispatchStatus;
}
export function matchingBuildDispatch(board:CycleBuildBoard|null,cycle:EngineeringCycle):BuildDispatchStatus|null{
  return board?.dispatches.find(d=>d.cycle_id===cycle.id&&
    (cycle.state==='awaiting_build'&&cycle.revision===d.revision&&cycle.bundle_sha256===d.bundle_sha256||
     cycle.state==='cancelled'&&cycle.revision===d.revision+1))??null;
}
export const buildStates={profile_passed:'Επιτυχία περιορισμένης δοκιμής',profile_failed:'Αποτυχία περιορισμένης δοκιμής',
  timed_out:'Υπέρβαση χρόνου',unconfirmed:'Μη επιβεβαιωμένο αποτέλεσμα'} as const;
export function engineeringBuildResult(v:unknown):CycleBuildResult|null{
  if(!rec(v,['cycle_id','revision','bundle_sha256','state','exit_code','profile','image_id','candidate_blob_sha','patch_sha256',
    'receipt_sha256','signer_sha256','attestation_sha256','finished_at','recorded_at'])||!guid(v.cycle_id)||
    (v.revision!==2&&v.revision!==5)||!hex(v.bundle_sha256,64)||typeof v.state!=='string'||!Object.hasOwn(buildStates,v.state)||
    (v.profile!=='backend'&&v.profile!=='frontend')||typeof v.image_id!=='string'||!v.image_id.startsWith('sha256:')||!hex(v.image_id.slice(7),64)||
    !hex(v.candidate_blob_sha,40)||!hex(v.patch_sha256,64)||!hex(v.receipt_sha256,64)||!hex(v.signer_sha256,64)||
    !hex(v.attestation_sha256,64)||!date(v.finished_at)||!date(v.recorded_at)||Date.parse(v.finished_at)>Date.parse(v.recorded_at)+300000)return null;
  if(v.state==='profile_passed'?v.exit_code!==0:v.state==='profile_failed'?!number(v.exit_code,1,255):v.exit_code!==null)return null;
  return v as unknown as CycleBuildResult;
}
export function engineeringBuildBoard(v:unknown):CycleBuildBoard|null{
  if(!rec(v,['enabled','builds','dispatch_enabled','dispatches'])||typeof v.enabled!=='boolean'||typeof v.dispatch_enabled!=='boolean'||
    (v.dispatch_enabled&&!v.enabled)||!Array.isArray(v.builds)||v.builds.length>50||
    !v.builds.every(b=>engineeringBuildResult(b)!==null)||new Set(v.builds.map(b=>b.cycle_id)).size!==v.builds.length||
    !Array.isArray(v.dispatches)||v.dispatches.length>50||!v.dispatches.every(d=>engineeringBuildDispatch(d)!==null)||
    new Set(v.dispatches.map(d=>d.cycle_id)).size!==v.dispatches.length)return null;
  return v as unknown as CycleBuildBoard;
}
export function matchingBuild(board:CycleBuildBoard|null,cycle:EngineeringCycle):CycleBuildResult|null{
  if(cycle.state!=='awaiting_build')return null;
  return board?.builds.find(b=>b.cycle_id===cycle.id&&b.revision===cycle.revision&&b.bundle_sha256===cycle.bundle_sha256&&
    b.profile===(cycle.location.path.startsWith('backend/')?'backend':'frontend'))??null;
}
export function buildImport(text:string):CycleBuildCommand|null{
  if(new TextEncoder().encode(text).length>65536)return null;
  try{
    const v:unknown=JSON.parse(text);
    return rec(v,['payload','signature'])&&typeof v.payload==='string'&&v.payload.length>0&&
      new TextEncoder().encode(v.payload).length<=8192&&typeof v.signature==='string'&&v.signature.length===88&&
      /^[A-Za-z0-9+/]{86}==$/.test(v.signature)?{payload:v.payload,signature:v.signature}:null;
  }catch{return null;}
}
export function cycleBuildHandoff(preview:CycleDispatch|null):string|null{
  const c=preview?.cycle;
  if(!preview?.claimed||!preview.draft||!preview.bundle_json||!c||c.state!=='awaiting_build'||
    (c.revision!==2&&c.revision!==5)||!hex(c.bundle_sha256,64))return null;
  return JSON.stringify({schema_version:1,cycle_id:c.id,revision:c.revision,bundle_sha256:c.bundle_sha256,bundle_json:preview.bundle_json},null,2)+'\n';
}

export type CiFailureTarget={check_id:string;path:string;start_line:number;end_line:number;error_code:string};
const ciRepairCodes=new Set(['CS0712','CS0103','CS0246','CS0029','CS1503','CS0120','CS0117','CS1061','CS8602',
  'TS2322','TS2307','TS2339','TS2345','TS2554','TS7006']);
export function engineeringCiFailureTarget(v:unknown):CiFailureTarget|null{
  if(!rec(v,['check_id','path','start_line','end_line','error_code'])||!checkId(v.check_id)||
    typeof v.path!=='string'||!number(v.start_line,1,2147483647)||!number(v.end_line,v.start_line,2147483647)||
    !engineeringRepairAllowed({path:v.path,start_line:v.start_line,end_line:v.end_line,level:'failure'})||
    typeof v.error_code!=='string'||!ciRepairCodes.has(v.error_code)||
    !v.error_code.startsWith(/\.cs$/i.test(v.path)?'CS':'TS'))return null;
  return v as unknown as CiFailureTarget;
}
export type CycleCiObservation={attempt:number;state:'reserved'|'observed'|'unconfirmed'|'stale';checked_at:string;
  total:number|null;success:number|null;failure:number|null;pending:number|null;other:number|null;failure_target:CiFailureTarget|null};
export function engineeringCiObservation(v:unknown):CycleCiObservation|null{
  if(!rec(v,['attempt','state','checked_at','total','success','failure','pending','other','failure_target'])||
    !number(v.attempt,1,12)||!date(v.checked_at)||typeof v.state!=='string')return null;
  if(v.state==='observed'){
    if(!number(v.total,0,100)||!number(v.success,0,100)||!number(v.failure,0,100)||!number(v.pending,0,100)||!number(v.other,0,100)||
      v.success+v.failure+v.pending+v.other!==v.total)return null;
  }else if(!['reserved','unconfirmed','stale'].includes(v.state)||[v.total,v.success,v.failure,v.pending,v.other].some(n=>n!==null))return null;
  if(v.failure_target!==null&&(v.state!=='observed'||typeof v.failure!=='number'||v.failure<1||!engineeringCiFailureTarget(v.failure_target)))return null;
  return v as unknown as CycleCiObservation;
}
export function ciObservationLabel(v:CycleCiObservation):string{
  if(v.state==='reserved')return 'Έλεγχος CI σε εξέλιξη (καταγεγραμμένη κράτηση)';
  if(v.state==='stale')return 'Το PR δεν αντιστοιχεί πλέον στην επαληθευμένη έκδοση';
  if(v.state==='unconfirmed')return 'Το αποτέλεσμα CI δεν επιβεβαιώθηκε';
  if((v.failure??0)>0)return 'Παρατηρήθηκαν αποτυχίες CI';
  if((v.pending??0)>0)return 'Υπάρχουν εκκρεμή checks';
  if((v.total??0)>0&&v.success===v.total)return 'Όλα τα παρατηρημένα checks πέρασαν';
  return 'Μη οριστικό αποτέλεσμα checks';
}
export type FollowupCommand={request_id:string;cycle_id:string;revision:number;head_sha:string;check_id:string;consent:true;auto_build:boolean};
export type FollowupRetest={state:'queued'|'leased'|'submitted'|'verified'|'rejected'|'failed'|'expired'|'cancelled';
  queued_at:string;updated_at:string;lease_until:string|null;evidence:CycleBuildResult|null};
export const retestStates={queued:'Στην κρυπτογραφημένη ουρά δεύτερης δοκιμής',leased:'Παραλήφθηκε από τον runner',
  submitted:'Αναμονή ανεξάρτητης επαλήθευσης',verified:'Υπογεγραμμένο αποτέλεσμα δεύτερης δοκιμής',
  rejected:'Η αναφορά απορρίφθηκε',failed:'Δεν παρήχθη αναφορά',expired:'Έληξε η δεύτερη δοκιμή',cancelled:'Η δεύτερη δοκιμή ακυρώθηκε'} as const;
export function engineeringFollowupRetest(v:unknown,parent:FollowupStatus):FollowupRetest|null{
  if(!rec(v,['state','queued_at','updated_at','lease_until','evidence'])||
    parent.state!=='proposal'||!parent.finished_at||typeof v.state!=='string'||!Object.hasOwn(retestStates,v.state)||
    !date(v.queued_at)||!date(v.updated_at)||Date.parse(v.queued_at)<Date.parse(parent.finished_at)||
    Date.parse(v.updated_at)<Date.parse(v.queued_at))return null;
  if(v.state==='leased'?(!date(v.lease_until)||Date.parse(v.lease_until)<=Date.parse(v.updated_at)):v.lease_until!==null)return null;
  if(v.state==='verified'){
    const e=engineeringBuildResult(v.evidence);
    if(!e||e.cycle_id!==parent.request_id||e.revision!==parent.revision||e.bundle_sha256!==parent.bundle_sha256||
      Date.parse(e.finished_at)<Date.parse(v.queued_at)||Date.parse(e.recorded_at)!==Date.parse(v.updated_at))return null;
  }else if(v.evidence!==null)return null;
  return v as unknown as FollowupRetest;
}
export type FollowupStatus={request_id:string;cycle_id:string;revision:number;head_sha:string;check_id:string;
  state:'reserved'|'proposal'|'inconclusive'|'failed'|'expired'|'cancelled';requested_at:string;finished_at:string|null;bundle_sha256:string|null;retest:FollowupRetest|null};
export type FollowupResult={status:FollowupStatus;draft:EngineeringRepairDraft|null;bundle_json:string|null};
export const followupStates={reserved:'Δημιουργία δεύτερης πρότασης',proposal:'Δεύτερη πρόταση διαθέσιμη για δοκιμή',
  inconclusive:'Ανεπαρκές πλαίσιο για δεύτερη πρόταση',failed:'Η δεύτερη προσπάθεια δεν επιβεβαιώθηκε',
  expired:'Έληξε η δεύτερη προσπάθεια',cancelled:'Η δεύτερη προσπάθεια ακυρώθηκε'} as const;
export function engineeringFollowupStatus(v:unknown):FollowupStatus|null{
  if(!rec(v,['request_id','cycle_id','revision','head_sha','check_id','state','requested_at','finished_at','bundle_sha256','retest'])||
    !guid(v.request_id)||!guid(v.cycle_id)||(v.revision!==2&&v.revision!==5)||!hex(v.head_sha,40)||!checkId(v.check_id)||
    typeof v.state!=='string'||!Object.hasOwn(followupStates,v.state)||!date(v.requested_at))return null;
  if(v.state==='reserved'?v.finished_at!==null:(!date(v.finished_at)||Date.parse(v.finished_at)<Date.parse(v.requested_at)))return null;
  if(v.state==='proposal'?!hex(v.bundle_sha256,64):v.bundle_sha256!==null)return null;
  if(v.retest!==null&&!engineeringFollowupRetest(v.retest,v as unknown as FollowupStatus))return null;
  return v as unknown as FollowupStatus;
}
export function followupCommand(row:EngineeringCycle,p:CyclePublicationResult,requestId:string,consent:boolean,now=Date.now(),autoBuild=false):FollowupCommand|null{
  const ci=p.ci_observation,target=ci?.failure_target;
  if(!consent||!guid(requestId)||row.state!=='awaiting_build'||row.id!==p.cycle_id||row.revision!==p.revision||
    row.bundle_sha256!==p.bundle_sha256||row.head_sha!==p.source_head_sha||p.followup!==null||
    ci?.state!=='observed'||(ci.failure??0)<1||!target||target.path!==row.location.path||!engineeringCiFailureTarget(target)||
    Date.parse(ci.checked_at)<now-86400000||Date.parse(ci.checked_at)>now+300000)return null;
  return {request_id:requestId,cycle_id:row.id,revision:row.revision,head_sha:p.draft_head_sha,check_id:target.check_id,consent:true,auto_build:autoBuild};
}
export function matchesFollowup(s:FollowupStatus,c:FollowupCommand):boolean{
  return s.request_id===c.request_id&&s.cycle_id===c.cycle_id&&s.revision===c.revision&&s.head_sha===c.head_sha&&s.check_id===c.check_id;
}
export async function engineeringFollowupResult(v:unknown,c:FollowupCommand,p:CyclePublicationResult):Promise<FollowupResult|null>{
  if(!rec(v,['status','draft','bundle_json']))return null;
  const status=engineeringFollowupStatus(v.status);
  if(!status||!matchesFollowup(status,c)||p.cycle_id!==c.cycle_id||p.revision!==c.revision||p.draft_head_sha!==c.head_sha)return null;
  if(v.draft===null&&v.bundle_json===null)return {status,draft:null,bundle_json:null};
  const t=p.ci_observation?.failure_target;
  if(status.state!=='proposal'||(c.auto_build&&status.retest===null)||!t||t.check_id!==c.check_id||typeof v.bundle_json!=='string')return null;
  const location:EngineeringLocation={path:t.path,start_line:t.start_line,end_line:t.end_line,level:'failure'};
  const failure:EngineeringFailure={check_id:t.check_id,name:null,conclusion:'failure',locations:[location]};
  const draft=engineeringRepairDraft(v.draft,c.head_sha,failure,location);
  const expected=draft&&engineeringPatchBundle(draft,c.head_sha,failure,location);
  if(!draft||!expected||!draft.error_codes.includes(t.error_code))return null;
  const bytes=new TextEncoder().encode(v.bundle_json);
  if(bytes.length>32768)return null;
  try{
    const parsed:unknown=JSON.parse(v.bundle_json),keys=Object.keys(expected);
    if(!rec(parsed,keys)||keys.some(key=>JSON.stringify(parsed[key])!==JSON.stringify(expected[key as keyof typeof expected])))return null;
    const hash=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes))).map(b=>b.toString(16).padStart(2,'0')).join('');
    return hash===status.bundle_sha256?{status,draft,bundle_json:v.bundle_json}:null;
  }catch{return null;}
}
export type CyclePublicationCommand={cycle_id:string;revision:number;draft_pull_number:number};
export type CyclePublicationResult={cycle_id:string;revision:number;bundle_sha256:string;source_pull_number:number;source_head_sha:string;
  draft_pull_number:number;draft_head_sha:string;base_branch:string;branch:string;candidate_blob_sha:string;attestation_sha256:string;recorded_at:string;ci_observation:CycleCiObservation|null;followup:FollowupStatus|null};
export type PublicationApprovalCommand={cycle_id:string;revision:number;attestation_sha256:string;consent:true};
export type PublicationReconciliation={attempt:number;state:'reserved'|'verified'|'unconfirmed'|'cancelled';checked_at:string};
export function engineeringPublicationReconciliation(v:unknown):PublicationReconciliation|null{
  if(!rec(v,['attempt','state','checked_at'])||!number(v.attempt,1,4)||typeof v.state!=='string'||
    !['reserved','verified','unconfirmed','cancelled'].includes(v.state)||!date(v.checked_at))return null;
  return v as unknown as PublicationReconciliation;
}
export const reconciliationStates={reserved:'Αυτόματη επαλήθευση σε εξέλιξη',verified:'Ανεξάρτητη παρατήρηση καταγράφηκε',
  unconfirmed:'Αυτόματη επαλήθευση μη επιβεβαιωμένη',cancelled:'Η παρατήρηση ακυρώθηκε'} as const;
export type PublicationDispatchStatus={cycle_id:string;revision:number;bundle_sha256:string;key_sha256:string;
  state:'staged'|'approved'|'leased'|'reported'|'unconfirmed'|'expired'|'cancelled';
  queued_at:string;updated_at:string;claimed_at:string|null;lease_until:string|null;approved_attestation_sha256:string|null;
  draft_pull_number:number|null;draft_head_sha:string|null;reconciliation:PublicationReconciliation|null};
export type CyclePublicationBoard={enabled:boolean;publications:CyclePublicationResult[];dispatch_enabled:boolean;dispatches:PublicationDispatchStatus[];followup_enabled:boolean;followup_build_enabled:boolean};
export const publicationDispatchStates={staged:'Κρυπτογραφημένο πακέτο διαθέσιμο',approved:'Έγκριση καταγράφηκε — αναμονή publisher',
  leased:'Παραλήφθηκε από τον publisher',reported:'Ο publisher ανέφερε draft PR — απαιτείται επαλήθευση',
  unconfirmed:'Μη επιβεβαιωμένη δημοσίευση — απαιτείται έλεγχος GitHub',
  expired:'Έληξε η προθεσμία αποστολής',cancelled:'Η αποστολή ακυρώθηκε'} as const;
export function engineeringPublicationDispatch(v:unknown):PublicationDispatchStatus|null{
  if(!rec(v,['cycle_id','revision','bundle_sha256','key_sha256','state','queued_at','updated_at','claimed_at','lease_until',
    'approved_attestation_sha256','draft_pull_number','draft_head_sha','reconciliation'])||!guid(v.cycle_id)||(v.revision!==2&&v.revision!==5)||
    !hex(v.bundle_sha256,64)||!hex(v.key_sha256,64)||typeof v.state!=='string'||!Object.hasOwn(publicationDispatchStates,v.state)||
    !date(v.queued_at)||!date(v.updated_at)||Date.parse(v.updated_at)<Date.parse(v.queued_at))return null;
  if(v.claimed_at!==null&&(!date(v.claimed_at)||Date.parse(v.claimed_at)<Date.parse(v.queued_at)||
    Date.parse(v.claimed_at)>Date.parse(v.updated_at)))return null;
  if(v.state==='leased'?(!date(v.lease_until)||v.claimed_at===null||Date.parse(v.lease_until)<=Date.parse(v.updated_at)):v.lease_until!==null)return null;
  if(v.approved_attestation_sha256===null?!['staged','expired','cancelled'].includes(v.state):!hex(v.approved_attestation_sha256,64))return null;
  if(v.state==='reported'?(!number(v.draft_pull_number,1,2147483647)||!hex(v.draft_head_sha,40)||v.claimed_at===null):
    (v.draft_pull_number!==null||v.draft_head_sha!==null))return null;
  if(v.state==='unconfirmed'&&v.claimed_at===null)return null;
  if(v.reconciliation!==null){
    const observation=engineeringPublicationReconciliation(v.reconciliation);
    if(v.state!=='reported'||!observation||Date.parse(observation.checked_at)<Date.parse(v.updated_at))return null;
  }
  return v as unknown as PublicationDispatchStatus;
}
export function matchingPublicationDispatch(board:CyclePublicationBoard|null,row:EngineeringCycle):PublicationDispatchStatus|null{
  return board?.dispatches.find(d=>d.cycle_id===row.id&&
    (row.state==='awaiting_build'&&row.revision===d.revision&&row.bundle_sha256===d.bundle_sha256||
     row.state==='cancelled'&&row.revision===d.revision+1))??null;
}
export function publicationApproval(row:EngineeringCycle,build:CycleBuildResult|null,dispatch:PublicationDispatchStatus|null,consent:boolean):PublicationApprovalCommand|null{
  if(!consent||row.state!=='awaiting_build'||!build||build.state!=='profile_passed'||build.cycle_id!==row.id||
    build.revision!==row.revision||build.bundle_sha256!==row.bundle_sha256||!dispatch||dispatch.state!=='staged'||
    dispatch.cycle_id!==row.id||dispatch.revision!==row.revision||dispatch.bundle_sha256!==row.bundle_sha256)return null;
  return {cycle_id:row.id,revision:row.revision,attestation_sha256:build.attestation_sha256,consent:true};
}
const baseBranch=(v:unknown):v is string=>typeof v==='string'&&v.length<=120&&['feat/','fix/','rewrite/'].some(p=>v.startsWith(p))&&
  !v.startsWith('fix/zev-repair/')&&!v.includes('..')&&v.split('/').every(s=>s.length>0&&!s.startsWith('.')&&!s.endsWith('.')&&!s.endsWith('.lock')&&!/[^A-Za-z0-9._-]/.test(s));
export function engineeringPublicationResult(v:unknown):CyclePublicationResult|null{
  if(!rec(v,['cycle_id','revision','bundle_sha256','source_pull_number','source_head_sha','draft_pull_number','draft_head_sha','base_branch',
    'branch','candidate_blob_sha','attestation_sha256','recorded_at','ci_observation','followup'])||!guid(v.cycle_id)||(v.revision!==2&&v.revision!==5)||
    !hex(v.bundle_sha256,64)||!number(v.source_pull_number,1,2147483647)||!number(v.draft_pull_number,1,2147483647)||
    v.source_pull_number===v.draft_pull_number||!hex(v.source_head_sha,40)||!hex(v.draft_head_sha,40)||v.source_head_sha===v.draft_head_sha||
    !baseBranch(v.base_branch)||!hex(v.candidate_blob_sha,40)||!hex(v.attestation_sha256,64)||!date(v.recorded_at)||
    v.branch!=='fix/zev-repair/pr-'+v.source_pull_number+'-'+v.source_head_sha.slice(0,12)+'-'+v.candidate_blob_sha.slice(0,12))return null;
  if(v.ci_observation!==null){
    const ci=engineeringCiObservation(v.ci_observation);
    if(!ci||Date.parse(ci.checked_at)<Date.parse(v.recorded_at))return null;
  }
  if(v.followup!==null){
    const f=engineeringFollowupStatus(v.followup),ci=engineeringCiObservation(v.ci_observation);
    if(!f||!ci?.failure_target||f.cycle_id!==v.cycle_id||f.revision!==v.revision||f.head_sha!==v.draft_head_sha||
      f.check_id!==ci.failure_target.check_id||Date.parse(f.requested_at)<Date.parse(ci.checked_at))return null;
  }
  return v as unknown as CyclePublicationResult;
}
export function engineeringPublicationBoard(v:unknown):CyclePublicationBoard|null{
  if(!rec(v,['enabled','publications','dispatch_enabled','dispatches','followup_enabled','followup_build_enabled'])||typeof v.enabled!=='boolean'||typeof v.dispatch_enabled!=='boolean'||
    typeof v.followup_enabled!=='boolean'||(v.followup_enabled&&!v.enabled)||typeof v.followup_build_enabled!=='boolean'||
    (v.followup_build_enabled&&!v.followup_enabled)||
    (v.dispatch_enabled&&!v.enabled)||!Array.isArray(v.publications)||v.publications.length>50||
    !v.publications.every(p=>engineeringPublicationResult(p)!==null)||new Set(v.publications.map(p=>p.cycle_id)).size!==v.publications.length||
    new Set(v.publications.map(p=>p.draft_pull_number)).size!==v.publications.length||
    !Array.isArray(v.dispatches)||v.dispatches.length>50||!v.dispatches.every(d=>engineeringPublicationDispatch(d)!==null)||
    new Set(v.dispatches.map(d=>d.cycle_id)).size!==v.dispatches.length)return null;
  return v as unknown as CyclePublicationBoard;
}
export function matchingPublication(board:CyclePublicationBoard|null,row:EngineeringCycle,build:CycleBuildResult|null):CyclePublicationResult|null{
  return board?.publications.find(p=>p.cycle_id===row.id&&p.source_pull_number===row.pull_number&&p.source_head_sha===row.head_sha&&
    (row.state==='cancelled'&&row.revision===p.revision+1||
     row.state==='awaiting_build'&&row.revision===p.revision&&row.bundle_sha256===p.bundle_sha256&&build?.state==='profile_passed'&&
     build.cycle_id===row.id&&build.revision===p.revision&&build.bundle_sha256===p.bundle_sha256&&
     build.candidate_blob_sha===p.candidate_blob_sha&&build.attestation_sha256===p.attestation_sha256))??null;
}
