import type {components} from '../api/schema';
type S=components['schemas'];
export type EngineeringCommand=S['ZevEngineeringCommand'];
export type EngineeringLocation={path:string;start_line:number;end_line:number;level:'failure'|'warning'|'notice'};
export type EngineeringFailure={check_id:string;name:string|null;conclusion:'failure'|'timed_out'|'action_required'|'startup_failure';locations:EngineeringLocation[]|null};
export type EngineeringChecks={total:number;observed:number;success:number;failure:number;pending:number;other:number;failure_details?:EngineeringFailure[]|null};
export type EngineeringPull=Omit<S['ZevEngineeringPull'],'number'|'checks'>&{number:number;checks:EngineeringChecks|null};
export type EngineeringInspection=Omit<S['ZevEngineeringInspection'],'pulls'>&{pulls:EngineeringPull[]};
export type RepairProvider='local'|'openai';
export type EngineeringBoard={enabled:boolean;total:number;inspections:EngineeringInspection[];source_enabled:boolean;diagnostics_enabled:boolean;ai_review_enabled:boolean;repair_enabled:boolean;repair_provider?:RepairProvider};
export type EngineeringSourceCommand={inspection_id:string;pull_number:number;check_id:string;location_index:number};
export type EngineeringSourceExcerpt={head_sha:string;path:string;start_line:number;lines:string[]};
export type EngineeringRepairCommand=EngineeringSourceCommand&{consent:true};
export type EngineeringRepairDraft={head_sha:string;check_id:string;path:string;start_line:number;original_lines:string[];
  replacement_lines:string[];error_codes:string[];state:'proposal'|'inconclusive';reason:string};
