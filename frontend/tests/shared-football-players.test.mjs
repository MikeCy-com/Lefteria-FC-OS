import test,{after} from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {createHash} from 'node:crypto';
import * as THREE from 'three';
import {createFootballResources} from '../src/lib/football/resources.ts';
import {createFootballPlayerGeometry,createFootballPlayers,poseFootballPlayer} from '../src/lib/football/players.ts';
import {createFootballAthletes,poseFootballAthlete} from '../src/lib/mobile/football-iq-athlete.ts';

// CPU geometry/rig checks use genuine Three.js objects. Canvas/bitmap reads are
// deliberately inert; actual materials and shader/asset readiness are covered
// separately through the native browser game and drill routes.
const previousDocument=globalThis.document,previousImage=globalThis.Image;
const gradient=()=>({addColorStop(){}});
globalThis.document={createElement(type){
  assert.equal(type,'canvas');
  return {width:0,height:0,getContext(){return {
    createLinearGradient:gradient,createRadialGradient:gradient,
    createImageData:(width,height)=>({data:new Uint8ClampedArray(width*height*4)}),
    fillRect(){},putImageData(){},beginPath(){},arc(){},fill(){},stroke(){},moveTo(){},lineTo(){},
    save(){},restore(){},translate(){},fillText(){},strokeText(){},drawImage(){},
  };}};
}};
globalThis.Image=class {complete=false;naturalWidth=0;removeAttribute(){}};
after(()=>{globalThis.document=previousDocument;globalThis.Image=previousImage;});

const resources=()=>createFootballResources({capabilities:{getMaxAnisotropy:()=>8}});
const included=(geometry,name)=>{
  const data=geometry.userData;
  const names=['skin','hands','jersey','sleeves','shorts','socks','hair','boots','trim','eyes'];
  const group=geometry.groups[names.indexOf(name)];
  assert.ok(group,name+' has a material range');
  const indices=geometry.index.array;
  return [...new Set(indices.slice(group.start,group.start+group.count))];
};
const update=(model)=>{model.group.updateMatrixWorld(true);model.mesh.skeleton.update();};
const posedVertex=(model,index)=>model.mesh.applyBoneTransform(index,new THREE.Vector3().fromBufferAttribute(model.mesh.geometry.getAttribute('position'),index));

test('shared player has bounded, finite anatomy and normalized four-bone skin weights',()=>{
  const r=resources(),geometry=createFootballPlayerGeometry(r);
  const positions=geometry.getAttribute('position'),normals=geometry.getAttribute('normal');
  const indices=geometry.getAttribute('skinIndex'),weights=geometry.getAttribute('skinWeight');
  assert.ok(positions.count>2500&&positions.count<15000);
  assert.ok(geometry.index.count/3<20000);
  assert.equal(indices.count,positions.count);assert.equal(weights.count,positions.count);
  for(let i=0;i<positions.count;i++){
    for(let axis=0;axis<3;axis++)assert.ok(Number.isFinite(positions.array[i*3+axis])&&Number.isFinite(normals.array[i*3+axis]));
    let sum=0;
    for(let slot=0;slot<4;slot++){assert.ok(indices.array[i*4+slot]<14);sum+=weights.array[i*4+slot];}
    assert.ok(Math.abs(sum-1)<1e-6,'No exploding or unbound vertex');
  }
  for(const index of geometry.index.array)assert.ok(index>=0&&index<positions.count);
  assert.ok(geometry.boundingBox.min.y>=-.001&&geometry.boundingBox.max.y>1.7&&geometry.boundingBox.max.y<1.85);
  r.dispose();
});

test('the shipped skin omits the body covered by football kit',()=>{
  const r=resources(),geometry=createFootballPlayerGeometry(r),positions=geometry.getAttribute('position');
  for(const i of included(geometry,'skin')){
    const x=positions.getX(i),y=positions.getY(i);
    assert.ok(!(Math.abs(x)<.08&&y>.73&&y<1.44),'Covered torso/pelvis is not a hidden nude mesh');
  }
  r.dispose();
});

