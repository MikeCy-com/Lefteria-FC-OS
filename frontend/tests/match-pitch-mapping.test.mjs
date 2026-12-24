import test from 'node:test';
import assert from 'node:assert/strict';
import {calibratePitch,projectPitchPoint,emptyPitchMapping,applyPitchPick,mappedPitchEvent} from '../src/lib/football/match-pitch-mapping.ts';
const forward=(x,y)=>({x:(.1+.8*x+.05*y)/(1+.5*y),y:(.15+.65*y)/(1+.5*y)});
const corners=[forward(0,0),forward(1,0),forward(1,1),forward(0,1)];
const near=(actual,x,y)=>{assert.ok(actual);assert.ok(Math.abs(actual.x-x)<1e-7);assert.ok(Math.abs(actual.y-y)<1e-7);};
test('manual projective mapping recovers normalized ground positions through perspective',()=>{
  const before=structuredClone(corners),calibration=calibratePitch(corners);
  assert.ok(calibration);
  near(projectPitchPoint(calibration,forward(.25,.8)),.25,.8);
  near(projectPitchPoint(calibration,corners[2]),1,1);
  assert.equal(projectPitchPoint(calibration,{x:.99,y:.99}),null);
  assert.deepEqual(corners,before);
});
test('calibration refuses crossed, duplicate, nearly flat and incomplete corners',()=>{
  for(const points of [[corners[0],corners[2],corners[1],corners[3]],[corners[0],corners[0],corners[2],corners[3]],
    [{x:.1,y:.1},{x:.9,y:.1},{x:.9,y:.1001},{x:.1,y:.1001}],corners.slice(0,3),
    [{x:NaN,y:0},...corners.slice(1)],[{x:2,y:0},...corners.slice(1)]]){
    assert.equal(calibratePitch(points),null);
  }
  const reversed=[corners[1],corners[0],corners[3],corners[2]];
  const calibration=calibratePitch(reversed);assert.ok(calibration);
  near(projectPitchPoint(calibration,forward(.25,.8)),.75,.8);
});
test('event draft requires calibrated corners and ground origin, and resets stale targets',()=>{
  let draft=emptyPitchMapping();
  assert.equal(applyPitchPick(draft,'origin',forward(.2,.3)),null);
  for(const corner of corners)draft=applyPitchPick(draft,'corner',corner);
  assert.ok(draft);assert.equal(applyPitchPick(draft,'corner',forward(.5,.5)),null);
  assert.equal(applyPitchPick(draft,'target',forward(.2,.3)),null);
  assert.equal(applyPitchPick(draft,'origin',{x:.99,y:.99}),null);
  const before=structuredClone(draft);
  const withOrigin=applyPitchPick(draft,'origin',forward(.2,.3));
  assert.deepEqual(draft,before);
  const both=applyPitchPick(withOrigin,'target',forward(.7,.6));
  const mapped=mappedPitchEvent(both);near(mapped.origin,.2,.3);near(mapped.target,.7,.6);
  assert.equal(applyPitchPick(both,'origin',forward(.4,.4)).target,null);
  assert.equal(mappedPitchEvent(emptyPitchMapping()),null);
});
