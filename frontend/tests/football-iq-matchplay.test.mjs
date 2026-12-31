import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {createRunningLine,createPassBlend,passRollDistance,createBallTrack,bootOffset,guardTouchline,touchlineFocus} from '../src/lib/mobile/football-iq-tracking.ts';
import {footballCameraPose} from '../src/lib/mobile/football-iq-input.ts';
import {addFootballConcourse} from '../src/lib/mobile/football-iq-concourse.ts';
import {createGroundContact} from '../src/lib/football/ground-contact.ts';
import {FOOTBALL_RADIUS} from '../src/lib/football/equipment.ts';

const v=(x=0,z=0)=>new THREE.Vector3(x,0,z);
const close=(x,y)=>assert.ok(Math.abs(x-y)<1e-7,`${x} differs from ${y}`);

test('a held diagonal tracks a straight centre line at 20–120 Hz and always comes to rest at the verified point',()=>{
  for(const hz of [20,30,50,60,90,120]){
    const path=createRunningLine(),goal=v(),p=v();
    path.step(goal,0,false);
    for(let tick=1;tick<=20;tick++){
      goal[tick%2?'x':'z']+=.6;
      const before=path.sample(p,100).clone();
      const direction=path.step(goal,100,true);
      close(path.sample(p,0).distanceTo(before),0);
      if(tick>1)close(direction,Math.PI/4);
      for(let j=1;j<=hz/10;j++){
        path.sample(p,j*1000/hz);
        assert.ok(p.x<=goal.x+1e-9&&p.z<=goal.z+1e-9);
        if(tick>=3){
          close(p.x-p.z,.3);
          close(p.distanceTo(before),Math.SQRT2*.3*j/(hz/10));
        }
      }
    }
    close(p.distanceTo(goal),.3);
    close(path.sample(p,170).distanceTo(goal),0);
    assert.deepEqual(path.sample(p,999),goal);
  }
});

test('missing draws, turns, stops, seeks and pause consume only confirmed endpoints',()=>{
  const path=createRunningLine(),p=v();
  path.step(v(),0,false);path.step(v(1),100,true);
  path.step(v(1,1),100,true);
  close(path.sample(p,100).z,.5);
  path.step(v(1,1),100,true);
  close(path.sample(p,0).z,.5);close(path.sample(p,70).z,1);
  path.step(v(1,2),100,true);path.step(v(0,2),100,true);
  close(path.sample(p,40).x,.8);
  assert.deepEqual(path.sample(p,40,true),v(0,2));
  assert.deepEqual(path.sample(p,41),v(0,2));
  path.step(v(-4,3),0,false);
  assert.deepEqual(path.sample(p,0),v(-4,3));
  close(path.step(v(-4,4),100,true),0);
  close(path.step(v(-4,3),100,true),Math.PI);
  assert.deepEqual(path.sample(p,100),v(-4,3));
});

test('sprint touches travel ahead on release and meet the right boot again, without affecting stationary control',()=>{
  const model={group:new THREE.Group(),angle:0,phase:0,stride:1,pace:1,moving:true};
  const offset=phase=>{model.phase=phase*Math.PI*2;return bootOffset(v(),model,true);};
  const touch=offset(.45),push=offset(.73),back=offset(1.45);
  assert.ok(push.z-touch.z>.21&&push.y>FOOTBALL_RADIUS&&push.y<=FOOTBALL_RADIUS+.0141);
  close(touch.distanceTo(back),0);close(touch.y,FOOTBALL_RADIUS);
  const ball=new THREE.Group(),track=createBallTrack(ball);
  model.phase=.73*Math.PI*2;
  track.start(0,0,0,0,false,undefined,false);track.draw(model,1,true);
  model.moving=false;track.draw(model,1,true);
  close(ball.position.y,FOOTBALL_RADIUS);
  const settled=ball.position.clone();
  model.phase=4;track.draw(model,1,true);assert.deepEqual(ball.position,settled);
});

test('a driven ball skids into roll without changing a pass endpoint or spinning on a seek',()=>{
  close(passRollDistance(2,5),2);
  assert.ok(passRollDistance(2,25)<.7);
  close(passRollDistance(25,12)-passRollDistance(24,12),1);
  const runs=[];
  for(const hz of [20,30,50,60,120]){
    const ball=new THREE.Group(),track=createBallTrack(ball);
    ball.position.y=FOOTBALL_RADIUS;
    for(let tick=1;tick<=5;tick++){
      track.start(100*tick,100*tick-100,2*tick,0,tick>1,undefined,true);
      for(let j=1;j<=hz/10;j++)track.draw(undefined,j*10/hz,true);
      close(ball.position.x,tick*2);
    }
    const before=ball.quaternion.clone();
    track.start(1000,500,0,0,true,undefined,false);track.draw(undefined,1,false);
    assert.ok(ball.quaternion.equals(before));runs.push(before);
  }
  for(const rotation of runs)close(Math.abs(rotation.dot(runs[0])),1);
});

test('the kick inherits running shoulders and reaches the authored follow-through before peak extension',()=>{
  const limb=()=>({root:new THREE.Bone(),joint:new THREE.Bone(),end:new THREE.Bone()});
  const player={kickAt:200,body:new THREE.Bone(),leftArm:limb(),rightArm:limb(),rightLeg:limb()};
  const blend=createPassBlend(player);
  blend.begin(200);
  for(const t of [0,36,72,96]){
    player.body.rotation.y=1;player.rightArm.root.rotation.x=1;player.rightLeg.end.rotation.y=.32;
    blend.apply(200+t,true);
    close(player.body.rotation.y,Math.min(1,t/72));
    close(player.rightArm.root.rotation.x,Math.min(1,t/72));
    close(player.rightLeg.end.rotation.y,.32);
  }
});

