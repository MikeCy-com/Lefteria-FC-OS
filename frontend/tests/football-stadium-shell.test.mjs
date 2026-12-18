import test,{after} from 'node:test';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import * as THREE from 'three';
import {createFootballResources} from '../src/lib/football/resources.ts';
import {createFootballEnvironment} from '../src/lib/football/environment.ts';
import {footballCameraPose} from '../src/lib/mobile/football-iq-input.ts';

// Real Three objects and merged attributes are exercised here. Rasterization,
// texture decoding and sampled appearance remain the native browser's job.
const previousDocument=globalThis.document,previousImage=globalThis.Image,images=[];
let canvasDraws=0;
const gradient=()=>({addColorStop(){}});
globalThis.document={createElement(type){
  assert.equal(type,'canvas');
  return {width:0,height:0,getContext(){return {
    createLinearGradient:gradient,createRadialGradient:gradient,
    createImageData:(width,height)=>({data:new Uint8ClampedArray(width*height*4)}),
    fillRect(){},putImageData(){},beginPath(){},arc(){},fill(){},stroke(){},moveTo(){},lineTo(){},
    save(){},restore(){},translate(){},fillText(){},strokeText(){},drawImage(){canvasDraws++;},
  };}};
}};
globalThis.Image=class {
  complete=false;naturalWidth=0;onload=null;onerror=null;src='';
  constructor(){images.push(this);}
  removeAttribute(name){if(name==='src')this.src='';}
};
after(()=>{
  if(previousDocument===undefined)delete globalThis.document;else globalThis.document=previousDocument;
  if(previousImage===undefined)delete globalThis.Image;else globalThis.Image=previousImage;
});

const prefix='Stadium upper deck ',endPrefix=prefix+'end ';
// Side-tier signatures were measured from exact main
// 7d0817f7227f7b74211c6a1db3faf2925a77b9ed, environment blob b4ac59c.
// They pin actual merged attributes, transforms and materials, not source text.
const dimensions=[
  {width:1200,height:800,sideTriangles:3696,endTriangles:3696,sideDigest:'bdb66a22017d91a939bf0418ee90eadb6537bb54115b747a21bbbdb2e289fe54'},
  {width:2400,height:1600,sideTriangles:6384,endTriangles:4704,sideDigest:'92dd185da28710e98180831b56e9efb3f90368c31938c0d19d24304c65b39f67'},
  {width:6000,height:4000,sideTriangles:8064,endTriangles:8064,sideDigest:'8fb13d1c5486b646ef1dba3f436c33695c5ea94e5b41d2dcb467ae4aa56556a0'},
  {width:1200,height:4000,sideTriangles:3696,endTriangles:8064,sideDigest:'adeb95ac0cdbebe23c5942aff59d343a966c4f399b1e05f3f9d07fc33c5acf08'},
  {width:6000,height:800,sideTriangles:8064,endTriangles:3696,sideDigest:'e48e8d42348d148715a80f754b30f8aee99d3ad476f74339f70d8c25e774430b'},
];

