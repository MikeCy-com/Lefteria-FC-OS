import test from 'node:test';
import assert from 'node:assert/strict';
import {exerciseTwin} from '../../ops/zev/twin-cycle.mjs';

const image=c=>'sha256:'+c.repeat(64);
const previous={source_sha:'1'.repeat(40),images:{api:image('a'),web:image('b')}};
const candidate={source_sha:'2'.repeat(40),images:{api:image('c'),web:image('d')}};
const archive='e'.repeat(64);
const expected=[
  'switch previous','probe previous','backup','switch candidate','probe candidate','write','stop API',
  ...Array(6).fill('probe outage'), // Three trigger samples and three fresh dispatch checks.
  'switch previous','probe previous','probe previous','probe previous','verify recovery'
];

function fixture(reply=(_,value)=>value){
  const calls=[];
  let running,outage=false;
  const event=(name,value)=>{
    calls.push(name);
    return reply(name,value,calls);
  };
  const adapter={
    async isolated(){return event('isolation',true);},
    async switchTo(build){
      assert.ok(Object.isFrozen(build)&&Object.isFrozen(build.images));
      const old=build.source_sha===previous.source_sha;
      assert.deepEqual(build,old?previous:candidate);
      running=build;
      outage=false;
      event(old?'switch previous':'switch candidate');
    },
    async probe(build){
      assert.deepEqual(build,running);
      return event(outage?'probe outage':build.source_sha===previous.source_sha?'probe previous':'probe candidate',!outage);
    },
    async seedAndBackup(){return event('backup',archive);},
    async writeAfterUpgrade(){event('write');},
    async injectFailure(){
      assert.deepEqual(running,candidate);
      outage=true;
      event('stop API');
    },
    async verifyRecovery(){
      assert.deepEqual(running,previous);
      return event('verify recovery',true);
    }
  };
  return {calls,run:(pair={previous,candidate})=>exerciseTwin({...pair,adapter})};
}

test('disposable twin rolls back the exact pair and confirms recovery with outbound paused',async()=>{
  const twin=fixture();
  assert.deepEqual(await twin.run(),{state:'rolled_back',backup_sha256:archive});
  assert.deepEqual(twin.calls.filter(name=>name!=='isolation'),expected);
  for(const [index,name] of twin.calls.entries()){
    if(name!=='isolation')assert.equal(twin.calls[index-1],'isolation',name);
  }
  assert.equal(twin.calls.at(-1),'isolation');
});

test('invalid or indistinguishable builds fail before any adapter call',async()=>{
  for(const bad of [previous,{...candidate,source_sha:previous.source_sha},
    {...candidate,images:{...candidate.images,web:'latest'}},
    {...candidate,images:{...candidate.images,api:previous.images.api}}]){
    const twin=fixture();
    await assert.rejects(twin.run({previous,candidate:bad}),/twin_requires_distinct_pinned_builds/);
    assert.deepEqual(twin.calls,[]);
  }
});

test('caller mutation cannot change the image pair once the exercise starts',async()=>{
  const pair=structuredClone({previous,candidate});
  const twin=fixture((name,result)=>{
    if(name==='backup'){
      pair.candidate.images.web='latest';
      pair.previous.source_sha='3'.repeat(40);
    }
    return result;
  });
  assert.deepEqual(await twin.run(pair),{state:'rolled_back',backup_sha256:archive});
});

test('loss or uncertainty of isolation stops the exercise immediately, including during dispatch',async()=>{
  const baseline=fixture();
  await baseline.run();
  for(const [index,name] of baseline.calls.entries()){
    if(name!=='isolation')continue;
    const twin=fixture((_,value,calls)=>calls.length===index+1?(index%2?false:undefined):value);
    await assert.rejects(twin.run(),/twin_isolation_unconfirmed|release_execution_disabled/);
    assert.deepEqual(twin.calls,baseline.calls.slice(0,index+1));
  }
});

test('backup validation blocks the candidate switch on invalid or absent archive evidence',async()=>{
  for(const bad of [undefined,archive.toUpperCase(),archive.slice(1),archive+'\n',Buffer.from(archive)]){
    const twin=fixture((name,value)=>name==='backup'?bad:value);
    await assert.rejects(twin.run(),/twin_invalid_backup/);
    assert.equal(twin.calls.at(-1),'backup');
  }
});

test('every health sample requires the exact result, including outage and recovery rechecks',async()=>{
  const baseline=fixture();
  await baseline.run();
  for(const [index,name] of baseline.calls.entries()){
    if(!name.startsWith('probe '))continue;
    for(const bad of [undefined,name==='probe outage']){
      const twin=fixture((_,value,calls)=>calls.length===index+1?bad:value);
      await assert.rejects(twin.run(),/twin_unexpected_health/);
      assert.deepEqual(twin.calls,baseline.calls.slice(0,index+1));
    }
  }
});

test('an uncertain probe is never counted as the injected failure',async()=>{
  const twin=fixture((name,value)=>{
    if(name==='probe outage')throw Error('unknown_database_identity');
    return value;
  });
  await assert.rejects(twin.run(),/unknown_database_identity/);
  assert.deepEqual(twin.calls.filter(name=>name!=='isolation'),expected.slice(0,8));
});

test('healthy old images alone cannot substitute for application data and backup recovery',async()=>{
  for(const bad of [false,null,1]){
    const twin=fixture((name,value)=>name==='verify recovery'?bad:value);
    await assert.rejects(twin.run(),/twin_recovery_unconfirmed/);
    assert.equal(twin.calls.at(-1),'verify recovery');
  }
});
