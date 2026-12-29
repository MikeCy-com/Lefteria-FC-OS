import test from 'node:test';
import assert from 'node:assert/strict';
import {
  FOOTBALL_KICK_MS,FOOTBALL_RECEIVE_MS,footballContactPose,footballFootstep,
  footballStrideLength,nextFootballMotion,
} from '../src/lib/football/motion.ts';

const tau=2*Math.PI;
const rest=()=>({phase:1.6,stride:0,pace:0,lean:0,turn:0});
function close(a,b,tolerance=1e-9){
  assert.ok(Math.abs(a-b)<tolerance,`Expected ${b}, received ${a}`);
}

test('acceleration, braking and changes of direction agree across frame rates',()=>{
  function sample(hz){
    let motion=rest();
    const samples=[];
    for(const [seconds,speed,turnRate] of [[.2,5.5,2.4],[.3,2.3,-1.7],[.1,0,0],[.5,4.2,1.3]]){
      const start=motion.phase;
      for(let n=0;n<Math.round(seconds*hz);n++){
        motion=nextFootballMotion(motion,speed/hz,1/hz,turnRate/hz);
      }
      if(!speed)assert.equal(motion.phase,start);
      samples.push(motion);
    }
    return samples;
  }
  const reference=sample(120);
  for(const hz of [20,30,60]){
    sample(hz).forEach((motion,i)=>{
      for(const field of Object.keys(motion))close(motion[field],reference[i][field]);
    });
  }
});

test('a slight correction cannot start a full running pose',()=>{
  let motion=rest();
  for(let n=0;n<60;n++)motion=nextFootballMotion(motion,.04/60,1/60,0);
  assert.ok(motion.phase>rest().phase && motion.stride<.03);
  const stopped=nextFootballMotion(motion,0,1/60,0);
  assert.equal(stopped.phase,motion.phase);
  assert.ok(stopped.stride<=motion.stride);
});

test('boot velocity matches the moving body at both ends of each planted stance',()=>{
  const epsilon=1e-5;
  for(const pace of [0,.2,.4,.6,.8,1]){
    const length=footballStrideLength(pace);
    const at=value=>footballFootstep(value*tau,pace,1);
    for(const edge of [0,.56-pace*.27]){
      const before=at(edge-epsilon),now=at(edge),after=at(edge+epsilon);
      for(const field of ['forward','lift','toe']){
        const expected=field==='forward'?-length:0;
        close((now[field]-before[field])/epsilon,expected,.0002);
        close((after[field]-now[field])/epsilon,expected,.0002);
      }
    }
  }
});

test('the ankle stays within reach and rolls from toe-off into a heel-first landing',()=>{
  for(let n=0;n<=100;n++){
    const pace=n/100,stance=.56-pace*.27;
    const foot=t=>footballFootstep(t*tau,pace,1);
    for(let i=0;i<400;i++){
      const point=foot(i/400);
      const reach=i/400<stance ? .379 : .403;
      assert.ok(Math.abs(point.forward)<=reach);
      assert.ok(point.lift>=0 && point.lift<=.19);
      assert.ok(point.toe>=-.09 && point.toe<=.21);
    }
    assert.ok(foot(stance+.28*(1-stance)).toe>0);
    assert.ok(foot(stance+.77*(1-stance)).toe<0);
  }
});

test('contact is immediate but enters and leaves the follow-through at zero velocity',()=>{
  const epsilon=1e-5;
  const sample=t=>footballContactPose(t*FOOTBALL_KICK_MS,t*FOOTBALL_RECEIVE_MS);
  for(const field of ['kick','follow','receive']){
    close((sample(epsilon)[field]-sample(0)[field])/epsilon,0,.0003);
    close((sample(1)[field]-sample(1-epsilon)[field])/epsilon,0,.0003);
  }
  const peak=sample(.4);
  assert.ok(peak.kick>0 && peak.follow>.5 && peak.follow<=.64);
  assert.deepEqual(sample(1),{kick:0,follow:0,receive:0});
});
