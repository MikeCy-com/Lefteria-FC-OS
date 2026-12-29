import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import data from '../src/lib/football/player-mesh.json' with {type:'json'};
import * as poses from '../src/lib/football/player-pose.ts';
import {createFootballPlayerGeometry} from '../src/lib/football/players.ts';
import {fitFootballer} from '../src/lib/football/player-profiles.ts';
import {nextFootballMotion,footballFootstep} from '../src/lib/football/motion.ts';

const tau=2*Math.PI;
const point=bone=>new THREE.Vector3().setFromMatrixPosition(bone.matrixWorld);
const close=(a,b)=>assert.ok(Math.abs(a-b)<1e-8,`${a} vs ${b}`);
function athlete(id=9){
  const group=new THREE.Group();
  const bones=data.bones.map(b=>{
    const bone=new THREE.Bone();
    bone.position.fromArray(b.position);
    return bone;
  });
  data.bones.forEach((b,i)=>(b.parent<0?group:bones[b.parent]).add(bones[i]));
  const limb=i=>({root:bones[i],joint:bones[i+1],end:bones[i+2]});
  return {group,bones,identity:{kit:'home',id},body:bones[0],head:bones[1],leftArm:limb(2),rightArm:limb(5),
    leftLeg:limb(8),rightLeg:limb(11),phase:0,stride:0,pace:0,turn:0,lean:0,kickAt:-Infinity,receiveAt:-Infinity};
}
function pose(p,now=0){
  poses.animateFootballRig(p,now,true);
  p.group.updateMatrixWorld(true);
}

test('ready stance is staggered, knees loaded and hands clear of the shorts',()=>{
  const p=athlete();
  pose(p);
  assert.ok(p.body.position.y<.865);
  assert.ok(point(p.rightLeg.end).z-point(p.leftLeg.end).z>.14);
  assert.ok(point(p.rightLeg.end).x-point(p.leftLeg.end).x>.34);
  assert.ok(point(p.leftArm.end).y>.9&&point(p.rightArm.end).y>.9);
  assert.ok(Math.abs(point(p.rightArm.end).z-point(p.leftArm.end).z)>.07);
});

test('a launch drives the chest ahead of the hips and braking arrests the lean',()=>{
  const p=athlete();
  function run(distance,frames){
    for(let i=0;i<frames;i++)Object.assign(p,nextFootballMotion(p,distance,1/60,0));
    pose(p);
    return p.body.rotation.x;
  }
  const launch=run(5.5/60,5),cruise=run(5.5/60,55),brake=run(0,5);
  assert.ok(launch>cruise+.045&&cruise>brake+.12,`${launch}, ${cruise}, ${brake}`);
});

test('the heel folds up early and the sprint arm pumps past the ribs with a flexed elbow',()=>{
  const p=Object.assign(athlete(),{stride:1,pace:1,lean:.1});
  const foot=t=>footballFootstep((.29+.71*t)*tau,1,1);
  assert.ok(foot(.33).lift-foot(.67).lift>.04);
  let high=0,rear=0;
  for(let i=0;i<=120;i++){
    p.phase=tau*i/120;pose(p);
    const wrist=point(p.leftArm.end),shoulder=point(p.leftArm.root);
    high=Math.max(high,wrist.y);rear=Math.max(rear,shoulder.z-wrist.z);
    assert.ok(p.leftArm.joint.rotation.x<-.92);
  }
  assert.ok(high>1.3&&rear>.24,`${high}, ${rear}`);
});

test('the trailing fingers stay outside the hip envelope even when cutting hard in either direction',()=>{
  for(const detail of ['near','distant']){
    const p=Object.assign(athlete(),{stride:1,pace:1,lean:.1});
    const geometry=createFootballPlayerGeometry({geometry:g=>g},detail);
    const mesh=new THREE.SkinnedMesh(geometry);
    p.group.add(mesh);p.group.updateMatrixWorld(true);
    mesh.bind(new THREE.Skeleton(p.bones));fitFootballer(mesh,p.identity.id);
    const {start,count}=geometry.groups[1];
    const fingers=new Set(geometry.index.array.slice(start,start+count));
    const local=new THREE.Matrix4(),v=new THREE.Vector3();
    for(const turn of [-.16,.16])for(let i=0;i<36;i++){
      p.turn=turn;p.phase=tau*i/36;pose(p);
      local.copy(p.body.matrixWorld).invert();
      for(const index of fingers){
        mesh.getVertexPosition(index,v).applyMatrix4(local);
        assert.ok(Math.hypot(v.x,v.z*1.35)>.19,'Hand intersects the waist or shorts');
      }
    }
    mesh.skeleton.dispose();geometry.dispose();mesh.material.dispose();
  }
});

test('striking transfers weight over a fixed support boot through the follow-through',()=>{
  const p=Object.assign(athlete(),{kickAt:0,stride:1,pace:1,lean:.1});
  pose(p);
  const anchor=point(p.leftLeg.end),open=p.body.rotation.y;
  assert.ok(p.body.position.x<-.075);
  for(let ms=0;ms<=96;ms+=4){
    p.phase=ms*.012;pose(p,ms);
    close(point(p.leftLeg.end).distanceTo(anchor),0);
  }
  assert.ok(Math.abs(p.body.rotation.y-open)>.23);
  assert.ok(point(p.rightLeg.end).z>.24);
});

test('the receiver opens the instep and draws it back after first contact',()=>{
  const p=Object.assign(athlete(),{receiveAt:100});
  pose(p,100);
  const trap=point(p.rightLeg.end),height=p.body.position.y;
  pose(p,210);
  assert.ok(point(p.rightLeg.end).z<trap.z-.015);
  pose(p,320);
  assert.ok(height<p.body.position.y-.035);
});

test('gaze follows the rendered ball in player space without twisting the root or carrying state through pause',()=>{
  const p=athlete();
  p.group.position.set(1,0,2);p.group.rotation.y=Math.PI/2;
  const look=(z,active=true)=>{
    pose(p);
    poses.focusFootballPlayer(p,{x:2,y:.116,z},1/60,active);
    p.group.updateMatrixWorld(true);
    assert.ok(Math.abs(p.head.rotation.y)<=.65&&Math.abs(p.head.rotation.x)<=.3);
    return p.head.getWorldDirection(new THREE.Vector3());
  };
  const right=look(1);
  assert.ok(right.z<-.24&&right.y<-.23);
  const turning=look(3);
  assert.ok(turning.z<0&&turning.z>right.z);
  for(let i=0;i<20;i++)look(3);
  assert.ok(look(3).z>.24);
  close(look(1,false).distanceTo(look(3,false)),0);
  close(look(1).distanceTo(right),0);
  assert.deepEqual(p.group.position.toArray(),[1,0,2]);
  close(p.group.rotation.y,Math.PI/2);
});

test('a runner checks upfield as the touch rolls out and settles back to the ball at every frame rate',()=>{
  function sample(hz){
    const p=Object.assign(athlete(),{stride:1,pace:1,lean:.1});
    const hold=z=>{
      for(let i=0;i<hz/5;i++){
        pose(p);
        poses.focusFootballPlayer(p,{x:.1,y:.116,z},1/hz,true);
      }
      return p.head.getWorldDirection(new THREE.Vector3()).y;
    };
    const contact=hold(.43),scan=hold(1),next=hold(.555);
    assert.ok(scan>contact+.2&&scan>next+.2);
    return [contact,scan,next];
  }
  const high=sample(120);
  for(const hz of [20,30,60])sample(hz).forEach((value,i)=>close(value,high[i]));
});
