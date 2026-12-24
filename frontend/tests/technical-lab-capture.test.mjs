import test from 'node:test';
import assert from 'node:assert/strict';
import {measureTechnicalFixture,technicalLabFixtureProtocol} from '../src/lib/football/technical-lab-capture.ts';

const point=(x,y,visibility=1,presence=1)=>({x,y,visibility,presence});
function syntheticPose(){
  const pose=Array.from({length:33},()=>point(.5,.5));
  pose[11]=point(.25,.05);pose[23]=point(.25,.25);pose[25]=point(.5,.5);pose[27]=point(.75,.25);
  pose[12]=point(.55,.05);pose[24]=point(.55,.25);pose[26]=point(.55,.5);pose[28]=point(.55,.75);
  return pose;
}
function fixture(){
  return {source:'synthetic-fixture',protocol:technicalLabFixtureProtocol.id,width:1000,height:500,
    frames:Array.from({length:7},(_,i)=>({timestampMs:i*100,detections:[syntheticPose()]}))};
}
test('image aspect correction and both sides use actual pixel-space angles, without rating or mutation',()=>{
  const input=fixture(),before=structuredClone(input),result=measureTechnicalFixture(input);
  assert.equal(result.status,'measured');
  assert.equal(result.frames,7);assert.equal(result.durationMs,600);
  assert.ok(Math.abs(result.measurements.leftKnee.medianDegrees-126.86989764584402)<1e-8);
  assert.equal(result.measurements.rightKnee.medianDegrees,180);
  assert.deepEqual(Object.keys(result.measurements),['leftKnee','rightKnee','leftHip','rightHip']);
  for(const m of Object.values(result.measurements)){assert.equal(m.usable,7);assert.equal(m.total,7);}
  assert.deepEqual(input,before);
  assert.doesNotMatch(JSON.stringify(result),/score|rating|grade|player|talent/iu);
});
test('off-screen, absent, or low-presence detections are unknown, not interpolated',()=>{
  const input=fixture();
  input.frames[0].detections=[];
  input.frames[1].detections[0][27]=point(1.05,.25);
  let result=measureTechnicalFixture(input);
  assert.equal(result.status,'measured');assert.equal(result.measurements.leftKnee.usable,5);
  assert.equal(result.measurements.rightKnee.usable,6);assert.equal(result.measurements.leftKnee.total,7);
  input.frames[2].detections[0][27].presence=.79;
  assert.deepEqual(measureTechnicalFixture(input),{status:'insufficient_evidence'});
});
test('multiple people never produce a best-person measurement',()=>{
  const input=fixture();input.frames[3].detections.push(syntheticPose());
  assert.deepEqual(measureTechnicalFixture(input),{status:'multiple_detections'});
});
test('reject real-source labels, malformed dimensions, invalid landmark structures and irregular chronology',()=>{
  for(const mutate of [
    x=>x.source='camera',x=>x.protocol='other',x=>x.width=0,x=>x.height=Infinity,
    x=>x.frames[0].timestampMs=1,x=>x.frames[2].timestampMs=100,
    x=>x.frames[6].timestampMs=15001,x=>x.frames[3].timestampMs=550,
    x=>x.frames[0].detections[0].pop(),x=>delete x.frames[0].detections[0][25],x=>x.frames[0].detections[0][25].visibility=NaN,
    x=>x.frames[0].detections[0][25].presence=1.1,x=>x.frames[0].detections[0][25].x=Infinity
  ]){
    const input=fixture();mutate(input);
    assert.deepEqual(measureTechnicalFixture(input),{status:'invalid_fixture'},String(mutate));
  }
  assert.deepEqual(measureTechnicalFixture(null),{status:'invalid_fixture'});
});
test('too-short or entirely absent observations cannot produce a measurement',()=>{
  const input=fixture();input.frames=input.frames.slice(0,5);
  assert.deepEqual(measureTechnicalFixture(input),{status:'insufficient_evidence'});
  const absent=fixture();for(const f of absent.frames)f.detections=[];
  assert.deepEqual(measureTechnicalFixture(absent),{status:'insufficient_evidence'});
});
