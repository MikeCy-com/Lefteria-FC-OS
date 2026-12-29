import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import {
  checkFields, planFields, priceCents, readPlans, savePlan, transitionPlan
} from '../src/lib/admin/footvers-subscription-plans.ts';

const id='7442f94c-c76f-4745-a803-ba26339a8820';
const other='5258329f-021b-4e8d-90e7-5e5223f3ba07';
const draft={
  plan_id:id,revision:1,name:'Dedicated Plus',duration_days:30,amount_cents:995,
  status:'draft',interested_count:0,updated_at:'2026-12-29T10:01:02.321+00:00'
};
const published={...draft,revision:2,status:'published',interested_count:12};
const paused={...draft,revision:3,status:'paused'};
const fields={name:'Dedicated Plus',days:'30',price:'9,95'};
const values={plan_id:id,name:fields.name,duration_days:30,amount_cents:995};

test('EUR input preserves cents exactly, without rounding or accepting ambiguous grouping',()=>{
  for (const [raw,cents] of [[' 0,01 ',1],['9.95',995],['69,9',6990],['9',900],['10000.00',1000000]])
    assert.equal(priceCents(raw),cents);
  for (const raw of ['','0','0,00','0.005','-5','1e2','1.000','1,000.00','1 000','10000.01','12€','1,'])
    assert.equal(priceCents(raw),null,raw);
  assert.deepEqual(planFields(draft),fields);
});

test('plan terms normalize Greek text, require a letter, check bounds and reject duplicate names',()=>{
  const greek={name:'  Α\u0301νοιξη + 2  ',days:'366',price:'0.01'};
  assert.deepEqual(checkFields([],id,greek).terms,{name:'Άνοιξη + 2',duration_days:366,amount_cents:1});
  assert.equal(checkFields([],id,{...greek,days:'1'}).terms.duration_days,1);
  for (const days of ['0','367','4.5','2e1','-3'])
    assert.equal(checkFields([],id,{...greek,days}).terms,null);
  for (const name of ['','Α','A'.repeat(49),'123-+','Κακό  όνομα','Test\nTest','<b>','Τελικός!'])
    assert.equal(checkFields([],id,{...greek,name}).terms,null);
  assert.equal(checkFields([draft],other,{...fields,name:'dedicated PLUS'}).terms,null);
  assert.ok(checkFields([draft],id,fields).terms);
});

test('create and edit bind a fixed identifier and known revision, omitting status, counts and timestamps',()=>{
  assert.deepEqual(savePlan([],id,null,fields),{action:'create',revision:0,...values});
  assert.equal(savePlan([draft],id,null,fields),null);
  assert.equal(savePlan([],'00000000-0000-0000-0000-000000000000',null,fields),null);
  assert.equal(savePlan(Array(25).fill(draft),other,null,{...fields,name:'Other'}),null);
  const updated={...fields,price:'8.50'};
  assert.deepEqual(savePlan([paused],id,paused,updated),{action:'edit',revision:3,...values,amount_cents:850});
  for (const [plans,original] of [[[published],published],[[paused],draft],[[],draft]])
    assert.equal(savePlan(plans,id,original,updated),null);
  assert.equal(savePlan([draft],id,draft,fields),null);
});

test('lifecycle preserves current terms and forbids publishing an active plan or archiving it directly',()=>{
  for (const p of [draft,paused]) {
    for (const action of ['publish','archive'])
      assert.deepEqual(transitionPlan(p,action),{action,revision:p.revision,...values});
    assert.equal(transitionPlan(p,'pause'),null);
  }
  assert.deepEqual(transitionPlan(published,'pause'),{action:'pause',revision:2,...values});
  assert.equal(transitionPlan(published,'publish'),null);
  assert.equal(transitionPlan(published,'archive'),null);
});

test('reject malformed catalogue snapshots, including interest on hidden plans and ambiguous identities',()=>{
  assert.deepEqual(readPlans({plans:[]}),[]);
  assert.deepEqual(readPlans({plans:[published]}),[published]);
  for (const value of [null,{}, {plans:{}},{plans:[null]},{plans:[published,{...published,name:'Other',plan_id:id.toUpperCase()}]},
      {plans:[draft,{...paused,name:'DEDICATED PLUS',plan_id:other}]}])
    assert.equal(readPlans(value),null);
  for (const patch of [{plan_id:'bad'},{revision:0},{name:'  Test'},{duration_days:367},{amount_cents:'995'},
    {interested_count:-1},{interested_count:1},{updated_at:'soon'},{updated_at:'2026-12-29T10:00:00'},{status:'archived'}])
    assert.equal(readPlans({plans:[{...draft,...patch}]}),null);
});

test('every successful mutation requires an exact authoritative receipt, including pause and archive',()=>{
  const create=savePlan([],id,null,fields);
  const publish=transitionPlan(draft,'publish');
  const pause=transitionPlan(published,'pause');
  const edit=savePlan([paused],id,paused,{...fields,price:'8'});
  const edited={...paused,revision:4,amount_cents:800};
  const archive=transitionPlan(edited,'archive');
  for(const [command,before,after] of [[create,[],[draft]],[publish,[draft],[published]],[pause,[published],[paused]],
    [edit,[paused],[edited]],[archive,[edited],[]]]) {
    assert.deepEqual(readPlans({plans:after},command,before),after);
    assert.equal(readPlans({plans:before},command,before),null);
  }
  for(const patch of [{plan_id:other},{amount_cents:994},{duration_days:29},{name:'Dedicated Extra'},
    {revision:5},{status:'draft'},{interested_count:1}])
    assert.equal(readPlans({plans:[{...paused,...patch}]},pause,[published]),null);
  assert.equal(readPlans({plans:[{...edited,status:'draft'}]},edit,[paused]),null);
  assert.equal(readPlans({plans:[]},archive,[paused]),null);
});

test('both plan operations reach the correct origin without opening finance on the native host',()=>{
  const read = path => readFileSync(new URL('../../'+path,import.meta.url),'utf8');
  const native = read('deploy/footvers/Caddyfile');
  const routes = native.match(/^\s*@fan path (.+)$/m)?.[1].split(/\s+/)??[];
  const member = '/api/mobile/footvers/subscription-plans';
  const staff = '/api/admin/footvers/finance/subscription-plans';
  assert.ok(routes.includes(member));
  assert.ok(!routes.some(path=>path.startsWith('/api/admin') || path==='/api/mobile/footvers/*' || path==='/api/*'));
  assert.match(native,/handle @fan \{\s+header Cache-Control "private, no-store"\s+reverse_proxy api:8080/);
  const api = JSON.parse(read('contracts/openapi.json')).paths;
  for (const [path,scheme] of [[member,'Mobile'],[staff,'WebAdmin']]) {
    for (const method of ['get','put']) assert.deepEqual(api[path][method].security,[{[scheme]:[]}]);
  }
});
