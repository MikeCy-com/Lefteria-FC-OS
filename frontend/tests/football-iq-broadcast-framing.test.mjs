import test from 'node:test';
import assert from 'node:assert/strict';
import {PerspectiveCamera,Vector3} from 'three';
import {solveBroadcastFraming,BROADCAST_SAFE_NDC} from '../src/lib/mobile/football-iq-broadcast-framing.ts';
import {footballCameraPose} from '../src/lib/mobile/football-iq-input.ts';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';

const pitch={width:2400,height:1600};
const base={pitch,aspect:1064/650,distanceBudgetMeters:32,carrier:{x:450,y:850}};
const vector=p=>new Vector3(p.x,p.y,p.z);
function envelope(pitch,point,half,low,high){
  const x=(point.x-pitch.width/2)/100,z=(point.y-pitch.height/2)/100;
  return [-half,half].flatMap(dx=>[-half,half].flatMap(dz=>[low,high].map(y=>new Vector3(x+dx,y,z+dz))));
}
const player=(pitch,p)=>envelope(pitch,p,.3,0,1.8);
function projection(result,aspect){
  const {pose}=result;
  const camera=new PerspectiveCamera(pose.fov,aspect,.02,1e4);
  camera.position.copy(vector(pose.position));camera.lookAt(vector(pose.target));camera.updateMatrixWorld();
  return camera;
}
function contained(camera,points){
  return points.every(p=>{
    const v=p.clone().project(camera),depth=-p.clone().applyMatrix4(camera.matrixWorldInverse).z;
    return Math.max(Math.abs(v.x),Math.abs(v.y))<=BROADCAST_SAFE_NDC+1e-10&&depth>=.2-1e-10&&v.z>-1&&v.z<1;
  });
}
function verify(result,input){
  assert.equal(result.kind,'framed');
  assert.ok(result.distanceMeters<=input.distanceBudgetMeters,'Budget uses an exact comparison');
  const current=vector(result.pose.position).sub(vector(result.pose.target));
  assert.equal(Math.hypot(current.x,current.y,current.z),result.distanceMeters,'Reported distance is the actual camera pose');
  const existing=footballCameraPose('broadcast',input.pitch,input.carrier??input.flightBall.position,input.aspect);
  assert.equal(result.pose.fov,existing.fov);
  const old=vector(existing.position).sub(vector(existing.target)).normalize();
  assert.ok(old.distanceTo(current.normalize())<1e-10,'Heading and movement basis are preserved');
  const camera=projection(result,input.aspect);
  if(input.carrier)assert.ok(contained(camera,player(input.pitch,input.carrier)),'Carrier envelope stays in safe view');
  if(input.flightBall){
    const {position:p,heightMeters:y}=input.flightBall;
    assert.ok(contained(camera,envelope(input.pitch,p,.12,Math.max(0,y-.12),y+.12)),'In-flight ball envelope stays in safe view');
  }
  if(input.receiver&&result.receiver==='visible')assert.ok(contained(camera,player(input.pitch,input.receiver)),'Visible receiver actually fits');
  if(input.receiver&&result.receiver==='offscreen')assert.equal(contained(camera,player(input.pitch,input.receiver)),false);
}

test('near receiver and in-flight ball fit without changing the existing broadcast basis',()=>{
  const input={...base,receiver:{x:800,y:1350}};
  const result=solveBroadcastFraming(input);
  verify(result,input);assert.equal(result.receiver,'visible');
  const primary=solveBroadcastFraming({...input,receiver:undefined});
  const receiverCentre=new Vector3(-4,.7,5.5);
  assert.ok(vector(result.pose.target).distanceTo(vector(primary.pose.target).lerp(receiverCentre,.35))<1e-12,
    'Keep the preferred .35 composition when it already fits');
  const flightOnly={...input,carrier:undefined,flightBall:{position:{x:680,y:1100},heightMeters:.65}};
  const flightResult=solveBroadcastFraming(flightOnly);
  verify(flightResult,flightOnly);assert.equal(flightResult.receiver,'visible');
});

