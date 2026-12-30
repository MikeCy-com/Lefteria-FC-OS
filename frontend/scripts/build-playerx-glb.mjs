// Repack the project's clothed MakeHuman athlete. No external downloads or new meshes.
// Run with Node 24 from frontend. Source and CC0 notices in static/football/players.
import {mkdirSync,readFileSync,writeFileSync} from 'node:fs';
import {crc32,deflateSync} from 'node:zlib';
import * as T from 'three';
import {GLTFExporter} from 'three/addons/exporters/GLTFExporter.js';
import {createFootballPlayerGeometry} from '../src/lib/football/players.ts';
import {animateFootballRig} from '../src/lib/football/player-pose.ts';
import {footballStrideLength} from '../src/lib/football/motion.ts';
import source from '../src/lib/football/player-mesh.json' with {type:'json'};

// GLTFExporter uses the browser FileReader API even for binary output.
globalThis.FileReader??=class {
  async readAsArrayBuffer(blob){this.result=await blob.arrayBuffer();this.onloadend();}
};
const path=new URL('../src/lib/playerx/match/assets/',import.meta.url);
const assets=new URL('../static/football/players/',import.meta.url);
const scene=new T.Scene(),root=new T.Bone(),neck=new T.Bone();
root.name='rig';neck.name='neck';scene.add(root);
const bones=source.bones.map(b=>{
  const joint=new T.Bone();joint.name=b.name;joint.position.fromArray(b.position);return joint;
});
source.bones.forEach((b,i)=>(b.parent<0?root:bones[b.parent]).add(bones[i]));
bones[0].add(neck);neck.position.y=.552;neck.add(bones[1]);bones[1].position.y-=neck.position.y;
scene.updateMatrixWorld(true);
const skeleton=new T.Skeleton([...bones,root,neck]);
const slots=[...source.groups.map(g=>g.material),'studs'];
const surfaces=slots.map((name,i)=>{
  const mat=new T.MeshPhysicalMaterial({
    roughness:[.59,.59,.85,.84,.83,.88,.71,.42,.72,.26,.52][i],
    metalness:name==='boots'?.015:0,clearcoat:name==='boots'?.32:0,
    clearcoatRoughness:.29,vertexColors:true,
    color:name==='studs'?'#14191f':name==='socks'?'#ebece6':'#ffffff',
    side:name==='hair'?T.DoubleSide:T.FrontSide,alphaTest:name==='hair'?.33:0
  });mat.name=name;return mat;
});
for(const detail of ['near','distant']){
  const g=createFootballPlayerGeometry({geometry:v=>v},detail);
  // Soles were packed in the black area of the shorts atlas. Separate them
  // before colour customization, preserving every authored triangle.
  const parts=slots.map(()=>[]),p=g.attributes.position;
  for(const {start,count,materialIndex:slot} of g.groups){
    for(let i=start;i<start+count;i+=3){
      const ids=g.index.array.subarray(i,i+3);
      const sole=slot===4&&ids.every(j=>p.getY(j)<.2);
      parts[sole?slots.indexOf('studs'):slot].push(...ids);
    }
  }
  g.clearGroups();let offset=0;
  parts.forEach((indices,i)=>{
    if(indices.length)g.addGroup(offset,indices.length,i);
    offset+=indices.length;
  });
  g.setIndex(parts.flat());
  // Match glTF's UV origin to the existing Y-flipped local PNG/JPEG atlases.
  const uv=g.attributes.uv;
  for(let i=0;i<uv.count;i++)uv.setY(i,1-uv.getY(i));
  const mesh=new T.SkinnedMesh(g,surfaces);
  mesh.name=detail;mesh.normalizeSkinWeights();scene.add(mesh);mesh.bind(skeleton);
}

// Bake the same sampled running cycle used by the school into the rig.
// Runtime foot IK and gaze can then layer over real joint rotations.
const limb=i=>({root:bones[i],joint:bones[i+1],end:bones[i+2]});
const actor={body:bones[0],head:bones[1],leftArm:limb(2),rightArm:limb(5),leftLeg:limb(8),rightLeg:limb(11),
  identity:{id:9,kit:'home'},turn:0,angle:0,receiveAt:-10000};
