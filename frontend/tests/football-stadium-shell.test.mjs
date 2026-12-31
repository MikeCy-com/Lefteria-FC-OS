import test,{after} from 'node:test';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import * as THREE from 'three';
import {createFootballResources} from '../src/lib/football/resources.ts';
import {createFootballEnvironment} from '../src/lib/football/environment.ts';
import {fieldFor} from '../src/lib/playerx/match/TeamAI.js';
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

const prefix='Stadium upper deck ',endPrefix=prefix+'end ',backingPrefix='Stadium backing ';
// Side-tier signatures were measured from exact main
// 7d0817f7227f7b74211c6a1db3faf2925a77b9ed, environment blob b4ac59c.
// They pin actual merged attributes, transforms and materials, not source text.
const dimensions=[
  {width:1200,height:800,sideTriangles:3696,endTriangles:3696,sideDigest:'bdb66a22017d91a939bf0418ee90eadb6537bb54115b747a21bbbdb2e289fe54',tierDigest:'92e8192fa60e07224bb23144e728ee80aa47066731e94acc6cb0a0874bb36415'},
  {width:2400,height:1600,sideTriangles:6384,endTriangles:4704,sideDigest:'92dd185da28710e98180831b56e9efb3f90368c31938c0d19d24304c65b39f67',tierDigest:'4dec3258d704bee541a8c31b54d7b673241fa55ce6286496359988fe49435a8a'},
  {width:6000,height:4000,sideTriangles:8064,endTriangles:8064,sideDigest:'8fb13d1c5486b646ef1dba3f436c33695c5ea94e5b41d2dcb467ae4aa56556a0',tierDigest:'bb7ef17916b8142c035e95cba8c464022e500014b6befb7e9505d9b3e902220b'},
  {width:1200,height:4000,sideTriangles:3696,endTriangles:8064,sideDigest:'adeb95ac0cdbebe23c5942aff59d343a966c4f399b1e05f3f9d07fc33c5acf08',tierDigest:'92899c76da2f7aff51aa217651fa41f53495d12f5f49a407e21dd1cfd3fd5b3d'},
  {width:6000,height:800,sideTriangles:8064,endTriangles:3696,sideDigest:'e48e8d42348d148715a80f754b30f8aee99d3ad476f74339f70d8c25e774430b',tierDigest:'1453213d38766f4869cb3d1f6cfbac8d225554994532a9423e1dd8f0588574f8'},
];
// All-eight-tier signatures above were independently measured before editing
// main be3c97ab, environment blob 89bfced, including both existing goal ends.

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
  const batches=[],batch=r.batch;r.batch=(...args)=>{
    const meshes=batch(...args),parts=[];
    for(const mesh of meshes){
      record(mesh.geometry);record(mesh.material);let start=0;
      for(const piece of args[0].filter(piece=>piece.surface===mesh.material)){
        const count=piece.shape.index?.count??piece.shape.getAttribute('position').count;
        parts.push({mesh,start,count,shape:piece.shape});start+=count;
      }
      assert.equal(start,mesh.geometry.getAttribute('position').count,'Every actual merged vertex belongs to a measured primitive');
    }
    batches.push({parent:args[1],parts});return meshes;
  };
  const scene=new THREE.Scene(),update=createFootballEnvironment(scene,r,scenario,options);
  scene.updateMatrixWorld(true);
  const decks=scene.children.filter(object=>object.name.startsWith(prefix));
  const backings=scene.children.filter(object=>object.name.startsWith(backingPrefix));
  return {scene,r,update,owned,batches,decks,backings,ends:decks.filter(group=>group.name.startsWith(endPrefix)),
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
    children:object.children.filter(child=>!child.name.startsWith(prefix)&&!child.name.startsWith(backingPrefix)).map(visit)
  });
  return visit(scene);
}
const bounds=group=>new THREE.Box3().setFromObject(group);
const close=(actual,expected,message)=>assert.ok(Math.abs(actual-expected)<1e-5,`${message}: ${actual} vs ${expected}`);