export type EngineeringDiagnosticCommand={inspection_id:string;pull_number:number;check_id:string;ai_review:boolean};
export type EngineeringFailedStep={number:number;name:string|null;conclusion:EngineeringFailure['conclusion']};
export type EngineeringDiagnostic={head_sha:string;check_id:string;run_id:string;job_id:string;job_name:string|null;
  conclusion:EngineeringFailure['conclusion'];failed_steps:EngineeringFailedStep[];steps_truncated:boolean;error_codes:string[]|null;
  analysis_mode:'local'|'ai_prioritized'|'ai_inconclusive'|'ai_unavailable';priority_code:string|null};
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
export function engineeringRepairAllowed(location:EngineeringLocation):boolean{
  return engineeringLocation(location)&&location.level==='failure'&&location.end_line-location.start_line<5&&
    engineeringSourceReadable(location.path)&&
    !location.path.split('/').some(s=>/auth|identity|security|secret|credential|password|token|apikey|privatekey|keystore|certificate|payment|billing|migration|config|generated|schema|zev/i.test(s))&&
    /\.(cs|ts|tsx|svelte)$/i.test(location.path);
}
export function engineeringRepairCommand(inspection:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number,consent:boolean):EngineeringRepairCommand|null{
  const verified=engineeringInspection(inspection);
  if(!consent||!verified||verified.state!=='completed'||!number(index,0,4))return null;
  const observed=verified.pulls.find(p=>p.number===pull.number&&p.head_sha===pull.head_sha);
  const item=observed?.checks?.failure_details?.find(f=>f.check_id===failure.check_id&&f.conclusion==='failure'&&failure.conclusion==='failure');
  const location=item?.locations?.[index];
  return observed&&item&&location&&engineeringRepairAllowed(location)?
    {inspection_id:verified.id,pull_number:observed.number,check_id:item.check_id,location_index:index,consent:true}:null;
}
const repairText=(v:unknown,max:number):v is string=>typeof v==='string'&&v.length<=max&&!/[\x00-\x08\x0a-\x1f\x7f-\x9f\p{Cf}]/u.test(v)&&
  !/-----BEGIN |github_pat_|gh[pousr]_[A-Za-z0-9]|sk-[A-Za-z0-9_-]{12,}|AKIA[A-Z0-9]{16}|Bearer\s+\S+|https?:\/\/[^/\s]+:[^/\s]+@|(?:password|secret|token|api[_-]?key|connection[_-]?string|private[_-]?key)\s*[:=]\s*["'][^"']+|[A-Za-z0-9+/=_-]{40,}/i.test(v);
export function engineeringRepairDraft(v:unknown,head:string,failure:EngineeringFailure,location:EngineeringLocation):EngineeringRepairDraft|null{
  if(!sha(head)||!engineeringFailure(failure)||failure.conclusion!=='failure'||!engineeringRepairAllowed(location)||
    !failure.locations?.some(l=>l.path===location.path&&l.start_line===location.start_line&&l.end_line===location.end_line&&l.level===location.level)||
    !rec(v,['head_sha','check_id','path','start_line','original_lines','replacement_lines','error_codes','state','reason'])||
    v.head_sha!==head||v.check_id!==failure.check_id||v.path!==location.path||v.start_line!==location.start_line||
    !Array.isArray(v.original_lines)||v.original_lines.length!==location.end_line-location.start_line+1||
    !v.original_lines.every(l=>repairText(l,500))||!Array.isArray(v.replacement_lines)||v.replacement_lines.length>10||
    !v.replacement_lines.every(l=>repairText(l,400))||v.replacement_lines.reduce((sum,l)=>sum+l.length,0)>3000||
    !repairText(v.reason,400)||!v.reason.trim()||!Array.isArray(v.error_codes)||!v.error_codes.length||v.error_codes.length>10||
    !v.error_codes.every(c=>errorCode(c)&&Object.hasOwn(repairRules,c)&&c.startsWith(/\.cs$/i.test(location.path)?'CS':'TS'))||
    new Set(v.error_codes).size!==v.error_codes.length)return null;
  if(v.state==='inconclusive'){if(v.replacement_lines.length)return null;}
  else if(v.state!=='proposal'||!v.replacement_lines.some(l=>l.trim())||
    JSON.stringify(v.original_lines)===JSON.stringify(v.replacement_lines))return null;
  return v as unknown as EngineeringRepairDraft;
}
export type EngineeringPatchBundle={
  schema_version:1;repository:'MikeCy-com/Lefteria-FC-OS';head_sha:string;check_id:string;path:string;
  start_line:number;original_lines:string[];replacement_lines:string[];error_codes:string[];
};
export function engineeringPatchBundle(v:unknown,head:string,failure:EngineeringFailure,location:EngineeringLocation):EngineeringPatchBundle|null{
  const d=engineeringRepairDraft(v,head,failure,location);
  if(!d||d.state!=='proposal')return null;
  return {schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:d.head_sha,check_id:d.check_id,path:d.path,
    start_line:d.start_line,original_lines:[...d.original_lines],replacement_lines:[...d.replacement_lines],error_codes:[...d.error_codes]};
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
export function engineeringDiagnosticCommand(inspection:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,aiReview=false):EngineeringDiagnosticCommand|null{
  const verified=engineeringInspection(inspection);
  if(!verified||verified.state!=='completed')return null;
  const observed=verified.pulls.find(p=>p.number===pull.number&&p.head_sha===pull.head_sha);
  const item=observed?.checks?.failure_details?.find(f=>f.check_id===failure.check_id&&f.conclusion===failure.conclusion);
  return observed&&item?{inspection_id:verified.id,pull_number:observed.number,check_id:item.check_id,ai_review:aiReview}:null;
}
export function engineeringDiagnostic(v:unknown,head:string,failure:EngineeringFailure):EngineeringDiagnostic|null{
  if(!sha(head)||!engineeringFailure(failure)||!rec(v,['head_sha','check_id','run_id','job_id','job_name','conclusion','failed_steps','steps_truncated','error_codes','analysis_mode','priority_code'])||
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
  if(v.analysis_mode==='ai_prioritized'){
    if(typeof v.priority_code!=='string'||!Array.isArray(v.error_codes)||
      v.error_codes.filter(c=>Object.hasOwn(repairRules,c)).length<2||
      !Object.hasOwn(repairRules,v.priority_code)||!v.error_codes.includes(v.priority_code))return null;
  }else if(typeof v.analysis_mode!=='string'||!['local','ai_unavailable','ai_inconclusive'].includes(v.analysis_mode)||
    v.priority_code!==null)return null;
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
type RepairRule={cause:string;inspect:string;change:string;verify:string};
const repairRules:Record<string,RepairRule>={
  CS0712:{cause:'Πιθανή δημιουργία instance στατικής κλάσης.',inspect:'Έλεγξε το new και τη δήλωση του τύπου· αναζήτησε ομώνυμο DTO ή helper.',change:'Χρησιμοποίησε το πλήρες όνομα του σωστού instance τύπου ή κάλεσε το στατικό μέλος χωρίς new. Μην αλλάξεις τη στατική κλάση χωρίς έλεγχο.',verify:'Μεταγλώττισε το συγκεκριμένο project και εκτέλεσε τα σχετικά tests.'},
  CS0103:{cause:'Το αναγνωριστικό δεν υπάρχει στο συγκεκριμένο scope.',inspect:'Έλεγξε δήλωση, ορθογραφία, scope και αναφορές.',change:'Διόρθωσε την αναφορά ή μετέφερε τη δήλωση στο κατάλληλο scope.',verify:'Μεταγλώττισε το project και έλεγξε τις επηρεαζόμενες διαδρομές.'},
  CS0246:{cause:'Δεν εντοπίζεται ο τύπος ή το namespace.',inspect:'Έλεγξε using, project references, πακέτα και πραγματική θέση του τύπου.',change:'Αποκατάστησε τη σωστή αναφορά χωρίς προσθήκη περιττών εξαρτήσεων.',verify:'Εκτέλεσε restore και build του επηρεαζόμενου project.'},
  CS0029:{cause:'Μη επιτρεπτή έμμεση μετατροπή τύπου.',inspect:'Σύγκρινε δηλωμένο τύπο, επιστρεφόμενο τύπο και nullability.',change:'Ευθυγράμμισε το συμβόλαιο ή κάνε τεκμηριωμένη μετατροπή· όχι αυθαίρετο cast.',verify:'Build και tests με κανονικές, οριακές και null τιμές όπου επιτρέπονται.'},
  CS1503:{cause:'Ο τύπος ορίσματος δεν ταιριάζει στην υπογραφή.',inspect:'Έλεγξε overload, σειρά ορισμάτων και τύπο παραμέτρου.',change:'Προσάρμοσε τον caller ή το κοινό συμβόλαιο με συμβατό τρόπο.',verify:'Build και tests των επηρεαζόμενων callers.'},
  CS0120:{cause:'Χρήση instance μέλους χωρίς instance.',inspect:'Έλεγξε αν το μέλος είναι στατικό ή ανήκει σε αντικείμενο.',change:'Χρησιμοποίησε το κατάλληλο instance ή το πραγματικό στατικό API.',verify:'Build και tests της διαδρομής εκτέλεσης.'},
  CS0117:{cause:'Ο δηλωμένος τύπος δεν διαθέτει το συγκεκριμένο μέλος.',inspect:'Έλεγξε τον ακριβή τύπο και την έκδοση της διεπαφής.',change:'Χρησιμοποίησε το σωστό μέλος ή ενημέρωσε το συμβόλαιο και τους callers μαζί.',verify:'Build και regression tests των σχετικών consumers.'},
  CS1061:{cause:'Μέλος ή extension method δεν επιλύεται για τον τύπο.',inspect:'Έλεγξε πραγματικό τύπο, namespaces και references.',change:'Διόρθωσε τον τύπο, το member call ή την απαιτούμενη αναφορά.',verify:'Build και tests του συγκεκριμένου σημείου.'},
  CS8602:{cause:'Πιθανή αποαναφορά null.',inspect:'Έλεγξε όλες τις διαδρομές που οδηγούν στην τιμή.',change:'Πρόσθεσε ουσιαστικό null guard ή διόρθωσε το συμβόλαιο· μην κρύψεις το warning.',verify:'Tests που καλύπτουν null και έγκυρες τιμές.'},
  TS2322:{cause:'Μη συμβατή ανάθεση TypeScript.',inspect:'Σύγκρινε τον πραγματικό τύπο με το αναμενόμενο schema ή prop, μαζί με nullability.',change:'Διόρθωσε το mapping ή το κοινό συμβόλαιο· απόφυγε any και αυθαίρετο assertion.',verify:'Type check, build και tests των επηρεαζόμενων components.'},
  TS2307:{cause:'Αδυναμία επίλυσης module ή δηλώσεων τύπου.',inspect:'Έλεγξε import path, casing, exports, tsconfig και lockfile.',change:'Διόρθωσε το import ή την πραγματικά απαιτούμενη dependency.',verify:'Καθαρό install και type check/build.'},
  TS2339:{cause:'Η ιδιότητα δεν υπάρχει στον τύπο.',inspect:'Έλεγξε API schema, narrowing και πραγματικό σχήμα δεδομένων.',change:'Χρησιμοποίησε τη σωστή ιδιότητα ή ενημέρωσε με συνέπεια το συμβόλαιο.',verify:'Type check και tests πραγματικών/ελλιπών payloads.'},
  TS2345:{cause:'Μη συμβατό όρισμα συνάρτησης.',inspect:'Σύγκρινε υπογραφή, generics και πραγματικό input.',change:'Διόρθωσε το input mapping ή την υπογραφή χωρίς να χαλαρώσεις τον έλεγχο τύπων.',verify:'Type check και regression tests του caller.'},
  TS2554:{cause:'Λανθασμένος αριθμός ορισμάτων.',inspect:'Έλεγξε την τρέχουσα υπογραφή και όλες τις κλήσεις της.',change:'Ενημέρωσε τα ορίσματα με τις σωστές τιμές· μην αφαιρέσεις απαιτούμενες παραμέτρους.',verify:'Type check και tests όλων των επηρεαζόμενων callers.'},
  TS7006:{cause:'Παράμετρος με έμμεσο τύπο any.',inspect:'Εντόπισε τη δήλωση και τον πραγματικό τύπο εισόδου.',change:'Πρόσθεσε συγκεκριμένο type ή σωστή inference μέσω typed interface.',verify:'Strict type check χωρίς απενεργοποίηση του noImplicitAny.'},
  NETSDK1045:{cause:'Το εγκατεστημένο SDK δεν υποστηρίζει το target framework.',inspect:'Σύγκρινε global.json, target framework, SDK στον runner και image.',change:'Ευθυγράμμισε το εγκεκριμένο SDK με το target framework· μην υποβαθμίσεις αυθαίρετα το framework.',verify:'Restore και build στο ίδιο CI περιβάλλον.'},
  NETSDK1004:{cause:'Απουσιάζει το αρχείο project.assets.json.',inspect:'Έλεγξε restore, working directory και project references.',change:'Αποκατάστησε επιτυχημένο restore πριν το build.',verify:'Καθαρό restore και build χωρίς παλιό cache.'},
  NU1101:{cause:'Το ζητούμενο πακέτο δεν βρέθηκε στις διαθέσιμες πηγές.',inspect:'Έλεγξε package ID, εγκεκριμένα feeds, mapping και πρόσβαση.',change:'Διόρθωσε την αναφορά ή την εγκεκριμένη ρύθμιση πηγών χωρίς έκθεση credentials.',verify:'Restore με τις κανονικές CI πηγές.'},
  NU1107:{cause:'Σύγκρουση απαιτούμενων εκδόσεων πακέτου.',inspect:'Έλεγξε το dependency graph και τις αλληλεξαρτώμενες εκδόσεις.',change:'Επίλεξε συμβατή εγκεκριμένη έκδοση και ενημέρωσε τις σχετικές αναφορές.',verify:'Restore, build και tests συμβατότητας.'},
  NU1605:{cause:'Εντοπίστηκε υποβάθμιση έκδοσης πακέτου.',inspect:'Έλεγξε άμεσες και transitive dependencies και τις ελάχιστες απαιτήσεις.',change:'Ευθυγράμμισε τις εκδόσεις σε συμβατό επίπεδο, χωρίς απόκρυψη του warning.',verify:'Restore, build και έλεγχος του dependency graph.'},
  MSB4019:{cause:'Δεν βρέθηκε εισαγόμενο MSBuild project.',inspect:'Έλεγξε import path, SDK/workload και build prerequisites.',change:'Αποκατάστησε το πραγματικό prerequisite ή τη σωστή διαδρομή.',verify:'Build σε καθαρό, ισοδύναμο CI περιβάλλον.'}
};
export type EngineeringRepairFinding=RepairRule&{code:string;prioritized:boolean;known:boolean};
export function engineeringRepairFindings(d:EngineeringDiagnostic):EngineeringRepairFinding[]{
  if(!d.error_codes?.length)return [];
  const codes=d.error_codes.filter(errorCode);
  const ordered=d.priority_code&&d.analysis_mode==='ai_prioritized'&&codes.includes(d.priority_code)?
    [d.priority_code,...codes.filter(c=>c!==d.priority_code)]:codes;
  return ordered.map(code=>{
    const known=Object.hasOwn(repairRules,code);
    return {code,prioritized:d.analysis_mode==='ai_prioritized'&&d.priority_code===code,known,
      ...(known?repairRules[code]:{cause:'Δεν υπάρχει συγκεκριμένος τοπικός κανόνας για αυτόν τον κωδικό.',
        inspect:'Δες το πλήρες diagnostic message και τις σχετικές γραμμές στο ίδιο commit.',
        change:'Επιβεβαίωσε την αιτία πριν προτείνεις περιορισμένη αλλαγή.',
        verify:'Αναπαρήγαγε το αποτυχημένο check και έλεγξε τη διόρθωση με regression test.'})};
  });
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
export function repairBoard(v:unknown,keys:string[]):v is Record<string,unknown>{
  return rec(v,keys)||(rec(v,[...keys,'repair_provider'])&&(v.repair_provider==='local'||v.repair_provider==='openai'));
}
export function engineeringBoard(v:unknown):EngineeringBoard|null{
  if(!repairBoard(v,['enabled','total','inspections','source_enabled','diagnostics_enabled','ai_review_enabled','repair_enabled'])||typeof v.enabled!=='boolean'||typeof v.source_enabled!=='boolean'||
    (v.repair_provider!==undefined&&!v.repair_enabled)||
    typeof v.diagnostics_enabled!=='boolean'||typeof v.ai_review_enabled!=='boolean'||typeof v.repair_enabled!=='boolean'||
    ((v.source_enabled||v.diagnostics_enabled)&&!v.enabled)||(v.ai_review_enabled&&!v.diagnostics_enabled)||(v.repair_enabled&&!v.source_enabled)||!number(v.total,0,1000)||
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
