import type {components} from '../api/schema';

type WireReport=components['schemas']['ZevNativeEvidenceReport'];
export type NativeEvidenceReport=Omit<WireReport,'schema_version'|'revision'|'source_pull_number'|'draft_pull_number'|'artifact_size'> & {
  schema_version:1;revision:2|5;source_pull_number:number;draft_pull_number:number;artifact_size:number;
};
export type NativeEvidenceStatus='fresh'|'expired'|'superseded';
export type NativeEvidenceRow=Omit<components['schemas']['ZevNativeEvidenceRow'],'report'|'status'> & {
  report:NativeEvidenceReport;status:NativeEvidenceStatus;
};
export type NativeEvidenceBoard=Omit<components['schemas']['ZevNativeEvidenceBoard'],'reports'> & {reports:NativeEvidenceRow[]};
export type NativeEvidenceDisplayStatus=NativeEvidenceStatus|'unconfirmed';
export type NativeEvidenceClock={wall_time:number;monotonic_time:number};

const reportKeys=[
  'schema_version','repository','environment','report_id','cycle_id','revision','bundle_sha256','lineage_dossier_sha256','source_pull_number','draft_pull_number',
  'base_commit_sha','candidate_commit_sha','candidate_tree_sha','repaired_path','build_attestation_payload_sha256',
  'build_attestation_file_sha256','build_signer_sha256','build_finished_at','source_evidence_sha256','source_context_sha256',
  'source_evidence_signer_sha256','source_path','source_blob_sha','source_sha256','contract_path','contract_blob_sha','contract_sha256',
  'verifier_sha256','solver_sha256','query_sha256','source_checked_at','source_expires_at','native_evidence_sha256',
  'native_build_context_sha256','native_build_signer_sha256','native_built_at','native_expires_at','profile_id','artifact_kind',
  'artifact_name','artifact_sha256','artifact_size','compiler_version','compiler_sha256','recipe_sha256','target_os','target_arch',
  'goamd64','import_path','language_version','observed_at','valid_until','observation_signer_sha256','source_contract_verified',
  'compilation_observed','artifact_provenance_verified','compiler_correctness_verified','compiled_semantics_verified',
  'repaired_source_verified','release_authorized'
] as const;
const hashKeys=reportKeys.filter(key=>key.endsWith('_sha256'));
const object=(value:unknown,keys:readonly string[]):value is Record<string,unknown>=>
  value!==null&&typeof value==='object'&&!Array.isArray(value)&&Object.keys(value).length===keys.length&&
  keys.every(key=>Object.hasOwn(value,key));
const integer=(value:unknown,min:number,max:number):value is number=>
  typeof value==='number'&&Number.isSafeInteger(value)&&value>=min&&value<=max;
const hex=(value:unknown,size:number):value is string=>
  typeof value==='string'&&value.length===size&&!/[^0-9a-f]/.test(value);
const guid=(value:unknown):value is string=>typeof value==='string'&&
  /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(value)&&value!=='00000000-0000-0000-0000-000000000000';
const path=(value:unknown):value is string=>typeof value==='string'&&value.length>0&&value.length<=512&&
  value.split('/').every(part=>/^[A-Za-z0-9_][A-Za-z0-9._-]*$/.test(part)&&part.toLowerCase()!=='.git');

// Match UTC values emitted by both the signed host report and ASP.NET/SQL.
// Keep 100 ns precision for chronology and the exact minimum validity bound.
function instant(value:unknown):bigint|null {
  if(typeof value!=='string')return null;
  const match=/^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(?:\.(\d{1,7}))?(?:Z|\+00:00)$/.exec(value);
  if(!match)return null;
  const milliseconds=Date.parse(match[1]+'Z');
  if(!Number.isFinite(milliseconds)||milliseconds<=0||new Date(milliseconds).toISOString().slice(0,19)!==match[1])return null;
  return BigInt(milliseconds)*10000n+BigInt((match[2]??'').padEnd(7,'0'));
}
const minute=600000000n,day=864000000000n;
const minimum=(values:bigint[])=>values.reduce((a,b)=>a<b?a:b);