for(const [size,length,width,opening,clearance] of [
  [11,105,65,7.32,2.44],[9,60,40,5,2],[7,45,40,5,2],[5,40,20,3,2],
  // The separate school practice renderer has always specified frame centres.
  [null,32,21,5.11,2.005]
])test(`${size??'practice'} pitch and clear goal openings at both ends`,()=>{
  const f=size&&fieldFor(size);
  const pitch=f?{width:f.x*200+54,height:f.z*200+56}:{width:3200,height:2100};
  const {scene,cleanup}=environment(pitch,f?{matchGoal:{width:f.goal*2,height:f.bar}}:{});
  try{
    const goals=scene.children.filter(g=>g.name==='football-goal').sort((a,b)=>a.position.x-b.position.x);
    assert.equal(goals.length,2);
    if(f){
      const paint=bounds(scene.getObjectByName('football-pitch-markings')).getSize(new THREE.Vector3());
      close(paint.x-.089,length,'Goal line centres');
      close(paint.z-.089,width,'Touchline centres');
    }
    for(const [i,goal] of goals.entries()){
      close(goal.position.x,(i?1:-1)*(f?length/2:length/2-.27),'Frame on goal line');
      const origin=new THREE.Vector3(goal.position.x,1,0);
      const frame=goal.children.filter(n=>n.isMesh);
      const distance=(dy,dz)=>new THREE.Raycaster(origin,new THREE.Vector3(0,dy,dz)).intersectObjects(frame)[0].distance;
      close(distance(0,-1),opening/2,'Left inside edge');
      close(distance(0,1),opening/2,'Right inside edge');
      close(1+distance(1,0),clearance,'Underside of bar');
    }
  }finally{cleanup();}
});
const triangleCount=groups=>groups.flatMap(group=>group.children).reduce((total,mesh)=>
  total+(mesh.geometry.index?.count??mesh.geometry.getAttribute('position').count)/3,0);
