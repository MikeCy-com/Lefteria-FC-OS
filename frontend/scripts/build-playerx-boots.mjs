// Offline only. Run with the supplied PlayerX-Boots.glb to rebuild the two
// compact LODs. Both feet share a texture, UVs and mirrored local geometry.
import {createHash} from 'node:crypto';
import {readFileSync,writeFileSync} from 'node:fs';
import {execFileSync} from 'node:child_process';
import assert from 'node:assert/strict';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {MeshoptSimplifier} from 'three/addons/libs/meshopt_simplifier.module.js';

const file=readFileSync(process.argv[2]);
const sha256=createHash('sha256').update(file).digest('hex');
assert.equal(sha256,'ce4455b4e8cd7dc1b94c5a34e0ce7ff407fb5c807446ffa1db65f2934c7e62fe');
globalThis.self=globalThis;
let jpeg;
globalThis.createImageBitmap=async blob=>{
  jpeg=Buffer.from(await blob.arrayBuffer());
  return {width:1024,height:1024};
};
const pair=await new GLTFLoader().parseAsync(new Uint8Array(file).buffer,'');
const [left,right]=pair.scene.children;
assert.equal(left.material.map,right.material.map);
for(const [mesh,sign] of [[left,-1],[right,1]]){
  assert.deepEqual(mesh.position.toArray(),[sign*.101,.08,0]);
}
const {position,normal,uv}=right.geometry.attributes;
for(const name of ['position','normal','uv']){
  const a=left.geometry.attributes[name].array,b=right.geometry.attributes[name].array;
  assert.equal(a.length,b.length);
  for(let i=0;i<a.length;i++)assert.equal(a[i],name!=='uv'&&i%3===0?-b[i]:b[i]);
}
const ix=right.geometry.index.array,lx=left.geometry.index.array;
for(let i=0;i<ix.length;i+=3)assert.deepEqual([...lx.subarray(i,i+3)],[ix[i],ix[i+2],ix[i+1]]);

// Protect ground contacts, heel and strike extents during simplification.
// Keep UV seams intact, particularly around the laces and the heel panel.
const lock=new Uint8Array(position.count),attributes=new Float32Array(position.count*5);
for(let i=0;i<position.count;i++){
  const x=position.getX(i),y=position.getY(i),z=position.getZ(i);
  if(y<-.07999||z<-.08195||z>.20695||Math.abs(x)>.04915)lock[i]=1;
  attributes.set([normal.getX(i),normal.getY(i),normal.getZ(i),uv.getX(i),uv.getY(i)],5*i);
}
await MeshoptSimplifier.ready;
function compact(target,maxVertices){
  const [faces]=MeshoptSimplifier.simplifyWithAttributes(ix,position.array,3,attributes,5,
    [.04,.04,.04,.3,.3],lock,target*3,1,[]);
  const remap=new Map(),vertices=[];
  const indices=Uint16Array.from(faces,i=>{
    if(!remap.has(i)){
      remap.set(i,remap.size);
      vertices.push(...[position.getX(i),position.getY(i),position.getZ(i)].map(x=>Math.round(x*100000)),
        ...[normal.getX(i),normal.getY(i),normal.getZ(i),uv.getX(i),uv.getY(i)].map(x=>Math.round(x*32767)));
    }
    return remap.get(i);
  });
  assert.ok(remap.size<=maxVertices&&faces.length<=target*3);
  // A UV split can lose a duplicate while keeping the same contact point.
  const key=i=>position.array.subarray(i*3,i*3+3).join(',');
  const retained=new Set(Array.from(remap.keys(),key));
  assert.ok(lock.every((keep,i)=>!keep||retained.has(key(i))));
  console.log(target,remap.size,'vertices',faces.length/3,'triangles per boot');
  return {vertices:Buffer.from(new Int16Array(vertices).buffer).toString('base64'),
    indices:Buffer.from(indices.buffer).toString('base64')};
}
const data={sha256,credit:pair.asset.copyright,near:compact(1100,1018),distant:compact(300,385)};
writeFileSync(new URL('../src/lib/playerx/boot-mesh.json',import.meta.url),JSON.stringify(data)+'\n');
writeFileSync(new URL('../static/football/players/playerx-boots.jpg',import.meta.url),
  execFileSync('convert',['jpeg:-','-resize','256x256','-sampling-factor','4:4:4','-quality','92','-strip','jpeg:-'],{input:jpeg}));
