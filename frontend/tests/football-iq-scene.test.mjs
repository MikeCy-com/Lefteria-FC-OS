import test from 'node:test';
import assert from 'node:assert/strict';
import {BoxGeometry,MeshBasicMaterial,PerspectiveCamera,Plane,Raycaster,Texture,Vector2,Vector3} from 'three';
import {createFootballResources} from '../src/lib/football/resources.ts';
import {footballCameraPose,scenarioToWorld,worldToScenario} from '../src/lib/mobile/football-iq-input.ts';

const scenario={width:2400,height:1600,contact_radius:40};
function cameraFor(mode,s=scenario,aspect=430/600,focus={x:300,y:800},yaw=0,pitch=0){
 const pose=footballCameraPose(mode,s,focus,aspect,yaw,pitch);
 const camera=new PerspectiveCamera(pose.fov,aspect,.08,800);
 camera.position.set(pose.position.x,pose.position.y,pose.position.z);
 camera.lookAt(pose.target.x,pose.target.y,pose.target.z);camera.updateMatrixWorld();return camera;
}
test('tactical view fits every authorized pitch corner on portrait and desktop displays',()=>{
 for(const s of [scenario,{...scenario,width:1200,height:800},{...scenario,width:6000,height:4000}]){
  for(const aspect of [320/700,430/600,1440/800]){
   const camera=cameraFor('tactical',s,aspect);
   for(const x of [0,s.width])for(const y of [0,s.height]){
    const world=scenarioToWorld({x,y},s),projection=new Vector3(world.x,0,world.z).project(camera);
    assert.ok(Math.abs(projection.x)<1&&Math.abs(projection.y)<1,'field stays in view');
    assert.ok(projection.z>-1&&projection.z<1,'field lies between clipping planes');
   }
  }
 }
});

test('real Three.js camera and raycaster project a visible pitch point back to the same engine centimetres',()=>{
 const target={x:700,y:800},world=scenarioToWorld(target,scenario);
 for(const mode of ['broadcast','follow','player','tactical']){
  const camera=cameraFor(mode),ndc=new Vector3(world.x,0,world.z).project(camera);
  assert.ok(Math.abs(ndc.x)<1&&Math.abs(ndc.y)<1,'test uses a visible pitch point');
  const raycaster=new Raycaster();raycaster.setFromCamera(new Vector2(ndc.x,ndc.y),camera);
  const hit=raycaster.ray.intersectPlane(new Plane(new Vector3(0,1,0),0),new Vector3());
  assert.ok(hit);assert.deepEqual(worldToScenario(hit,scenario),target);
 }
});

test('camera look changes are bounded presentation values and leave the scenario/focus untouched',()=>{
 const focus={x:733,y:1227},before=structuredClone({scenario,focus});
 for(const mode of ['broadcast','follow','player','tactical']){
  const normal=footballCameraPose(mode,scenario,focus,.6,0,0);
  const look=footballCameraPose(mode,scenario,focus,.6,Math.PI/2,1e9);
  assert.ok(Object.values(look.position).concat(Object.values(look.target)).every(Number.isFinite));
  if(mode==='tactical'||mode==='broadcast')assert.deepEqual(normal,look);
  else assert.notDeepEqual(normal.target,look.target);
 }
 assert.deepEqual({scenario,focus},before);
});

test('broadcast framing retains the carrier at field edges across phone, landscape and desktop layouts',()=>{
 for(const s of [scenario,{...scenario,width:1200,height:800},{...scenario,width:6000,height:4000}]){
  for(const aspect of [390/700,390/500,844/390,1440/800]){
   for(const x of [s.contact_radius,s.width/2,s.width-s.contact_radius]){
    for(const y of [s.contact_radius,s.height/2,s.height-s.contact_radius]){
     const camera=cameraFor('broadcast',s,aspect,{x,y}),world=scenarioToWorld({x,y},s);
     for(const height of [.1,1.8]){
      const projection=new Vector3(world.x,height,world.z).project(camera);
      assert.ok(Math.abs(projection.x)<.96&&Math.abs(projection.y)<.96,
       `carrier remains visible on ${s.width}×${s.height}, aspect ${aspect}`);
      assert.ok(projection.z>-1&&projection.z<1);
     }
    }
   }
  }
 }
});

test('broadcast keeps the nearby passing choices visible without needing a look drag',()=>{
 const focus={x:450,y:850};
 for(const aspect of [390/700,390/500,844/390,1440/800]){
  const camera=cameraFor('broadcast',scenario,aspect,focus);
  for(const point of [focus,{x:1500,y:350},{x:800,y:1350}]){
   const world=scenarioToWorld(point,scenario),projection=new Vector3(world.x,.8,world.z).project(camera);
   assert.ok(Math.abs(projection.x)<.94&&Math.abs(projection.y)<.94,'carrier and two passing options remain readable');
  }
 }
 const normal=footballCameraPose('broadcast',scenario,focus,1);
 for(const aspect of [0,-1,NaN,Infinity])assert.deepEqual(footballCameraPose('broadcast',scenario,focus,aspect),normal);
});