function environment(scenario,options){
  const imageStart=images.length;let wakeups=0,cleaned=false;
  const r=createFootballResources({capabilities:{getMaxAnisotropy:()=>8}},()=>wakeups++);
  const owned={geometries:new Set([r.box,r.sphere,r.cylinder,r.capsule]),materials:new Set(),textures:new Set()};
  const record=value=>{
    if(value?.isBufferGeometry)owned.geometries.add(value);
    if(value?.isMaterial)owned.materials.add(value);
    if(value?.isTexture)owned.textures.add(value);
    return value;
  };
  for(const name of ['geometry','material','texture','standard','paint','imageMap']){
    const original=r[name];r[name]=(...args)=>record(original(...args));
  }
  const canvasMap=r.canvasMap;r.canvasMap=(...args)=>{const value=canvasMap(...args);record(value.map);return value;};
  // batch closes over its original registry. Inspect its actual merged return
  // values as well; wrapping r.geometry alone would miss those allocations.
  const batch=r.batch;r.batch=(...args)=>{
    const meshes=batch(...args);for(const mesh of meshes){record(mesh.geometry);record(mesh.material);}return meshes;
  };
  const scene=new THREE.Scene(),update=createFootballEnvironment(scene,r,scenario,options);
  scene.updateMatrixWorld(true);
  const decks=scene.children.filter(object=>object.name.startsWith(prefix));
  return {scene,r,update,owned,decks,ends:decks.filter(group=>group.name.startsWith(endPrefix)),
    sides:decks.filter(group=>!group.name.startsWith(endPrefix)),images:images.slice(imageStart),wakeups:()=>wakeups,
    cleanup(){
      if(cleaned)return;cleaned=true;
      // Match the real scene caller: resource disposal does not clear a scene,
      // release an InstancedMesh's allocation, or dispose a light's shadow.
      scene.traverse(object=>{
        if(object instanceof THREE.InstancedMesh)object.dispose();
        if(object instanceof THREE.DirectionalLight)object.shadow.dispose();
      });
      r.dispose();scene.clear();
    }};
}
function geometryDigest(geometry){
  const hash=createHash('sha256').update(JSON.stringify(geometry.groups));
  for(const [name,attribute] of [['index',geometry.index],...Object.entries(geometry.attributes).sort(([a],[b])=>a.localeCompare(b))]){
    if(!attribute)continue;
    hash.update(JSON.stringify([name,attribute.itemSize,attribute.normalized,attribute.array.constructor.name]));
    hash.update(Buffer.from(attribute.array.buffer,attribute.array.byteOffset,attribute.array.byteLength));
  }
  return hash.digest('hex');
}
function tierDigest(groups){
  return createHash('sha256').update(JSON.stringify(groups.map(group=>[
    group.name,group.matrix.elements,...group.children.map(mesh=>[
      mesh.matrix.elements,geometryDigest(mesh.geometry),mesh.material.color.getHex(),mesh.material.roughness,
      mesh.material.metalness,mesh.material.opacity,mesh.material.transparent,mesh.castShadow,mesh.receiveShadow
    ])
  ]))).digest('hex');
}
const bufferDigest=attribute=>attribute?createHash('sha256').update(Buffer.from(
  attribute.array.buffer,attribute.array.byteOffset,attribute.array.byteLength)).digest('hex'):null;
function nonDeckSnapshot(scene){
  const visit=object=>({
    type:object.type,name:object.name,matrix:[...object.matrix.elements],visible:object.visible,
    castShadow:object.castShadow,receiveShadow:object.receiveShadow,renderOrder:object.renderOrder,
    geometry:object.geometry?geometryDigest(object.geometry):null,
    materials:object.material?[object.material].flat().map(material=>({
      type:material.type,colour:material.color?.getHex(),roughness:material.roughness,metalness:material.metalness,
      opacity:material.opacity,transparent:material.transparent,side:material.side,depthWrite:material.depthWrite,
      maps:Object.entries(material).filter(([,value])=>value?.isTexture).map(([name,map])=>[
        name,map.image?.width,map.image?.height,map.colorSpace,map.mapping,map.wrapS,map.wrapT,map.repeat.toArray()
      ])
    })):null,
    instances:object.isInstancedMesh?[object.count,bufferDigest(object.instanceMatrix),bufferDigest(object.instanceColor)]:null,
    light:object.isLight?[object.color.getHex(),object.intensity,object.groundColor?.getHex()]:null,
    children:object.children.filter(child=>!child.name.startsWith(prefix)).map(visit)
  });
  return visit(scene);
}
const bounds=group=>new THREE.Box3().setFromObject(group);
const close=(actual,expected,message)=>assert.ok(Math.abs(actual-expected)<1e-5,`${message}: ${actual} vs ${expected}`);
const triangleCount=groups=>groups.flatMap(group=>group.children).reduce((total,mesh)=>
  total+(mesh.geometry.index?.count??mesh.geometry.getAttribute('position').count)/3,0);
