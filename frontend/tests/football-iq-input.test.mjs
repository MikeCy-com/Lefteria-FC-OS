import test from 'node:test';
import assert from 'node:assert/strict';
import {clampPitchPoint,nextCardinalStep,scenarioToWorld,worldToScenario,normalisedPitchPointer} from '../src/lib/mobile/football-iq-input.ts';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';

const scenario={rule_version:1,width:2400,height:1600,tick_limit:120,move_speed:50,
 pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
 actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:300}},
 {id:3,attacker:true,start:{x:1600,y:1300}},{id:4,attacker:false,start:{x:2200,y:800}}]};

test('touch destinations compile to verifier-admissible cardinal movement without overshoot oscillation',()=>{
 for(const target of [{x:775,y:1027},{x:41,y:42},{x:399,y:713},{x:300,y:800}]){
  let replay=replayPassing(scenario,[]);const commands=[];
  while(commands.length<scenario.tick_limit){
   const frame=replay.frames.at(-1),position=frame.actors.find(a=>a.id===frame.carrier).position;
   const step=nextCardinalStep(position,target,scenario);
   if(!step)break;
   assert.equal(Math.abs(step.x)+Math.abs(step.y),1);
   commands.push({tick:commands.length+1,action:'move',...step,target:0});
   replay=replayPassing(scenario,commands);
  }
  assert.ok(commands.length<scenario.tick_limit,'navigation settles before the run limit');
  const final=replay.frames.at(-1).actors.find(a=>a.id===1).position;
  assert.ok(Math.abs(final.x-target.x)<=scenario.move_speed/2);
  assert.ok(Math.abs(final.y-target.y)<=scenario.move_speed/2);
  assert.equal(nextCardinalStep(final,target,scenario),null);
 }
});

test('pointer bounds and off-field world picks cannot create invalid engine coordinates',()=>{
 assert.deepEqual(clampPitchPoint({x:-500,y:9000},scenario),{x:40,y:1560});
 assert.deepEqual(worldToScenario({x:-100,z:100},scenario),{x:40,y:1560});
 assert.equal(clampPitchPoint({x:NaN,y:100},scenario),null);
 assert.equal(clampPitchPoint({x:1,y:1},{...scenario,width:0}),null);
 assert.equal(nextCardinalStep({x:NaN,y:0},{x:100,y:100},scenario),null);
 assert.equal(nextCardinalStep({x:50,y:50},{x:100,y:100},{...scenario,move_speed:0}),null);
 const target={x:-800,y:9999},before=structuredClone(target);
 nextCardinalStep({x:300,y:800},target,scenario);assert.deepEqual(target,before);
});

test('world projection round-trips the exact authorized positions across every camera',()=>{
 for(const point of [{x:40,y:40},{x:2360,y:1560},{x:1200,y:800},{x:733,y:1227}]){
  assert.deepEqual(worldToScenario(scenarioToWorld(point,scenario),scenario),point);
 }
 assert.deepEqual(scenarioToWorld({x:1200,y:800},scenario),{x:0,z:0});
 assert.equal(worldToScenario({x:Infinity,z:0},scenario),null);
});

test('offset and resized pointer surfaces have identical local aim and reject out-of-surface taps',()=>{
 assert.deepEqual(normalisedPitchPointer(315,210,{left:100,top:60,width:430,height:300}),{x:0,y:0});
 assert.deepEqual(normalisedPitchPointer(100,60,{left:100,top:60,width:430,height:300}),{x:-1,y:1});
 assert.deepEqual(normalisedPitchPointer(960,660,{left:100,top:60,width:860,height:600}),{x:1,y:-1});
 assert.equal(normalisedPitchPointer(99,60,{left:100,top:60,width:430,height:300}),null);
 assert.equal(normalisedPitchPointer(1,1,{left:0,top:0,width:0,height:300}),null);
 assert.equal(normalisedPitchPointer(Infinity,1,{left:0,top:0,width:430,height:300}),null);
});
