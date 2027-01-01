import test from 'node:test';
import assert from 'node:assert/strict';
import {assistedAvailable,brainBoard,knowledgeRow,planView,validKnowledgeCommand} from '../src/lib/admin/zev-brain.ts';
const id='11111111-2222-4333-8444-555555555555';
const at='2026-12-31T12:00:00Z';
const note=()=>({id,revision:1,scope:'football',kind:'research',title:'Passing',body:'Public coaching summary.',
  source_url:'https://example.org/research',state:'reviewed',expires_on:'2027-01-31',created_at:at,updated_at:at});
const command=()=>{const {revision,created_at,updated_at,...fields}=note();return {...fields,expected_revision:0};};
const plan=()=>({plan:{id,goal:'engineering_review',priority:'quality',requested_mode:'assisted',approach:'thorough',
  model_tier:'advanced',model_state:'completed',created_at:at,policy_version:1,knowledge_refs:[]},
  steps:[{code:'review_context',title:'Context',detail:'Review',authority:'review',href:null},
    {code:'engineering_inspect',title:'Inspect',detail:'Repository review',authority:'operator',href:'/admin/zev#zev-engineering-title'},
    {code:'engineering_test',title:'Test',detail:'Isolated tests',authority:'planned',href:null},
    {code:'engineering_release',title:'Review',detail:'Independent release review',authority:'review',href:null}]});
test('knowledge is bounded, sourced and versioned; only safe public URLs are accepted',()=>{
  assert.deepEqual(knowledgeRow(note()),note());assert.ok(validKnowledgeCommand(command()));
  for(const source of ['http://example.org','https://user@example.org/path','https://example.org/?token=x','https://example.org:8080',null]){
    assert.equal(validKnowledgeCommand({...command(),source_url:source}),false);
  }
  assert.equal(knowledgeRow({...note(),revision:'1'}),null);
  assert.equal(knowledgeRow({...note(),expires_on:'2027-02-31'}),null);
  assert.equal(validKnowledgeCommand({...command(),body:'x'.repeat(1201)}),false);
});
test('brain keeps the exact mandatory workflow, not a model-selected arbitrary action or URL',()=>{
  assert.deepEqual(planView(plan()),plan());
  for(const change of [
    p=>p.steps.pop(),p=>p.steps[0].href='https://evil.example',p=>p.steps[2].code='execute_shell',
    p=>p.steps[3].authority='operator',p=>p.plan.priority='fast',p=>p.plan.policy_version=2,
    p=>p.plan.knowledge_refs=[{id,revision:1,current:false,title:'stale private text'}]
  ]){const p=plan();change(p);assert.equal(planView(p),null);}
});
test('local plans are preferred for predictable work and advanced tier is quality only',()=>{
  const flags={economy_available:true,advanced_available:true};
  assert.equal(assistedAvailable('club_finance','quality',flags),false);
  assert.equal(assistedAvailable('platform_health','balanced',flags),false);
  assert.equal(assistedAvailable('engineering_review','quality',flags),true);
  assert.equal(assistedAvailable('engineering_review','fast',{economy_available:false,advanced_available:true}),false);
  const local=plan();local.plan.requested_mode='local';local.plan.model_tier='none';local.plan.model_state='local';
  assert.ok(planView(local));local.plan.approach='focused';assert.equal(planView(local),null);
});
test('board requires actual counts and distinct validated entries',()=>{
  const b={economy_available:false,advanced_available:false,knowledge_total:1,plan_total:1,knowledge:[note()],plans:[plan()]};
  assert.ok(brainBoard(b));assert.equal(brainBoard({...b,plan_total:2}),null);
  assert.equal(brainBoard({...b,knowledge_total:2,knowledge:[note(),note()]}),null);
});
