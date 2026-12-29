import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {createPlayerRaster} from '../src/lib/mobile/football-iq-raster.ts';
import {createFootballAthletes,poseFootballAthlete} from '../src/lib/mobile/football-iq-athlete.ts';

// Use the real low-detail geometry, skin, kit slots, and shirt-number morphs.
// Provide raw texels for the UV checks so no GPU or DOM is required.
const athlete=createFootballAthletes({
  geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
  standard:(color,params)=>new THREE.MeshStandardMaterial({color,...params}),
  canvasMap:()=>({map:new THREE.Texture()}),imageMap:()=>new THREE.Texture()
});
const camera=(near=.1)=>{
  const result=new THREE.PerspectiveCamera(42,1,near,40);
  result.position.set(0,.9,3);
  return result;
};
const createTarget=()=>{
  const width=320,height=320;
  const data=new Uint8ClampedArray(width*height*4);
  const depth=new Float32Array(width*height).fill(Infinity);
  return {image:{width,height,data},depth};
};
const draw=createPlayerRaster();
function render(people,eye=camera()){
  const {image,depth}=createTarget();
  for(const person of people)draw(person,eye,image,depth);
  return {data:image.data,depth};
}
const count=depth=>depth.reduce((sum,z)=>sum+Number.isFinite(z),0);

test('the actual skinned low detail player follows a pose and an exact reverse seek',()=>{
  const player=athlete({id:9,attacker:true}),eye=camera();
  assert.equal(player.distantMesh.visible,false);
  const first=render([player],eye);
  assert.ok(count(first.depth)>8000);
  assert.ok(first.depth.every(z=>z===Infinity||z>2.75&&z<3.25));
  const palette=new Set();
  for(let i=0;i<first.depth.length;i++)if(first.data[i*4+3])palette.add(first.data[i*4]);
  assert.ok(palette.size>90);
  const bone=player.rightArm.root;
  bone.rotation.x=1.36;
  const changed=render([player],eye);
  assert.ok(changed.depth.some((z,i)=>z!==first.depth[i]));
  bone.rotation.x=0;
  assert.deepEqual(render([player],eye),first);
  assert.equal(player.distantMesh.visible,false);
});

test('positive camera depth matches Three skinned-mesh intersections in a running pose',()=>{
  const player=athlete({id:11,attacker:true}),eye=camera();
  poseFootballAthlete(player,100,.05,true,9,.21,.23);
  player.group.position.z=.19;
  const ray=new THREE.Raycaster();
  for(const near of [false,true]){
    const mesh=near?player.mesh:player.distantMesh;
    // The first sample is already posed. A subsequent turn must use the
    // same cached body without retaining the first skeleton transform.
    for(const angle of [.56,-.34]){
      player.group.rotation.y=angle;
      const {image,depth}=createTarget();
      draw(player,eye,image,depth,near);
      let checked=0;
      for(let row=68;row<=156;row+=11){
        const column=160;
        ray.setFromCamera({x:(column+.5)/160-1,y:1-(row+.5)/160},eye);
        const [hit]=ray.intersectObject(mesh);
        if(!hit)continue;
        const distance=-hit.point.applyMatrix4(eye.matrixWorldInverse).z;
        assert.ok(Math.abs(distance-depth[row*320+column])<.0001);
        checked++;
      }
      assert.ok(checked>=6);
    }
  }
});

test('nearest player wins regardless of draw order and earlier depth blocks a player',()=>{
  const back=athlete({id:5,attacker:false}),front=athlete({id:9,attacker:true});
  back.group.position.set(.13,0,-.8);
  assert.deepEqual(render([back,front]),render([front,back]));
  const {image,depth}=createTarget();
  image.data.fill(123);depth.fill(1);
  draw(front,camera(),image,depth);
  assert.ok(image.data.every(value=>value===123)&&depth.every(z=>z===1));
});

test('hidden and off-screen actors skip the surface, and near clipping is bounded',()=>{
  const player=athlete({id:7,attacker:true});
  player.group.visible=false;
  assert.equal(count(render([player]).depth),0);
  player.group.visible=true;player.group.position.x=-6;
  assert.equal(count(render([player]).depth),0);
  player.group.position.x=0;
  const clipped=render([player],camera(2.94));
  assert.ok(count(clipped.depth)>0&&count(clipped.depth)<count(render([player]).depth));
  assert.ok(clipped.depth.every(z=>z>=2.94-1e-6));
});

test('perspective UVs preserve both halves of a kit atlas and a late texture refresh',()=>{
  const player=athlete({id:9,attacker:true});
  const material=player.distantMesh.material[2];
  const map=new THREE.DataTexture(new Uint8Array([0,255,0,255,0,0,255,255]),1,2);
  material.map=map;
  function colours(){
    const {data}=render([player]);
    let blue=0,green=0;
    for(let i=0;i<data.length;i+=4){
      if(data[i+2]>data[i]+100)blue++;
      if(data[i+1]>data[i]+100)green++;
    }
    return {blue,green};
  }
  const both=colours();
  assert.ok(both.green>300&&both.blue>300);
  map.image.data=new Uint8Array([0,255,0,255,0,255,0,255]);
  map.needsUpdate=true;
  const changed=colours();
  assert.equal(changed.blue,0);
  assert.equal(changed.green,both.green+both.blue);
});
