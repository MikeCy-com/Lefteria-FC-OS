import test from 'node:test';
import assert from 'node:assert/strict';
import {checkedPair,digest,readTwinRequest,twinReport,requireTwinReport} from '../../ops/zev/twin-report.mjs';
import {withTwin,POSTGRES,assertOwnedContainer} from '../../ops/zev/twin-docker.mjs';
import {exerciseTwin} from '../../ops/zev/twin-cycle.mjs';
import {scenarioScript} from '../../ops/zev/twin-scenarios.mjs';

const image=c=>'sha256:'+c.repeat(64);
const pair={previous:{source_sha:'1'.repeat(40),images:{api:image('a'),web:image('b')}},
  candidate:{source_sha:'2'.repeat(40),images:{api:image('c'),web:image('d')}}};
const result={state:'rolled_back',backup_sha256:'e'.repeat(64)};
const now=new Date('2027-01-01T10:00:00Z');
const bytes=twinReport(pair,result,now);
const plan={...pair.candidate,previous:pair.previous,environment:'preview',target_id:'lefteria-os-preview',
  migration_mode:'none',approved_at:now.toISOString(),rollback_rehearsal_sha256:digest(bytes)};
const serialize=v=>Buffer.from(JSON.stringify(v)+'\n');

test('only two distinct, exact OS image pairs are accepted as input',()=>{
  assert.deepEqual(readTwinRequest(serialize(pair)),pair);
  for(const candidate of [pair.previous,{...pair.candidate,images:pair.previous.images},
    {...pair.candidate,images:{...pair.candidate.images,web:'latest'}},{...pair.candidate,path:'/data'}])
    assert.throws(()=>checkedPair({...pair,candidate}));
  for(const body of [Buffer.alloc(5000),Buffer.from(JSON.stringify(pair)),
    Buffer.from('{"candidate":{},'+serialize(pair).toString().slice(1))])assert.throws(()=>readTwinRequest(body));
});
test('promotion report is current, complete, immutable and bound to the exact approved rollback pair',()=>{
  assert.equal(requireTwinReport(plan,bytes,now),true);
  assert.throws(()=>twinReport(pair,{...result,state:'healthy'}));
  assert.throws(()=>requireTwinReport(plan,bytes,new Date(+now+86400001)));
  for(const override of [{environment:'production'},{target_id:'alternate'},{migration_mode:'forward'},
    {approved_at:new Date(+now-1).toISOString()},{source_sha:pair.previous.source_sha},
    {previous:{...pair.previous,images:pair.candidate.images}},{images:pair.previous.images},
    {rollback_rehearsal_sha256:digest('different')}])assert.throws(()=>requireTwinReport({...plan,...override},bytes,now));
  for(const override of [{version:2},{scope:'production'},{state:'failed'},{backup_sha256:null},{extra:true}]){
    const altered=serialize({...JSON.parse(bytes),...override});
    assert.throws(()=>requireTwinReport({...plan,rollback_rehearsal_sha256:digest(altered)},altered,now));
  }
});
const key='cy.lefteria.zev.twin',repo='https://github.com/MikeCy-com/Lefteria-FC-OS';
const dbMount={Type:'volume',Name:'9'.repeat(64),Destination:'/var/lib/postgresql',RW:true};
const container=(Id,Image,network,nonce,db)=>({Id,Image,Config:{Labels:{[key]:nonce}},State:{Running:false,Status:'created'},
  NetworkSettings:{Networks:{[network]:{}}},HostConfig:{NetworkMode:network,Privileged:false,ReadonlyRootfs:true},
  Mounts:db?[{...dbMount}]:[]});
test('cleanup refuses unrelated containers, a swapped disk or a published port',()=>{
  const opts={container:digest('owned'),image:image('f'),network:'isolated',nonce:'test',db:true,volume:dbMount.Name};
  const row=container(opts.container,opts.image,opts.network,opts.nonce,true);
  assertOwnedContainer(row,opts);
  for(const mutate of [r=>r.Id=digest('other'),r=>r.Image=image('d'),r=>r.Config.Labels[key]='foreign',
    r=>r.HostConfig.NetworkMode='host',r=>r.HostConfig.PortBindings={5432:[]},r=>r.HostConfig.Privileged=true,
    r=>r.Mounts[0].Name=digest('other'),r=>r.Mounts[0].Type='bind',r=>r.NetworkSettings.Networks.public={} ]){
    const other=structuredClone(row);mutate(other);assert.throws(()=>assertOwnedContainer(other,opts));
  }
});