function worldVertices(mesh){
  const position=mesh.geometry.getAttribute('position');
  return Array.from({length:position.count},(_,i)=>new THREE.Vector3().fromBufferAttribute(position,i).applyMatrix4(mesh.matrixWorld));
}
// A planar box face may use the other diagonal after reflection, repeating
// its same spatial corners with different triangle-index multiplicities.
const mirroredVertices=(mesh,axis)=>[...new Set(worldVertices(mesh).map(point=>{
  if(axis)point[axis]*=-1;return point.toArray().map(value=>value.toFixed(5)).join(',');
}))].sort();
function finiteSegmentHits(camera,target,box){
  if(box.containsPoint(camera))return true;
  const direction=target.clone().sub(camera),length=direction.length();
  if(length===0)return false;
  const hit=new THREE.Ray(camera,direction.divideScalar(length)).intersectBox(box,new THREE.Vector3());
  return hit!==null&&camera.distanceTo(hit)<=length+1e-7;
}
const pitchTargets=scenario=>[-scenario.width/200,scenario.width/200].flatMap(x=>[0,2].flatMap(y=>
  [-scenario.height/200,scenario.height/200].map(z=>new THREE.Vector3(x,y,z))));
const hiddenNames=groups=>groups.filter(group=>!group.visible).map(group=>group.name).sort();
function visibilitySnapshot(fixture){
  const eaves=fixture.scene.getObjectByName('Stadium eaves');
  return {decks:hiddenNames(fixture.decks),roofs:hiddenNames(fixture.scene.children.filter(object=>object.name.startsWith('Stadium roof '))),
    eaves:eaves.count,trimVisible:eaves.visible,matrices:Array.from(eaves.instanceMatrix.array.slice(0,eaves.count*16))};
}

for(const size of dimensions)test(`${size.width/100}x${size.height/100} stadium adds four finite end halves within the shared resource budget`,()=>{
  const plain=environment(size),off=environment(size,{upperDeck:false}),full=environment(size,{upperDeck:true});
  try{
    assert.equal(plain.decks.length,0);assert.equal(off.decks.length,0);
    assert.deepEqual(nonDeckSnapshot(off.scene),nonDeckSnapshot(plain.scene),'The default Drill path stays lightweight');
    assert.deepEqual(nonDeckSnapshot(full.scene),nonDeckSnapshot(off.scene),'Roofs, lower seating, crowd, LED geometry and transforms stay unchanged');
    assert.equal(full.decks.length,8);assert.equal(full.sides.length,4);assert.equal(full.ends.length,4);
    assert.equal(tierDigest(full.sides),size.sideDigest,'Existing side tiers retain their exact main geometry and surfaces');
    const meshes=full.decks.flatMap(group=>group.children),materials=new Set(meshes.map(mesh=>mesh.material));
    const endMeshes=full.ends.flatMap(group=>group.children),sideMaterials=new Set(full.sides.flatMap(group=>group.children).map(mesh=>mesh.material));
    assert.equal(meshes.length,16);assert.equal(endMeshes.length,8);
    assert.equal(new Set(meshes.map(mesh=>mesh.geometry)).size,16);assert.equal(materials.size,2);
    assert.ok(endMeshes.every(mesh=>sideMaterials.has(mesh.material)),'All ends reuse the two actual side-tier material identities');
    assert.equal(full.owned.geometries.size-off.owned.geometries.size,16);
    assert.equal(full.owned.materials.size-off.owned.materials.size,2);
    assert.equal(full.owned.textures.size,off.owned.textures.size,'Enabling every tier creates no maps');
    assert.equal(triangleCount(full.sides),size.sideTriangles);assert.equal(triangleCount(full.ends),size.endTriangles);
    assert.equal(triangleCount(full.decks),size.sideTriangles+size.endTriangles);
    for(const group of full.decks){
      assert.equal(group.children.length,2);
      const box=bounds(group),isEnd=group.name.startsWith(endPrefix),radial=isEnd?'x':'z',across=isEnd?'z':'x';
      const radialPitch=(isEnd?size.width:size.height)/200,acrossPitch=(isEnd?size.height:size.width)/200;
      assert.ok([...box.min.toArray(),...box.max.toArray()].every(Number.isFinite));
      close(Math.min(Math.abs(box.min[radial]),Math.abs(box.max[radial])),radialPitch+2.93,'Inner radial bound');
      close(Math.max(Math.abs(box.min[radial]),Math.abs(box.max[radial])),radialPitch+8.74,'Outer radial bound');
      close(Math.min(Math.abs(box.min[across]),Math.abs(box.max[across])),.34,'Each half leaves half of the centre gap');
      close(Math.max(Math.abs(box.min[across]),Math.abs(box.max[across])),acrossPitch+1.8,'Transverse span follows its own pitch axis');
      close(box.min.y,4.295,'Plinth base');close(box.max.y,8.53,'Tier height');
      for(const mesh of group.children){
        assert.ok(mesh instanceof THREE.Mesh&&!mesh.isInstancedMesh&&full.owned.geometries.has(mesh.geometry));
        assert.equal(mesh.castShadow,false);assert.equal(mesh.receiveShadow,false);
        assert.equal(mesh.material.transparent,false);assert.equal(mesh.material.opacity,1);
        assert.ok(!Object.values(mesh.material).some(value=>value?.isTexture),'Both opaque paints stay map-free');
        for(const attribute of Object.values(mesh.geometry.attributes))assert.ok([...attribute.array].every(Number.isFinite));
        const position=mesh.geometry.getAttribute('position');assert.ok(position.count>0&&position.count%3===0);
        for(const index of mesh.geometry.index?.array??[])assert.ok(index>=0&&index<position.count);
      }
    }
    for(const half of [-1,1]){
      const negative=full.scene.getObjectByName(`${endPrefix}-1 ${half}`),positive=full.scene.getObjectByName(`${endPrefix}1 ${half}`);
      for(const mesh of negative.children)assert.deepEqual(mirroredVertices(mesh,'x'),
        mirroredVertices(positive.children.find(other=>other.material===mesh.material)),'Opposite goal ends mirror actual vertices');
    }
    for(const side of [-1,1]){
      const negative=bounds(full.scene.getObjectByName(`${endPrefix}${side} -1`));
      const positive=bounds(full.scene.getObjectByName(`${endPrefix}${side} 1`));
      close(positive.min.z-negative.max.z,.68,'The central end gap remains open');
    }
  }finally{plain.cleanup();off.cleanup();full.cleanup();}
});

