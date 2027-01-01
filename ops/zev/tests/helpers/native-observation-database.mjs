// Opt-in acceptance fixture. Only the exact disposable identity-test database
// is accepted. Source/Z3 verification and retained Go compilation are real;
// the original repair receipt and publication lineage are synthetic fixtures.
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {createPublicKey,randomUUID} from 'node:crypto';
import {readFileSync,rmSync,writeFileSync} from 'node:fs';
import {setTimeout as delay} from 'node:timers/promises';
import {nativeObservationFixture} from './native-observation-fixture.mjs';
import {hash} from './native-build-fixture.mjs';
import {readBoundedFile} from '../../source-evidence.mjs';

const literal=value=>"convert_from(decode('"+Buffer.from(String(value)).toString('hex')+"','hex'),'UTF8')";
export function disposableSql(configurationPath,psqlPath){
  const c=JSON.parse(readBoundedFile(configurationPath,8192,{privateFile:true}));
  assert.equal(c.disposable,true);assert.equal(c.purpose,'Lefteria rewrite identity integration tests only');
  assert.equal(c.host,'127.0.0.1');assert.equal(c.port,54329);assert.equal(c.database,'lefteria_rewrite_identity_tests');
  assert.equal(c.username,'lefteria_tests');
  const match=/^Host=127\.0\.0\.1;Port=54329;Database=lefteria_rewrite_identity_tests;Username=lefteria_tests;Password=([0-9a-f]{64})$/.exec(c.connectionString);
  assert.ok(match,'A private generated disposable owner connection is required.');
  return sql=>{
    const r=spawnSync(psqlPath,['-X','--no-password','-qAt','--set=ON_ERROR_STOP=1','-h','127.0.0.1','-p','54329',
      '-U','lefteria_tests','-d',c.database,'-f','-'],{input:"SET TimeZone='UTC'; SET statement_timeout=10000;\n"+sql,
      env:{PATH:'/usr/bin:/bin',LANG:'C',LC_ALL:'C',PGPASSWORD:match[1],LD_LIBRARY_PATH:process.env.LD_LIBRARY_PATH??''},
      encoding:'utf8',timeout:15000,maxBuffer:1024*1024});
    if(r.error||r.status!==0)throw Error('Disposable SQL operation refused: '+(r.stderr.match(/ERROR: [^\n]+/)?.[0]??'unavailable'));
    return r.stdout.trim();
  };
}

