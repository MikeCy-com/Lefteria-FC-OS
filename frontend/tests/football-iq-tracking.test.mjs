import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {footballPanelGeometry,rollFootballBall,FOOTBALL_RADIUS} from '../src/lib/football/equipment.ts';
import {createBallTrack,travelHeading,turnFootballer,bootOffset} from '../src/lib/mobile/football-iq-tracking.ts';
import {createFootballPlayerGeometry,selectFootballPlayerDetail} from '../src/lib/football/players.ts';
import {footballFootstep} from '../src/lib/football/motion.ts';

const near=(x,y,tolerance=1e-8)=>assert.ok(Math.abs(x-y)<tolerance,`${x} ≈ ${y}`);
function owner(x,angle){
  const group=new THREE.Group();group.position.set(x,0,0);
  return {angle,group,stride:0,phase:0,moving:false};
}
function setup(){
  const ball=new THREE.Group(),track=createBallTrack(ball),from=owner(0,Math.PI/2);
  track.start(0,0,0,0,false,undefined,false);track.draw(from,1,false);
  return {ball,track,from};
}

test('the 32 rounded panels close at every seam and all 1,800 triangles face out',()=>{
  const geometry=footballPanelGeometry(),index=geometry.index.array,edges=new Map();
  const vertex=i=>new THREE.Vector3().fromBufferAttribute(geometry.attributes.position,i);
  const key=p=>p.toArray().map(d=>Math.round(d*1e5)).join(',');
  assert.equal(index.length,1800*3);
  assert.equal(geometry.groups.length,0,'One surface draw');
  for(let i=0;i<index.length;i+=3){
    const [a,b,c]=[vertex(index[i]),vertex(index[i+1]),vertex(index[i+2])];
    assert.ok(b.clone().sub(a).cross(c.clone().sub(a)).dot(a)>0);
    for(const [p,q] of [[a,b],[b,c],[c,a]]){
      const edge=[key(p),key(q)].sort().join('/');
      edges.set(edge,(edges.get(edge)??0)+1);
      assert.ok(p.length()>.993&&p.length()<1.00001);
    }
  }
  assert.equal(edges.size,2700);
  for(const uses of edges.values())assert.equal(uses,2);
  for(const uv of geometry.attributes.uv.array)assert.ok(uv>0&&uv<1);
  geometry.dispose();
});

test('world-space roll follows a bend, independent of how each leg is subdivided',()=>{
  const arc=Math.PI/2*FOOTBALL_RADIUS;
  for(const frames of [1,3,7,30,60,120]){
    const ball=new THREE.Group();
    for(let i=0;i<frames;i++)rollFootballBall(ball,arc/frames,0);
    for(let i=0;i<frames;i++)rollFootballBall(ball,0,arc/frames);
    near(new THREE.Vector3(1,0,0).applyQuaternion(ball.quaternion).z,-1);
    const settled=ball.quaternion.clone();
    rollFootballBall(ball,0,0);rollFootballBall(ball,NaN,0);
    assert.ok(ball.quaternion.equals(settled));
  }
});

test('a moving ball reaches a receiving boot continuously, even across a single command',()=>{
  for(const free of [false,true]){
    const {ball,track}=setup(),to=owner(free?6:2,-Math.PI/2);
    if(free){
      track.start(100,0,3,0,false,undefined,true);track.draw(undefined,1,true);
    }
    const start=ball.position.clone(),end=bootOffset(new THREE.Vector3(),to,false).add(to.group.position);
    track.start(200,100,to.group.position.x,0,free,to,true);
    track.draw(to,0,true);
    near(ball.position.distanceTo(start),0);
    const distances=[0];
    for(let n=1;n<=100;n++){
      track.draw(to,n/100,true);
      distances.push(start.distanceTo(ball.position));
      near(ball.position.y,FOOTBALL_RADIUS);
      assert.ok(distances[n]>=distances[n-1]);
      near(distances[n]+ball.position.distanceTo(end),start.distanceTo(end));
    }
    near(distances[50],start.distanceTo(end)/2);
    assert.ok(distances[100]-distances[99]<distances[1]*.05,'Control the ball before the next step');
    near(ball.position.distanceTo(end),0);
    const spin=ball.quaternion.clone();
    track.draw(to,1,true);
    assert.ok(ball.quaternion.equals(spin));
  }
});