test('every merged end half has positive separation from the actual tilted roof top plane',()=>{
  for(const size of dimensions){
    const fixture=environment(size,{upperDeck:true});
    try{
      assert.equal(fixture.ends.length,4,'Four actual end halves are measured');
      for(const end of fixture.ends){
        const box=bounds(end),side=Math.sign(box.getCenter(new THREE.Vector3()).x);
        const roofs=fixture.scene.children.filter(roof=>roof.name.startsWith(`Stadium roof z ${side} `));
        assert.equal(roofs.length,2);assert.ok(roofs.some(roof=>box.intersectsBox(bounds(roof))),'Clearance must not be a vacuous AABB gap');
        for(const roof of roofs){
          const positions=roof.geometry.getAttribute('position'),normals=roof.geometry.getAttribute('normal'),top=[];
          for(let i=0;i<positions.count;i++)if(normals.getY(i)>.99)top.push(
            new THREE.Vector3().fromBufferAttribute(positions,i).applyMatrix4(roof.matrixWorld));
          assert.ok(top.length>=4);
          const plane=new THREE.Plane().setFromCoplanarPoints(top[0],top[1],top[2]);if(plane.normal.y<0)plane.negate();
          assert.ok(top.every(point=>Math.abs(plane.distanceToPoint(point))<1e-10));
          assert.ok(worldVertices(roof).every(point=>plane.distanceToPoint(point)<1e-10),'The measured face supports the actual roof');
          const clearance=Math.min(...end.children.flatMap(worldVertices).map(point=>plane.distanceToPoint(point)));
          assert.ok(clearance>.004&&clearance<.005,`${end.name}: actual normal clearance ${clearance}m`);
        }
      }
    }finally{fixture.cleanup();}
  }
});

