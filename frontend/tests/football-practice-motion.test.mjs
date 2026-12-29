import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {createFootballPlayers,poseFootballPlayerMotion} from '../src/lib/football/players.ts';
import {animateFootballRig} from '../src/lib/football/player-pose.ts';

const make=createFootballPlayers({
  geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
  standard:(color,params)=>new THREE.MeshStandardMaterial({color,...params}),
  canvasMap:()=>({map:new THREE.Texture()}),imageMap:()=>new THREE.Texture()
});
const athlete=()=>Object.assign(make({id:9,kit:'home'}),{phase:0,angle:0});
const point=bone=>bone.getWorldPosition(new THREE.Vector3());
const close=(a,b)=>assert.ok(Math.abs(a-b)<1e-8,`${a} vs ${b}`);
const step=(speed,hz)=>({dx:0,dz:speed/hz,pressure:0,ready:0,carrying:true});

function stride(speed,hz=60,control=false){
  const p=athlete(),work={...step(speed,hz),control};
  for(let i=0;i<hz;i++)poseFootballPlayerMotion(p,i*1000/hz,1/hz,true,work.dz,0,work);
  const phase=p.phase;
  let high=0,pitch=0,drive=0;
  for(let i=0;i<96;i++){
    p.phase=i*Math.PI/48;animateFootballRig(p,1000,true,work,0);
    high=Math.max(high,point(p.leftLeg.end).y-.081);
    pitch+=p.body.rotation.x/96;
    drive=Math.max(drive,Math.abs(p.leftArm.root.rotation.x));
  }
  return {high,pitch,drive,phase};
}

test('walk, jog, run and sprint use progressively higher heels and stronger shoulder drive at real travel speeds',()=>{
  const [walk,jog,run,sprint]=[1.55,3.15,5.1,7.5].map(speed=>stride(speed));
  assert.ok(walk.high<.08&&walk.pitch<.15);
  assert.ok(sprint.high>run.high+.04&&sprint.pitch>run.pitch+.035);
  for(const [a,b] of [[walk,jog],[jog,run],[run,sprint]]){
    assert.ok(a.high<b.high&&a.pitch<b.pitch&&a.drive<b.drive);
  }
  for(const hz of [20,30,120]){
    const result=stride(7.5,hz);
    for(const key of Object.keys(sprint))close(result[key],sprint[key]);
  }
});

test('tight control gathers the recovery foot without changing the distance clock',()=>{
  const run=stride(4.3),control=stride(4.3,60,true);
  close(run.phase,control.phase);assert.ok(control.high<run.high-.045);
  assert.ok(control.drive<run.drive-.1);
});

function strike(kind,sign){
  const p=athlete();p.kickAt=100;
  const boot={sign,reach:.125,width:.125,plantX:-sign*.2,plantZ:.033};
  const work={...step(0,60),strike:kind,strikeFoot:boot};
  const kicking=sign<0?p.leftLeg:p.rightLeg,support=sign<0?p.rightLeg:p.leftLeg;
  for(let ms=0;ms<=96;ms+=4){
    animateFootballRig(p,100+ms,true,work,1/60);
    const plant=point(support.end),toe=point(kicking.end);
    close(plant.x,boot.plantX);close(plant.z,boot.plantZ);close(plant.y,.081);
    if(ms===0){close(toe.z,boot.reach);close(toe.x,sign*boot.width);close(toe.y,.11);}
    for(const leg of [support,kicking])assert.ok(leg.joint.rotation.x>.19&&leg.joint.rotation.x<2.35);
  }
  return {boot:point(kicking.end),pitch:p.body.rotation.x,arm:Math.abs((sign<0?p.rightArm:p.leftArm).root.rotation.z)};
}

test('a lofted cross opens the torso and a driven shot follows through over the ball from either boot',()=>{
  for(const side of [-1,1]){
    const pass=strike('pass',side),cross=strike('cross',side),shot=strike('shot',side);
    assert.ok(cross.boot.y>pass.boot.y+.07&&cross.pitch<pass.pitch-.05);
    assert.ok(shot.boot.z>pass.boot.z+.06&&shot.pitch>pass.pitch+.14);
    assert.ok(cross.arm>pass.arm+.09&&shot.arm>pass.arm+.09);
  }
});

test('a directed touch guides the instep after contact, with no residual body turn on pause',()=>{
  const p=athlete();p.receiveAt=100;
  function touch(side,now,active=true){
    animateFootballRig(p,now,active,{...step(0,60),firstTouchSide:side},1/60);
    return {ankle:point(p.rightLeg.end),turn:p.body.rotation.y};
  }
  close(touch(-1,100).ankle.distanceTo(touch(1,100).ankle),0);
  const a=touch(-1,210),b=touch(1,210);
  assert.ok(b.ankle.x>a.ankle.x+.09&&b.turn>a.turn+.18);
  close(touch(-1,320).ankle.distanceTo(touch(1,320).ankle),0);
  close(touch(-1,210,false).turn,touch(1,210,false).turn);
});

test('a frozen replay rebuilds the same movement after a turn, a different gait or reverse seek',()=>{
  const p=Object.assign(athlete(),{speed:7.5,stride:1,pace:1,lean:.1,phase:2.9});
  const draw=(dx,dz,control=false,exactDirection=true)=>{
    animateFootballRig(p,1500,true,{...step(0,60),dx,dz,carrying:false,control,exactDirection},exactDirection?0:.05);
    p.group.updateMatrixWorld(true);p.mesh.skeleton.update();
    return p.mesh.skeleton.boneMatrices.slice();
  };
  const straight=draw(0,.375);
  draw(-.375,0,false,false);
  const lateral=draw(.375,0);
  assert.notDeepEqual(straight,lateral);
  assert.deepEqual(draw(0,.375),straight);
  assert.deepEqual(draw(.375,0),lateral);
  p.speed=4.2;
  assert.notDeepEqual(draw(0,.21),straight);
  p.speed=7.5;
  assert.deepEqual(draw(0,.375),straight);
});