const clips=[];
function sample(name,speed,lateral=0,duration=0){
  const pace=Math.min(1,speed/5.5),seconds=duration||(speed?footballStrideLength(pace)/speed/(lateral?1.75:1):2);
  const frames=32,times=[],values=bones.map(()=>[]);
  for(let i=0;i<=frames;i++){
    const t=i/frames,now=t*seconds*1000;
    times.push(t*seconds);
    Object.assign(actor,{speed,phase:2*Math.PI*t/(lateral?1.75:1),stride:speed?1:0,pace,lean:.1*pace,
      kickAt:name==='Kick'||name==='Pass'?0:-10000});
    animateFootballRig(actor,now,true,{practice:true,exactDirection:true,dx:lateral*speed,
      dz:lateral?0:speed,carrying:false,ready:0,pressure:0,strike:name==='Kick'?'shot':'pass'},seconds/frames);
    const reach=Math.sin(Math.PI*t);
    if(name==='Tackle'){
      actor.rightLeg.root.rotation.x-=.83*reach;
      actor.rightLeg.joint.rotation.x*=1-.8*reach;
      actor.body.rotation.x+=.26*reach;
    }
    if(name==='GoalkeeperDive'){
      for(const [arm,sign] of [[actor.leftArm,-1],[actor.rightArm,1]]){
        arm.root.rotation.x-=1.4*reach;arm.root.rotation.z+=sign*reach;
        arm.joint.rotation.x*=1-reach;
      }
    }
    bones.forEach((b,j)=>values[j].push(...b.quaternion.toArray()));
  }
  const tracks=bones.map((b,j)=>{
    if(!duration)values[j].splice(-4,4,...values[j].slice(0,4));
    return new T.QuaternionKeyframeTrack(b.name+'.quaternion',times,values[j]);
  });
  clips.push(new T.AnimationClip(name,seconds,tracks));
}
sample('Idle',0);sample('Jog',2.45);sample('Run',4.8);sample('Sprint',7.55);
sample('StrafeLeft',2.4,-1);sample('StrafeRight',2.4,1);
sample('Kick',0,0,.36);sample('Pass',0,0,.33);sample('Tackle',0,0,.44);sample('GoalkeeperDive',0,0,.86);
bones.forEach((b,i)=>{b.quaternion.identity();if(i!==1)b.position.fromArray(source.bones[i].position);});
scene.updateMatrixWorld(true);

// Small embedded RGB textures for the authored iris and boot UV islands.
function png(w,h,pixel){
  const word=n=>{const b=Buffer.alloc(4);b.writeUInt32BE(n);return b;};
  const chunk=(tag,bytes)=>{
    const data=Buffer.concat([Buffer.from(tag),bytes]);return Buffer.concat([word(bytes.length),data,word(crc32(data))]);
  };
  const lines=Buffer.alloc((3*w+1)*h);
  for(let y=0;y<h;y++)for(let x=0;x<w;x++)lines.set(pixel(x,y),(3*w+1)*y+1+3*x);
  return Buffer.concat([Buffer.from('89504e470d0a1a0a','hex'),
    chunk('IHDR',Buffer.concat([word(w),word(h),Buffer.from([8,2,0,0,0])])),
    chunk('IDAT',deflateSync(lines,{level:9})),chunk('IEND',Buffer.alloc(0))]);
}
const eye=png(128,128,(x,y)=>{
  const radius=Math.hypot(x-64,y-64),grain=14*Math.sin(71*Math.atan2(x-64,y-64)+radius*.25);
  if(Math.hypot(x-59,y-58)<3)return [255,254,233];
  if(radius<10||radius>22&&radius<24)return [19,22,19];
  if(radius<=22)return [86+grain,67+grain,39+grain];
  const k=225-Math.min(56,radius*.7);return [k,k-4,k-16];
});
const boot=png(128,256,(x,y)=>{
  const d=Math.abs(x-32);
  if(y>210)return y>=218&&y<223?[93,214,222]:[16,31,53];
  if(d<9&&y>109&&y<197)return [19,25,32];
  if(d>15&&d<42&&y>52+2*d&&y<198)return d<21?[43,174,208]:[22,45,77];
  if(y<111&&y>19&&d<32&&(y+d*.45)%7<1.6)return [175,188,197];
  return [241,245,245];
});
const read=name=>readFileSync(new URL(name,assets));
const exporter=new GLTFExporter();
exporter.register(writer=>({afterParse(){
  const gltf=writer.json;
  gltf.images=[];gltf.textures=[];
  function image(bytes,mimeType){
    const padded=Buffer.alloc(Math.ceil(bytes.length/4)*4);bytes.copy(padded);
    const bufferView=gltf.bufferViews.push({buffer:writer.processBuffer(padded.buffer),
      byteOffset:writer.byteOffset,byteLength:bytes.length})-1;
    writer.byteOffset+=padded.length;
    return {index:gltf.textures.push({source:gltf.images.push({mimeType,bufferView})-1})-1};
  }
  const skin=image(read('skin-light.jpg'),'image/jpeg'),dark=image(read('skin-dark.jpg'),'image/jpeg');
  const maps={skin,hands:skin,hair:image(read('hair-short.png'),'image/png'),eyes:image(eye,'image/png'),boots:image(boot,'image/png')};
  gltf.materials.forEach(mat=>{
    if(maps[mat.name])mat.pbrMetallicRoughness.baseColorTexture=maps[mat.name];
  });
  gltf.materials.push({name:'second-skin',pbrMetallicRoughness:{baseColorTexture:dark,roughnessFactor:.59,metallicFactor:0}});
  const rig=gltf.nodes.findIndex(n=>n.name==='rig');
  for(const skin of gltf.skins)skin.skeleton=rig;
}}));
const data=await exporter.parseAsync(scene,{binary:true,animations:clips,trs:true,
  copyright:'MakeHuman graphical assets CC0-1.0, PlayerX kit and football motion. See static/football/players/README.md'});
mkdirSync(path,{recursive:true});
writeFileSync(new URL('player.glb',path),Buffer.from(data));
console.log('PlayerX athlete',data.byteLength,'bytes',clips.length,'clips');