test('bounded centre search recovers the portrait shared shot skipped by a 35% target',()=>{
  const input={pitch:{width:6000,height:4000},aspect:334/514,distanceBudgetMeters:32,
    carrier:{x:4000,y:1500},receiver:{x:2500,y:1500}};
  const {pitch,carrier,receiver,aspect}=input;
  const legacy=footballCameraPose('broadcast',pitch,carrier,aspect);
  const oldHeading=vector(legacy.position).sub(vector(legacy.target)).normalize();
  const envelopes=[...player(pitch,carrier),...player(pitch,receiver)];
  const cameraAt=(blend,distance)=>{
    const target=new Vector3(10-15*blend,.7,-5);
    const position=target.clone().addScaledVector(oldHeading,distance);
    return projection({pose:{fov:legacy.fov,target,position}},aspect);
  };
  assert.equal(contained(cameraAt(.35,32),envelopes),false);
  assert.equal(contained(cameraAt(.5,31),envelopes),true,'Independent Three.js witness fits below cap');

  const result=solveBroadcastFraming(input);
  verify(result,input);assert.equal(result.receiver,'visible');
  assert.ok(result.pose.target.x<4.75&&result.pose.target.x>2.5,'Choose the feasible blend nearest .35, not a sampled midpoint');

  // Locate the near-singleton at the crossover of increasing projected
  // carrier width and decreasing receiver width, independently of the solver.
  const extent=(camera,points)=>Math.max(...points.map(p=>Math.abs(p.clone().project(camera).x)));
  const carrierEnvelope=player(pitch,carrier),receiverEnvelope=player(pitch,receiver);
  const crossover=distance=>{
    let lo=0,hi=1;
    for(let i=0;i<55;i++){
      const mid=(lo+hi)/2,camera=cameraAt(mid,distance);
      if(extent(camera,carrierEnvelope)<extent(camera,receiverEnvelope))lo=mid;
      else hi=mid;
    }
    return cameraAt((lo+hi)/2,distance);
  };
  let lo=20,hi=32;
  assert.equal(contained(crossover(lo),envelopes),false);
  assert.equal(contained(crossover(hi),envelopes),true);
  for(let i=0;i<48;i++){
    const mid=(lo+hi)/2;
    if(contained(crossover(mid),envelopes))hi=mid;else lo=mid;
  }
  const near={...input,distanceBudgetMeters:hi+1e-7},below={...input,distanceBudgetMeters:lo-1e-7};
  assert.ok(hi>20&&hi<32,'Independently projected crossover lies within the interval');
  const nearResult=solveBroadcastFraming(near);
  verify(nearResult,near);assert.equal(nearResult.receiver,'visible','Near-tangent fit is not missed');
  const belowResult=solveBroadcastFraming(below);
  verify(belowResult,below);assert.equal(belowResult.receiver,'offscreen','No shared blend just below the crossover');
  assert.deepEqual(belowResult,{...solveBroadcastFraming({...below,receiver:undefined}),receiver:'offscreen'});
});

test('far portrait receiver cannot push the camera beyond budget or reframe the primary shot',()=>{
  const input={pitch:{width:6000,height:4000},aspect:334/650,distanceBudgetMeters:32,carrier:{x:100,y:100},
    receiver:{x:5900,y:3900}};
  const result=solveBroadcastFraming(input),primaryOnly=solveBroadcastFraming({...input,receiver:undefined});
  verify(result,input);assert.equal(result.receiver,'offscreen');
  assert.deepEqual(result,{...primaryOnly,receiver:'offscreen'});
});

test('primary fit accepts the exact metre budget but not the next smaller float',()=>{
  const tooSmall=solveBroadcastFraming({...base,distanceBudgetMeters:.01});
  assert.equal(tooSmall.kind,'primary-unfit');
  const cap=tooSmall.requiredDistanceMeters;
  const view=new DataView(new ArrayBuffer(8));view.setFloat64(0,cap);
  view.setBigUint64(0,view.getBigUint64(0)-1n);
  const below=view.getFloat64(0),edge={...base,distanceBudgetMeters:cap};
  const result=solveBroadcastFraming(edge);
  verify(result,edge);assert.ok(result.distanceMeters<=cap);
  assert.ok(cap-result.distanceMeters<1e-12,'The exact limit is accepted despite pose rounding');
  assert.deepEqual(solveBroadcastFraming({...base,distanceBudgetMeters:below}),tooSmall);
  const unfitFlight=solveBroadcastFraming({...base,carrier:undefined,aspect:.2,distanceBudgetMeters:.001,
    flightBall:{position:{x:2300,y:1550},heightMeters:1.5}});
  assert.equal(unfitFlight.kind,'primary-unfit');assert.equal('pose' in unfitFlight,false);
});

test('Cartesian reconstruction never exceeds the hard budget by rounding',()=>{
  const budget=8;
  for(let i=0;i<1000;i++){
    const input={...base,aspect:.55+i/1000,distanceBudgetMeters:budget,carrier:{x:i*2,y:i}};
    const r=solveBroadcastFraming(input);
    assert.equal(r.kind,'framed');
    const {position:p,target:t}=r.pose;
    assert.ok(Math.hypot(p.x-t.x,p.y-t.y,p.z-t.z)<=budget);
  }
});

