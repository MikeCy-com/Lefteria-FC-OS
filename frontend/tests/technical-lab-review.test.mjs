import test from 'node:test';
import assert from 'node:assert/strict';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';
import {passingReviewSummary,replayIntervalMs,passingReviewFocus} from '../src/lib/mobile/football-iq-review-summary.ts';
import {projectedJointAngle,summarizeProjectedAngles} from '../src/lib/football/technical-lab-geometry.ts';
const scenario={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
 actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},{id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:900,y:800}}]};
const c=(tick,action='wait',target=0)=>({tick,action,target,x:0,y:0});
test('summary counts received and intercepted evidence without scoring or mutation',()=>{
 const replay=replayPassing(scenario,[c(1,'pass',3),c(2),c(3,'pass',1),c(4),c(5,'pass',2),c(6)]);
 const before=structuredClone(replay);
 assert.deepEqual(passingReviewSummary(scenario,replay),{completed:3,received:2,intercepted:1,openLanes:2});
 assert.deepEqual(replay,before);
});
test('idle completed replay has zero observations; incomplete or inconsistent replay is not summarized',()=>{
 assert.deepEqual(passingReviewSummary(scenario,replayPassing(scenario,Array.from({length:40},(_,i)=>c(i+1)))),{completed:0,received:0,intercepted:0,openLanes:0});
 assert.equal(passingReviewSummary(scenario,replayPassing(scenario,[c(1,'pass',3)])),null);
 const replay=replayPassing(scenario,[c(1,'pass',2),c(2)]);
 for(const changed of [{outcome:'received'},{lane_clear:'true'},{origin:{x:0,y:0}},{other_clear_targets:null},{started_tick:0}])
   assert.equal(passingReviewSummary(scenario,{...replay,evidence:[{...replay.evidence[0],...changed}]}),null);
 assert.equal(passingReviewSummary(scenario,{...replay,evidence:[...replay.evidence,...replay.evidence]}),null);
});
test('playback speed is presentation-only and bounded',()=>{
 assert.deepEqual([.25,.5,1,NaN].map(replayIntervalMs),[400,200,100,200]);
});
const p=(x,y,confidence=1)=>({x,y,confidence});
test('projected angles in pixel space, rejecting low confidence and degeneracy',()=>{
 assert.equal(projectedJointAngle(p(10,0),p(0,0),p(0,10),.8),90);
 assert.equal(projectedJointAngle(p(-10,0),p(0,0),p(10,0),.8),180);
 assert.equal(projectedJointAngle(p(10,0,.7),p(0,0),p(0,10),.8),null);
 assert.equal(projectedJointAngle(p(0,0),p(0,0),p(0,10),.8),null);
 assert.equal(projectedJointAngle(p(NaN,0),p(0,0),p(0,10),.8),null);
 assert.equal(projectedJointAngle(p(10,0),p(0,0),p(0,10),-1),null);
});
test('summary requires ordered timestamps and sufficient usable samples, without imputing missed frames',()=>{
 const samples=[{timestampMs:0,angle:50},{timestampMs:40,angle:null},{timestampMs:80,angle:70}];
 const before=structuredClone(samples);
 assert.deepEqual(summarizeProjectedAngles(samples,2,.6),{medianDegrees:60,usable:2,total:3});
 assert.equal(summarizeProjectedAngles(samples,2,.8),null);
 assert.equal(summarizeProjectedAngles(samples,3,.6),null);
 assert.equal(summarizeProjectedAngles([...samples,samples[2]],2,.6),null);
 assert.equal(summarizeProjectedAngles([{timestampMs:0,angle:181}],1,1),null);
 assert.deepEqual(samples,before);
});

test('camera focus follows replay time, including reverse seek into flight and terminal interception',()=>{
 const replay=replayPassing(scenario,[c(1,'pass',3),c(2),c(3,'pass',1),c(4),c(5,'pass',2),c(6)]);
 assert.equal(passingReviewFocus(scenario,replay,4),1);
 assert.equal(passingReviewFocus(scenario,replay,3),3);
 assert.equal(passingReviewFocus(scenario,replay,1),1);
 assert.equal(passingReviewFocus(scenario,replay,6),1);
 assert.equal(passingReviewFocus(scenario,replay,-1),null);
 assert.equal(passingReviewFocus(scenario,replay,7),null);
});