export async function prepareNativeObservation({configurationPath,handshakePath,signingKeyPath,psqlPath,scenario='fresh',publish=true}){
  assert.ok(['fresh','expired','superseded','near-expiry'].includes(scenario));
  const handshake=JSON.parse(readBoundedFile(handshakePath,16384,{privateFile:true}));
  assert.equal(handshake.purpose,'ZEV native evidence disposable browser acceptance only');
  assert.match(handshake.owner_a?.id??'',/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/);
  const sql=disposableSql(configurationPath,psqlPath),cleanups=[];
  const sequence=Number(sql('SELECT coalesce(max(draft_pull_number),30000)+1 FROM zev.engineering_publication_evidence;'));
  assert.ok(Number.isSafeInteger(sequence)&&sequence<2147483647);
  const f=nativeObservationFixture({after:fn=>cleanups.push(fn)},{cycleId:randomUUID(),checkId:String(sequence),
    buildAgeMs:scenario==='near-expiry'?86400000-3000:scenario==='expired'?86400000-6000:5000});
  try{
    f.observerKeyPath=signingKeyPath;
    f.observerPin=hash(createPublicKey(readBoundedFile(signingKeyPath,8192,{privateFile:true})).export({format:'der',type:'spki'}));
    assert.equal(f.observerPin,handshake.observation_signer_sha256);
    const d=f.dossier,cid=literal(d.cycle_id)+'::uuid',actor=literal(handshake.owner_a.id)+'::uuid',inspection=literal(randomUUID())+'::uuid';
    const build=JSON.parse(d.payload);const head=literal(d.source_head_sha),bundle=literal(d.bundle_sha256),attestation=literal(d.attestation_sha256);
    const baseBranch='feat/native-observation-fixture';
    const branch='fix/zev-repair/pr-'+(sequence-10000)+'-'+d.source_head_sha.slice(0,12)+'-'+build.candidate_blob_sha.slice(0,12);
    // This privileged seed is test-only. It satisfies actual table constraints
    // without claiming a remote build, PR, approval or GitHub reconciliation.
    sql(`BEGIN;
      DO $guard$ BEGIN
        IF current_database()<>'lefteria_rewrite_identity_tests' OR current_user<>'lefteria_tests' OR
          inet_server_port()<>54329 OR host(inet_server_addr())<>'127.0.0.1' THEN RAISE EXCEPTION 'fixture_only'; END IF;
      END $guard$;
      INSERT INTO zev.engineering_inspections(id,actor_id,state,requested_at,finished_at,main_sha)
        VALUES(${inspection},${actor},'completed',clock_timestamp()-interval '1 second',clock_timestamp(),${head});
      INSERT INTO zev.engineering_cycles(id,actor_id,inspection_id,pull_number,head_sha,check_id,location_index,location,priority,state,
        revision,attempts,created_at,updated_at,bundle_sha256)
        VALUES(${cid},${actor},${inspection},${sequence-10000},${head},${literal(d.check_id)},0,
          jsonb_build_object('path',${literal(d.path)},'start_line',2,'end_line',2,'level','failure'),0,'awaiting_build',2,1,
          clock_timestamp()-interval '1 second',clock_timestamp(),${bundle});
      INSERT INTO zev.engineering_build_evidence(cycle_id,revision,bundle_sha256,payload_text,signature,signer_sha256,attestation_sha256,finished_at,recorded_at)
        VALUES(${cid},2,${bundle},${literal(d.payload)},${literal(d.signature)},${literal(d.signer_sha256)},${attestation},
          ${literal(build.finished_at)}::timestamptz,clock_timestamp());
      INSERT INTO zev.engineering_build_dispatches(cycle_id,revision,bundle_sha256,key_sha256,state,queued_at,claimed_at,updated_at)
        VALUES(${cid},2,${bundle},${literal(hash('synthetic build encryption purpose'))},'verified',clock_timestamp()-interval '1 second',
          clock_timestamp()-interval '1 second',clock_timestamp());
      INSERT INTO zev.engineering_publication_dispatches(cycle_id,revision,bundle_sha256,report_sha256,key_sha256,state,queued_at,updated_at,
        approved_attestation_sha256,claimed_at,draft_pull_number,draft_head_sha)
        VALUES(${cid},2,${bundle},${literal(d.report_sha256)},${literal(hash('synthetic publication encryption purpose'))},'reported',
          clock_timestamp()-interval '1 second',clock_timestamp(),${attestation},clock_timestamp()-interval '1 second',${sequence},${literal(d.draft_head_sha)});
      INSERT INTO zev.engineering_publication_evidence(cycle_id,revision,draft_pull_number,draft_head_sha,base_branch,branch,attestation_sha256,recorded_at)
        VALUES(${cid},2,${sequence},${literal(d.draft_head_sha)},${literal(baseBranch)},${literal(branch)},${attestation},clock_timestamp());
      INSERT INTO zev.engineering_publication_reconciliations(id,cycle_id,revision,attempt,lease,requested_at,lease_until,finished_at,state)
        VALUES(gen_random_uuid(),${cid},2,1,gen_random_uuid(),clock_timestamp()-interval '1 second',clock_timestamp()+interval '1 minute',clock_timestamp(),'verified');
      COMMIT;`);
    const readDossier=()=>JSON.parse(sql(`SELECT zev.cycle_lineage_packet(${cid},2)::text;`));
    const observed=await f.observe({readDossier});
    if(publish){
      assert.equal(sql(`SELECT zev.publish_native_evidence(${literal(observed.envelope.payload)},${literal(observed.envelope.signature)});`),'t');
      if(scenario==='superseded')sql(`BEGIN; SELECT singleton FROM zev.engineering_control WHERE singleton FOR UPDATE;
        UPDATE zev.engineering_cycles SET state='cancelled',revision=3,bundle_sha256=NULL WHERE id=${cid}; COMMIT;`);
      if(scenario==='expired')await delay(Math.max(0,Date.parse(observed.report.valid_until)-Date.now()+30));
    }
    return {reportId:observed.report.report_id,report:observed.report,envelope:observed.envelope,
      expected:{candidate_commit_sha:observed.report.candidate_commit_sha,artifact_sha256:observed.report.artifact_sha256,
        source_path:observed.report.source_path,repaired_path:observed.report.repaired_path}};
  }finally{for(const cleanup of cleanups)cleanup();}
}
