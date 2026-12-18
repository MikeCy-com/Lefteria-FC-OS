import test from 'node:test';
import assert from 'node:assert/strict';
import {PerspectiveCamera, Vector3} from 'three';
import {BROADCAST_SAFE_NDC, solveBroadcastFraming} from '../src/lib/mobile/football-iq-broadcast-framing.ts';
import {footballSegmentProgress, FOOTBALL_SEGMENT_MS} from '../src/lib/football/motion.ts';

const pitch={width:6000,height:4000},aspect=334/514,budget=7;
const frontClip=.065,backClip=800,stepMs=20;
const vector=p=>new Vector3(p.x,p.y,p.z);

// A flight-only presentation fixture, not a rendered scene or input replay.
// Project all eight corners of the occupied ball proxy with Three's matrices.
function projectedExtent(position,target,fov,point){
  const camera=new PerspectiveCamera(fov,aspect,frontClip,backClip);
  camera.position.copy(position);camera.lookAt(target);camera.updateMatrixWorld();
  const x=(point.x-pitch.width/2)/100,z=(point.y-pitch.height/2)/100;
  let extent=0;
  for(const dx of [-.12,.12])for(const dz of [-.12,.12])for(const y of [0,.236]){
    const p=new Vector3(x+dx,y,z+dz);
    const depth=-p.clone().applyMatrix4(camera.matrixWorldInverse).z;
    assert.ok(depth>frontClip&&depth<backClip,'Sample stays inside the depth range');
    const ndc=p.project(camera);
    extent=Math.max(extent,Math.abs(ndc.x),Math.abs(ndc.y));
  }
  return extent;
}

test('safe desired poses do not guarantee that the eased broadcast pose keeps a moving ball in the safe area',()=>{
  let position,target,maxEased=0,maxDesired=0;
  // A 4 m flight segment. Sample at 50 Hz and apply the existing broadcast
  // easing rate to the otherwise hypothetical adaptive position and look.
  for(let elapsed=0;elapsed<=FOOTBALL_SEGMENT_MS;elapsed+=stepMs){
    const point={x:2500+400*footballSegmentProgress(elapsed),y:1500};
    const result=solveBroadcastFraming({pitch,aspect,distanceBudgetMeters:budget,
      flightBall:{position:point,heightMeters:.116}});
    assert.equal(result.kind,'framed');
    const desiredPosition=vector(result.pose.position),desiredTarget=vector(result.pose.target);
    assert.ok(desiredPosition.distanceTo(desiredTarget)<=budget,'Desired camera respects the cap');
    if(elapsed===0){position=desiredPosition.clone();target=desiredTarget.clone();}
    else{
      const alpha=1-Math.exp(-8*stepMs/1000);
      position.lerp(desiredPosition,alpha);target.lerp(desiredTarget,alpha);
    }
    // Linear interpolation is bounded analytically; Vector3's rounded
    // reconstruction of cap-distance endpoints can overshoot by an ULP.
    assert.ok(position.distanceTo(target)<=budget+1e-12,'Eased distance is within measurement tolerance');
    maxDesired=Math.max(maxDesired,projectedExtent(desiredPosition,desiredTarget,result.pose.fov,point));
    maxEased=Math.max(maxEased,projectedExtent(position,target,result.pose.fov,point));
  }
  assert.ok(maxDesired<.2,'Every desired sample has room to spare');
  assert.ok(maxEased>BROADCAST_SAFE_NDC+.03&&maxEased<1,
    'The eased shot leaves the safe inset without proving screen clipping');
});
