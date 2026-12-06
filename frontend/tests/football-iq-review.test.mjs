import test from 'node:test';
import assert from 'node:assert/strict';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';
import {passingReviewMoments,reviewLaneDirection,reviewTimeText} from '../src/lib/mobile/football-iq-review.ts';
const scenario={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
 actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},
 {id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:900,y:800}}]};
const c=(tick,action='wait',target=0,x=0,y=0)=>({tick,action,x,y,target});
test('review reconstructs the decision before interception, with exact alternative position',()=>{
 const replay=replayPassing(scenario,[c(1,'move',0,1),c(2,'pass',2),c(3)]);
 const [m]=passingReviewMoments(scenario,replay);
 assert.equal(m.start,1);assert.equal(m.end,3);assert.equal(m.outcome,'intercepted');
 assert.deepEqual(m.selected,{target:2,from:{x:350,y:800},to:{x:1500,y:800}});
 assert.deepEqual(m.alternatives,[{target:3,from:{x:350,y:800},to:{x:300,y:1400}}]);
 m.alternatives[0].to.x=0;assert.equal(replay.frames[1].actors.find(a=>a.id===3).position.x,300);
});
test('no fabricated feedback for unfinished, idle or inconsistent replay',()=>{
 assert.deepEqual(passingReviewMoments(scenario,replayPassing(scenario,[c(1,'pass',3)])),[]);
 assert.deepEqual(passingReviewMoments(scenario,replayPassing(scenario,Array.from({length:40},(_,i)=>c(i+1)))),[]);
 const replay=replayPassing(scenario,[c(1,'pass',2),c(2)]);
 assert.deepEqual(passingReviewMoments(scenario,{...replay,evidence:[{...replay.evidence[0],origin:{x:0,y:0}}]}),[]);
});

test('verified replay text describes chosen and alternative pitch directions, not an outcome',()=>{
 const replay=replayPassing(scenario,[c(1,'move',0,1),c(2,'pass',2),c(3)]);
 const [m]=passingReviewMoments(scenario,replay);
 assert.equal(reviewLaneDirection(m.selected),'δεξιά');
 assert.equal(reviewLaneDirection(m.alternatives[0]),'κάτω');
 const forged={...replay,evidence:[{...replay.evidence[0],other_clear_targets:[3,3,4,99]}]};
 assert.deepEqual(passingReviewMoments(scenario,forged)[0].alternatives.map(lane=>lane.target),[3]);
});
test('pitch-relative lane directions are deterministic at boundaries and reject undefined geometry',()=>{
 const direction=(x,y)=>reviewLaneDirection({target:2,from:{x:100,y:100},to:{x:100+x,y:100+y}});
 for(const [x,y,expected] of [
   [20,10,'δεξιά'],[-20,0,'αριστερά'],[0,-20,'πάνω'],[-10,20,'κάτω'],
   [20,-20,'διαγώνια πάνω δεξιά'],[-20,-20,'διαγώνια πάνω αριστερά'],
   [20,20,'διαγώνια κάτω δεξιά'],[-20,20,'διαγώνια κάτω αριστερά'],
   [0,0,null],[Infinity,0,null],[0,NaN,null]
 ])assert.equal(direction(x,y),expected);
 assert.equal(reviewTimeText(1,3),'0,1 από 0,3 δευτερόλεπτα');
 assert.equal(reviewTimeText(0,0),'0,0 από 0,0 δευτερόλεπτα');
});
