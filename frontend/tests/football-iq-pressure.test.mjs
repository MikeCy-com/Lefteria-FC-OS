import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import data from '../src/lib/football/player-mesh.json' with {type:'json'};
import {poseFootballPlayerMotion} from '../src/lib/football/players.ts';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';
import {scenarioToWorld} from '../src/lib/mobile/football-iq-input.ts';
import {createFootballPressure} from '../src/lib/mobile/football-iq-pressure.ts';
import {bootOffset,turnFootballer} from '../src/lib/mobile/football-iq-tracking.ts';

const point=(x,z)=>({x,z});
const close=(a,b)=>assert.ok(Math.abs(a-b)<1e-8,`${a} vs ${b}`);
const difference=(a,b)=>Math.atan2(Math.sin(a-b),Math.cos(a-b));
function athlete(id,attacker,x,z){
  return {actor:{id,attacker},group:{position:point(x,z)},angle:0,targetAngle:0,kickAt:-Infinity,receiveAt:-Infinity};
}
const setup=(...players)=>createFootballPressure(new Map(players.map(p=>[p.actor.id,p])));
const wait=tick=>({tick,action:'wait',x:0,y:0,target:0});

function rig(id,attacker){
  const group=new THREE.Group(),bones=data.bones.map(b=>{
    const bone=new THREE.Bone();bone.position.fromArray(b.position);return bone;
  });
  data.bones.forEach((b,i)=>(b.parent<0?group:bones[b.parent]).add(bones[i]));
  const limb=i=>({root:bones[i],joint:bones[i+1],end:bones[i+2]});
  return {...athlete(id,attacker,0,0),identity:{id,kit:attacker?'home':'away'},group,body:bones[0],head:bones[1],
    leftArm:limb(2),rightArm:limb(5),leftLeg:limb(8),rightLeg:limb(11),phase:0,stride:0,pace:0,turn:0,lean:0};
}

test('only the actual Rule V1 presser steps, then sets when blocked, with no change to replay or positions',()=>{
  const scenario={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,pressure_speed:20,
    ball_speed:400,contact_radius:40,initial_carrier:1,actors:[
      {id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},
      {id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:480,y:800}},
      {id:5,attacker:false,start:{x:300,y:620}}]};
  const commands=Array.from({length:7},(_,i)=>wait(i+1));
  const replay=replayPassing(scenario,commands),before=structuredClone(replay);
  const models=new Map(scenario.actors.map(actor=>{
    const {x,z}=scenarioToWorld(actor.start,scenario);
    return [actor.id,athlete(actor.id,actor.attacker,x,z)];
  }));
  const {pressure}=createFootballPressure(models);
  for(const frame of replay.frames.slice(1)){
    const ball=scenarioToWorld(frame.ball,scenario);
    for(const {id,position} of frame.actors){
      const p=models.get(id),from=p.group.position,to=scenarioToWorld(position,scenario);
      p.group.position=to;p.targetAngle=Math.atan2(ball.x-to.x,ball.z-to.z);
      const prior=structuredClone(p);
      const {footwork,heading}=pressure(p,ball,frame.carrier,to.x-from.x,to.z-from.z,frame.tick*100,.05,true);
      assert.deepEqual(p,prior);
      const pressing=id===4&&frame.tick<=5;
      close(footwork.dx,pressing?-.2:0);close(footwork.dz,0);
      if(id===4||id===5){
        assert.ok(footwork.pressure>.6&&footwork.ready>.7);
        assert.equal(Math.sign(difference(heading,p.targetAngle)),id===4?1:-1);
      }
    }
  }
  assert.deepEqual(replay,before);
  assert.deepEqual(replay,replayPassing(scenario,commands));
});

test('a defender closes along the run, then opens toward a crossing ball while a support player shows a shoulder',()=>{
  const back=athlete(4,false,0,0),support=athlete(3,true,0,0);
  const {pressure}=setup(back,support);
  const chase=pressure(back,point(1,8),1,0,.2,0,.04,true);
  const cut=pressure(back,point(1,0),null,0,.2,40,.04,true);
  assert.ok(chase.heading<.1&&cut.heading>1);
  assert.ok(chase.footwork.pressure<cut.footwork.pressure);
  close(cut.footwork.dz,.2);close(cut.footwork.dx,0);
  const receive=pressure(support,point(0,3),1,0,0,40,.04,true);
  assert.ok(receive.heading<-.3&&receive.footwork.ready>.75);
  close(receive.footwork.pressure,0);
});

test('carrier shielding uses the closest opponent in local space and ignores nearby teammates',()=>{
  const p=athlete(1,true,2,2),mate=athlete(2,true,2,2.1);
  const right=athlete(4,false,2,1.15),left=athlete(5,false,2,3.8);
  p.targetAngle=p.angle=Math.PI/2;
  const {pressure,resetPressure}=setup(mate,left,p,right);
  const sample=()=>pressure(p,point(2.4,2),1,.08,.02,500,1/60,true);
  let pose=sample();
  close(pose.heading,p.targetAngle);close(pose.pressureSide,1);
  close(pose.footwork.pressureSide,pose.pressureSide);
  close(pose.footwork.pressure,1);close(pose.footwork.ready,0);
  assert.equal(pose.footwork.carrying,true);
  right.group.position=point(2,-4);
  pose=sample();
  assert.ok(pose.pressureSide>0&&pose.pressureSide<1,'No sudden flip on a change of marker');
  resetPressure();assert.ok(sample().pressureSide<-.4);
  left.group.position=point(3,2);
  resetPressure();close(sample().pressureSide,0);
  left.group.position=point(2,6);
  resetPressure();close(sample().footwork.pressure,0);
});

