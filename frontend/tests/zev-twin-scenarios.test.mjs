import test from 'node:test';
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {scenarioScript,simulateUsers} from '../../ops/zev/twin-scenarios.mjs';

const markers=['a'.repeat(32),'b'.repeat(32)];
const targets=[
  'http://web:3000/','http://web:3000/app-service-worker.js',
  'http://api:8080/api/public/polls?organization_id=lefteria_fc',
  'http://api:8080/api/public/polls?organization_id=lefteria_fc_academy',
  'http://api:8080/api/mobile/polls?organization_id=lefteria_fc','http://api:8080/api/admin/auth/me'
];
function replies(records){
  const poll=(organization_id,index)=>({organization_id,question:'Twin kit '+records[index],
    is_active:true,user_vote:null,total_votes:0,options:[{label:'Gold',votes:0},{label:'Black',votes:0}]});
  const denial=()=>({status:401,headers:{'cache-control':'private, no-store'},
    body:{code:'not_authenticated',detail:'Not authenticated.'}});
  return [
    {mime:'text/html; charset=utf-8',body:'<main id="public-main"><div data-testid="home-page"></div></main>'},
    {mime:'text/javascript',body:"self.addEventListener('fetch',()=>{});"},
    {body:[poll('lefteria_fc',0)]},
    {body:records.length===2?[poll('lefteria_fc_academy',1)]:[]},
    denial(),denial()
  ];
}
function response({body,status=200,mime='application/json',headers={}}){
  return new Response(typeof body==='string'?body:JSON.stringify(body),{status,headers:{'content-type':mime,...headers}});
}
async function trial(mutate=()=>{},records=markers,delay=0){
  const repliesForStep=replies(records),calls=[];
  mutate(repliesForStep);
  let time=0;
  const outcome=await simulateUsers(records,async(url,options)=>{
    calls.push({url,options});
    time+=delay;
    return response(repliesForStep[targets.indexOf(url)]);
  },()=>time);
  return {outcome,calls};
}

test('baseline and upgraded journeys make only the six fixed credential-free requests',async()=>{
  for(const records of [markers.slice(0,1),markers]){
    const {outcome,calls}=await trial(undefined,records);
    assert.equal(outcome,'verified');
    assert.deepEqual(calls.map(c=>c.url),targets);
    for(const {options} of calls){
      assert.deepEqual(options,{method:'GET',credentials:'omit',redirect:'error',signal:options.signal});
      assert.ok(options.signal.aborted);
    }
  }
  for(const invalid of [[],[markers[0],markers[0]],['bad'],[...markers,'c'.repeat(32)]]){
    const {outcome,calls}=await trial(undefined,invalid);
    assert.equal(outcome,'fixture');assert.equal(calls.length,0);
  }
});

test('the exact standalone observer program runs without a mounted checkout or network',()=>{
  const fake=`const rows=${JSON.stringify(replies(markers))};
    globalThis.fetch=async()=> (${response.toString()})(rows.shift());\n`;
  const run=spawnSync(process.execPath,['--input-type=module','-e',fake+scenarioScript],
    {encoding:'utf8',timeout:5000,input:JSON.stringify(markers)});
  assert.equal(run.status,0,run.stderr);
  assert.equal(run.stdout.trim(),'verified');
});

test('an error page, redirect, damaged worker, partial data or cross-club mix cannot pass',async()=>{
  for(const [stage,mutate] of [
    ['home',r=>r[0].body='<html>Unavailable</html>'],
    ['home',r=>{r[0].status=302;r[0].headers={location:'https://example.invalid/'};}],
    ['install',r=>r[1].mime='text/html'],
    ['install',r=>r[1].body='self.addEventListener(\'fetch\','+'x'.repeat(65536)],
    ['club',r=>r[2].body='['],
    ['club',r=>r[2].body[0].user_vote=['private']],
    ['club',r=>r[2].body[0].options.reverse()],
    ['academy',r=>r[3].body=r[2].body],
    ['academy',r=>r[3].body[0].question='Stale'],
    ['academy',r=>r[3].body=[]]
  ])assert.equal((await trial(mutate)).outcome,stage);
  assert.equal((await trial(r=>r[3].body=r[2].body,markers.slice(0,1))).outcome,'academy');
});

test('both signed-out journeys demand an explicit private 401 and no session or data',async()=>{
  for(const [index,name] of [[4,'mobile'],[5,'admin']]){
    for(const apply of [r=>r.status=200,r=>r.status=503,r=>r.status=403,r=>r.body.code='unavailable',
      r=>r.body.user={},r=>r.headers={},r=>r.headers['set-cookie']='unexpected']){
      const {outcome}=await trial(rows=>apply(rows[index]));
      assert.equal(outcome,name);
    }
  }
});

test('the observer stops at its per-request and aggregate time budgets without returning errors or body text',async()=>{
  for(const [delay,count] of [[6000,1],[4000,5]]){
    const {outcome,calls}=await trial(undefined,markers,delay);
    assert.equal(outcome,'slow');assert.equal(calls.length,count);
  }
  assert.equal(await simulateUsers(markers,async()=>{throw Error('private response detail');}),'home');
});
