import test from 'node:test';
import assert from 'node:assert/strict';
import {footballSegmentProgress,footballStrideLength,nextFootballMotion,footballFootstep,
 footballDribbleTouch,footballContactPose,FOOTBALL_KICK_MS,FOOTBALL_RECEIVE_MS} from '../src/lib/mobile/football-iq-motion.ts';

const tau=Math.PI*2;
const resting=()=>({phase:.7,stride:0,pace:0,lean:0,turn:0});
const close=(actual,expected,tolerance=1e-10)=>assert.ok(Math.abs(actual-expected)<tolerance,`${actual} ≈ ${expected}`);

test('presentation reaches exactly the current endpoint within 100 ms and never extrapolates',()=>{
 for(const [elapsed,expected] of [[-1,0],[0,0],[25,.25],[50,.5],[75,.75],[100,1],[200,1]]){
  close(footballSegmentProgress(elapsed),expected);
 }
 for(let time=-100;time<=300;time++){
  const amount=footballSegmentProgress(time);
  for(const [origin,destination] of [[-8,3],[2,-7],[4,4]]){
   const value=origin+(destination-origin)*amount;
   assert.ok(value>=Math.min(origin,destination)&&value<=Math.max(origin,destination));
  }
 }
});

test('steady segments have equal quarter-step distances instead of a repeating slow-fast pulse',()=>{
 const samples=Array.from({length:9},(_,index)=>Math.floor(index/4)+footballSegmentProgress(index%4*25));
 for(let index=1;index<samples.length;index++)close(samples[index]-samples[index-1],.25);
});

test('pause/reduced-motion/terminal settlement always uses the canonical endpoint',()=>{
 for(const elapsed of [-100,0,20,90,100,NaN,Infinity])assert.equal(footballSegmentProgress(elapsed,true),1);
 assert.equal(footballSegmentProgress(NaN),1);
});

test('gait advances with actual travelled distance, never merely with the passage of time',()=>{
 const start={phase:1.6,stride:1,pace:.6,lean:.06,turn:.05};
 let stopped=start;
 for(let index=0;index<80;index++)stopped=nextFootballMotion(stopped,0,1/60,0);
 assert.equal(stopped.phase,start.phase);
 assert.equal(stopped.stride,0);
 assert.equal(stopped.pace,0);
 assert.equal(stopped.lean,0);
 assert.ok(Math.abs(stopped.turn)<.0001);
 assert.deepEqual(start,{phase:1.6,stride:1,pace:.6,lean:.06,turn:.05},'Sampling leaves the previous state unchanged');
 const moved=nextFootballMotion(start,.12,.02,0);
 assert.ok(moved.phase>start.phase);
});

test('the same distance at steady pace produces the same gait phase at different render rates',()=>{
 for(const pace of [.2,.55,.9]){
  const results=[];
  for(const frequency of [20,30,60,120]){
   let state={phase:.2,stride:1,pace,lean:pace*.1,turn:0};
   for(let index=0;index<frequency*2;index++)state=nextFootballMotion(state,pace*5.5/frequency,1/frequency,0);
   results.push(state.phase);
  }
  for(const phase of results)close(phase,results[0],1e-9);
 }
});

test('a grounded stance foot cancels the body displacement instead of sliding across the turf',()=>{
 for(const pace of [0,.25,.6,1]){
  const stance=.56-pace*.27,length=footballStrideLength(pace),distance=.04;
  const phase=stance*.2*tau;
  const before=footballFootstep(phase,pace,1);
  const after=footballFootstep(phase+distance/length*tau,pace,1);
  assert.equal(before.lift,0);assert.equal(after.lift,0);
  close(after.forward-before.forward,-distance);
 }
});