test('invalid inputs never yield a pose or replace the legacy camera implicitly',()=>{
  for(const change of [{aspect:0},{aspect:NaN},{aspect:Infinity},{distanceBudgetMeters:0},
    {distanceBudgetMeters:Infinity},{carrier:undefined},{carrier:{x:-1,y:0}},
    {receiver:{x:0,y:1601}},{pitch:{width:0,height:1500}},{pitch:{width:6001,height:4000}},
    {carrier:undefined,flightBall:{position:{x:1,y:1},heightMeters:-1}},
    {carrier:undefined,flightBall:{position:{x:NaN,y:1},heightMeters:1}},
    {carrier:undefined,flightBall:{position:null,heightMeters:1}}]){
    assert.deepEqual(solveBroadcastFraming({...base,...change}),{kind:'invalid'});
  }
});

test('exactly one primary anchor is required, including at the dual-anchor portrait counterexample',()=>{
  const geometry={pitch:{width:6000,height:4000},aspect:334/514,distanceBudgetMeters:32};
  const carrier={x:4000,y:1500},flightBall={position:{x:2500,y:1500},heightMeters:.116};
  for(const subjects of [{carrier,flightBall},{},{carrier:null,flightBall},{carrier,flightBall:null}]){
    assert.deepEqual(solveBroadcastFraming({...geometry,...subjects}),{kind:'invalid'});
  }
  for(const subjects of [{carrier},{flightBall},{carrier,flightBall:undefined},{carrier:undefined,flightBall}]){
    const input={...geometry,...subjects};
    verify(solveBroadcastFraming(input),input);
  }
});

test('7,200 independent projection cases keep the primary frame and honest receiver visibility',()=>{
  let checked=0,visible=0,offscreen=0;
  for(const pitch of [{width:1200,height:800},{width:2400,height:1600},{width:6000,height:4000}]){
    const grid=[];
    for(const x of [0,.25,.5,.75,1])for(const y of [0,.25,.5,.75,1])grid.push({x:x*pitch.width,y:y*pitch.height});
    for(const aspect of [334/514,1064/650,1024/650,844/250])for(const carrier of grid)for(const receiver of grid){
      if(carrier===receiver)continue;
      const input={pitch,aspect,distanceBudgetMeters:36,carrier,receiver};
      const result=solveBroadcastFraming(input);
      verify(result,input);checked++;
      if(result.receiver==='visible')visible++;
      else if(result.receiver==='offscreen'){
        offscreen++;
        assert.deepEqual(result,{...solveBroadcastFraming({...input,receiver:undefined}),receiver:'offscreen'});
      }
    }
  }
  assert.equal(checked,7200);assert.ok(visible>0&&offscreen>0);
});

test('framing is deterministic and neither mutates frames nor canonical replay',()=>{
  const scenario={...pitch,rule_version:1,tick_limit:10,move_speed:50,pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
    actors:[{id:1,attacker:true,start:{x:450,y:850}},{id:2,attacker:true,start:{x:1500,y:350}},
      {id:3,attacker:true,start:{x:1700,y:1250}},{id:4,attacker:true,start:{x:800,y:1350}},
      {id:5,attacker:false,start:{x:1000,y:650}}]};
  const commands=[
    {tick:1,action:'move',x:1,y:0,target:0},{tick:2,action:'pass',x:0,y:0,target:4},
    ...Array.from({length:8},(_,i)=>({tick:i+3,action:'wait',x:0,y:0,target:0}))
  ];
  const original=structuredClone({scenario,commands}),before=replayPassing(scenario,commands);
  assert.equal(before.finished,true);assert.equal(before.evidence[0].outcome,'received');
  const phases=[];
  const geometry={pitch,aspect:base.aspect,distanceBudgetMeters:base.distanceBudgetMeters};
  for(const frame of before.frames){
    const phase=frame.carrier;
    if(!phases.length||phases.at(-1)!==phase)phases.push(phase);
    const actor=frame.actors.find(a=>a.id===phase);
    if(phase!==null)assert.ok(actor,'Canonical possession has a known player');
    const primary=actor?{carrier:actor.position}:{flightBall:{position:frame.ball,heightMeters:.45}};
    const input={...geometry,...primary,receiver:frame.actors.find(a=>a.id===4).position};
    const copy=structuredClone(input),result=solveBroadcastFraming(input);
    assert.deepEqual(solveBroadcastFraming(input),result);assert.deepEqual(input,copy);
    verify(result,input);
  }
  assert.deepEqual(phases,[1,null,4],'Canonical pass releases the old carrier before receipt');
  assert.deepEqual({scenario,commands},original);assert.deepEqual(replayPassing(scenario,commands),before);
});