test('each end half has a finite blocking witness while its clear neighbour and far halves survive',()=>{
  for(const size of dimensions){
    const fixture=environment(size,{upperDeck:true});
    try{
      assert.equal(fixture.ends.length,4,'Every size supplies four nonvacuous witnesses');
      for(const end of fixture.ends){
        const box=bounds(end),centre=box.getCenter(new THREE.Vector3()),side=Math.sign(centre.x);
        const camera=new THREE.Vector3(side<0?box.min.x-1:box.max.x+1,box.min.y+.4,centre.z);
        const target=new THREE.Vector3(0,1.1,Math.max(-size.height/200,Math.min(size.height/200,centre.z)));
        assert.ok(finiteSegmentHits(camera,target,box),'The intended half is actually between camera and play');
        fixture.update(camera);assert.deepEqual(hiddenNames(fixture.ends),[end.name],'Only the independently intersected half is hidden');
        const far=fixture.ends.filter(group=>Math.sign(bounds(group).getCenter(new THREE.Vector3()).x)!==side);
        const neighbour=fixture.ends.filter(group=>group!==end&&!far.includes(group));
        assert.equal(far.length,2);assert.equal(neighbour.length,1);
        for(const group of [...neighbour,...far]){
          assert.ok(pitchTargets(size).every(point=>!finiteSegmentHits(camera,point,bounds(group))),'Neighbouring and far bounds are clear of finite play rays');
          assert.equal(group.visible,true,'Clear neighbouring and far structure survives each local cut');
        }
      }
      fixture.update(new THREE.Vector3(0,1.6,0));assert.deepEqual(hiddenNames(fixture.decks),[],'Returning onto the pitch restores every tier');
    }finally{fixture.cleanup();}
  }
});

test('edge and seam cameras hide only intersected end halves and restore with mirrored Player views',()=>{
  const size=dimensions[2],fixture=environment(size,{upperDeck:true}),targets=pitchTargets(size);
  try{
    const roofs=fixture.scene.children.filter(object=>object.name.startsWith('Stadium roof '));
    for(const side of [-1,1])for(const z of [0,5.64]){
      const camera=new THREE.Vector3(side*34.7,4.5,z);
      const hits=fixture.ends.filter(group=>targets.some(target=>finiteSegmentHits(camera,target,bounds(group))));
      const expected=(z?[1]:[-1,1]).map(half=>`${endPrefix}${side} ${half}`).sort();
      assert.deepEqual(hits.map(group=>group.name).sort(),expected,'Independent finite rays establish a nonempty blocking set');
      fixture.update(camera);assert.deepEqual(hiddenNames(fixture.ends),expected);
      assert.deepEqual(hiddenNames(roofs),(z?[0,1]:[0]).map(index=>`Stadium roof z ${side} ${index}`).sort(),'Existing roof cuts are unchanged');
      if(z)assert.equal(fixture.scene.getObjectByName(`${endPrefix}${side} -1`).visible,true,'The clear nearby half has its own bounds');
      fixture.update(new THREE.Vector3(side*29.44,1.6,z));
      assert.deepEqual(hiddenNames(fixture.decks),[]);assert.deepEqual(hiddenNames(roofs),[]);
      assert.equal(fixture.scene.getObjectByName('Stadium eaves').count,8);
    }
  }finally{fixture.cleanup();}
});

test('A/B/A and identical camera updates are stable without geometry, material, texture or scene allocations',()=>{
  const fixture=environment(dimensions[2],{upperDeck:true});
  const a=new THREE.Vector3(-34.7,4.5,5.64),b=new THREE.Vector3(34.7,4.5,0),inside=new THREE.Vector3(0,1.6,0);
  const ids=()=>{
    const geometry=new THREE.BufferGeometry(),material=new THREE.Material(),texture=new THREE.Texture(),object=new THREE.Object3D();
    const result=[geometry.id,material.id,texture.id,object.id];geometry.dispose();material.dispose();texture.dispose();return result;
  };
  try{
    fixture.update(a);const initial=visibilitySnapshot(fixture),children=[...fixture.scene.children];
    const owned=Object.values(fixture.owned).map(set=>[...set]),before=ids();
    for(let i=0;i<12;i++){
      fixture.update(b);fixture.update(inside);fixture.update(a);
      assert.deepEqual(visibilitySnapshot(fixture),initial,'A returns to the same visible sections and active trim');
    }
    const eaves=fixture.scene.getObjectByName('Stadium eaves'),version=eaves.instanceMatrix.version;
    for(let i=0;i<100;i++)fixture.update(a.clone());
    assert.deepEqual(visibilitySnapshot(fixture),initial);assert.equal(eaves.instanceMatrix.version,version);
    const after=ids();assert.deepEqual(after.map((value,i)=>value-before[i]),[1,1,1,1],'Only the test sentinels allocate render resources or scene objects');
    assert.deepEqual(Object.values(fixture.owned).map(set=>[...set]),owned);assert.deepEqual(fixture.scene.children,children);
  }finally{fixture.cleanup();}
});