test('the swing foot lifts, returns to ground continuously and has a bounded stride',()=>{
 for(const pace of [0,.4,1]){
  const stance=.56-pace*.27;
  const stanceEnd=footballFootstep(stance*tau,pace,1);
  const middle=footballFootstep((stance+(1-stance)/2)*tau,pace,1);
  const touchdown=footballFootstep(tau,pace,1);
  close(stanceEnd.lift,0);close(touchdown.lift,0);
  assert.ok(middle.lift>.07&&middle.lift<=.19);
  close(touchdown.forward,-stanceEnd.forward);
  for(let phase=0;phase<tau;phase+=.01){
   const foot=footballFootstep(phase,pace,1);
   assert.ok(Math.abs(foot.forward)<.41&&foot.lift>=0&&foot.lift<=.19);
  }
 }
});

test('stopped and reduced-motion poses have no extra step, turn or lean regardless of elapsed time',()=>{
 const prior={phase:2.4,stride:.9,pace:.8,lean:.13,turn:.14};
 const paused=nextFootballMotion(prior,.8,.05,Math.PI,false);
 assert.deepEqual(paused,{phase:2.4,stride:0,pace:0,lean:0,turn:0});
 for(let index=0;index<20;index++)assert.deepEqual(nextFootballMotion(paused,.5,.05,.3,false),paused);
 for(const phase of [0,1,3,7])assert.deepEqual(footballFootstep(phase,0,0),{forward:0,lift:0,toe:0});
});

test('a long or invalid clock interval cannot turn a stopped player into a new stride',()=>{
 const initial=resting();
 for(const seconds of [0,-1,NaN,Infinity])assert.deepEqual(nextFootballMotion(initial,0,seconds,0),initial);
 const later=nextFootballMotion(initial,0,900,0);
 assert.equal(later.phase,initial.phase);assert.equal(later.stride,0);
});

test('turn weight follows the signed rotation and remains bounded without moving the root',()=>{
 const prior={phase:1,stride:1,pace:1,lean:.1,turn:0};
 const right=nextFootballMotion(prior,.275,.05,Math.PI);
 const left=nextFootballMotion(prior,.275,.05,-Math.PI);
 assert.ok(right.turn>0&&right.turn<=.16);
 close(left.turn,-right.turn);
 close(right.phase,left.phase);
});

test('dribble touches roll on the ground within a small, continuous boot-space envelope',()=>{
 const values=[];
 for(let index=0;index<=1000;index++){
  const touch=footballDribbleTouch(index/1000*tau,1);
  values.push(touch.forward);
  assert.ok(touch.forward>=.31&&touch.forward<=.48);
  assert.ok(touch.side>=.083-1e-12&&touch.side<=.127+1e-12);
  assert.equal(touch.height,.116);
  if(index)assert.ok(Math.abs(touch.forward-values[index-1])<.002,'No snap at the repeating contact');
 }
 assert.ok(Math.max(...values)-Math.min(...values)>.16,'A distinct push and recovery is visible');
 close(values[0],values.at(-1));
});

test('new ownership, pause and terminal states can reset a dribble instantly to the resting touch',()=>{
 const rest={forward:.31,side:.105,height:.116};
 for(const phase of [0,.5,2,9]){
  assert.deepEqual(footballDribbleTouch(phase,1,false),rest);
  assert.deepEqual(footballDribbleTouch(phase,0),rest);
 }
});

test('passing starts with contact and then follows through without a wind-up delay',()=>{
 const launch=footballContactPose(0,1000);
 assert.equal(launch.kick,1);assert.equal(launch.follow,0);
 const follow=footballContactPose(FOOTBALL_KICK_MS*.4,1000);
 assert.ok(follow.kick>0&&follow.kick<1&&follow.follow>0);
 assert.deepEqual(footballContactPose(FOOTBALL_KICK_MS,1000),{kick:0,follow:0,receive:0});
});

test('receiving starts on the possession frame and ends without keeping a dribble alive',()=>{
 assert.equal(footballContactPose(1000,0).receive,1);
 assert.ok(footballContactPose(1000,100).receive>0);
 assert.equal(footballContactPose(1000,FOOTBALL_RECEIVE_MS).receive,0);
 assert.deepEqual(footballContactPose(20,20,false),{kick:0,follow:0,receive:0});
 assert.deepEqual(footballContactPose(-1,-1),{kick:0,follow:0,receive:0});
});
