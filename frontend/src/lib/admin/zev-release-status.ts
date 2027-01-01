import type {components} from '../api/schema';
type Wire=components['schemas']['ZevReleaseReport'];
type WireObservation=components['schemas']['ZevReleaseObservation'];
export type ReleaseObservation=Omit<WireObservation,'sequence'> & {sequence:number};
export type ReleaseReport=Omit<Wire,'schema_version'|'sequence'|'revision'|'observation'> & {
  schema_version:1;sequence:number;revision:number|null;observation:ReleaseObservation|null;
};
export type ReleaseBoard={configured:boolean;fresh:boolean;latest:ReleaseReport|null;history:ReleaseReport[]};
export const releaseStates={
  not_prepared:'Υπογεγραμμένο σχέδιο · χωρίς προετοιμασία',ready:'Έτοιμο για εγκεκριμένη εγκατάσταση',
  deployment_in_progress:'Εντολή εγκατάστασης καταγράφηκε',monitoring:'Παρακολούθηση έκδοσης',
  healthy:'Επιβεβαιωμένη λειτουργία',rollback_required:'Απαιτείται επαναφορά',
  rollback_in_progress:'Εντολή επαναφοράς καταγράφηκε',rolled_back:'Επαναφορά επιβεβαιώθηκε',hold:'Σε αναστολή'
} as const;
const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min;
const id=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const sha=(v:unknown,n:number):v is string=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const time=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&Date.parse(v)>0;
const health=(v:unknown)=>rec(v,['api','web','readiness','critical_smoke'])&&Object.values(v).every(s=>s==='healthy'||s==='failed'||s==='unknown');
function report(v:unknown,now:number):ReleaseReport|null{
  if(!rec(v,['schema_version','repository','environment','target_id','release_id','source_sha','previous_sha','plan_sha256',
    'revision','state','execution_enabled','auto_rollback','rollback_attempted','approval_expires_at','rollback_until',
    'reported_at','sequence','observation','production_authorized','monitor_enabled'])||
    v.schema_version!==1||v.repository!=='MikeCy-com/Lefteria-FC-OS'||v.environment!=='preview'||v.target_id!=='lefteria-os-preview'||
    !id(v.release_id)||!sha(v.source_sha,40)||!sha(v.previous_sha,40)||v.source_sha===v.previous_sha||!sha(v.plan_sha256,64)||
    !number(v.sequence,1)||typeof v.state!=='string'||!Object.hasOwn(releaseStates,v.state)||
    (v.state==='not_prepared'?v.revision!==null:!number(v.revision,0))||
    typeof v.execution_enabled!=='boolean'||typeof v.monitor_enabled!=='boolean'||typeof v.auto_rollback!=='boolean'||
    typeof v.rollback_attempted!=='boolean'||v.production_authorized!==false||
    (v.rollback_attempted&&!v.auto_rollback)||(v.state==='not_prepared'&&v.rollback_attempted)||
    (['rollback_in_progress','rolled_back'].includes(v.state)&&!v.rollback_attempted)||
    !time(v.reported_at)||!time(v.approval_expires_at)||!time(v.rollback_until)||
    Date.parse(v.reported_at)>now+30000||Date.parse(v.reported_at)>=Date.parse(v.rollback_until)||
    Date.parse(v.rollback_until)<=Date.parse(v.approval_expires_at)||Date.parse(v.rollback_until)-Date.parse(v.approval_expires_at)>7200000)return null;
  if(v.observation!==null){
    const o=v.observation;
    if(!v.monitor_enabled||!rec(o,['release_id','source_sha','sequence','observed_at','health'])||!id(o.release_id)||!number(o.sequence,1)||
      o.source_sha!==(o.release_id===v.release_id?v.source_sha:v.previous_sha)||!time(o.observed_at)||
      Date.parse(o.observed_at)>Date.parse(v.reported_at)||Date.parse(v.reported_at)-Date.parse(o.observed_at)>120000||!health(o.health))return null;
  }
  return v as unknown as ReleaseReport;
}
export function zevReleaseBoard(v:unknown,now=Date.now()):ReleaseBoard|null{
  if(!Number.isFinite(now)||!rec(v,['configured','fresh','latest','history'])||typeof v.configured!=='boolean'||typeof v.fresh!=='boolean'||
    !Array.isArray(v.history)||v.history.length>50)return null;
  if(v.latest===null)return !v.fresh&&v.history.length===0?{configured:v.configured,fresh:false,latest:null,history:[]}:null;
  if(!v.configured||v.history.length===0)return null;
  const latest=report(v.latest,now),history=v.history.map(row=>report(row,now));
  if(!latest||history.some(row=>row===null))return null;
  const rows=history as ReleaseReport[],first=rows[0];
  if(first.release_id!==latest.release_id||first.plan_sha256!==latest.plan_sha256||first.state!==latest.state||
    rows.some((row,i)=>row.sequence>latest.sequence||Date.parse(row.reported_at)>Date.parse(latest.reported_at)||
      (i>0&&(row.sequence>=rows[i-1].sequence||Date.parse(row.reported_at)>Date.parse(rows[i-1].reported_at)))))return null;
  return {configured:true,fresh:v.fresh&&releaseReportFresh(latest,now),latest,history:rows};
}
export function releaseReportFresh(r:ReleaseReport,now=Date.now()):boolean{
  return Date.parse(r.reported_at)<=now&&now-Date.parse(r.reported_at)<=120000&&now<Date.parse(r.rollback_until);
}
export function releaseHealthFresh(board:ReleaseBoard|null,now=Date.now()):boolean{
  const r=board?.latest,o=r?.observation;
  return !!(board?.fresh&&r&&o&&r.monitor_enabled&&releaseReportFresh(r,now)&&
    Date.parse(o.observed_at)<=now&&now-Date.parse(o.observed_at)<=120000);
}
