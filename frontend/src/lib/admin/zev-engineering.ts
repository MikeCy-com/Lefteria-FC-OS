import type {components} from '../api/schema';
type S=components['schemas'];
export type EngineeringCommand=S['ZevEngineeringCommand'];
export type EngineeringLocation={path:string;start_line:number;end_line:number;level:'failure'|'warning'|'notice'};
export type EngineeringFailure={check_id:string;name:string|null;conclusion:'failure'|'timed_out'|'action_required'|'startup_failure';locations:EngineeringLocation[]|null};
export type EngineeringChecks={total:number;observed:number;success:number;failure:number;pending:number;other:number;failure_details?:EngineeringFailure[]|null};
export type EngineeringPull=Omit<S['ZevEngineeringPull'],'number'|'checks'>&{number:number;checks:EngineeringChecks|null};
export type EngineeringInspection=Omit<S['ZevEngineeringInspection'],'pulls'>&{pulls:EngineeringPull[]};
export type EngineeringBoard={enabled:boolean;total:number;inspections:EngineeringInspection[];source_enabled:boolean;diagnostics_enabled:boolean};
export type EngineeringSourceCommand={inspection_id:string;pull_number:number;check_id:string;location_index:number};
export type EngineeringSourceExcerpt={head_sha:string;path:string;start_line:number;lines:string[]};
export type EngineeringDiagnosticCommand={inspection_id:string;pull_number:number;check_id:string};
export type EngineeringFailedStep={number:number;name:string|null;conclusion:EngineeringFailure['conclusion']};
export type EngineeringDiagnostic={head_sha:string;check_id:string;run_id:string;job_id:string;job_name:string|null;
  conclusion:EngineeringFailure['conclusion'];failed_steps:EngineeringFailedStep[];steps_truncated:boolean;error_codes:string[]|null};
export const engineeringStates={reserved:'Χωρίς επιβεβαιωμένο αποτέλεσμα',completed:'Ολοκληρώθηκε',failed:'Αποτυχία επιθεώρησης'} as const;
const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const id=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const sha=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{40}$/.test(v);
const time=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v));
const title=(v:unknown):v is string=>typeof v==='string'&&v.length>=1&&v.length<=256&&v.trim()===v&&!/[\x00-\x1f\x7f-\x9f\ud800-\udfff]/u.test(v);
const repo='https://github.com/MikeCy-com/Lefteria-FC-OS';
export const mainCommitLink=(value:unknown)=>sha(value)?repo+'/commit/'+value:null;
export const pullLink=(value:unknown)=>number(value,1,2147483647)?repo+'/pull/'+value:null;
export const checkLink=(value:unknown)=>sha(value)?repo+'/commit/'+value+'/checks':null;
const checkId=(v:unknown):v is string=>typeof v==='string'&&/^[1-9][0-9]{0,18}$/.test(v)&&
  (v.length<19||v<='9223372036854775807');
const sourcePath=(v:unknown):v is string=>typeof v==='string'&&v.length<=200&&v.split('/').every(s=>
  /^[A-Za-z0-9._-]+$/.test(s)&&s!=='.'&&s!=='..');