test('deferred Football IQ resource cleanup releases registered GPU objects across idle slices',async()=>{
 const originalImage=globalThis.Image,originalIdle=globalThis.requestIdleCallback;
 class StubImage{
  complete=false;naturalWidth=0;onload=null;onerror=null;src='';
  removeAttribute(name){if(name==='src')this.src='';}
 }
 let idleCalls=0,disposed=0;
 globalThis.Image=StubImage;
 globalThis.requestIdleCallback=(callback)=>{idleCalls++;return setTimeout(callback,0);};
 try{
  const renderer={capabilities:{getMaxAnisotropy:()=>1}};
  const resources=createFootballResources(renderer);
  for(let index=0;index<25;index++){
   const geometry=resources.geometry(new BoxGeometry());
   const material=resources.material(new MeshBasicMaterial());
   const texture=resources.texture(new Texture());
   for(const value of [geometry,material,texture])value.addEventListener('dispose',()=>disposed++);
  }
  const cleanup=resources.disposeDeferred();
  assert.equal(disposed,0,'GPU resources are not disposed in the view-change task');
  await cleanup;
  assert.equal(disposed,75,'Every registered geometry, material and texture is released');
  assert.equal(idleCalls,4,'Large resource sets are released in bounded idle batches');
  resources.dispose();
  assert.equal(disposed,75,'Repeated cleanup is idempotent');
 }finally{
  if(originalImage===undefined)delete globalThis.Image;else globalThis.Image=originalImage;
  if(originalIdle===undefined)delete globalThis.requestIdleCallback;else globalThis.requestIdleCallback=originalIdle;
 }
});


test('deferred GPU cleanup continues after an individual resource disposer throws',async()=>{
 const originalImage=globalThis.Image,originalIdle=globalThis.requestIdleCallback;
 class StubImage{
  complete=false;naturalWidth=0;onload=null;onerror=null;src='';
  removeAttribute(name){if(name==='src')this.src='';}
 }
 let idleCalls=0,geometryDisposed=0,materialDisposed=0,textureDisposed=0;
 globalThis.Image=StubImage;
 globalThis.requestIdleCallback=(callback)=>{idleCalls++;return setTimeout(callback,0);};
 try{
  const resources=createFootballResources({capabilities:{getMaxAnisotropy:()=>1}});
  const broken=resources.geometry(new BoxGeometry());
  broken.dispose=()=>{throw new Error('synthetic GPU disposal failure');};
  const geometry=resources.geometry(new BoxGeometry());
  const material=resources.material(new MeshBasicMaterial());
  const texture=resources.texture(new Texture());
  geometry.addEventListener('dispose',()=>geometryDisposed++);
  material.addEventListener('dispose',()=>materialDisposed++);
  texture.addEventListener('dispose',()=>textureDisposed++);
  const report=await resources.disposeDeferred();
  assert.deepEqual(report,{attempted:8,failed:1});
  assert.equal(geometryDisposed,1,'A later geometry is still released');
  assert.equal(materialDisposed,1,'Materials are still released after a geometry failure');
  assert.equal(textureDisposed,1,'Textures are still released after a geometry failure');
  assert.ok(idleCalls>=1,'Cleanup remains split across idle slices');
  assert.deepEqual(await resources.disposeDeferred(),{attempted:0,failed:0},
   'Repeated teardown is idempotent after a partial disposer failure');
 }finally{
  if(originalImage===undefined)delete globalThis.Image;else globalThis.Image=originalImage;
  if(originalIdle===undefined)delete globalThis.requestIdleCallback;else globalThis.requestIdleCallback=originalIdle;
 }
});

test('unmount immediately cancels pending image callbacks while deferred GPU cleanup remains available',async()=>{
 const originalImage=globalThis.Image,originalIdle=globalThis.requestIdleCallback;
 const instances=[];
 class StubImage{
  complete=false;naturalWidth=0;onload=null;onerror=null;src='';
  constructor(){instances.push(this);}
  removeAttribute(name){if(name==='src')this.src='';}
 }
 let textureChanges=0,textureDisposed=0;
 globalThis.Image=StubImage;
 globalThis.requestIdleCallback=(callback)=>setTimeout(callback,0);
 try{
  const resources=createFootballResources({capabilities:{getMaxAnisotropy:()=>1}},()=>textureChanges++);
  const fallback={width:4,height:4};
  const map=resources.imageMap('/late-surface.png',fallback);
  const lateLoad=instances[1]?.onload;
  assert.ok(lateLoad,'The local surface image is pending');
  map.addEventListener('dispose',()=>textureDisposed++);
  resources.stopPendingImages();
  assert.equal(instances[1].onload,null,'Unmount removes the pending image callback immediately');
  lateLoad();
  assert.equal(map.image,fallback,'A late image callback cannot replace the fallback texture after unmount');
  assert.equal(textureChanges,0,'A late image callback cannot schedule another render');
  const report=await resources.disposeDeferred();
  assert.equal(report.failed,0);
  assert.ok(report.attempted>=5,'Deferred cleanup still disposes registered resources after immediate callback cancellation');
  assert.equal(textureDisposed,1,'The fallback texture is eventually disposed');
 }finally{
  if(originalImage===undefined)delete globalThis.Image;else globalThis.Image=originalImage;
  if(originalIdle===undefined)delete globalThis.requestIdleCallback;else globalThis.requestIdleCallback=originalIdle;
 }
});