test('existing fixture camera frusta include real end meshes without a changed pose',()=>{
  const fixture=environment(dimensions[1],{upperDeck:true});
  try{
    for(const aspect of [334/514,1064/650])for(const mode of ['broadcast','follow','player']){
      const pose=footballCameraPose(mode,dimensions[1],{x:450,y:850},aspect);
      const camera=new THREE.PerspectiveCamera(pose.fov,aspect,.065,800);
      camera.position.set(pose.position.x,pose.position.y,pose.position.z);camera.lookAt(pose.target.x,pose.target.y,pose.target.z);camera.updateMatrixWorld();
      const frustum=new THREE.Frustum().setFromProjectionMatrix(new THREE.Matrix4().multiplyMatrices(camera.projectionMatrix,camera.matrixWorldInverse));
      fixture.update(camera.position);
      const included=fixture.ends.filter(group=>group.visible&&group.children.some(mesh=>frustum.intersectsObject(mesh)));
      assert.ok(included.length>0,`${mode} includes end geometry at aspect ${aspect}`);
      if(mode==='follow'||mode==='player')assert.ok(included.some(group=>bounds(group).getCenter(new THREE.Vector3()).x>0),'The existing view includes the far goal end');
    }
  }finally{fixture.cleanup();}
});

test('actual merged and shared resources dispose once, and saved late image callbacks stay inert',()=>{
  const fixture=environment(dimensions[1],{upperDeck:true});
  const counts=new Map(Object.values(fixture.owned).flatMap(set=>[...set]).map(value=>[value,0]));
  for(const value of counts.keys())value.addEventListener('dispose',()=>counts.set(value,counts.get(value)+1));
  const instanceCounts=new Map(),shadowCounts=new Map();
  fixture.scene.traverse(object=>{
    if(object instanceof THREE.InstancedMesh){instanceCounts.set(object,0);object.addEventListener('dispose',()=>instanceCounts.set(object,instanceCounts.get(object)+1));}
    if(object instanceof THREE.DirectionalLight){
      shadowCounts.set(object.shadow,0);const dispose=object.shadow.dispose.bind(object.shadow);
      object.shadow.dispose=()=>{shadowCounts.set(object.shadow,shadowCounts.get(object.shadow)+1);dispose();};
    }
  });
  try{
    const merged=fixture.decks.flatMap(group=>group.children.map(mesh=>mesh.geometry));
    assert.equal(merged.length,16);assert.ok(merged.every(geometry=>counts.has(geometry)));
    const callbacks=fixture.images.map(image=>({image,load:image.onload,error:image.onerror}));
    assert.equal(callbacks.length,3);assert.ok(callbacks.every(({load})=>typeof load==='function'));
    const textures=[...fixture.owned.textures].map(map=>({map,image:map.image,version:map.version}));
    const draws=canvasDraws,wakeups=fixture.wakeups(),children=[...fixture.scene.children];
    fixture.r.dispose();fixture.r.dispose();
    assert.deepEqual(fixture.scene.children,children,'Resource disposal alone does not clear the scene');
    assert.ok([...counts.values()].every(count=>count===1),'All registered resources, including merged geometry, dispose exactly once');
    assert.equal(counts.get(fixture.r.box),1,'The shared primitive is not disposed once per user');
    for(const {image,load,error} of callbacks){
      assert.equal(image.onload,null);assert.equal(image.onerror,null);assert.equal(image.src,'');load();error?.();
    }
    for(const {map,image,version} of textures){assert.equal(map.image,image);assert.equal(map.version,version);}
    assert.equal(canvasDraws,draws);assert.equal(fixture.wakeups(),wakeups);
    assert.ok([...counts.values()].every(count=>count===1),'Late completions cannot revive or dispose a resource again');
    assert.ok([...instanceCounts.values()].every(count=>count===0));assert.ok([...shadowCounts.values()].every(count=>count===0));
    fixture.cleanup();fixture.cleanup();
    assert.equal(fixture.scene.children.length,0);
    assert.ok([...instanceCounts.values()].every(count=>count===1));assert.ok([...shadowCounts.values()].every(count=>count===1));
    assert.ok([...counts.values()].every(count=>count===1));
  }finally{fixture.cleanup();}
});