/** Validate a server-authenticated report; this parser does not verify signatures. */
export function nativeEvidenceReport(value:unknown,readAt:string):NativeEvidenceReport|null {
  const read=instant(readAt);
  if(read===null||!object(value,reportKeys)||value.schema_version!==1||
    value.repository!=='MikeCy-com/Lefteria-FC-OS'||value.environment!=='preview'||!guid(value.report_id)||!guid(value.cycle_id)||
    (value.revision!==2&&value.revision!==5)||!integer(value.source_pull_number,1,2147483647)||
    !integer(value.draft_pull_number,1,2147483647)||value.source_pull_number===value.draft_pull_number||
    !['base_commit_sha','candidate_commit_sha','candidate_tree_sha','source_blob_sha','contract_blob_sha'].every(key=>hex(value[key],40))||
    value.base_commit_sha===value.candidate_commit_sha||!hashKeys.every(key=>hex(value[key],64))||
    new Set([value.build_signer_sha256,value.source_evidence_signer_sha256,value.native_build_signer_sha256,value.observation_signer_sha256]).size!==4||
    !path(value.repaired_path)||!path(value.source_path)||!path(value.contract_path)||
    !value.source_path.endsWith('.go')||!value.contract_path.endsWith('.json')||
    new Set([value.repaired_path,value.source_path,value.contract_path]).size!==3||
    !integer(value.artifact_size,256,1048576)||value.profile_id!=='go1.27.5-linux-amd64-package-v1'||
    value.artifact_kind!=='go_package_archive'||value.artifact_name!=='package.a'||value.compiler_version!=='go1.27.5'||
    value.compiler_sha256!=='328e7d5a1f90e7d90b553255c1e45ba4196254b2b5fccab2f07bfb5f981faf1f'||
    value.target_os!=='linux'||value.target_arch!=='amd64'||value.goamd64!=='v1'||
    value.import_path!=='zev/verified-source'||value.language_version!=='go1.23'||
    value.source_contract_verified!==true||value.compilation_observed!==true||value.artifact_provenance_verified!==true||
    value.compiler_correctness_verified!==false||value.compiled_semantics_verified!==false||
    value.repaired_source_verified!==false||value.release_authorized!==false)return null;
  const build=instant(value.build_finished_at),source=instant(value.source_checked_at),native=instant(value.native_built_at),
    observed=instant(value.observed_at),sourceExpiry=instant(value.source_expires_at),nativeExpiry=instant(value.native_expires_at),
    validUntil=instant(value.valid_until);
  if(build===null||source===null||native===null||observed===null||sourceExpiry===null||nativeExpiry===null||validUntil===null||
    build>source||source>native||native>observed||observed>read||
    sourceExpiry<=source||sourceExpiry-source>10n*minute||nativeExpiry<=native||nativeExpiry-native>10n*minute||
    nativeExpiry>sourceExpiry||validUntil<=observed||
    validUntil!==minimum([sourceExpiry,nativeExpiry,build+day,observed+2n*minute]))return null;
  return value as unknown as NativeEvidenceReport;
}

export function nativeEvidenceBoard(value:unknown,now=Date.now()):NativeEvidenceBoard|null {
  if(!Number.isSafeInteger(now)||now<=0||!object(value,['configured','read_at','reports'])||
    typeof value.configured!=='boolean'||typeof value.read_at!=='string'||!Array.isArray(value.reports)||
    value.reports.length>50||(!value.configured&&value.reports.length!==0))return null;
  const readAt=instant(value.read_at);
  if(readAt===null||readAt>BigInt(now)*10000n)return null;
  const reports:NativeEvidenceRow[]=[];
  for(const entry of value.reports){
    if(!object(entry,['report','status'])||typeof entry.status!=='string'||!['fresh','expired','superseded'].includes(entry.status))return null;
    const report=nativeEvidenceReport(entry.report,value.read_at);
    if(!report)return null;
    const expired=readAt>=instant(report.valid_until)!;
    if((entry.status==='fresh'&&expired)||(entry.status==='expired'&&!expired))return null;
    reports.push({report,status:entry.status as NativeEvidenceStatus});
  }
  if(new Set(reports.map(row=>row.report.report_id)).size!==reports.length||
    reports.some((row,index)=>index>0&&instant(row.report.observed_at)!>instant(reports[index-1].report.observed_at)!))return null;
  return {configured:value.configured,read_at:value.read_at,reports};
}

/** Conservative time: request elapsed time cannot be recovered by moving the wall clock back. */
export function nativeEvidenceTime(readAt:string,anchor:NativeEvidenceClock,now:NativeEvidenceClock):number|null {
  const read=instant(readAt);
  if(read===null||![anchor.wall_time,anchor.monotonic_time,now.wall_time,now.monotonic_time].every(Number.isFinite)||
    anchor.wall_time<=0||anchor.monotonic_time<0||now.wall_time<anchor.wall_time||now.monotonic_time<anchor.monotonic_time)return null;
  const elapsed=now.monotonic_time-anchor.monotonic_time;
  return Math.max(Number(read/10000n)+elapsed,anchor.wall_time+elapsed,now.wall_time);
}

export function nativeEvidenceDisplayStatus(row:NativeEvidenceRow,readAt:string,anchor:NativeEvidenceClock,
  now:NativeEvidenceClock):NativeEvidenceDisplayStatus {
  // Superseded is the server's current-lineage decision, even for an expired report.
  if(row.status!=='fresh')return row.status;
  const effective=nativeEvidenceTime(readAt,anchor,now);
  if(effective===null)return 'unconfirmed';
  if(effective>=Date.parse(row.report.valid_until))return 'expired';
  return effective-Date.parse(readAt)>=60000?'unconfirmed':'fresh';
}

export const nativeEvidenceStatusLabels:Record<NativeEvidenceDisplayStatus,string>={
  fresh:'Πρόσφατη επιβεβαίωση',expired:'Ιστορική επιβεβαίωση · έληξε',
  superseded:'Ιστορική επιβεβαίωση · άλλαξε ο κύκλος',unconfirmed:'Χρειάζεται νέα επιβεβαίωση'
};
