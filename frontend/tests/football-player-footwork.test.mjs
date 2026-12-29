import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {createFootballPlayers,poseFootballPlayerMotion} from '../src/lib/football/players.ts';
import {animateFootballRig} from '../src/lib/football/player-pose.ts';
import {footballFootstep,footballStrideLength} from '../src/lib/football/motion.ts';

// Real shared skeleton and boot transforms, with only the GPU surfaces inert.
const make=createFootballPlayers({
  geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
  standard:(color,params)=>new THREE.MeshStandardMaterial({color,...params}),
  canvasMap:()=>({map:new THREE.Texture()}),imageMap:()=>new THREE.Texture()
});
const player=(id=9)=>Object.assign(make({id,kit:'home'}),{phase:0,angle:0});
const tau=2*Math.PI;
const point=bone=>new THREE.Vector3().setFromMatrixPosition(bone.matrixWorld);
const near=(a,b,tolerance=1e-8)=>assert.ok(Math.abs(a-b)<tolerance,`${a} vs ${b}`);
const state=(dx,dz,extra={})=>({dx,dz,ready:0,pressure:0,carrying:false,...extra});
function pose(model,footwork,phase=model.phase,now=1000){
  model.phase=phase;
  animateFootballRig(model,now,true,footwork,1/60);
  model.group.updateMatrixWorld(true);
  return [point(model.leftLeg.end),point(model.rightLeg.end)];
}
function moving(id=9){
  return Object.assign(player(id),{stride:1,pace:1,lean:.1});
}

test('the jockey plant cancels lateral travel in local coordinates and a backpedal plants in reverse',()=>{
  const length=footballStrideLength(1);
  for(const sign of [-1,1]){
    const p=moving(),step=state(sign*.04,0,{pressure:.9,ready:1});
    const phase=tau*.145/1.75;
    const [a]=pose(p,step,phase),[b]=pose(p,step,phase+.04/length*tau);
    near(b.x-a.x,-sign*.04);near(b.z,a.z);
    near(a.y,.081);near(b.y,.081);
    const turned=Object.assign(moving(),{angle:Math.PI/2});
    const [rotated]=pose(turned,state(0,-sign*.04,{pressure:.9,ready:1}),phase);
    near(rotated.x,a.x);near(rotated.y,a.y);near(rotated.z,a.z);
  }
  const p=moving(),back=state(0,-.04),[a]=pose(p,back,0),[b]=pose(p,back,.04/length*tau);
  near(b.z-a.z,.04);near(a.y,.081);near(b.y,.081);
});

test('from diagonal recovery to a hard cut the feet stay apart and the studs clear the grass',()=>{
  for(const [x,z] of [[0,1],[1,1],[1,0],[1,-1],[0,-1]])for(const sign of [-1,1]){
    const model=Object.assign(moving(),{turn:sign*.16});
    const stance=state(x*sign,z,{pressure:1,ready:1});
    for(let i=0;i<320;i++){
      const [a,b]=pose(model,stance,tau*i/80);
      assert.ok(b.x-a.x>.115&&b.x-a.x<.87,`Ankle separation ${b.x-a.x}`);
      for(const leg of [model.leftLeg,model.rightLeg]){
        assert.ok(leg.joint.rotation.x>.19&&leg.joint.rotation.x<2.35);
        for(const z of [-.027,.14]){
          const stud=new THREE.Vector3(.034,-.08,z).applyMatrix4(leg.end.matrixWorld);
          assert.ok(stud.y>=0&&stud.y<.37,`Stud height ${stud.y}`);
        }
      }
    }
  }
});