// Simulate the Docker CLI, not the policy. Inspect actual commands, SQL and cleanup.
function daemon(fault=''){
  const rows=new Map(),sequence=[],journeys=[],networkId=digest('ephemeral');
  let net,serial=0,markers=[],stored=[],databaseId,stopped=false,restored=false,reference=false;
  const calls=[],preparation=[];
  function docker(args,opts={}){
    const [op,sub,value]=args,arg=name=>args[args.indexOf(name)+1];
    calls.push(args);
    if(op==='image'&&sub==='inspect'){
      if(value===POSTGRES)return JSON.stringify([{Id:image('f'),RepoDigests:[POSTGRES]}]);
      const build=Object.values(pair).find(b=>Object.values(b.images).includes(value));
      return JSON.stringify([{Id:value,Os:'linux',Architecture:'amd64',Config:{Labels:{
        'org.opencontainers.image.source':repo,'org.opencontainers.image.revision':build.source_sha}}}]);
    }
    if(op==='network'){
      if(sub==='create'){
        assert.ok(args.includes('--internal'));
        net={Id:networkId,Name:args.at(-1),Driver:'bridge',Internal:true,Labels:{[key]:arg('--label').split('=')[1]},Containers:{}};
        return networkId;
      }
      assert.equal(value,networkId);
      if(sub==='inspect')return JSON.stringify([net]);
      assert.equal(sub,'rm');assert.equal(rows.size,0);net=null;return '';
    }
    if(op==='create'){
      assert.equal(arg('--network'),net.Name);
      for(const token of ['--read-only','--cap-drop=ALL','--pull=never','--security-opt=no-new-privileges:true'])assert.ok(args.includes(token));
      assert.ok(!args.some(s=>['--privileged','-v','--mount','--publish','-p'].includes(s)));
      assert.ok(!Object.keys(opts.env).some(k=>/token|github|api[_-]?key|twilio/i.test(k)));
      assert.ok(!Object.values(opts.env).some(v=>v.length>20&&args.includes(v)));
      const alias=arg('--network-alias'),db=alias==='postgres',id=digest(String(++serial));
      const row=container(id,args.find(s=>s.startsWith('sha256:')),net.Name,net.Labels[key],db);
      if(alias==='migrate'){
        assert.equal(args.at(-1),'--migrate');
        assert.equal(opts.env.LEFTERIA_MIGRATION_DATABASE,'zev_twin');
        assert.deepEqual(sequence,[]);
        preparation.push(row.Image);
      }
      if(alias==='api'||alias==='web')sequence.push(row.Image);
      if(db){assert.equal(databaseId,undefined);databaseId=id;}
      rows.set(id,row);
      return id;
    }
    if(op==='container')return JSON.stringify([rows.get(value)]);
    if(op==='start'){
      if(sub===databaseId&&fault==='start')throw Error('twin_start_failed');
      const row=rows.get(sub);row.State={Status:'running',Running:true};
      row.NetworkSettings.Networks[net.Name].NetworkID=networkId;
      net.Containers[sub]={};return sub;
    }
    if(op==='wait'){
      assert.equal(opts.timeout,180000);
      return fault==='candidate_schema'&&rows.get(sub).Image===pair.candidate.images.api?'1':'0';
    }
    if(op==='stop'){
      assert.equal(rows.get(args.at(-1)).Image,pair.candidate.images.api);
      rows.get(args.at(-1)).State={Running:false,Status:'exited'};
      delete net.Containers[args.at(-1)];stopped=true;return '';
    }
    if(op==='rm'){
      const name=args.at(-1);
      assert.equal(args.includes('--volumes'),name===databaseId);
      assert.ok(rows.delete(name));delete net.Containers[name];return name;
    }
    assert.equal(op,'exec');
    if(value==='node')return 'healthy';
    if(sub==='-i'&&args[3]==='node'){
      const stage=restored?'recovery':sequence.length===2?'baseline':'candidate';
      assert.equal(rows.get(value).Image,pair.previous.images.web);
      assert.deepEqual(args.slice(4),['--input-type=module','-e',scenarioScript]);
      assert.equal(opts.timeout,25000);
      assert.equal(opts.maxBuffer,1024);
      assert.deepEqual(JSON.parse(opts.input),markers);
      assert.equal(markers.length,stage==='baseline'?1:2);
      journeys.push(stage);
      if(fault===stage+'_journey')return 'club';
      if(fault==='slow'&&stage==='candidate')return 'slow';
      if(fault==='unknown'&&stage==='candidate')return 'untrusted response text';
      return 'verified';
    }
    if(sub==='-i'){
      assert.equal(value,databaseId);
      const sql=opts.input;
      if(sql.includes('CREATE ROLE')){
        preparation.push('grants');
        assert.ok(sql.includes('REVOKE ALL ON SCHEMA media')&&!sql.includes('\\ir '));return '';
      }
      if(sql.includes('INSERT INTO twin_control')){
        assert.ok(sql.startsWith('BEGIN;')&&sql.endsWith('COMMIT;\n'));
        assert.ok(sql.includes('INSERT INTO engagement.polls(')&&sql.includes('INSERT INTO engagement.poll_options('));
        assert.ok(sql.includes(markers.length?"'lefteria_fc_academy'":"'lefteria_fc'"));
        if(!markers.length)assert.ok(sql.includes("'manager',false,false,false"));
        markers.push(sql.match(/VALUES\(\d,'([0-9a-f]+)'\)/)[1]);return '';
      }
      if(sql.includes('CREATE DATABASE')){
        assert.equal(sql,'CREATE DATABASE zev_twin_'+(stopped?'restored':'reference')+' TEMPLATE template0;\n');
        return '';
      }
      if(sql.includes('MigrationId'))return '47|current|10|20|30';
      if(sql.includes('FROM definitions;')){
        assert.ok(reference);
        assert.equal(arg('-d'),restored?'zev_twin_restored':'zev_twin_reference');
        const copy=arg('-d')==='zev_twin_restored';
        assert.equal(copy,restored);
        for(const term of ['pg_attribute','pg_get_constraintdef','pg_get_indexdef','pg_policies',
          'pg_get_triggerdef','pg_get_functiondef','ORDER BY item::text COLLATE "C"'])assert.ok(sql.includes(term));
        if(fault==='invalid_catalog')return '';
        return digest(copy&&fault==='changed_restored_schema'?'changed':'baseline');
      }
      if(sql.includes('string_agg'))return (arg('-d')==='zev_twin_restored'?stored:markers).join(',');
      if(sql.includes('jsonb_agg(p ORDER BY p.id)')){
        const copy=arg('-d')==='zev_twin_restored',records=copy?stored:markers;
        assert.ok(sql.includes('FROM engagement.polls)='+records.length));
        assert.ok(sql.includes('FROM engagement.poll_options)='+records.length*2));
        if(fault==='empty_poll_snapshot')return '';
        if(fault==='changed_initial_poll'&&sequence.length===4||fault==='changed_restored_poll'&&copy||
           fault==='changed_live_poll'&&restored&&!copy)return digest('row changed');
        return digest(records.join(','));
      }
    }
    assert.equal(sub,databaseId);
    if(value==='pg_isready')return 'accepting connections';
    if(value==='pg_dump'&&args.includes('--schema-only')){
      assert.equal(arg('-d'),'zev_twin');
      if(args.includes('-Fc')){
        assert.equal(arg('-f'),'/tmp/reference.dump');
        assert.ok(!stopped&&!reference);
        return '';
      }
      const column=stopped&&fault==='changed_schema'?'other':'id';
      return '--\n-- PostgreSQL database dump\n--\nCREATE TABLE t ('+column+' int);\n-- PostgreSQL database dump complete\n--';
    }
    if(value==='pg_dump'){stored=[...markers];return '';}
    if(value==='sha256sum')return (fault==='tamper'&&stopped?digest('tampered'):result.backup_sha256)+'  /tmp/twin.dump';
    if(value==='pg_restore'){
      if(arg('-d')==='zev_twin_reference'){
        assert.equal(args.at(-1),'/tmp/reference.dump');
        assert.ok(!stopped&&!reference&&args.includes('--exit-on-error'));
        reference=true;
        return '';
      }
      assert.equal(arg('-d'),'zev_twin_restored');assert.ok(stopped);restored=true;
      if(fault==='lost_write')markers.pop();
      if(fault==='bad_restore')stored=[];
      return '';
    }
    throw Error('unexpected Docker operation');
  }
  return {run:(input=pair,exercise=exerciseTwin,options)=>withTwin(input,exercise,docker,options),
    sequence,journeys,preparation,clean:()=>!net&&rows.size===0,finished:()=>!net&&rows.size===0&&restored&&stopped};
}
test('only CI prepares both schemas before grants and checks old, new and recovered apps',async()=>{
  const ci=daemon();
  assert.deepEqual(await ci.run(pair,exerciseTwin,{prepareCiSchema:true}),result);
  assert.deepEqual(ci.preparation,[pair.previous.images.api,pair.candidate.images.api,'grants']);
  assert.deepEqual(ci.journeys,['baseline','candidate','recovery']);
  assert.ok(ci.finished());
  const failed=daemon('candidate_schema');
  await assert.rejects(failed.run(pair,exerciseTwin,{prepareCiSchema:true}),/twin_candidate_schema_failed/);
  assert.deepEqual(failed.preparation,[pair.previous.images.api,pair.candidate.images.api]);
  assert.deepEqual(failed.sequence,[]);
  assert.ok(failed.clean());
});
test('real adapter issues app-only changes, restores separately and detects loss of either copy',async()=>{
  for(const fault of ['','bad_restore','lost_write']){
    const host=daemon(fault);
    if(fault)await assert.rejects(host.run(),/recovery/);
    else {
      assert.deepEqual(await host.run(),result);
      assert.deepEqual(host.journeys,['baseline','candidate','recovery']);
    }
    assert.deepEqual(host.sequence,[image('a'),image('b'),image('c'),image('d'),image('a'),image('b')]);
    assert.deepEqual(host.preparation,[pair.previous.images.api,'grants']);
    assert.ok(host.finished());
  }
});
test('only successful synthetic journeys at all three stages can pass the rehearsal',async()=>{
  for(const [fault,reason] of [['baseline_journey','baseline_journey_club'],['candidate_journey','candidate_journey_club'],
    ['recovery_journey','recovery_journey_club'],['slow','candidate_journey_slow'],['unknown','candidate_journey_unconfirmed']]){
    const host=daemon(fault);
    await assert.rejects(host.run(),{message:'twin_'+reason});
    assert.ok(host.clean());
  }
});
test('unchanged row counts cannot hide a modified poll or a changed restored schema',async()=>{
  for(const [fault,reason] of [['changed_initial_poll',/initial_poll_changed/],['empty_poll_snapshot',/poll_snapshot_invalid/],
    ['changed_live_poll',/recovery_lost_polls/],['changed_restored_poll',/recovery_restored_polls/],
    ['changed_restored_schema',/recovery_restored_schema/],['invalid_catalog',/recovery_catalog_invalid/]]){
    const host=daemon(fault);
    await assert.rejects(host.run(),reason);
    assert.ok(host.clean());
  }
});
test('a failed start releases the verified disk and schema or archive drift blocks restore',async()=>{
  for(const [fault,reason] of [['start',/twin_start_failed/],['tamper',/twin_archive_changed/],['changed_schema',/twin_recovery_live_schema/]]){
    const host=daemon(fault);
    await assert.rejects(host.run(),reason);
    assert.ok(host.clean());
    assert.equal(host.finished(),false);
  }
});
test('source references cannot change the image allowlist after inspection',async()=>{
  const host=daemon(),input=structuredClone(pair);
  await host.run(input,async({previous,candidate,adapter})=>{
    input.candidate.images.web=image('f');
    assert.throws(()=>{previous.source_sha='4'.repeat(40);},TypeError);
    assert.throws(()=>{candidate.images.web=image('f');},TypeError);
    await assert.rejects(adapter.switchTo(input.candidate),/unexpected_release/);
    assert.deepEqual(candidate,pair.candidate);
  });
  assert.ok(host.clean());
  assert.deepEqual(host.sequence,[]);
});
