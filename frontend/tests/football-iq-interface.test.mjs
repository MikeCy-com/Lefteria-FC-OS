import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {validPassingGame,validPassingReceipt} from '../src/lib/mobile/football-iq.ts';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';
const id='12345678-1234-1234-1234-123456789012',v='12345678-1234-1234-1234-123456789013';
const definition={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
 actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},
 {id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:900,y:800}}]};
const issued={status:'issued',run_id:id,scenario_version_id:v,fingerprint:'a'.repeat(64),definition,title:'Passing',objective:'Choose a teammate',
 issued_at:'2026-12-03T08:00:00+00:00',expires_at:'2026-12-03T08:15:00+00:00'};
const request={operation:'read',assignment_id:v,unit_version_id:v,run_id:id};
const commands=[{tick:1,action:'pass',x:0,y:0,target:2},{tick:2,action:'wait',x:0,y:0,target:0}];
const replay=replayPassing(definition,commands);
const receipt={status:'completed',run_id:id,rule_version:1,ticks:2,opportunities:1,received:0,intercepted:1,
 decision_points:0,execution_points:0,completed_at:'2026-12-03T08:00:01+00:00'};
test('private run projection and holds reject injected or mismatched content',()=>{
 assert.equal(validPassingGame(issued,request),true);
 assert.equal(validPassingGame({...issued,run_id:v},request),false);
 assert.equal(validPassingGame({...issued,identity_id:id},request),false);
 assert.equal(validPassingGame({...issued,definition:{...definition,rule_version:2}},request),false);
 assert.equal(validPassingGame({...issued,expires_at:'2026-12-03T08:15:01Z'},request),false);
 for(const status of ['locked','no_approved_scenario','run_in_progress','practice_limit'])assert.equal(validPassingGame({status},request),true);
 assert.equal(validPassingGame({status:'locked',definition},request),false);
});
test('only server receipts matching the complete local replay may show confirmation',()=>{
 assert.equal(validPassingReceipt(receipt,issued,replay),true);
 for(const altered of [{...receipt,run_id:v},{...receipt,decision_points:1},{...receipt,received:1},
  {...receipt,ticks:3},{...receipt,command_digest:'secret'},{...receipt,completed_at:issued.expires_at}])
  assert.equal(validPassingReceipt(altered,issued,replay),false);
 assert.equal(validPassingReceipt(receipt,issued,replayPassing(definition,[commands[0]])),false);
});
test('interactive pitch uses bounded commands, accessible controls and private in-memory lifecycle',()=>{
 const source=readFileSync(new URL('../src/lib/mobile/components/MobileFootballIqPitch.svelte',import.meta.url),'utf8');
 for(const expected of ['replayPassing(scenario,next)','onclick={()=>pass(actor.id)}','ArrowUp','aria-label="Κίνηση παίκτη"','prefers-reduced-motion','validPassingReceipt(result,run,replay)','document.visibilityState','commands:commands.map','},100)'])
  assert.ok(source.includes(expected),expected);
 for(const forbidden of ['localStorage','sessionStorage','{@html','Math.random','fetch('])assert.ok(!source.includes(forbidden),forbidden);
});
