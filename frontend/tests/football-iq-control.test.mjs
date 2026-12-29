import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {createMatchRun,createBallTrack,bootOffset,createPassBlend} from '../src/lib/mobile/football-iq-tracking.ts';
import {createFootballPlayers} from '../src/lib/football/players.ts';
import {animateFootballRig} from '../src/lib/football/player-pose.ts';
import {footballFootstep} from '../src/lib/football/motion.ts';
import {FOOTBALL_RADIUS} from '../src/lib/football/equipment.ts';

const v=(x=0,z=0)=>new THREE.Vector3(x,0,z);
const close=(a,b,tolerance=1e-8)=>assert.ok(Math.abs(a-b)<tolerance,`${a} vs ${b}`);
const rates=[20,30,50,60,90,120];

test('the run loads the plant, gains speed, holds speed then brakes into the confirmed stop',()=>{
  const path=createMatchRun(),out=v();
  path.step(v(),0,false);path.step(v(.6),100,true);
  const x=t=>path.sample(out,t).x;
  close(x(0),0);assert.ok(x(10)<x(20)-x(10));close(x(60),.18);
  close(x(100),.42);
  path.step(v(1.2),100,true);
  close(x(0),.42);close(x(10),.48);close(x(100),1.02);
  path.step(v(1.2),100,true);
  assert.ok(x(10)-x(0)>x(50)-x(40));
  close(x(60),1.2);close(x(100),1.2);
  path.step(v(.6),100,true);path.step(v(1.2),100,true);
  assert.ok(x(0)>x(30)&&x(60)>x(30));
  close(x(160),1.2);
});

test('direction changes, missed renders, a trailing diagonal, seek and pause have no residual drift',()=>{
  const goals=[v(.6),v(1.2),v(1.2,.6),v(1.8,.6),v(1.8,1.2)];
  const saved=[];
  for(const hz of rates){
    const path=createMatchRun(),out=v();
    path.step(v(),0,false);
    for(const [index,goal] of goals.entries()){
      path.step(goal,100,true);
      if(hz===20)saved.push(path.sample(out,50).clone());
      else close(saved[index].distanceTo(path.sample(out,50)),0);
      if(hz===30)continue;
      for(let j=1;j<=hz/10;j++){
        path.place(out,j*1000/hz,false);
        assert.ok(out.x<=goal.x+1e-9&&out.z<=goal.z+1e-9);
      }
    }
    const last=goals.at(-1);
    let current=path.sample(out,100).clone();
    for(let i=101;i<=240;i++){
      path.sample(out,i);
      assert.ok(out.distanceTo(current)<.007);
      assert.ok(out.distanceTo(last)<=current.distanceTo(last)+1e-10);
      current.copy(out);
    }
    close(last.distanceTo(out),0);
    path.step(v(-2,3),0,false);
    assert.deepEqual(path.sample(out,0),v(-2,3));
    path.step(v(-2,4),100,true);path.place(out,10,true);path.place(out,20,false);
    assert.deepEqual(out,v(-2,4));assert.deepEqual(path.displacement,{dx:0,dz:0});
  }
});

test('tight control meets alternating insteps, shortens the push and shields the ball from either side',()=>{
  const owner={group:new THREE.Group(),angle:0,turn:0,phase:0,stride:1,pace:1,moving:true};
  const get=(cycle,pressure=1,side=0)=>{
    owner.phase=2*Math.PI*cycle;
    return bootOffset(v(),owner,true,pressure,side);
  };
  const right=get(.435),left=get(.935);
  assert.ok(right.x>.1&&left.x<-.1);close(right.z,left.z);
  for(const pace of [.1,.45,.75,1]){
    owner.pace=pace;
    let last;
    for(let i=0;i<=400;i++){
      const p=i/400,ball=get(p);
      const nearRight=get(p,1,1),nearLeft=get(p,1,-1);
      assert.ok(nearRight.x<0&&nearLeft.x>0);
      assert.ok(ball.z<=.73);close(ball.y,FOOTBALL_RADIUS);
      for(const side of [0,Math.PI]){
        const ankle=footballFootstep(owner.phase+side,pace,1);
        if(ankle.lift<.04)assert.ok(ball.z-ankle.forward>=.207+FOOTBALL_RADIUS-.002);
      }
      if(last)assert.ok(last.distanceTo(ball)<.005);
      last=ball;
    }
  }
  assert.ok(get(.73,0).z-get(.73,1).z>.3);
  owner.turn=.16;
  const turned=get(.73,0);assert.ok(turned.z<=.73&&turned.x>get(.73,1,1).x);
  owner.turn=-.16;
  assert.ok(get(.73,0).x<turned.x);
  assert.deepEqual(bootOffset(v(),owner,false,1,-1).toArray(),[.105,FOOTBALL_RADIUS,.43]);
});