test('a set defender lowers and widens the stance without moving either grounded boot off the pitch',()=>{
  const p=rig(4,false),{pressure,resetPressure}=setup(p);
  function stance(range){
    resetPressure();
    const {heading,footwork}=pressure(p,point(0,range),1,0,0,0,1/60,true);
    p.angle=p.group.rotation.y=heading;
    poseFootballPlayerMotion(p,0,1/60,true,0,0,footwork);
    const left=p.leftLeg.end.getWorldPosition(new THREE.Vector3());
    const right=p.rightLeg.end.getWorldPosition(new THREE.Vector3());
    close(left.y,.081);close(right.y,.081);
    return {height:p.body.position.y,width:left.distanceTo(right),lead:left.z-right.z};
  }
  const far=stance(10),closeDown=stance(1);
  assert.ok(closeDown.height<far.height-.03);
  assert.ok(closeDown.width>far.width+.06&&closeDown.lead>.15);
  close(p.group.position.length(),0);close(p.phase,0);
});

test('the shielding arm and live boot offset respond on opposite sides of the same challenge',()=>{
  function draw(side){
    const p=Object.assign(rig(1,true),{phase:4,stride:1,pace:.9,lean:.09});
    const back=athlete(4,false,.8*side,0);
    const {pressure}=setup(p,back);
    const {pressureSide,footwork}=pressure(p,point(.1,.6),1,0,.08,0,1/60,true);
    poseFootballPlayerMotion(p,0,1/60,true,.08,0,footwork);
    const arm=side>0?p.rightArm:p.leftArm;
    assert.ok(arm.root.rotation.z*side>1);
    return bootOffset(new THREE.Vector3(),p,true,footwork.pressure,pressureSide);
  }
  const right=draw(1),left=draw(-1);
  assert.ok(left.x>right.x+.18);
  close(left.y,right.y);close(left.z,right.z);
});

test('kick and receive exclude pressure, then recover smoothly at 20, 30, 60 and 120 Hz',()=>{
  for(const event of ['kickAt','receiveAt']){
    const samples=[];
    for(const hz of [20,30,60,120]){
      const p=athlete(1,true,0,0),back=athlete(4,false,.8,0);
      const {pressure,pressurePending}=setup(p,back);
      const receiving=event==='receiveAt',end=receiving?320:340;
      p[event]=100;
      const sample=now=>pressure(p,point(.8,0),receiving?1:2,receiving?2/hz:0,0,now,1/hz,true);
      for(const now of [receiving?0:100,100,end-1]){
        const held=sample(now);
        close(held.heading,0);close(held.footwork.ready,0);
        close(held.footwork.pressure,0);close(held.pressureSide,0);
      }
      let value;
      for(let i=1;i<=hz/10;i++){
        const result=sample(end-1+i*1000/hz);
        value=receiving?result.pressureSide:result.footwork.ready;
        if(i===1)assert.ok(value>0&&value<.61,'No snap out of contact');
      }
      assert.ok(pressurePending(p));
      samples.push(value);
    }
    for(const v of samples)close(v,samples[0]);
  }
});

test('heading settles at the presented angle, including a ball directly under the boots',()=>{
  const p=athlete(5,false,0,0);
  const {pressure,pressurePending}=setup(p);
  for(const ball of [point(.6,1),point(0,0)]){
    for(let i=0;i<120;i++){
      const {heading}=pressure(p,ball,1,0,0,i*1000/60,1/60,true);
      p.angle=turnFootballer(p.angle,heading,1/60);
    }
    assert.equal(pressurePending(p),false);
  }
});

test('pause, seeks and reduced motion drop the last opponent and the off-ball angle',()=>{
  const p=athlete(4,false,0,0),other=athlete(1,true,.8,0);
  const {pressure,pressurePending,resetPressure}=setup(p,other);
  const ball=point(.8,0);
  pressure(p,ball,1,.08,.02,0,1/60,true);
  assert.ok(pressurePending(p));
  const frozen=pressure(p,ball,1,3,7,500,1/60,false);
  assert.equal(pressurePending(p),false);
  close(frozen.heading,p.targetAngle);close(frozen.pressureSide,0);
  for(const field of ['dx','dz','pressure','ready'])close(frozen.footwork[field],0);
  pressure(p,ball,1,0,0,0,1/60,true);
  resetPressure();assert.equal(pressurePending(p),false);
  const fresh=pressure(p,point(0,18),1,0,0,1000,1/60,true);
  close(fresh.footwork.pressure,0);
});
