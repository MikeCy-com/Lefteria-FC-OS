import test from 'node:test';
import assert from 'node:assert/strict';
import {replayPassing,validPassingScenario} from '../src/lib/mobile/football-iq-engine.ts';
// Same reviewed geometry and expected results as FootballIqPassingChecks.cs.
const s={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
 actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},
 {id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:900,y:800}}]};
const c=(tick,action='wait',target=0,x=0,y=0)=>({tick,action,x,y,target});
const last=r=>r.frames.at(-1);
test('support, forward and intercepted passes match server rule V1 fixtures',()=>{
 const support=replayPassing(s,[c(1,'pass',3),c(2)]);
 assert.equal(support.frames[1].carrier,null);assert.deepEqual(support.frames[1].ball,{x:300,y:1100});
 assert.equal(last(support).carrier,3);assert.deepEqual(last(support).ball,{x:300,y:1400});
 assert.equal(support.evidence[0].decision_points,1);assert.equal(support.evidence[0].execution_points,2);
 assert.equal(support.evidence[0].outcome,'received');assert.equal(support.evidence[0].lane_clear,true);
 const blocked=replayPassing(s,[c(1,'pass',2),c(2)]);
 assert.equal(blocked.finished,true);assert.equal(last(blocked).carrier,4);assert.equal(blocked.evidence[0].outcome,'intercepted');
 assert.equal(blocked.evidence[0].decision_points,0);assert.deepEqual(blocked.evidence[0].other_clear_targets,[3]);
 assert.equal(blocked.evidence[0].feedback_code,'try_clear_passing_lane');
 const open={...s,actors:s.actors.map(a=>a.id===4?{...a,start:{x:900,y:200}}:a)};
 const forward=replayPassing(open,[c(1,'pass',2),c(2),c(3)]);
 assert.equal(forward.evidence[0].decision_points,2);assert.equal(last(forward).carrier,2);
 assert.deepEqual(blocked,replayPassing(s,[c(1,'pass',2),c(2)]));
});
test('movement collision geometry, defender pressure, bounded time and incomplete pass',()=>{
 const moving=replayPassing(s,[c(1,'move',0,1)]);
 assert.deepEqual(last(moving).ball,{x:350,y:800});assert.equal(last(moving).actors.find(a=>a.id===4).position.x,890);
 const touching={...s,actors:s.actors.map(a=>a.id===2?{...a,start:{x:380,y:800}}:a)};
 assert.deepEqual(last(replayPassing(touching,[c(1,'move',0,-1)])).ball,{x:250,y:800});
 assert.deepEqual(last(replayPassing(touching,[c(1,'move',0,0,1)])).ball,{x:300,y:850});
 assert.deepEqual(last(replayPassing(touching,[c(1,'move',0,1)])).ball,{x:300,y:800});
 const pressing={...s,actors:s.actors.map(a=>a.id===2?{...a,start:{x:980,y:800}}:a)};
 assert.equal(last(replayPassing(pressing,[c(1)])).actors.find(a=>a.id===4).position.x,890);
 assert.equal(replayPassing(s,[c(1,'pass',3)]).evidence.length,0);
 assert.equal(replayPassing(s,Array.from({length:40},(_,i)=>c(i+1))).finished,true);
});
test('malformed commands and invalid scenario fail closed; no caller mutation',()=>{
 assert.equal(validPassingScenario(s),true);
 assert.equal(validPassingScenario({...s,rule_version:2}),false);
 assert.equal(validPassingScenario({...s,script:'unsafe'}),false);
 assert.equal(validPassingScenario({...s,initial_carrier:4}),false);
 assert.equal(validPassingScenario({...s,actors:[...s.actors,{id:5,attacker:false,start:{x:900,y:800}}]}),false);
 for(const commands of [[c(2)],[c(1,'move',0,1,1)],[c(1,'pass',4)],[c(1,'pass',1)],
   [c(1,'pass',3),c(2,'move',0,1)],[c(1,'pass',2),c(2),c(3)],
   [{...c(1),score:100}],Array.from({length:41},(_,i)=>c(i+1))])
   assert.throws(()=>replayPassing(s,commands));
 const prior=structuredClone(s);const commands=[c(1,'pass',3),c(2)];const input=structuredClone(commands);
 const replay=replayPassing(s,commands);replay.frames[0].actors[0].position.x=0;
 assert.deepEqual(s,prior);assert.deepEqual(commands,input);assert.equal(replay.frames[1].actors[0].position.x,300);
});