test('a hard turn loads the outside foot and leans into the new direction, while support players set half-open',()=>{
  for(const sign of [-1,1]){
    const p=Object.assign(moving(),{turn:sign*.16});
    const plantPhase=sign>0?.145:.645;
    const [left,right]=pose(p,state(sign,0,{carrying:true}),plantPhase*tau);
    const outside=sign>0?left:right;
    near(outside.y,.081);
    assert.ok(outside.x*sign<-.20);
    assert.ok(p.body.rotation.z*sign<-.20);
    assert.ok(p.body.position.y<.8);
    const waiting=player(sign>0?9:10);
    const [l,r]=pose(waiting,state(0,0,{ready:1,pressure:.8}));
    assert.ok((r.z-l.z)*sign>.15,'The nearer foot is advanced');
    assert.ok(r.x-l.x>.44&&waiting.body.position.y<.83);
    assert.deepEqual(waiting.group.position.toArray(),[0,0,0]);
  }
});

test('the carrier shields on the challenged side, with a higher heel and unchanged dribble contacts',()=>{
  for(const sign of [-1,1]){
    const p=moving(),stance=state(0,.08,{carrying:true,pressure:1,pressureSide:sign});
    let high=0;
    for(let i=0;i<=120;i++){
      const phase=tau*i/120,feet=pose(p,stance,phase);
      const hand=point(sign>0?p.rightArm.end:p.leftArm.end);
      assert.ok(hand.x*sign>.44,`Shielding reach ${hand.x}`);
      for(const index of [0,1]){
        const reference=footballFootstep(phase+index*Math.PI,1,1);
        near(feet[index].z,reference.forward);
        if(reference.lift<.04)near(feet[index].y,.081+reference.lift);
        high=Math.max(high,feet[index].y);
      }
    }
    assert.ok(high>.315);
  }
});

test('ball release and reception override turning, pressure, and shielding without moving either root',()=>{
  for(const event of ['kickAt','receiveAt']){
    const actor=moving(),plain=moving();
    actor[event]=plain[event]=1000;
    const pressure=state(1,0,{ready:1,pressure:1,pressureSide:1,carrying:event==='receiveAt'});
    for(const now of event==='kickAt'?[1000,1048,1096]:[1000]){
      const [a,b]=pose(actor,pressure,2.1,now),[l,r]=pose(plain,undefined,2.1,now);
      near(a.distanceTo(l),0);near(b.distanceTo(r),0);
      near(actor.body.position.distanceTo(plain.body.position),0);
      near(point(actor.rightArm.end).distanceTo(point(plain.rightArm.end)),0);
    }
  }
});

test('launch, sprint, brake and a direction switch are consistent across display rates and settle on pause',()=>{
  function exercise(hz){
    const p=player(),seconds=1/hz;
    let now=0;
    function segment(dx,dz,duration){
      const input=state(dx/hz,dz/hz,{ready:.6,pressure:.65});
      for(let i=0;i<hz*duration;i++){
        now+=seconds*1000;
        poseFootballPlayerMotion(p,now,seconds,true,Math.hypot(input.dx,input.dz),0,input);
      }
      p.group.updateMatrixWorld(true);
      return p.body.rotation.x;
    }
    const start=segment(0,5.5,.1),run=segment(0,5.5,.6);
    segment(-2,0,.2);
    const switched=point(p.leftLeg.end);
    const brake=segment(0,0,.1);
    assert.ok(start>run+.085&&run>brake+.12,`${start} → ${run} → ${brake}`);
    const phase=p.phase;
    poseFootballPlayerMotion(p,now,seconds,false,.25,.16,state(1,0,{ready:1,pressure:1}));
    p.group.updateMatrixWorld(true);
    const paused=point(p.leftLeg.end);
    poseFootballPlayerMotion(p,now+300,seconds,false,0,0);
    p.group.updateMatrixWorld(true);
    near(point(p.leftLeg.end).distanceTo(paused),0);near(p.phase,phase);
    assert.deepEqual(p.group.position.toArray(),[0,0,0]);
    return [start,run,...switched.toArray(),brake];
  }
  const expected=exercise(30);
  for(const hz of [60,120])exercise(hz).forEach((value,i)=>near(value,expected[i]));
});