test('a fast pass is cushioned once with the boot on reception, even if the last catch paint was skipped',()=>{
  for(const hz of rates)for(const skip of [true,false]){
    const receiver={group:new THREE.Group(),angle:-Math.PI/2,stride:0,phase:0,moving:false};
    receiver.group.position.x=5;
    const ball=new THREE.Group(),track=createBallTrack(ball);
    ball.position.set(0,FOOTBALL_RADIUS,0);
    track.start(100,0,5,0,false,receiver,true);
    for(let i=1;i<=hz/10-(skip?1:0);i++)track.draw(receiver,i*10/hz,true,0,0,100+i*1000/hz);
    track.start(200,100,5,0,false,undefined,true);
    let prev=ball.position.x;
    for(let i=1;i<=hz*.4;i++){
      track.draw(receiver,Math.min(1,i*10/hz),true,1,1,200+i*1000/hz);
      assert.ok(ball.position.x>=prev-1e-10&&ball.position.x<=5-.368+1e-10);
      close(ball.position.y,FOOTBALL_RADIUS);
      prev=ball.position.x;
    }
    close(prev,5-.368);
    const fixed=ball.quaternion.clone();
    track.draw(receiver,1,true,1,-1,900);assert.ok(fixed.equals(ball.quaternion));
    track.start(1000,200,5,0,false,undefined,false);track.draw(receiver,1,false,0,0,1000);
    close(ball.position.x,5-.43);assert.ok(fixed.equals(ball.quaternion));
  }
});

test('turning out after a trap keeps the ball outside the planted foot on either side',()=>{
  for(const sign of [-1,1])for(const hz of rates){
    const owner={group:new THREE.Group(),angle:0,turn:0,phase:0,stride:0,pace:0,moving:false};
    const ball=new THREE.Group(),track=createBallTrack(ball);
    track.start(0,0,0,0,false,undefined,false);track.draw(owner,1,false);
    track.start(100,0,0,.51,false,undefined,true);
    owner.moving=true;
    for(let i=1;i<=hz/10;i++){
      const progress=i*10/hz;
      owner.angle=sign*progress*1.2;owner.stride=progress;owner.phase=.7*progress;
      track.draw(owner,progress,true,.8,.8*sign,100+progress*100);
      const radius=Math.hypot(ball.position.x,ball.position.z);
      assert.ok(radius>.40&&radius<.74);
      const along=ball.position.x*Math.sin(owner.angle)+ball.position.z*Math.cos(owner.angle);
      assert.ok(along>.4,'never cut through the standing leg');
    }
  }
});

test('release uses the nearer instep and balances over the opposite planted leg in world space',()=>{
  const make=createFootballPlayers({
    geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
    standard:(color,params)=>new THREE.MeshStandardMaterial({color,...params}),
    canvasMap:()=>({map:new THREE.Texture()}),imageMap:()=>new THREE.Texture()
  });
  for(const sign of [-1,1])for(const speed of [0,.6,1])for(const turn of [-1,0,1]){
    const model=make({id:9,kit:'home'}),pass=createPassBlend(model);
    Object.assign(model,{stride:1,pace:1,phase:Math.PI*(sign<0?1.94:.94)});
    const path=createMatchRun(),start=v(6,-8),heading=1.3;
    model.destination.copy(start).add(v(Math.sin(heading)*speed,Math.cos(heading)*speed));
    path.step(start,0,false);path.step(model.destination,100,true);
    path.place(model.group.position,100,false);
    close(model.group.position.distanceTo(model.destination),.3*speed);
    model.group.rotation.y=heading;
    animateFootballRig(model,980,true);
    const ball=model.group.localToWorld(new THREE.Vector3(sign*.105,FOOTBALL_RADIUS,.68));
    const kick=sign<0?model.leftLeg:model.rightLeg,plant=sign<0?model.rightLeg:model.leftLeg;
    pass.begin(1000,ball);model.kickAt=1000;
    path.step(model.destination,100,true);
    const strikeFoot=pass.strikeFoot(1000);
    assert.equal(strikeFoot.sign,sign);
    let support;
    for(const now of [1000,1020,1040,1060,1096]){
      path.place(model.group.position,now-1000,false);
      model.group.rotation.y=heading+turn*12*(now-1000)/1000;
      const input={...path.displacement,pressure:0,ready:0,carrying:false,strikeFoot:pass.strikeFoot(now)};
      animateFootballRig(model,now,true,input,1/60);
      pass.apply(now,true);
      const boot=kick.end.getWorldPosition(v()),other=plant.end.getWorldPosition(v());
      support??=other;
      close(support.distanceTo(other),0);
      close(other.y,.081);
      if(now===1000){
        const toe=kick.end.localToWorld(v(0,.207));
        close(toe.distanceTo(ball),FOOTBALL_RADIUS,.013);
      }
      if(now===1096){
        close(boot.y,.081+.029+.224*.6);
        assert.ok(model.body.position.x*sign<0);
      }
    }
    close(model.group.position.distanceTo(model.destination),0);
    assert.equal(pass.strikeFoot(1240),undefined);
    pass.apply(1100,false);assert.equal(pass.strikeFoot(1100),undefined);
  }
});
