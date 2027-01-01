// An isolated rehearsal can satisfy exactly one existing signed plan field.
// It can never authorize a release, migration, production backup or restore.
import {createHash} from 'node:crypto';

const exact=(v,keys)=>v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).sort().join(',')===keys;
const match=(v,re)=>typeof v==='string'&&re.test(v);
const sha=/^[a-f0-9]{64}$/,image=/^sha256:[a-f0-9]{64}$/;
export const digest=bytes=>createHash('sha256').update(bytes).digest('hex');
const valid=v=>exact(v,'images,source_sha')&&match(v.source_sha,/^[a-f0-9]{40}$/)&&
  exact(v.images,'api,web')&&match(v.images.api,image)&&match(v.images.web,image);

export function checkedPair(pair){
  if(!exact(pair,'candidate,previous')||!valid(pair.previous)||!valid(pair.candidate)||
    pair.previous.source_sha===pair.candidate.source_sha||
    new Set([...Object.values(pair.previous.images),...Object.values(pair.candidate.images)]).size!==4)
    throw Error('twin_requires_distinct_pinned_builds');
  return pair;
}
export function readTwinRequest(bytes){
  if(!Buffer.isBuffer(bytes)||bytes.length>2048)throw Error('twin_request_invalid');
  const pair=checkedPair(JSON.parse(bytes.toString('utf8')));
  if(!bytes.equals(Buffer.from(JSON.stringify(pair)+'\n')))throw Error('twin_request_not_canonical');
  return pair;
}
export function twinReport(pair,result,now=new Date()){
  checkedPair(pair);
  if(result?.state!=='rolled_back'||!match(result.backup_sha256,sha))throw Error('twin_recovery_unconfirmed');
  return Buffer.from(JSON.stringify({version:1,scope:'disposable_os_twin',pair,
    finished_at:now.toISOString(),backup_sha256:result.backup_sha256,state:result.state})+'\n');
}
const same=(v,release)=>v.source_sha===release.source_sha&&v.images.api===release.images.api&&v.images.web===release.images.web;
export function requireTwinReport(plan,bytes,now=new Date()){
  if(!Buffer.isBuffer(bytes)||bytes.length>4096||digest(bytes)!==plan?.rollback_rehearsal_sha256)
    throw Error('twin_report_digest_mismatch');
  const r=JSON.parse(bytes.toString('utf8')),finished=new Date(r.finished_at),approved=Date.parse(plan.approved_at);
  if(plan.environment!=='preview'||plan.target_id!=='lefteria-os-preview'||plan.migration_mode!=='none'||
     !bytes.equals(twinReport(r.pair,r,finished))||!same(r.pair.previous,plan.previous)||!same(r.pair.candidate,plan)||
     !(finished.getTime()<=approved&&approved<=now.getTime()&&now-finished<=24*3600000))
    throw Error('twin_report_mismatch_or_expired');
  return true;
}