function engineeringLocation(v:unknown):v is EngineeringLocation{
  return rec(v,['path','start_line','end_line','level'])&&sourcePath(v.path)&&number(v.start_line,1,2147483647)&&
    number(v.end_line,v.start_line,2147483647)&&(v.level==='failure'||v.level==='warning'||v.level==='notice');
}
function engineeringFailure(v:unknown):v is EngineeringFailure{
  return rec(v,['check_id','name','conclusion','locations'])&&checkId(v.check_id)&&
    (v.name===null||typeof v.name==='string'&&v.name.length<=120&&title(v.name)&&!/[\ud800-\udfff]/.test(v.name))&&
    (v.conclusion==='failure'||v.conclusion==='timed_out'||v.conclusion==='action_required'||v.conclusion==='startup_failure')&&
    (v.locations===null||Array.isArray(v.locations)&&v.locations.length<=5&&v.locations.every(engineeringLocation)&&
      new Set(v.locations.map(x=>JSON.stringify([x.path,x.start_line,x.end_line,x.level]))).size===v.locations.length);
}
export function engineeringSourceLink(head:unknown,location:unknown):string|null{
  if(!sha(head)||!engineeringLocation(location))return null;
  const {path,start_line,end_line}=location;
  return repo+'/blob/'+head+'/'+path+'#L'+start_line+(end_line===start_line?'':'-L'+end_line);
}
export function engineeringSourceReadable(path:unknown):path is string{
  return sourcePath(path)&&['backend/src/','backend/tests/','frontend/src/','frontend/tests/'].some(root=>path.startsWith(root))&&
    !path.split('/').some(s=>s.startsWith('.')||/secret|credential|password|token|apikey|privatekey|keystore|certificate/i.test(s))&&
    /\.(cs|ts|tsx|svelte|js|jsx|mjs|css)$/i.test(path);
}
export function engineeringSourceCommand(inspection:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number):EngineeringSourceCommand|null{
  const verified=engineeringInspection(inspection);
  if(!verified||verified.state!=='completed'||!number(index,0,4))return null;
  const observed=verified.pulls.find(p=>p.number===pull.number&&p.head_sha===pull.head_sha);
  const item=observed?.checks?.failure_details?.find(f=>f.check_id===failure.check_id);
  const location=item?.locations?.[index];
  return observed&&item&&location&&engineeringSourceReadable(location.path)?
    {inspection_id:verified.id,pull_number:observed.number,check_id:item.check_id,location_index:index}:null;
}
export function engineeringSourceExcerpt(v:unknown,head:string,location:EngineeringLocation):EngineeringSourceExcerpt|null{
  if(!engineeringLocation(location)||!engineeringSourceReadable(location.path)||!sha(head)||
    !rec(v,['head_sha','path','start_line','lines'])||v.head_sha!==head||v.path!==location.path||
    v.start_line!==Math.max(1,location.start_line-10)||!number(v.start_line,1,2147483647)||
    !Array.isArray(v.lines)||v.lines.length<1||v.lines.length>31||v.start_line+v.lines.length-1<location.start_line||
    v.lines.some(line=>typeof line!=='string'||line.length>500||/[\x00-\x08\x0a-\x1f\x7f-\x9f\p{Cf}]/u.test(line)))return null;
  return v as unknown as EngineeringSourceExcerpt;
}
const failedConclusion=(v:unknown):v is EngineeringFailure['conclusion']=>v==='failure'||v==='timed_out'||v==='action_required'||v==='startup_failure';
const diagnosticName=(v:unknown):v is string|null=>v===null||(typeof v==='string'&&v.length<=120&&title(v)&&!/[\ud800-\udfff\p{Cf}]/u.test(v));
const errorCode=(v:unknown):v is string=>typeof v==='string'&&/^(?:CS|TS|MSB|NETSDK|NU)[0-9]{4,5}$/.test(v);
export function engineeringDiagnosticCommand(inspection:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure):EngineeringDiagnosticCommand|null{
  const verified=engineeringInspection(inspection);
  if(!verified||verified.state!=='completed')return null;
  const observed=verified.pulls.find(p=>p.number===pull.number&&p.head_sha===pull.head_sha);
  const item=observed?.checks?.failure_details?.find(f=>f.check_id===failure.check_id&&f.conclusion===failure.conclusion);
  return observed&&item?{inspection_id:verified.id,pull_number:observed.number,check_id:item.check_id}:null;
}
export function engineeringDiagnostic(v:unknown,head:string,failure:EngineeringFailure):EngineeringDiagnostic|null{
  if(!sha(head)||!engineeringFailure(failure)||!rec(v,['head_sha','check_id','run_id','job_id','job_name','conclusion','failed_steps','steps_truncated','error_codes'])||
    v.head_sha!==head||v.check_id!==failure.check_id||v.conclusion!==failure.conclusion||!checkId(v.run_id)||!checkId(v.job_id)||
    !diagnosticName(v.job_name)||typeof v.steps_truncated!=='boolean'||!Array.isArray(v.failed_steps)||v.failed_steps.length>10||
    (v.steps_truncated&&v.failed_steps.length!==10))return null;
  let previous=0;
  for(const s of v.failed_steps){
    if(!rec(s,['number','name','conclusion'])||!number(s.number,1,2147483647)||s.number<=previous||
      !diagnosticName(s.name)||!failedConclusion(s.conclusion))return null;
    previous=s.number;
  }
  if(v.error_codes!==null&&(!Array.isArray(v.error_codes)||v.error_codes.length>10||
    !v.error_codes.every(errorCode)||new Set(v.error_codes).size!==v.error_codes.length))return null;
  return v as unknown as EngineeringDiagnostic;
}
export const engineeringJobLink=(run:unknown,job:unknown)=>checkId(run)&&checkId(job)?repo+'/actions/runs/'+run+'/job/'+job:null;
export function engineeringDiagnosticHints(codes:readonly string[]|null):string[]{
  if(!codes?.length)return [];
  const hints:string[]=[];
  if(codes.some(c=>/^CS[0-9]/.test(c)))hints.push('C#: έλεγξε τα αναφερόμενα αρχεία, τους τύπους και τις υπογραφές στο ακριβές commit.');
  if(codes.some(c=>/^TS[0-9]/.test(c)))hints.push('TypeScript: έλεγξε τους τύπους, τα imports και τις συμβάσεις API στο ακριβές commit.');
  if(codes.some(c=>/^NU[0-9]/.test(c)))hints.push('NuGet: έλεγξε την επαναφορά πακέτων και τη συμβατότητα εκδόσεων.');
  if(codes.some(c=>/^(MSB|NETSDK)[0-9]/.test(c)))hints.push('.NET build: έλεγξε το SDK, τις αναφορές έργων και τη ρύθμιση build.');
  return hints;
}
export function engineeringChecks(v:unknown):EngineeringChecks|null{
  const keys=['total','observed','success','failure','pending','other'];
  if(!(rec(v,keys)||rec(v,[...keys,'failure_details']))||!number(v.total,0,2147483647)||
    !number(v.observed,0,20)||v.observed!==Math.min(v.total,20)||!number(v.success,0,20)||!number(v.failure,0,20)||
    !number(v.pending,0,20)||!number(v.other,0,20)||v.success+v.failure+v.pending+v.other!==v.observed)return null;
  const details=v.failure_details;
  if(details!==undefined&&details!==null&&(!Array.isArray(details)||details.length!==Math.min(v.failure,5)||
    !details.every(engineeringFailure)||new Set(details.map(d=>d.check_id)).size!==details.length))return null;
  return v as unknown as EngineeringChecks;
}
export function engineeringInspection(v:unknown):EngineeringInspection|null{
  if(!rec(v,['id','state','requested_at','finished_at','main_sha','pulls'])||!id(v.id)||typeof v.state!=='string'||
    !Object.hasOwn(engineeringStates,v.state)||!time(v.requested_at)||!Array.isArray(v.pulls)||v.pulls.length>5)return null;
  if(v.state==='reserved')return v.finished_at===null&&v.main_sha===null&&!v.pulls.length?v as unknown as EngineeringInspection:null;
  if(!time(v.finished_at)||Date.parse(v.finished_at)<Date.parse(v.requested_at))return null;
  if(v.state==='failed')return v.main_sha===null&&!v.pulls.length?v as unknown as EngineeringInspection:null;
  if(!sha(v.main_sha))return null;
  const seen=new Set<number>();
  let previous=-Infinity;
  for(const p of v.pulls){
    if(!rec(p,['number','title','head_sha','draft','created_at','updated_at','checks'])||
      !number(p.number,1,2147483647)||seen.has(p.number)||!title(p.title)||!sha(p.head_sha)||typeof p.draft!=='boolean'||
      !time(p.created_at)||!time(p.updated_at)||Date.parse(p.updated_at)<Date.parse(p.created_at)||
      Date.parse(p.created_at)<previous||p.checks!==null&&!engineeringChecks(p.checks))return null;
    seen.add(p.number);previous=Date.parse(p.created_at);
  }
  return v as unknown as EngineeringInspection;
}
export function engineeringBoard(v:unknown):EngineeringBoard|null{
  if(!rec(v,['enabled','total','inspections','source_enabled','diagnostics_enabled'])||typeof v.enabled!=='boolean'||typeof v.source_enabled!=='boolean'||
    typeof v.diagnostics_enabled!=='boolean'||((v.source_enabled||v.diagnostics_enabled)&&!v.enabled)||!number(v.total,0,1000)||
    !Array.isArray(v.inspections)||v.inspections.length!==Math.min(v.total,20))return null;
  const results=v.inspections.map(engineeringInspection);
  return results.every(r=>r!==null)&&new Set(results.map(r=>r?.id)).size===results.length?v as unknown as EngineeringBoard:null;
}
export function checksSummary(checks:EngineeringChecks|null):string{
  if(!checks)return 'Τα checks δεν επιβεβαιώθηκαν.';
  if(checks.total===0)return 'Δεν επιστράφηκαν checks για αυτό το commit.';
  return checks.observed+' από '+checks.total+' checks · '+checks.success+' επιτυχημένα · '+checks.failure+
    ' αποτυχημένα · '+checks.pending+' εκκρεμή · '+checks.other+' λοιπά'+(checks.observed<checks.total?' · Μερική εικόνα':'');
}