test('shorts never bind to arms or hands, including at the same vertical height',()=>{
  const r=resources(),geometry=createFootballPlayerGeometry(r);
  const indices=geometry.getAttribute('skinIndex'),weights=geometry.getAttribute('skinWeight');
  for(const i of included(geometry,'shorts')){
    let arms=0;
    for(let slot=0;slot<4;slot++)if(indices.array[i*4+slot]>=2&&indices.array[i*4+slot]<=7)arms+=weights.array[i*4+slot];
    assert.ok(arms<.16,'No erroneous black wrist or forearm panels');
  }
  r.dispose();
});

test('shirt, sleeve and sock openings are clean clipped hems',()=>{
  const r=resources(),geometry=createFootballPlayerGeometry(r),positions=geometry.getAttribute('position');
  for(const [name,low,high] of [['jersey',.920,1.485],['sleeves',1.215,1.485],['socks',.105,.435]]){
    const heights=included(geometry,name).map(i=>positions.getY(i));
    assert.ok(Math.min(...heights)>=low-.0002&&Math.max(...heights)<=high+.0002,name+' stays within its cut lines');
    assert.ok(heights.filter(y=>Math.abs(y-low)<.0002).length>=6,name+' has a continuous lower hem');
  }
  r.dispose();
});

test('eye normals face outwards through the anatomical eyelid opening',()=>{
  const r=resources(),geometry=createFootballPlayerGeometry(r),positions=geometry.getAttribute('position'),normals=geometry.getAttribute('normal');
  const ids=included(geometry,'eyes');
  for(const sign of [-1,1]){
    const eye=ids.filter(i=>Math.sign(positions.getX(i))===sign);
    const centre=new THREE.Vector3();for(const i of eye)centre.add(new THREE.Vector3().fromBufferAttribute(positions,i));centre.divideScalar(eye.length);
    for(const i of eye){
      const direction=new THREE.Vector3().fromBufferAttribute(positions,i).sub(centre);
      const normal=new THREE.Vector3().fromBufferAttribute(normals,i);
      assert.ok(direction.dot(normal)>.009,'An inverted sphere must not leave the red socket exposed');
    }
  }
  r.dispose();
});

test('all kit variants share anatomy but have independent articulated skeletons',()=>{
  const r=resources(),make=createFootballPlayers(r),home=make({id:1,kit:'home'}),away=make({id:2,kit:'away'}),keeper=make({id:3,kit:'keeper'});
  assert.equal(home.mesh.geometry,away.mesh.geometry);assert.equal(home.mesh.geometry,keeper.mesh.geometry);
  assert.notEqual(home.mesh.skeleton,away.mesh.skeleton);
  assert.notEqual(home.leftLeg.root,away.leftLeg.root);
  assert.equal(home.mesh.skeleton.bones.length,14);
  assert.notEqual(keeper.mesh.material[1],keeper.mesh.material[0],'Keeper hands use glove material');
  const original=away.leftLeg.root.quaternion.clone();
  poseFootballPlayer(home,1000,1/60,true,3,.1,.1);
  assert.ok(away.leftLeg.root.quaternion.equals(original),'Moving one player cannot move another');
  r.dispose();
});

test('shared football kits use physical cloth and boot highlights without metallic plastic surfaces',()=>{
  const r=resources(),make=createFootballPlayers(r);
  for(const kit of ['home','away','keeper']){
    const player=make({id:9,kit}),materials=player.mesh.material;
    const jersey=materials[2],boot=materials[7];
    assert.ok(jersey instanceof THREE.MeshPhysicalMaterial,kit+' has a physically based jersey');
    assert.ok(boot instanceof THREE.MeshPhysicalMaterial,kit+' has physically based boots');
    assert.ok(jersey.sheen>.1&&jersey.sheen<.6,'Fabric scatter stays restrained');
    assert.ok(jersey.sheenRoughness>.8,'Football fabric does not look like polished plastic');
    assert.ok(jersey.roughness>.8&&jersey.metalness===0,'Jersey remains woven cloth');
    assert.ok(boot.clearcoat>.1&&boot.clearcoat<.4,'Boot coating is subtle');
    assert.ok(boot.clearcoatRoughness>.25&&boot.metalness<.05,'Boots do not become chrome');
    assert.equal(player.distantMesh.material,materials,'LOD uses the identical material surfaces');
  }
  r.dispose();
});

