import test from 'node:test';
import assert from 'node:assert/strict';
import {PerspectiveCamera,Vector3} from 'three';
import {drillPointToWorld,drillWorldToPoint,drillPointerNdc,nearestDrillTouchTarget,drillDragPosition,drillInsertionPoint,drillCameraPose} from '../src/lib/admin/drill-scene-input.ts';

test('drill scene percentages round-trip exactly through metre coordinates without editing saved frames',()=>{
  for(let x=0;x<=100;x++)for(let y=0;y<=100;y++){
    const saved=Object.freeze({x,y});
    assert.deepEqual(drillWorldToPoint(drillPointToWorld(saved)),saved);
  }
  assert.deepEqual(drillPointToWorld({x:0,y:0}),{x:-15,z:-10});
  assert.deepEqual(drillPointToWorld({x:100,y:100}),{x:15,z:10});
  assert.equal(drillWorldToPoint({x:15.01,z:0}),null,'outside tap must not move an object');
  assert.deepEqual(drillWorldToPoint({x:30,z:-30},true),{x:100,y:0},'captured drag clamps at the edge');
  for(const point of [{x:NaN,z:0},{x:0,z:Infinity}])assert.equal(drillWorldToPoint(point,true),null);
});

test('pointer projection uses actual canvas bounds and rejects off-canvas taps or invalid geometry',()=>{
  const rect={left:34,top:520,width:320,height:430};
  assert.deepEqual(drillPointerNdc(194,735,rect),{x:0,y:0});
  assert.deepEqual(drillPointerNdc(34,520,rect),{x:-1,y:1});
  assert.equal(drillPointerNdc(33,735,rect),null);
  assert.ok(drillPointerNdc(33,735,rect,true).x<-1,'captured drag can continue outside canvas');
  assert.equal(drillPointerNdc(40,550,{...rect,width:0}),null);
  assert.equal(drillPointerNdc(NaN,550,rect),null);
});

test('touch selection prefers the nearest visible object and never catches distant or behind-camera targets',()=>{
  const targets=[{index:0,x:100,y:100,depth:.5},{index:1,x:130,y:100,depth:.5}];
  assert.equal(nearestDrillTouchTarget({x:118,y:105},targets),1);
  assert.equal(nearestDrillTouchTarget({x:100,y:122},targets),0,'44px touch diameter includes its edge');
  assert.equal(nearestDrillTouchTarget({x:100,y:123},targets),null);
  assert.equal(nearestDrillTouchTarget({x:115,y:100},targets),0,'ties are stable');
  assert.equal(nearestDrillTouchTarget({x:100,y:100},[{...targets[0],depth:1.2}]),null);
  assert.equal(nearestDrillTouchTarget({x:NaN,y:100},targets),null);
});

test('drag preserves the grip offset and cannot create invalid persisted percentages',()=>{
  const start=Object.freeze({x:50,y:50}),grip=Object.freeze({x:.5,z:-.2});
  assert.deepEqual(drillDragPosition(start,grip,grip),start,'pressing a shoulder must not jump the player');
  assert.deepEqual(drillDragPosition(start,grip,{x:3.5,z:1.8}),{x:60,y:60});
  assert.deepEqual(drillDragPosition(start,grip,{x:-100,z:100}),{x:0,y:100});
  assert.equal(drillDragPosition(start,grip,{x:NaN,z:0}),null);
  assert.deepEqual(start,{x:50,y:50});
});

test('adding a full diagram keeps new players separate while preserving every saved position',()=>{
  const saved=Object.freeze({x:50,y:50}),positions=[saved];
  while(positions.length<16){
    const next=drillInsertionPoint(positions);
    assert.ok(positions.every(point=>Math.hypot((next.x-point.x)*.3,(next.y-point.y)*.2)>=1.8));
    assert.ok(Number.isInteger(next.x)&&Number.isInteger(next.y)&&next.x>=0&&next.x<=100&&next.y>=0&&next.y<=100);
    positions.push(next);
  }
  assert.deepEqual(saved,{x:50,y:50});
  assert.deepEqual(drillInsertionPoint([saved]),drillInsertionPoint([saved]),'placement is deterministic');
});

function projection(pose,aspect,point){
  const camera=new PerspectiveCamera(pose.fov,aspect,.08,600);
  camera.position.set(pose.position.x,pose.position.y,pose.position.z);
  camera.lookAt(pose.target.x,pose.target.y,pose.target.z);camera.updateMatrixWorld();
  return new Vector3(point.x,point.y,point.z).project(camera);
}

test('both full-pitch cameras contain all field corners at phone and desktop aspect ratios',()=>{
  for(const view of ['sideline','diagonal'])for(const aspect of [.35,.7,1,1.8,3]){
    const pose=drillCameraPose(view,{x:100,y:100},aspect,false,2);
    for(const x of [-15,15])for(const z of [-10,10])for(const y of [0,1.8]){
      const point=projection(pose,aspect,{x,y,z});
      assert.ok(Math.abs(point.x)<1&&Math.abs(point.y)<1&&point.z>-1&&point.z<1,`${view}/${aspect} cropped a field corner`);
    }
  }
});

test('selected-player focus shows the whole athlete, including near touchline positions',()=>{
  for(const view of ['sideline','diagonal'])for(const aspect of [.35,.7,1.8])for(const selection of [{x:0,y:0},{x:50,y:50},{x:100,y:100}])for(const zoom of [.65,1,2]){
    const pose=drillCameraPose(view,selection,aspect,true,zoom),centre=drillPointToWorld(selection);
    for(const height of [.05,1.9]){
      const point=projection(pose,aspect,{x:centre.x,y:height,z:centre.z});
      assert.ok(Math.abs(point.x)<1&&Math.abs(point.y)<1,`${view}/${aspect}/${zoom} cropped the focused athlete`);
    }
  }
  const focused=drillCameraPose('diagonal',{x:50,y:50},.7,true),whole=drillCameraPose('diagonal',{x:50,y:50},.7,false);
  assert.ok(focused.position.y<whole.position.y/3,'focus must visibly enlarge the player on a phone');
});