function worldVertices(mesh){
  const position=mesh.geometry.getAttribute('position');
  return Array.from({length:position.count},(_,i)=>new THREE.Vector3().fromBufferAttribute(position,i).applyMatrix4(mesh.matrixWorld));
}
function partBounds({mesh,start,count}){
  const box=new THREE.Box3(),point=new THREE.Vector3(),position=mesh.geometry.getAttribute('position');
  for(let i=start;i<start+count;i++)box.expandByPoint(point.fromBufferAttribute(position,i).applyMatrix4(mesh.matrixWorld));
  return box;
}
function instanceBounds(mesh,index){
  const matrix=new THREE.Matrix4();mesh.getMatrixAt(index,matrix);matrix.premultiply(mesh.matrixWorld);
  const box=new THREE.Box3(),point=new THREE.Vector3(),position=mesh.geometry.getAttribute('position');
  for(let i=0;i<position.count;i++)box.expandByPoint(point.fromBufferAttribute(position,i).applyMatrix4(matrix));
  return box;
}
const axes=['x','y','z'],overlap=(a,b)=>axes.map(axis=>Math.min(a.max[axis],b.max[axis])-Math.max(a.min[axis],b.min[axis]));
const separation=(a,b)=>Math.hypot(...overlap(a,b).map(value=>Math.max(0,-value)));
const positiveVolume=(a,b)=>overlap(a,b).every(value=>value>1e-5);
const batchParts=(fixture,parent)=>fixture.batches.filter(batch=>batch.parent===parent).flatMap(batch=>batch.parts);
function backingCoordinates(group,size){
  const end=group.name.startsWith(backingPrefix+'end '),radial=end?'x':'z',across=end?'z':'x';
  const box=bounds(group),centre=box.getCenter(new THREE.Vector3()),side=Math.sign(centre[radial]);
  const radius=(end?size.width:size.height)/200,length=((end?size.height:size.width)/100+2.92)/2;
  const local=world=>new THREE.Box3().setFromPoints([
    new THREE.Vector3(world.min[across]-centre[across],world.min.y,side*world.min[radial]-radius),
    new THREE.Vector3(world.max[across]-centre[across],world.max.y,side*world.max[radial]-radius)
  ]);
  return {end,radial,across,centre,side,radius,length,local};
}
function finiteMeshHits(camera,target,objects){
  const direction=target.clone().sub(camera),length=direction.length();
  return new THREE.Raycaster(camera,direction.divideScalar(length),0,length).intersectObjects(objects,true);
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
// Independent convex-hull oracle: enumerate all triples of the camera and
// expanded play vertices, rather than the product guard's fixed edges/faces.
function playSweep(size,camera){
  const w=size.width/200+.24,d=size.height/200+.24,tolerance=1e-9;
  const vertices=[camera.clone(),...Array.from({length:8},(_,i)=>
    new THREE.Vector3(i&1?w:-w,i&2?2.2:-.08,i&4?d:-d))],planes=[];
  for(let i=0;i<vertices.length;i++)for(let j=i+1;j<vertices.length;j++)for(let k=j+1;k<vertices.length;k++){
    const plane=new THREE.Plane().setFromCoplanarPoints(vertices[i],vertices[j],vertices[k]);
    if(plane.normal.lengthSq()<.5)continue;
    const distances=vertices.map(point=>plane.distanceToPoint(point)),min=Math.min(...distances),max=Math.max(...distances);
    if(min< -tolerance&&max>tolerance)continue;
    if(max>tolerance)plane.negate();
    // Expand outward by the measured residual and a numerical margin. Every
    // hull vertex stays inside; a positive separation cannot be a rounding gap.
    plane.constant-=Math.max(0,...vertices.map(point=>plane.distanceToPoint(point)))+tolerance;
    planes.push(plane);
  }
  return {vertices,planes};
}
function separatedFromSweep(planes,box){
  const corners=Array.from({length:8},(_,i)=>new THREE.Vector3(
    i&1?box.max.x:box.min.x,i&2?box.max.y:box.min.y,i&4?box.max.z:box.min.z));
  return planes.some(plane=>corners.every(point=>plane.distanceToPoint(point)>1e-7));
}
const pitchTargets=scenario=>[-scenario.width/200,scenario.width/200].flatMap(x=>[0,2].flatMap(y=>
  [-scenario.height/200,scenario.height/200].map(z=>new THREE.Vector3(x,y,z))));
const hiddenNames=groups=>groups.filter(group=>!group.visible).map(group=>group.name).sort();
function visibilitySnapshot(fixture){
  const eaves=fixture.scene.getObjectByName('Stadium eaves');
  return {decks:hiddenNames(fixture.decks),backings:hiddenNames(fixture.backings),roofs:hiddenNames(fixture.scene.children.filter(object=>object.name.startsWith('Stadium roof '))),
    eaves:eaves.count,trimVisible:eaves.visible,matrices:Array.from(eaves.instanceMatrix.array.slice(0,eaves.count*16))};
}

for(const size of dimensions)test(`${size.width/100}x${size.height/100} stadium preserves its eight tiers and adds bounded rear backing`,()=>{
  const plain=environment(size),off=environment(size,{upperDeck:false}),full=environment(size,{upperDeck:true});
  try{
    assert.equal(plain.decks.length,0);assert.equal(off.decks.length,0);
    assert.equal(plain.backings.length,0);assert.equal(off.backings.length,0);
    assert.deepEqual(nonDeckSnapshot(off.scene),nonDeckSnapshot(plain.scene),'The default Drill path stays lightweight');
    assert.deepEqual(nonDeckSnapshot(full.scene),nonDeckSnapshot(off.scene),'Roofs, lower seating, crowd, LED geometry and transforms stay unchanged');
    assert.equal(full.decks.length,8);assert.equal(full.sides.length,4);assert.equal(full.ends.length,4);
    assert.equal(tierDigest(full.sides),size.sideDigest,'Existing side tiers retain their exact main geometry and surfaces');
    assert.equal(tierDigest(full.decks),size.tierDigest,'All eight accepted tiers retain their actual merged attributes, transforms and surfaces');
    const meshes=full.decks.flatMap(group=>group.children),materials=new Set(meshes.map(mesh=>mesh.material));
    const endMeshes=full.ends.flatMap(group=>group.children),sideMaterials=new Set(full.sides.flatMap(group=>group.children).map(mesh=>mesh.material));
    assert.equal(meshes.length,16);assert.equal(endMeshes.length,8);
    assert.equal(new Set(meshes.map(mesh=>mesh.geometry)).size,16);assert.equal(materials.size,2);
    assert.ok(endMeshes.every(mesh=>sideMaterials.has(mesh.material)),'All ends reuse the two actual side-tier material identities');
    assert.equal(full.owned.geometries.size-off.owned.geometries.size,24);
    assert.equal(full.owned.materials.size-off.owned.materials.size,2);
    assert.equal(full.owned.textures.size,off.owned.textures.size,'Enabling every tier creates no maps');
    assert.equal(triangleCount(full.sides),size.sideTriangles);assert.equal(triangleCount(full.ends),size.endTriangles);
    assert.equal(triangleCount(full.decks),size.sideTriangles+size.endTriangles);
    assert.equal(full.backings.length,8);assert.equal(triangleCount(full.backings),576);
    const backingMeshes=full.backings.flatMap(group=>group.children),stone=full.decks[0].children.find(mesh=>mesh.material.color.getHex()===0x82908c).material;
    assert.equal(backingMeshes.length,8);assert.equal(new Set(backingMeshes.map(mesh=>mesh.geometry)).size,8);
    assert.ok(backingMeshes.every(mesh=>mesh.material===stone),'Every backing reuses the actual original stone identity');
    for(const group of full.backings){
      assert.equal(group.children.length,1);const mesh=group.children[0],box=bounds(group),coordinates=backingCoordinates(group,size);
      assert.ok(mesh instanceof THREE.Mesh&&!mesh.isInstancedMesh&&full.owned.geometries.has(mesh.geometry));
      assert.equal(mesh.castShadow,false);assert.equal(mesh.receiveShadow,false);
      assert.equal(mesh.material.transparent,false);assert.equal(mesh.material.opacity,1);
      assert.ok(!Object.values(mesh.material).some(value=>value?.isTexture));
      for(const attribute of Object.values(mesh.geometry.attributes))assert.ok([...attribute.array].every(Number.isFinite));
      assert.equal(mesh.geometry.getAttribute('position').count,216,'Exactly six closed boxes are merged into one opaque batch');
      const local=coordinates.local(box);
      close(local.min.x,-coordinates.length/2+.12,'Inset transverse start');close(local.max.x,coordinates.length/2-.12,'Inset transverse end');
      close(local.min.z,8.65,'Backing inner radial bound');close(local.max.z,9.05,'Backing outer radial bound');
      close(box.min.y,-.04,'Pier base');close(box.max.y,7.70,'Pier rear-wall joint');
    }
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

test('actual backing boxes retain recessed open bays without self-intersection or exposed coplanar faces',()=>{
  for(const size of dimensions){
    const fixture=environment(size,{upperDeck:true});
    try{
      assert.equal(fixture.backings.length,8);let joints=0;
      for(const group of fixture.backings){
        const coordinates=backingCoordinates(group,size),{length,local,centre,radial,across,side,radius}=coordinates,clear=length-.88;
        const parts=batchParts(fixture,group);assert.equal(parts.length,6);
        assert.ok(parts.every(part=>part.shape===fixture.r.box&&part.count===36));
        const boxes=parts.map(part=>local(partBounds(part)));
        const expected=[
          [[-length/2+.12,-.04,8.65],[-length/2+.44,7.70,9.05]],
          [[length/2-.44,-.04,8.65],[length/2-.12,7.70,9.05]],
          [[-clear/2,2.64,8.65],[clear/2,2.80,9.05]],
          [[-clear/2,3.90,8.65],[clear/2,4.05,9.05]],
          [[-clear/2,2.80,8.73],[-clear*.22,3.90,8.89]],
          [[clear*.22,2.80,8.73],[clear/2,3.90,8.89]]
        ];
        for(const [min,max] of expected)assert.equal(boxes.filter(box=>[
          ...box.min.toArray().map((value,i)=>Math.abs(value-min[i])),...box.max.toArray().map((value,i)=>Math.abs(value-max[i]))
        ].every(delta=>delta<1e-5)).length,1,'Each approved interval matches one actual merged box');
        const panels=boxes.filter(box=>Math.abs(box.max.y-box.min.y-1.10)<1e-5).sort((a,b)=>a.min.x-b.min.x);
        assert.equal(panels.length,2);close(panels[1].min.x-panels[0].max.x,clear*.44,'The central bay remains 44% open');
        close(panels[0].min.z-8.65,.08,'Panel fronts are recessed behind the frame');
        const world=(t,y,q)=>{
          const point=new THREE.Vector3();point[across]=centre[across]+t;point[radial]=side*(radius+q);point.y=y;return point;
        };
        assert.equal(finiteMeshHits(world(0,3.35,9.6),world(0,3.35,8.0),[group]).length,0,'A finite ray passes through the actual open bay');
        for(const panel of panels){
          const t=(panel.min.x+panel.max.x)/2;
          assert.ok(finiteMeshHits(world(t,3.35,9.6),world(t,3.35,8.0),[group]).length>0,'The adjacent recessed panel is real solid geometry');
        }
        for(let i=0;i<boxes.length;i++)for(let j=i+1;j<boxes.length;j++){
          const a=boxes[i],b=boxes[j],depths=overlap(a,b);
          assert.equal(positiveVolume(a,b),false,'Backing pieces must not intersect in volume');
          if(depths.filter(value=>Math.abs(value)<1e-5).length===1&&depths.filter(value=>value>1e-5).length===2)joints++;
          for(let axis=0;axis<3;axis++)for(const face of ['min','max']){
            const samePlane=Math.abs(a[face][axes[axis]]-b[face][axes[axis]])<1e-5;
            assert.ok(!samePlane||depths.some((value,index)=>index!==axis&&value<=1e-5),
              'Equal outward faces cannot overlap with positive exposed area');
          }
        }
      }
      assert.equal(joints,80,'Ten actual internal butt-face joints per backing frame');
    }finally{fixture.cleanup();}
  }
});

test('backing preserves lower geometry clearances and classifies actual ground, roof and rear-wall joints',()=>{
  for(const size of dimensions){
    const fixture=environment(size,{upperDeck:true});
    try{
      assert.equal(fixture.backings.length,8);
      const rootBatches=fixture.batches.filter(batch=>batch.parent===fixture.scene);
      const colour=part=>part.mesh.material.color.getHex();
      const lower=rootBatches.filter(batch=>batch.parts.some(part=>colour(part)===0x788482));
      const dugouts=rootBatches.filter(batch=>batch.parts.some(part=>colour(part)===0x50646b));
      const fittings=rootBatches.filter(batch=>batch.parts.some(part=>colour(part)===0xeee2bd));
      assert.equal(lower.length,1);assert.equal(dugouts.length,1);assert.equal(fittings.length,1);
      const seats=[],crowd=[];
      for(const mesh of fixture.scene.children.filter(object=>object.isInstancedMesh&&object.name!=='Stadium eaves')){
        const destination=mesh.material.roughness===.82?seats:crowd;
        for(let index=0;index<mesh.count;index++)destination.push(instanceBounds(mesh,index));
      }
      assert.ok(seats.length>100&&crowd.length>100,'Actual transformed seat and spectator instances are measured');
      const led=fixture.scene.children.filter(object=>object.name.startsWith('Stadium LED '));assert.equal(led.length,6);
      const eaves=fixture.scene.getObjectByName('Stadium eaves');assert.equal(eaves.count,8);
      const buckets=[
        ['lower treads',lower[0].parts.filter(part=>colour(part)===0x788482).map(partBounds),.059],
        ['lower seats and backs',seats,.229],['crowd',crowd,.337],
        ['dugouts',dugouts[0].parts.map(partBounds),4.51],['LED panels',led.map(bounds),6.12],
        ['roof posts and barriers',lower[0].parts.filter(part=>colour(part)!==0x788482).map(partBounds),.547],
        ['floodlights and corner fittings',fittings[0].parts.map(partBounds),4.958],
        ['eaves',Array.from({length:eaves.count},(_,index)=>instanceBounds(eaves,index)),4.374]
      ];
      const frameParts=fixture.backings.flatMap(group=>batchParts(fixture,group)),frames=frameParts.map(partBounds);
      assert.equal(frames.length,48);
      for(const [name,existing,minimum] of buckets){
        assert.ok(existing.length>0);let nearest=Infinity;
        for(const frame of frames)for(const box of existing){
          assert.equal(positiveVolume(frame,box),false,`No unintended contact with ${name}`);
          nearest=Math.min(nearest,separation(frame,box));
        }
        assert.ok(nearest>minimum,`${name} retains measured clearance: ${nearest}m`);
      }
      const roofs=fixture.scene.children.filter(object=>object.name.startsWith('Stadium roof '));assert.equal(roofs.length,8);
      const roofBounds=roofs.map(bounds),upper=fixture.decks.flatMap(group=>batchParts(fixture,group));
      const ground=fixture.scene.children.find(object=>object.isMesh&&object.geometry.type==='PlaneGeometry'&&object.material.color.getHex()===0x52663c);
      assert.ok(ground);const groundBounds=bounds(ground);close(groundBounds.min.y,-.018,'Actual surrounding ground level');
      let rearJoints=0,roofJoints=0,groundJoints=0;
      for(let index=0;index<frameParts.length;index++){
        const part=frameParts[index],frame=frames[index],pier=frame.max.y-frame.min.y>7;
        for(const old of upper){
          const oldBox=partBounds(old);if(!positiveVolume(frame,oldBox))continue;
          assert.ok(pier&&old.mesh.parent.name===part.mesh.parent.name.replace('Stadium backing','Stadium upper deck'));
          assert.equal(old.mesh.material.color.getHex(),0x82908c);close(oldBox.min.y,7.67,'Only the accepted rear stone is joined');
          const joint=overlap(frame,oldBox).sort((a,b)=>a-b);
          for(const [i,wanted] of [.03,.09,.32].entries())close(joint[i],wanted,'Designed rear-wall joint dimension');
          rearJoints++;
        }
        if(!pier){
          assert.ok(roofBounds.every(roof=>separation(frame,roof)>.074),'Headers, sills and panels retain roof clearance');continue;
        }
        assert.ok(frame.min.y<groundBounds.min.y&&frame.max.y>groundBounds.max.y,'Pier crosses the real ground plane');
        for(const axis of ['x','z'])assert.ok(frame.min[axis]>groundBounds.min[axis]&&frame.max[axis]<groundBounds.max[axis]);
        assert.ok(groundBounds.min.y-frame.min.y>.021,'No exposed coplanar pier bottom');groundJoints++;
        const axis=frame.getCenter(new THREE.Vector3()),above=axis.clone(),below=axis.clone();above.y=10;below.y=-1;
        const down=finiteMeshHits(above,below,roofs),up=finiteMeshHits(below,above,roofs);
        assert.ok(down.length&&up.length,'Both roof slab faces are hit by the actual vertical pier axis');
        assert.equal(down[0].object,up[0].object,'Both hits belong to the same actual roof section');
        assert.ok(up[0].point.y>4.42&&up[0].point.y<4.44&&down[0].point.y>4.56&&down[0].point.y<4.58);
        close(down[0].point.y-up[0].point.y,.14/Math.cos(.065),'Actual sloped roof thickness along the pier');
        const normal=down[0].face.normal.clone().applyNormalMatrix(new THREE.Matrix3().getNormalMatrix(down[0].object.matrixWorld));
        close(Math.acos(Math.abs(normal.y)),.065,'Pier is not parallel to the contacted roof surface');roofJoints++;
      }
      assert.equal(groundJoints,16);assert.equal(roofJoints,16);assert.equal(rearJoints,16);
    }finally{fixture.cleanup();}
  }
});

test('full camera-to-play sweep detects an obstruction missed by all eight corner rays',()=>{
  const size={width:200,height:200},camera=new THREE.Vector3(0,1.1,-5),{vertices,planes}=playSweep(size,camera);
  const obstruction=new THREE.Box3(new THREE.Vector3(-.05,1.05,-2.05),new THREE.Vector3(.05,1.15,-1.95));
  assert.ok(vertices.slice(1).every(point=>!finiteSegmentHits(camera,point,obstruction)),'Every corner ray misses the central obstruction');
  assert.ok(finiteSegmentHits(camera,new THREE.Vector3(0,1.1,0),obstruction),'An interior play ray hits the obstruction');
  assert.ok(planes.length>0&&planes.every(plane=>vertices.every(point=>plane.distanceToPoint(point)<=0)));
  assert.equal(separatedFromSweep(planes,obstruction),false,'The complete hull cannot separate an interior obstruction');
  const clear=new THREE.Box3(new THREE.Vector3(3,.8,-2.1),new THREE.Vector3(3.1,1.2,-1.9));
  assert.equal(separatedFromSweep(planes,clear),true,'All eight corners of a clear box have a strict separating plane');
});

test('every backing sector has an actual solid-pier obstruction while its seven neighbours and far sectors survive',()=>{
  for(const size of dimensions){
    const fixture=environment(size,{upperDeck:true});
    try{
      assert.equal(fixture.backings.length,8);
      for(const group of fixture.backings){
        const {radial,across,side,radius,end}=backingCoordinates(group,size);
        const piers=batchParts(fixture,group).map(partBounds).filter(box=>box.max.y-box.min.y>7);
        assert.equal(piers.length,2);
        const pier=piers.sort((a,b)=>Math.abs(a.getCenter(new THREE.Vector3())[across])-Math.abs(b.getCenter(new THREE.Vector3())[across]))[0];
        const centre=pier.getCenter(new THREE.Vector3()),acrossPitch=(end?size.height:size.width)/200,half=Math.sign(centre[across]);
        const camera=centre.clone();camera[radial]=side*(radius+9.2);camera.y=1.6;
        // Wide pitches need a slightly more transverse eye to keep the full
        // play sweep clear of the seam. The ray still crosses the inner pier.
        camera[across]=half*Math.max(Math.abs(centre[across]),acrossPitch*.05+.1);
        const target=camera.clone();target[radial]=side*(radius-.1);target.y=1.1;
        target[across]=camera[across]+(centre[across]-camera[across])*(target[radial]-camera[radial])/(centre[radial]-camera[radial]);
        assert.ok(Math.abs(target.x)<size.width/200&&Math.abs(target.z)<size.height/200,'The target is inside the real pitch');
        const hits=finiteMeshHits(camera,target,[group]);assert.ok(hits.length>0,'The witness hits real solid triangles, not the empty bay');
        assert.ok(pier.clone().expandByScalar(1e-5).containsPoint(hits[0].point),'The hit is on the measured inner pier');
        const {planes}=playSweep(size,camera);
        fixture.update(camera);assert.deepEqual(hiddenNames(fixture.backings),[group.name],'Only the obstructing backing sector is hidden');
        assert.deepEqual(hiddenNames(fixture.decks),[],'The original upper tiers remain visible above this low camera');
        for(const neighbour of fixture.backings.filter(value=>value!==group)){
          assert.ok(pitchTargets(size).every(point=>!finiteSegmentHits(camera,point,bounds(neighbour))),'Independent finite play rays clear the other seven bounds');
          assert.ok(separatedFromSweep(planes,bounds(neighbour)),
            'All eight actual neighbour AABB corners are strictly separated from the complete expanded play sweep');
          assert.equal(neighbour.visible,true);
        }
      }
      fixture.update(new THREE.Vector3(0,1.6,0));assert.deepEqual(hiddenNames(fixture.backings),[],'Returning onto the pitch restores all eight backings');
    }finally{fixture.cleanup();}
  }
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
    const merged=[...fixture.decks,...fixture.backings].flatMap(group=>group.children.map(mesh=>mesh.geometry));
    assert.equal(merged.length,24);assert.ok(merged.every(geometry=>counts.has(geometry)));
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
