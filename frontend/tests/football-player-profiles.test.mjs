import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {createFootballPlayers} from '../src/lib/football/players.ts';
import near from '../src/lib/football/player-mesh.json' with {type:'json'};
import distant from '../src/lib/football/player-mesh-low.json' with {type:'json'};

// The CPU path uses the same scene factory, material variants, 14-bone rig
// and morph-then-skin transforms as a match. Only bitmap drawing is inert.
const make=createFootballPlayers({
  geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
  standard:(color,params)=>new THREE.MeshStandardMaterial({color,...params}),
  canvasMap:()=>({map:new THREE.Texture()}),imageMap:()=>new THREE.Texture()
});
function player(id){
  const model=make({id,kit:'home'});
  model.group.updateMatrixWorld(true);
  return model;
}
function members(mesh,slot){
  const g=mesh.geometry,{start,count}=g.groups[slot];
  return new Set(g.index.array.subarray(start,start+count));
}
const points=(mesh,slot)=>[...members(mesh,slot)].map(i=>mesh.getVertexPosition(i,new THREE.Vector3()));
const box=(list)=>new THREE.Box3().setFromPoints(list);
const width=(list)=>box(list).getSize(new THREE.Vector3()).x;

test('shared profiles visibly change build and haircut at both distances, without adding triangles or material groups',()=>{
  const models=[2,7,9,11].map(player);
  for(const [level,vertices,triangles] of [['mesh',10702,17751],['distantMesh',3509,5002]]){
    const [short,lean,swept,taper]=models.map(p=>p[level]),g=short.geometry;
    assert.equal(g.attributes.position.count,vertices);
    assert.equal(g.index.count,3*triangles);
    assert.equal(g.groups.length,10);
    assert.equal(g.morphAttributes.position.length,3);
    for(const model of models){
      assert.equal(model[level].geometry,g);
      assert.equal(model.mesh.skeleton,model.distantMesh.skeleton);
      assert.deepEqual(model.mesh.morphTargetInfluences,model.distantMesh.morphTargetInfluences);
    }
    const a=points(short,6),b=points(swept,6),c=points(taper,6);
    assert.ok(box(b).max.y>box(a).max.y+.03);
    assert.ok(width(c)>width(a)+.015);
    const crownHeight=box(b).max.y;
    const crest=b.filter(p=>p.y>crownHeight-.022);
    assert.ok(box(crest).getCenter(new THREE.Vector3()).x>.014,'Swept crown is asymmetrical');
    assert.ok(width(points(short,3))>width(points(lean,3))+.018,'Shirt and deltoid silhouette varies');
    const jaw=actor=>points(actor,0).filter(p=>p.y>1.548&&p.y<1.582&&p.z>.08);
    assert.ok(width(jaw(short))>width(jaw(lean))+.005,'Jaw line varies with the head shape');
  }
});

test('both head profiles follow the animated head bone at the full glance and pitch limits',()=>{
  for(const id of [9,11]){
    const model=player(id);
    // Capture the actual bind pose before either animation, including profile morphs.
    const rest=new Map();
    for(const mesh of [model.mesh,model.distantMesh]){
      const vertices=new Map();
      for(const slot of [6,9])for(const i of members(mesh,slot))
        vertices.set(i,mesh.getVertexPosition(i,new THREE.Vector3()));
      rest.set(mesh,vertices);
    }
    for(const [yaw,pitch] of [[.65,.3],[-.65,-.3]]){
      model.body.rotation.set(.4,.1,.07);
      model.head.rotation.set(pitch,yaw,0);
      model.group.updateMatrixWorld(true);
      for(const mesh of [model.mesh,model.distantMesh]){
        const bone=mesh.skeleton.bones.indexOf(model.head);
        const transform=model.head.matrixWorld.clone().multiply(mesh.skeleton.boneInverses[bone]);
        for(const slot of [6,9])for(const i of members(mesh,slot)){
          const from=rest.get(mesh).get(i).clone();
          const actual=mesh.getVertexPosition(i,new THREE.Vector3());
          assert.ok(actual.distanceTo(from.applyMatrix4(transform))<1e-6,'No floating eye or hair vertex');
        }
      }
    }
  }
});

test('the sweep covers both temples and a loose grip does not pull individual fingers apart',()=>{
  const model=player(9);
  for(const [mesh,source] of [[model.mesh,near],[model.distantMesh,distant]]){
    const g=mesh.geometry,base=g.attributes.position;
    for(const i of members(mesh,6)){
      const before=base.getX(i);
      const after=mesh.getVertexPosition(i,new THREE.Vector3()).x;
      assert.ok(Math.abs(after)+1e-6>=Math.abs(before),'No strand pulled through the side of the scalp');
    }
    for(const i of members(mesh,0)){
      if(base.getY(i)>1.733)assert.ok(g.attributes.color.getX(i)<.1,'The scalp is shaded under the crown');
    }
    // Measure both sides of each authored finger against the pinned source.
    // The previous per-vertex curl stretched some edges several times over.
    const bytes=Buffer.from(source.position,'base64');
    const original=new THREE.BufferAttribute(new Int16Array(bytes.buffer,bytes.byteOffset,bytes.byteLength/2),3);
    const a=new THREE.Vector3(),b=new THREE.Vector3();
    const length=(positions,i,j)=>a.fromBufferAttribute(positions,i).distanceTo(b.fromBufferAttribute(positions,j));
    const {start,count}=g.groups[1];
    for(let n=start;n<start+count;n+=3)for(let k=0;k<3;k++){
      const i=g.index.getX(n+k),j=g.index.getX(n+(k+1)%3);
      const authored=length(original,i,j)/source.positionScale;
      assert.ok(length(base,i,j)<authored*1.8+.0002,'The bend retains each fingertip and knuckle');
    }
  }
});

test('appearance changes do not move the boot, sole, ankle or wrist, or overwrite the shared geometry',()=>{
  const a=player(2),b=player(9),c=player(11);
  for(const key of ['mesh','distantMesh']){
    const mesh=a[key],g=mesh.geometry;
    for(const slot of [1,4,7,8]){
      for(const i of members(mesh,slot)){
        if(slot===4&&g.attributes.position.getY(i)>.15)continue;
        const ref=mesh.getVertexPosition(i,new THREE.Vector3());
        for(const other of [b[key],c[key]])assert.ok(ref.distanceTo(other.getVertexPosition(i,new THREE.Vector3()))<1e-6);
      }
    }
    assert.ok(Math.abs(box(points(mesh,7)).max.z-.207)<.001);
    assert.ok(Math.abs(box(points(mesh,4)).min.y)<.002);
    assert.equal(g.attributes.color.count,g.attributes.position.count);
    assert.equal(g.attributes.color.normalized,true);
    for(const slot of [0,2,3,4,5,6])assert.ok(mesh.material[slot].vertexColors);
    const first=a[key].morphTargetInfluences.slice();
    b[key].morphTargetInfluences[0]=0;
    assert.deepEqual(a[key].morphTargetInfluences,first);
  }
});
