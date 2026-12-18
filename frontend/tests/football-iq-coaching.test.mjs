import test from 'node:test';
import assert from 'node:assert/strict';
import {footballCoaching,footballCoachingHints} from '../src/lib/mobile/football-iq-coaching.ts';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';

const scenario={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
  actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},
    {id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:900,y:800}}]};
const command=(tick,action='wait',target=0,x=0,y=0)=>({tick,action,x,y,target});
const support=()=>replayPassing(scenario,[command(1,'pass',3),command(2)]);
const intercepted=()=>replayPassing(scenario,[command(1,'pass',2),command(2)]);

test('observation and movement offer cues without inventing a pass or lesson completion',()=>{
  assert.deepEqual(footballCoaching(scenario,replayPassing(scenario,[])),{stage:'observe',inFlight:false,feedback:null});
  assert.deepEqual(footballCoaching(scenario,replayPassing(scenario,[command(1,'move',0,1)])),{stage:'choose',inFlight:false,feedback:null});
  const idle=replayPassing(scenario,Array.from({length:scenario.tick_limit},(_,index)=>command(index+1)));
  assert.deepEqual(footballCoaching(scenario,idle),{stage:'choose',inFlight:false,feedback:null});
});

test('a completed open-lane pass has immediate specific feedback before the run finishes',()=>{
  const replay=support();
  assert.equal(replay.finished,false);
  const state=footballCoaching(scenario,replay),feedback=state.feedback;
  assert.equal(state.stage,'reflect');assert.equal(state.inFlight,false);
  assert.equal(feedback.receiver,3);assert.equal(feedback.from,1);
  assert.equal(feedback.outcome,'received');assert.equal(feedback.laneClear,true);
  assert.equal(feedback.tone,'positive');assert.match(feedback.explanation,/#3/);
  assert.match(feedback.explanation,/τη στιγμή της επιλογής/);
  assert.doesNotMatch(JSON.stringify(state),/score|points|completed|receipt|σωστή επιλογή|καλύτερ/iu);
});

test('the supported received-under-pressure evidence does not become an unqualified correct answer',()=>{
  // Exercise the existing evidence contract without implementing lane rules here.
  const replay=support();
  replay.evidence[0]={...replay.evidence[0],lane_clear:false,feedback_code:'pass_received_under_pressure'};
  const feedback=footballCoaching(scenario,replay).feedback;
  assert.equal(feedback.outcome,'received');assert.equal(feedback.tone,'encouraging');
  assert.equal(feedback.laneClear,false);assert.match(feedback.title,/πίεση/);
  assert.match(feedback.explanation,/#3/);assert.match(feedback.nextAction,/πιο καθαρή/);
});

test('blocked interception describes the actual receiver and alternatives at decision time',()=>{
  const feedback=footballCoaching(scenario,intercepted()).feedback;
  assert.equal(feedback.receiver,2);assert.equal(feedback.outcome,'intercepted');
  assert.equal(feedback.tone,'encouraging');assert.deepEqual(feedback.alternatives,[3]);
  assert.match(feedback.explanation,/#2.*κλειστή/);
  assert.match(feedback.explanation,/#3.*εκείνη τη στιγμή/);
  assert.match(feedback.explanation,/δεν εγγυάται/);
});

test('an initially open lane intercepted by a moving defender does not blame a blocked choice',()=>{
  const moving={...scenario,pressure_speed:80,actors:scenario.actors.map(actor=>actor.id===4?{...actor,start:{x:900,y:850}}:actor)};
  const replay=replayPassing(moving,[command(1,'pass',2),command(2)]);
  assert.equal(replay.evidence[0].lane_clear,true);
  assert.equal(replay.evidence[0].outcome,'intercepted');
  const feedback=footballCoaching(moving,replay).feedback;
  assert.equal(feedback.laneClear,true);assert.match(feedback.explanation,/ανοιχτή.*μετακινήθηκε/);
  assert.doesNotMatch(feedback.explanation,/κλειστή|λάθος/);
  assert.match(feedback.nextAction,/κίνηση του αντιπάλου/);
});

test('no alternative produces an angle cue rather than a fabricated teammate',()=>{
  const blocked={...scenario,actors:[...scenario.actors,{id:5,attacker:false,start:{x:300,y:1100}}]};
  const replay=replayPassing(blocked,[command(1,'pass',2),command(2)]);
  assert.deepEqual(replay.evidence[0].other_clear_targets,[]);
  const feedback=footballCoaching(blocked,replay).feedback;
  assert.deepEqual(feedback.alternatives,[]);
  assert.match(feedback.explanation,/Δεν καταγράφηκε άλλη ανοιχτή γραμμή/);
  assert.match(feedback.nextAction,/διαφορετική γωνία/);
});

test('a new ball flight suppresses the previous pass feedback, including an unfinished terminal flight',()=>{
  const first=support();
  assert.notEqual(footballCoaching(scenario,first).feedback,null);
  const next=replayPassing(scenario,[command(1,'pass',3),command(2),command(3,'pass',1)]);
  assert.equal(next.evidence.length,1);
  assert.deepEqual(footballCoaching(scenario,next),{stage:'choose',inFlight:true,feedback:null});
  const short={...scenario,tick_limit:10};
  const atLimit=replayPassing(short,[command(1,'pass',3),command(2),...Array.from({length:7},(_,i)=>command(i+3)),command(10,'pass',1)]);
  assert.equal(atLimit.finished,true);assert.equal(atLimit.frames.at(-1).carrier,null);
  assert.equal(footballCoaching(short,atLimit).feedback,null);
});

test('feedback follows the newest completed pass and gives each decision a stable announcement key',()=>{
  const first=support(),later=replayPassing(scenario,[command(1,'pass',3),command(2),command(3,'pass',1),command(4)]);
  const initial=footballCoaching(scenario,first).feedback,current=footballCoaching(scenario,later).feedback;
  assert.equal(current.receiver,1);assert.equal(current.from,3);
  assert.notEqual(initial.key,current.key);
  assert.equal(footballCoaching(scenario,later).feedback.key,current.key);
});

test('mismatched or impossible latest evidence is hidden instead of falling back to an old success',()=>{
  const completed=support();
  for(const changed of [
    {origin:{x:0,y:0}}, {destination:{x:0,y:0}}, {from:4}, {to:4}, {started_tick:0},
    {started_tick:1.5}, {ended_tick:3}, {ended_tick:0}, {outcome:'intercepted'}, {outcome:'unknown'},
    {other_clear_targets:null}, {lane_clear:'true'}
  ]){
    const replay={...completed,evidence:[completed.evidence[0],{...completed.evidence[0],...changed}]};
    assert.equal(footballCoaching(scenario,replay).feedback,null,JSON.stringify(changed));
  }
  assert.equal(footballCoaching(scenario,{...completed,rule_version:2}).feedback,null);
  assert.equal(footballCoaching(scenario,{...completed,frames:completed.frames.slice(1)}).feedback,null);
  assert.equal(footballCoaching(scenario,{...completed,frames:[]}).feedback,null);
});

test('alternatives only name teammates present at the decision and never mutate replay inputs',()=>{
  const replay=intercepted();
  replay.evidence[0].other_clear_targets=[3,3,1,2,4,99];
  const before=structuredClone({scenario,replay});
  const feedback=footballCoaching(scenario,replay).feedback;
  assert.deepEqual(feedback.alternatives,[3]);
  feedback.alternatives.push(99);
  assert.deepEqual({scenario,replay},before);
});

test('progressive hints remain observation questions without a named best target or scoring',()=>{
  assert.equal(footballCoachingHints.length,3);
  assert.ok(footballCoachingHints.every(hint=>hint.title.length>0&&hint.text.length>0));
  assert.match(footballCoachingHints[0].text,/συμπαίκτες.*αντίπαλοι/);
  assert.match(footballCoachingHints[1].text,/Μπορεί.*ανάμεσα/);
  assert.match(footballCoachingHints[2].text,/μετακινήσου.*κοίτα ξανά/);
  assert.doesNotMatch(JSON.stringify(footballCoachingHints),/#\d|πόντο|σίγουρ|καλύτερ|σωστή επιλογή/);
  assert.ok(Object.isFrozen(footballCoachingHints));
  assert.ok(footballCoachingHints.every(hint=>Object.isFrozen(hint)));
});