test('a missed last render neither shortens the next pass segment nor leaves a handoff behind',()=>{
  const {ball,track}=setup(),to=owner(9,-Math.PI/2);
  track.start(100,0,3,0,false,undefined,true);
  track.draw(undefined,.83,true);
  track.start(200,100,6,0,true,undefined,true);
  track.draw(undefined,.5,true);
  near(ball.position.x,4.5);
  track.start(300,200,9,0,true,to,true);
  track.draw(to,.76,true);
  track.start(400,300,12,0,false,undefined,true);
  track.draw(undefined,0,true);
  near(ball.position.x,9-.43);
});

test('a first-time return pass stays on the grass when the entire catch tick went undrawn',()=>{
  const {ball,track}=setup(),to=owner(2,-Math.PI/2);
  track.start(100,0,2,0,false,to,true);
  track.start(200,100,-1,0,false,undefined,true);
  for(const amount of [0,.25,.5,.75,1]){
    track.draw(undefined,amount,true);
    near(ball.position.x,(2-.43)*(1-amount)-amount);
    near(ball.position.y,FOOTBALL_RADIUS);
  }
});

test('pause, seeks and reduced motion settle on the destination without adding spin',()=>{
  const {ball,track}=setup(),to=owner(5,-Math.PI/2);
  track.start(100,0,5,0,false,to,true);
  track.draw(to,.2,true);
  const before=ball.quaternion.clone();
  track.draw(to,1,false);
  near(ball.position.x,5-.43);
  track.start(1200,100,-3,2,false,undefined,false);
  track.draw(undefined,1,false);
  assert.deepEqual(ball.position.toArray(),[-3,FOOTBALL_RADIUS,2]);
  assert.ok(ball.quaternion.equals(before));
});

test('the dribble clears the advancing boot, stays parked on stopping and eases off again',()=>{
  const {ball,track,from}=setup();
  let closest=Infinity;
  for(const pace of [.25,.5,.75,1])for(let i=0;i<200;i++){
    from.moving=true;from.stride=1;from.phase=i*Math.PI/100;
    const touch=bootOffset(new THREE.Vector3(),from,true);
    const step=footballFootstep(from.phase+Math.PI,pace,1);
    if(step.lift<.04)closest=Math.min(closest,touch.x-step.forward-.207);
  }
  assert.ok(closest>.115&&closest<.14,'The ball meets the toes near touchdown');
  track.start(100,0,1,0,false,undefined,true);
  track.draw(from,1,true);
  const before=ball.position.clone();
  from.moving=false;from.stride=0;from.angle=0;
  track.draw(from,1,true);
  assert.ok(ball.position.equals(before));
  track.start(200,100,2,0,false,undefined,true);
  from.moving=true;
  track.draw(from,.01,true);
  assert.ok(before.distanceTo(ball.position)<.001);
});

test('steering damps alternating cardinal commands and bounds turns at every render frequency',()=>{
  near(travelHeading(1,0,0,1),Math.PI/4);
  near(travelHeading(0,1,1,0),Math.PI/4);
  near(travelHeading(-1,0,1,0),-Math.PI/2);
  near(travelHeading(1,0,0,0),Math.PI/2);
  let reference;
  for(const hz of [20,30,60,120]){
    let angle=0;
    for(let i=0;i<hz*.3;i++){
      const after=turnFootballer(angle,Math.PI,1/hz);
      assert.ok(after>=angle&&after-angle<=12/hz+1e-9);angle=after;
    }
    reference??=angle;near(angle,reference);
  }
  const short=turnFootballer(Math.PI-.01,-Math.PI+.01,1/60);
  assert.ok(short>Math.PI-.01&&short<Math.PI+.01);
});

test('featured HD preserves the shared skeleton and returns to distant detail when deselected',()=>{
  const model={mesh:{visible:false},distantMesh:{visible:true},face:{}};
  selectFootballPlayerDetail(model,25,true);
  assert.deepEqual([model.mesh.visible,model.distantMesh.visible,model.face.visible],[true,false,false]);
  selectFootballPlayerDetail(model,25);
  assert.deepEqual([model.mesh.visible,model.distantMesh.visible],[false,true]);
  for(const detail of ['near','distant']){
    const geometry=createFootballPlayerGeometry({geometry:v=>v},detail);
    for(const n of geometry.attributes.normal.array)assert.ok(Number.isFinite(n));
    const {start,count}=geometry.groups[1],hand=geometry.index.array.slice(start,start+count);
    const tips=[...hand].map(i=>geometry.attributes.position.getY(i));
    assert.ok(Math.min(...tips)>.65&&Math.min(...tips)<.71);
    geometry.dispose();
  }
});