test('distant geometry reuses the rig and switches only outside the 11–13 metre band',()=>{
  const r=resources(),make=createFootballPlayers(r),model=make({id:9,kit:'home'}),other=make({id:10,kit:'away'});
  assert.ok(model.distantMesh.geometry.index.count/3<6000,'Distant teammates have a bounded triangle budget');
  assert.equal(model.mesh.skeleton,model.distantMesh.skeleton,'LOD cannot create another bone texture or independent pose');
  assert.equal(model.mesh.material,model.distantMesh.material,'Kit identity stays identical across detail levels');
  assert.equal(model.distantMesh.geometry,other.distantMesh.geometry,'Distant topology is pooled across players');
  const root=model.group.position.clone(),pick=model.pick;
  for(const [distance,near] of [[10,true],[12,true],[14,false],[12,false],[10,true],[12,true]]){
    poseFootballPlayer(model,1000,0,false,distance,0,0);
    assert.equal(model.mesh.visible,near,'Near visibility at '+distance+' metres');
    assert.equal(model.distantMesh.visible,!near,'Exactly one detail level renders');
    assert.ok(model.group.position.equals(root));assert.equal(model.pick,pick);
  }
  r.dispose();
});

test('idle and passing poses keep canonical roots untouched and weighted feet above the grass',()=>{
  const r=resources(),model=createFootballPlayers(r)({id:4,kit:'home'});
  model.group.position.set(1.25,0,-.75);const root=model.group.position.clone();
  const boots=included(model.mesh.geometry,'boots');
  poseFootballPlayer(model,0,0,false,3,0,0);update(model);
  const idle=Math.min(...boots.map(i=>posedVertex(model,i).y));
  assert.ok(idle>=-.002&&idle<.025,'Idle boot soles meet the grass');
  for(let tick=0;tick<36;tick++){
    if(tick===12)model.kickAt=1000+tick*16;
    poseFootballPlayer(model,1000+tick*16,1/60,true,3,.07,tick===8?.12:0);update(model);
    assert.ok(model.group.position.equals(root),'Presentation must never move a canonical player root');
    for(const i of boots){const p=posedVertex(model,i);assert.ok(Number.isFinite(p.x+p.y+p.z)&&p.y>=-.012,'No invalid transform or buried boot');}
  }
  poseFootballPlayer(model,3000,0,false,3,0,0);update(model);
  const stopped=model.mesh.skeleton.boneMatrices.slice();
  poseFootballPlayer(model,6000,0,false,3,0,0);update(model);
  assert.deepEqual(model.mesh.skeleton.boneMatrices,stopped,'Paused/reduced-motion skeleton is settled');
  r.dispose();
});

test('mobile identity adaptation uses the same rig and preserves the actor and motion API',()=>{
  const r=resources(),actor={id:6,attacker:false,start:{x:200,y:300}},copy=structuredClone(actor);
  const model=createFootballAthletes(r)(actor);
  assert.equal(model.actor,actor);assert.deepEqual(model.identity,{id:6,kit:'away'});
  assert.equal(model.mesh.name,'academy-athlete-skinned');
  poseFootballAthlete(model,20,1/60,true,2,.03,.02);
  assert.deepEqual(actor,copy,'A presentation update cannot mutate canonical scenario data');
  r.dispose();
});

test('every bone texture participates in the shared scene disposal lifecycle',()=>{
  const r=resources(),make=createFootballPlayers(r),models=Array.from({length:8},(_,i)=>make({id:i+1,kit:i%2?'home':'away'}));
  const disposed=new Set();
  for(const model of models)model.mesh.skeleton.boneTexture.addEventListener('dispose',()=>disposed.add(model.identity.id));
  r.dispose();r.dispose();
  assert.equal(disposed.size,8,'Unmount releases all skeleton GPU allocations');
});

test('compiled source manifest matches every shipped mesh and texture',async()=>{
  const directory=new URL('../static/football/players/',import.meta.url);
  const manifest=JSON.parse(await readFile(new URL('manifest.json',directory),'utf8'));
  for(const file of manifest.files){
    const path=file.name.endsWith('.json')?new URL('../src/lib/football/'+file.name,import.meta.url):new URL(file.name,directory);
    const body=await readFile(path);assert.equal(body.length,file.bytes);
    assert.equal(createHash('sha256').update(body).digest('hex'),file.sha256,file.name+' has reviewed asset bytes');
  }
  assert.ok(manifest.sourceData.every(source=>/^[a-f0-9]{64}$/.test(source.sha256)));
});
