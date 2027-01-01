import type {components} from '../api/schema';
type Wire=components['schemas']['ZevCycleHistoryReport'];
export type CycleReport=Omit<Wire,'schema_version'|'revision'|'source_pull_number'|'draft_pull_number'|'journal_revision'> & {
  schema_version:1;revision:2|5;source_pull_number:number;draft_pull_number:number;journal_revision:number|null;
};
export type CycleHistory={configured:boolean;reports:CycleReport[]};
export const cycleStates={verified_preview:'Επαληθεύτηκε στο preview',recovered_previous:'Αποκαταστάθηκε η προηγούμενη έκδοση',
  waiting_runtime:'Αναμονή επιβεβαίωσης λειτουργίας',blocked:'Δεν επιβεβαιώθηκε'} as const;
export const cycleStages=[
  {id:'signed_isolated_build',label:'Υπογεγραμμένες απομονωμένες δοκιμές'},
  {id:'independently_reconciled_publication',label:'Ανεξάρτητα επιβεβαιωμένη δημοσίευση PR'},
  {id:'exact_pull_ci_and_independent_reviews',label:'Ακριβή CI και ανεξάρτητες αξιολογήσεις PR'},
  {id:'exact_reviewed_merge_and_tested_blob',label:'Ελεγμένη συγχώνευση και ίδιος δοκιμασμένος κώδικας'},
  {id:'exact_main_ci_protection_and_bundle',label:'CI main, προστασία κλάδου και πακέτο έκδοσης'}
] as const;
const rec=(v:unknown,k:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const num=(v:unknown,min:number,max=Number.MAX_SAFE_INTEGER):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const guid=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const sha=(v:unknown,n:number):v is string=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const time=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&Date.parse(v)>0;
export function cycleReport(v:unknown,now=Date.now()):CycleReport|null{
  if(!rec(v,['schema_version','repository','environment','report_id','cycle_id','revision','source_pull_number','draft_pull_number',
    'source_head_sha','draft_head_sha','attestation_sha256','candidate_sha','release_id','plan_sha256','state','reason','stages',
    'checked_at','journal_revision','observation_sha256','observed_at','deployment_authorized','production_authorized'])||
    v.schema_version!==1||v.repository!=='MikeCy-com/Lefteria-FC-OS'||v.environment!=='preview'||!guid(v.report_id)||
    !guid(v.cycle_id)||(v.revision!==2&&v.revision!==5)||!num(v.source_pull_number,1,2147483647)||!num(v.draft_pull_number,1,2147483647)||
    v.source_pull_number===v.draft_pull_number||!sha(v.source_head_sha,40)||!sha(v.draft_head_sha,40)||v.source_head_sha===v.draft_head_sha||
    !sha(v.attestation_sha256,64)||v.deployment_authorized!==false||v.production_authorized!==false||
    !time(v.checked_at)||Date.parse(v.checked_at)>now+30000||!Array.isArray(v.stages)||v.stages.length>6||
    !v.stages.slice(0,5).every((s,i)=>s===cycleStages[i].id))return null;
  const hasPlan=v.candidate_sha!==null||v.release_id!==null||v.plan_sha256!==null;
  if((hasPlan&&(!sha(v.candidate_sha,40)||!guid(v.release_id)||!sha(v.plan_sha256,64)))||(v.stages.length>=3&&!hasPlan))return null;
  if(v.state==='verified_preview'||v.state==='recovered_previous'){
    if(!hasPlan||v.stages.length!==6||v.stages[5]!== (v.state==='verified_preview'?'candidate_runtime_confirmed':'previous_runtime_recovered')||
      v.reason!==(v.state==='verified_preview'?null:'cycle_candidate_not_certified')||
      !num(v.journal_revision,0)||!sha(v.observation_sha256,64)||!time(v.observed_at)||
      Date.parse(v.observed_at)>Date.parse(v.checked_at)||Date.parse(v.checked_at)-Date.parse(v.observed_at)>120000)return null;
  }else if(typeof v.state!=='string'||!['blocked','waiting_runtime'].includes(v.state)||typeof v.reason!=='string'||!/^cycle_[a-z_]{1,74}$/.test(v.reason)||
    v.journal_revision!==null||v.observation_sha256!==null||v.observed_at!==null||v.stages.length>5||
    (v.state==='waiting_runtime'&&(!hasPlan||v.stages.length!==5||
      !['cycle_release_not_prepared','cycle_monitor_unavailable','cycle_runtime_not_confirmed'].includes(v.reason))))return null;
  return v as unknown as CycleReport;
}
export function cycleHistory(v:unknown,now=Date.now()):CycleHistory|null{
  if(!rec(v,['configured','reports'])||typeof v.configured!=='boolean'||!Array.isArray(v.reports)||v.reports.length>50||
    (!v.configured&&v.reports.length!==0))return null;
  const rows=v.reports.map(r=>cycleReport(r,now));
  if(rows.some(r=>r===null))return null;
  const reports=rows as CycleReport[];
  if(new Set(reports.map(r=>r.report_id)).size!==reports.length||
    reports.some((r,i)=>i>0&&Date.parse(r.checked_at)>Date.parse(reports[i-1].checked_at)))return null;
  return {configured:v.configured,reports};
}
