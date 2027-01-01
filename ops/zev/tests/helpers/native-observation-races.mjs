// Actual multi-session PostgreSQL acceptance in the guarded disposable fixture.
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {randomUUID} from 'node:crypto';
import {setTimeout as delay} from 'node:timers/promises';
import {readBoundedFile} from '../../source-evidence.mjs';
import {disposableSql,prepareNativeObservation} from './native-observation-database.mjs';
const literal=value=>"convert_from(decode('"+Buffer.from(String(value)).toString('hex')+"','hex'),'UTF8')";

function session(options,name){
  const c=JSON.parse(readBoundedFile(options.configurationPath,8192,{privateFile:true}));
  const password=/;Password=([0-9a-f]{64})$/.exec(c.connectionString)?.[1];assert.ok(password);
  const child=spawn(options.psqlPath,['-X','--no-password','-qAt','--set=ON_ERROR_STOP=1','-h','127.0.0.1','-p','54329',
    '-U','lefteria_tests','-d','lefteria_rewrite_identity_tests','-f','-'],{
    env:{PATH:'/usr/bin:/bin',LANG:'C',LC_ALL:'C',PGPASSWORD:password,PGAPPNAME:name,
      LD_LIBRARY_PATH:process.env.LD_LIBRARY_PATH??''},stdio:['pipe','pipe','pipe']});
  let output='',errors='',pending=null;
  child.stdout.on('data',bytes=>{
    output+=bytes.toString();
    if(pending&&output.includes(pending.marker+'\n')){
      const current=pending;pending=null;const at=output.indexOf(current.marker+'\n');
      const answer=output.slice(0,at).trim();output=output.slice(at+current.marker.length+1);current.resolve(answer);
    }
  });
  child.stderr.on('data',bytes=>{errors=(errors+bytes.toString()).slice(-8192);});
  const exited=new Promise(resolve=>child.on('close',code=>{
    if(pending){pending.reject(Error(errors.match(/ERROR: [^\n]+/)?.[0]??'Disposable SQL session closed'));pending=null;}
    resolve(code);
  }));
  return {name,
    run:sql=>new Promise((resolve,reject)=>{
      assert.equal(pending,null);if(child.exitCode!==null)return reject(Error('Disposable SQL session already closed'));
      const marker='native_done_'+randomUUID().replaceAll('-','');pending={marker,resolve,reject};
      child.stdin.write(sql+"\nSELECT '"+marker+"';\n");
    }),
    close:async()=>{if(child.exitCode===null)child.stdin.end();await exited;}
  };
}

export async function runNativeObservationRaces(options){
  const sql=disposableSql(options.configurationPath,options.psqlPath);
  assert.equal(sql("SELECT current_database()='lefteria_rewrite_identity_tests' AND current_user='lefteria_tests' AND inet_server_port()=54329;"),'t');
  const handshake=JSON.parse(readBoundedFile(options.handshakePath,16384,{privateFile:true}));
  const actor=literal(handshake.owner_a.id)+'::uuid';
  const blocked=async(name,expectedBlocker)=>{
    const deadline=Date.now()+2200;
    while(Date.now()<deadline){
      if(sql(`SELECT EXISTS(SELECT 1 FROM pg_stat_activity WHERE application_name=${literal(name)} AND ${expectedBlocker}=ANY(pg_blocking_pids(pid)));`)==='t')return;
      await delay(15);
    }
    throw Error('Expected PostgreSQL blocking was not observed.');
  };
  const results=[];
  for(const name of ['control-child-change','deadline-after-lock','grant-revoked-first','grant-waits-for-publication','repeatable-read']){
    const prepared=await prepareNativeObservation({...options,publish:false,
      scenario:name==='deadline-after-lock'?'near-expiry':'fresh'});
    const cid=literal(prepared.report.cycle_id)+'::uuid';
    const publish=`SELECT zev.publish_native_evidence(${literal(prepared.envelope.payload)},${literal(prepared.envelope.signature)});`;
    const a=session(options,'native_a_'+randomUUID()),b=session(options,'native_b_'+randomUUID());
    try{
      await a.run("SET statement_timeout=10000; SET TimeZone='UTC';");await b.run("SET statement_timeout=10000; SET TimeZone='UTC';");
      const aPid=Number(await a.run('SELECT pg_backend_pid();')),bPid=Number(await b.run('SELECT pg_backend_pid();'));
      assert.ok(Number.isSafeInteger(aPid)&&aPid>0&&Number.isSafeInteger(bPid)&&bPid>0&&aPid!==bPid);
      if(name==='repeatable-read'){
        await a.run('BEGIN ISOLATION LEVEL REPEATABLE READ;');
        await assert.rejects(a.run(`SELECT zev.admin_read_native_evidence('${'0'.repeat(64)}');`),/zev_native_read_committed_required/);
        await b.run('BEGIN ISOLATION LEVEL REPEATABLE READ;');
        await assert.rejects(b.run(publish),/zev_native_read_committed_required/);
      }else if(name==='grant-waits-for-publication'){
        await b.run('BEGIN;');assert.equal(await b.run(publish),'t');
        const revoke=a.run(`BEGIN; DELETE FROM identity.admin_organization_grants WHERE admin_account_id=${actor} AND organization_id='lefteria_fc_academy';`);
        await blocked(a.name,bPid);await b.run('COMMIT;');await revoke;await a.run('ROLLBACK;');
      }else{
        if(name==='deadline-after-lock'){
          await delay(Math.max(0,Date.parse(prepared.report.valid_until)-Date.now()-1800));
          assert.ok(Date.parse(prepared.report.valid_until)>Date.now());
        }
        await a.run('BEGIN;');
        if(name==='grant-revoked-first')await a.run(`DELETE FROM identity.admin_organization_grants WHERE admin_account_id=${actor} AND organization_id='lefteria_fc_academy';`);
        else await a.run('SELECT singleton FROM zev.engineering_control WHERE singleton FOR UPDATE;');
        const attempt=b.run(publish).then(value=>({value}),error=>({error}));
        await blocked(b.name,aPid);
        if(name==='control-child-change')await a.run(`UPDATE zev.engineering_build_dispatches SET state='cancelled' WHERE cycle_id=${cid} AND revision=2;`);
        if(name==='deadline-after-lock'){
          const remaining=Date.parse(prepared.report.valid_until)-Date.now();assert.ok(remaining<2200);
          await delay(Math.max(0,remaining+20));
        }
        await a.run('COMMIT;');const outcome=await attempt;
        assert.ok(outcome.error,'Publisher inserted a report after its authority, binding or deadline changed.');
        assert.match(outcome.error.message,name==='deadline-after-lock'?/zev_stale_native_evidence/:/zev_native_lineage_changed/);
      }
      assert.equal(sql(`SELECT count(*) FROM zev.native_evidence_observations WHERE cycle_id=${cid};`),
        name==='grant-waits-for-publication'?'1':'0');
      results.push({scenario:name,status:'passed',blocking_observed:name!=='repeatable-read',
        persisted_observations:name==='grant-waits-for-publication'?1:0});
    }finally{
      await Promise.all([a.close(),b.close()]);
      if(name==='grant-revoked-first')sql(`INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
        VALUES(${actor},'lefteria_fc_academy') ON CONFLICT DO NOTHING;`);
    }
  }
  return results;
}