test('close camera protects boots and head across orbit, elevation, touchlines and phone rotation',()=>{
  const pitch={width:2400,height:1600};
  for(const aspect of [9/19,9/16,1,16/9,19/9])for(const x of [40,1200,2360])for(const y of [40,800,1560]){
    for(const yaw of [-3,-1,0,1.56,2.4])for(const tilt of [-.45,0,.5]){
      const pose=footballCameraPose('touchline',pitch,{x,y},aspect,yaw,tilt);
      const camera=new THREE.PerspectiveCamera(pose.fov,aspect,.065,800);
      camera.position.copy(pose.position);camera.lookAt(pose.target.x,pose.target.y,pose.target.z);camera.updateMatrixWorld();
      for(const height of [.035,1.83]){
        const point=new THREE.Vector3(x/100-12,height,y/100-8).project(camera);
        assert.ok(Math.abs(point.x)<.95&&Math.abs(point.y)<.95&&Math.abs(point.z)<1);
      }
    }
  }
});

test('concourse faces inwards, and boot and ball shadows share one dynamic instanced draw',()=>{
  const scene=new THREE.Scene();
  const r={canvasMap:()=>({map:new THREE.Texture()}),geometry:g=>g,material:m=>m,
    mesh(g,m,parent){const mesh=new THREE.Mesh(g,m);parent.add(mesh);return mesh;}};
  addFootballConcourse(scene,r,48,30);
  const wall=scene.getObjectByName('Stadium concourse');
  assert.equal(wall.geometry.index.count,24);
  for(const dir of [v(1),v(-1),v(0,1),v(0,-1)]){
    const from=new THREE.Vector3(0,1.5,0);
    assert.ok(new THREE.Raycaster(from,dir).intersectObject(wall).length>0);
    from.addScaledVector(dir,60);
    assert.equal(new THREE.Raycaster(from,dir.clone().negate(),0,60).intersectObject(wall).length,0);
  }
  const ball=new THREE.Group(),leg=()=>({end:new THREE.Bone()});
  const model={group:new THREE.Group(),leftLeg:leg(),rightLeg:leg()};
  model.leftLeg.end.position.set(1,.08,4);model.rightLeg.end.position.set(3,.35,4);
  ball.position.set(2,FOOTBALL_RADIUS,4);
  const update=createGroundContact(scene,r,1),marks=scene.getObjectByName('Football ground contact');
  update([model],ball);
  assert.equal(marks.count,2);
  const m=new THREE.Matrix4();marks.getMatrixAt(1,m);
  close(m.elements[12],1);close(m.elements[14],4.052);
  model.group.visible=false;update([model],ball);assert.equal(marks.count,1);
});

function assertTracked(ball,owner,aspect,tilt,lag){
  const centre=touchlineFocus(v(),ball,owner),pitch={width:4000,height:2800};
  const pose=footballCameraPose('touchline',pitch,{x:2000+100*centre.x,y:1400+100*centre.z},aspect,.32,tilt);
  const camera=new THREE.PerspectiveCamera(pose.fov,aspect,.065,800);
  const target=v().copy(pose.target).sub(lag),position=camera.position.copy(pose.position).sub(lag);
  const original=position.clone().sub(target);
  guardTouchline(position,target,ball,aspect,pose.fov);
  close(original.distanceTo(position.clone().sub(target)),0);
  camera.lookAt(target);camera.updateMatrixWorld();
  for(const axis of ['x','y','z'])for(const sign of [-1,1]){
    const edge=ball.clone();edge[axis]+=sign*FOOTBALL_RADIUS;edge.project(camera);
    assert.ok(Math.max(Math.abs(edge.x),Math.abs(edge.y))<.95&&Math.abs(edge.z)<1);
  }
  return target;
}

test('a fast final pass tick tracks the rendered ball until the boot is close, including portrait catches',()=>{
  for(const aspect of [9/19,3/4,1,16/9])for(const hz of [20,30,60,120]){
    const ball=new THREE.Group(),receiver={group:new THREE.Group(),angle:-Math.PI/2,pace:0,phase:0,stride:0,moving:false};
    ball.position.set(-4,FOOTBALL_RADIUS,0);receiver.group.position.x=4;
    const track=createBallTrack(ball);
    track.start(100,0,0,0,false,undefined,true);track.draw(undefined,1,true);
    track.start(200,100,4,0,true,receiver,true);
    const lag=v(.5,0);
    let before=assertTracked(ball.position,undefined,aspect,.18,lag);
    for(let i=0;i<=hz/10;i++){
      track.draw(receiver,10*i/hz,true);
      const after=assertTracked(ball.position,receiver.group.position,aspect,.18,lag);
      if(i===0)close(after.distanceTo(before),0);
      if(ball.position.x<2)close(after.x,ball.position.x-.5);
      assert.ok(after.distanceTo(before)<87/hz);
      before=after;
    }
  }
});

test('a 10 m/s sprint toward a steep camera keeps the complete ball inside the final rendered frustum',()=>{
  for(const aspect of [9/19,3/4,1,16/9])for(const tilt of [-.45,0,.5]){
    const actor={group:new THREE.Group(),angle:0,pace:1,phase:0,stride:1,moving:true};
    for(let i=0;i<=60;i++){
      actor.phase=2*Math.PI*i/60;actor.group.position.z=10*i/60-5;
      const ball=bootOffset(v(),actor,true).add(actor.group.position);
      assertTracked(ball,actor.group.position,aspect,tilt,v(0,.5));
    }
  }
});
