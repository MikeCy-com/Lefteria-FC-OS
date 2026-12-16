import test from 'node:test';
import assert from 'node:assert/strict';
import {footballStickVector,footballMovementKey,footballKeyboardVector,footballControlDirection,
  newHeldControlState,nextHeldControl,footballPassTargets,footballPassTarget,cycleFootballPassTarget} from '../src/lib/mobile/football-iq-controls.ts';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';

const overview={right:{x:1,y:0},forward:{x:0,y:-1}};
const lookingEast={right:{x:0,y:1},forward:{x:1,y:0}};
const scenario={rule_version:1,width:4000,height:3000,tick_limit:100,move_speed:20,pressure_speed:10,ball_speed:200,
  contact_radius:30,initial_carrier:1,actors:[{id:1,attacker:true,start:{x:1600,y:1500}},
    {id:2,attacker:true,start:{x:3200,y:100}},{id:3,attacker:true,start:{x:3300,y:2900}},
    {id:4,attacker:false,start:{x:3900,y:100}}]};

test('captured stick intent has a dead zone, bounded outer ring, and rejects broken geometry',()=>{
  const rect={left:100,top:200,width:120,height:120};
  assert.deepEqual(footballStickVector(160,260,rect),{x:0,y:0});
  assert.deepEqual(footballStickVector(162,262,rect),{x:0,y:0});
  assert.deepEqual(footballStickVector(300,260,rect),{x:1,y:0});
  const diagonal=footballStickVector(1000,-1000,rect);
  assert.ok(Math.abs(Math.hypot(diagonal.x,diagonal.y)-1)<1e-12);
  for(const changed of [{width:0},{height:-1},{top:NaN}])assert.equal(footballStickVector(160,260,{...rect,...changed}),null);
  assert.equal(footballStickVector(Infinity,260,rect),null);
});

test('held keyboard direction works with physical Greek-layout WASD and cancels opposite keys',()=>{
  assert.equal(footballMovementKey({key:'ς',code:'KeyW'}),'up');
  assert.equal(footballMovementKey({key:'ArrowRight'}),'right');
  assert.equal(footballMovementKey({key:'Q',code:'KeyQ'}),null);
  assert.deepEqual(footballKeyboardVector(['left','right']),{x:0,y:0});
  assert.deepEqual(footballKeyboardVector(['up']),{x:0,y:-1});
  const diagonal=footballKeyboardVector(['up','right']);
  assert.ok(diagonal.x>0&&diagonal.y<0&&Math.abs(Math.hypot(diagonal.x,diagonal.y)-1)<1e-12);
});

test('screen movement follows the current camera ground basis without changing it',()=>{
  const basis=structuredClone(lookingEast);
  assert.deepEqual(footballControlDirection({x:0,y:-1},basis),{x:1,y:0});
  assert.deepEqual(footballControlDirection({x:1,y:0},basis),{x:0,y:1});
  assert.deepEqual(footballControlDirection({x:0,y:-1},overview),{x:0,y:-1});
  assert.deepEqual(basis,lookingEast);
  assert.equal(footballControlDirection({x:0,y:0},basis),null);
  assert.equal(footballControlDirection({x:NaN,y:1},basis),null);
  assert.equal(footballControlDirection({x:1,y:0},{right:{x:0,y:0},forward:{x:0,y:1}}),null);
  assert.equal(footballControlDirection({x:1,y:0},{right:{x:1,y:0},forward:{x:1,y:0}}),null);
});

test('diagonal held movement yields one canonical command per tick and balanced axes',()=>{
  let state=newHeldControlState();const commands=[];
  for(let i=0;i<20;i++){
    const next=nextHeldControl({x:1,y:1},overview,state);state=next.state;
    commands.push({tick:i+1,...next.command});
    assert.equal(Math.abs(next.command.x)+Math.abs(next.command.y),1);
  }
  assert.equal(commands.filter(command=>command.x===1).length,10);
  assert.equal(commands.filter(command=>command.y===1).length,10);
  assert.deepEqual(replayPassing(scenario,commands).frames.at(-1).actors.find(actor=>actor.id===1).position,{x:1800,y:1700});
});

test('lighter stick uses actual wait/move density and never advances time without intent',()=>{
  function collect(vector){let state=newHeldControlState();return Array.from({length:20},(_,i)=>{
    const next=nextHeldControl(vector,overview,state);state=next.state;return {tick:i+1,...next.command};});}
  const slow=collect({x:.5,y:0}),fast=collect({x:1,y:0});
  assert.ok(slow.some(command=>command.action==='wait'));
  assert.ok(slow.filter(command=>command.action==='move').length<fast.length);
  assert.equal(fast.filter(command=>command.action==='move').length,20);
  assert.ok(replayPassing(scenario,slow).frames.at(-1).ball.x<replayPassing(scenario,fast).frames.at(-1).ball.x);
  assert.equal(nextHeldControl({x:0,y:0},overview,newHeldControlState()),null);
  assert.equal(nextHeldControl({x:.1,y:0},overview,newHeldControlState()),null);
});

test('a direction reversal cannot replay a stale axis and state is not mutated',()=>{
  let state=newHeldControlState();
  state=nextHeldControl({x:.9,y:.8},overview,state).state;
  const old=structuredClone(state);
  const next=nextHeldControl({x:-1,y:0},overview,state);
  assert.deepEqual(next.command,{action:'move',x:-1,y:0,target:0});
  assert.deepEqual(state,old);
});

test('pass choices only contain current teammates and cycle explicitly across reception',()=>{
  const frame=replayPassing(scenario,[]).frames[0];
  assert.deepEqual(footballPassTargets(scenario,frame),[2,3]);
  assert.equal(footballPassTarget(scenario,frame,4),2);
  assert.equal(footballPassTarget(scenario,frame,3),3);
  assert.equal(cycleFootballPassTarget([2,3],2,1),3);
  assert.equal(cycleFootballPassTarget([2,3],2,-1),3);
  assert.equal(cycleFootballPassTarget([],null,1),null);
  assert.equal(footballPassTarget(scenario,{...frame,carrier:null},2),null);
  assert.equal(footballPassTarget(scenario,{...frame,carrier:2},2),1);
  assert.equal(footballPassTarget(scenario,{...frame,finished:true},2),null);
});