export type EngineeringTriageKind='failed'|'unknown'|'partial'|'pending'|'other'|'draft'|'review';
export type EngineeringTriage={kind:EngineeringTriageKind;label:string;next:string};
const triage:Record<EngineeringTriageKind,Omit<EngineeringTriage,'kind'>>={
  failed:{label:'Απαιτείται διάγνωση',next:'Επαλήθευσε το τρέχον head SHA, άνοιξε τα αποτυχημένα checks και εντόπισε την αιτία από τα αντίστοιχα logs. Προετοίμασε περιορισμένη διόρθωση και νέα tests σε απομονωμένο branch.'},
  unknown:{label:'Ανεπαρκή στοιχεία',next:'Ανανέωσε την επιθεώρηση και έλεγξε αν υπάρχουν checks για το συγκεκριμένο commit. Μην θεωρήσεις το PR επιτυχημένο.'},
  partial:{label:'Μερική εικόνα',next:'Έλεγξε όλα τα checks του ακριβούς commit, όχι μόνο τα πρώτα 20, πριν αξιολογήσεις την κατάσταση.'},
  pending:{label:'Έλεγχοι σε εξέλιξη',next:'Περίμενε την ολοκλήρωση των checks και επιθεώρησε ξανά το τρέχον commit πριν προτείνεις αλλαγή.'},
  other:{label:'Μη επιβεβαιωμένο αποτέλεσμα',next:'Έλεγξε τα checks που δεν καταγράφηκαν ως επιτυχημένα, όπως ακυρωμένα, ουδέτερα ή παραλειφθέντα.'},
  draft:{label:'Προσχέδιο προς επανεξέταση',next:'Επιβεβαίωσε την πληρότητα του προσχεδίου, όλα τα απαιτούμενα CI και τις εγκρίσεις. Δεν έχει επιβεβαιωθεί ετοιμότητα για release.'},
  review:{label:'Χρειάζεται ανεξάρτητος έλεγχος',next:'Επαλήθευσε το τρέχον base και head, τα απαιτούμενα CI, branch protection και τις εγκρίσεις. Η παρατήρηση δεν επιτρέπει merge.'}
};
export function engineeringTriage(pull:Pick<EngineeringPull,'checks'|'draft'>):EngineeringTriage{
  // Derive only from validated snapshot counts; never infer a root cause or permission.
  const c=engineeringChecks(pull.checks);
  const kind:EngineeringTriageKind=!c||c.total===0?'unknown':
    c.failure>0?'failed':c.observed<c.total?'partial':c.pending>0?'pending':
    c.other>0?'other':pull.draft?'draft':'review';
  return {kind,...triage[kind]};
}
