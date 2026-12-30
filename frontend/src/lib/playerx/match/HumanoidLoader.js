import * as THREE from 'three';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import * as SkeletonUtils from 'three/addons/utils/SkeletonUtils.js';
import {fitFootballer} from '../../football/player-profiles.ts';
import {actions} from './PlayerAnimator.js';

/** @import {Player} from './types.ts'
 * @import {FootballPlayer} from '../../football/players.ts'
 * @import {FootballResources} from '../../football/resources.ts' */

const slots=['skin','hands','jersey','sleeves','shorts','socks','hair','boots','trim','eyes','studs'];
const joints=['body','head','neck',...['left','right'].flatMap(side=>
  ['arm','elbow','hand','leg','knee','foot'].map(j=>side+'-'+j))];
const invalid=()=>new Error('Incomplete PlayerX rig');
export const teamColours={red:'#e32942',blue:'#1860e2'};

/** The GLB has eleven material groups per LOD sharing a vertex buffer.
 * Rejoin the index ranges once so cloned uniforms share a single bone palette.
 * @param {THREE.Group} group @param {FootballResources} resources */
function level(group,resources,name='near'){
  const source=group.getObjectByName(name);
  if(!source||source.children.length!==slots.length)throw invalid();
  const parts=source.children.map((part,i)=>{
    if(!(part instanceof THREE.SkinnedMesh)||!(part.material instanceof THREE.MeshStandardMaterial)
      ||part.material.name!==slots[i]||!part.geometry.index||!part.skeleton.bones.length
      ||!part.geometry.attributes.skinWeight||!part.geometry.attributes.skinIndex
      ||part.morphTargetInfluences?.length!==3)throw invalid();
    if(['skin','hands','hair','eyes','boots'].includes(part.material.name)&&!part.material.map)throw invalid();
    return part;
  });
  const first=parts[0],geometry=first.geometry;
  const indices=new Uint16Array(parts.reduce((n,p)=>n+p.geometry.index.count,0));
  let offset=0;
  parts.forEach((part,i)=>{
    if(part.geometry.attributes.position!==geometry.attributes.position||part.skeleton!==first.skeleton)throw invalid();
    const index=part.geometry.index.array;
    indices.set(index,offset);
    geometry.addGroup(offset,index.length,i);offset+=index.length;
    resources.geometry(part.geometry);
    resources.material(part.material);
    if(part.material.map)resources.texture(part.material.map);
    part.castShadow=part.receiveShadow=true;
  });
  geometry.setIndex(new THREE.BufferAttribute(indices,1));
  first.material=parts.map(part=>part.material);
  first.boundingSphere=new THREE.Sphere(new THREE.Vector3(0,.95,0),1.21);
  first.name=name;
  group.remove(source);group.add(first);
  return first;
}

/**
 * ImageBitmap has its own lifetime independent of a Three texture. Observe
 * embedded images as the loader decodes them, including late completions
 * after cancellation or an error in a different part of the asset.
 * @param {ArrayBuffer} bytes @param {FootballResources} resources @param {AbortSignal} [signal]
 */
export async function parseHumanoid(bytes,resources,signal){
  signal?.throwIfAborted();
  const manager=new THREE.LoadingManager();
  manager.setURLModifier(url=>{
    if(url.startsWith('blob:')||url.startsWith('data:'))return url;
    throw invalid();
  });
  const loader=new GLTFLoader(manager);
  const images=new Set(),seen=new WeakSet();
  let stopped=false;
  function release(){
    stopped=true;
    for(const image of images)image.close();
    images.clear();
  }
  signal?.addEventListener('abort',release,{once:true});
  loader.register(parser=>({
    name:'PlayerXBitmapLifetime',
    async loadTexture(index){
      const texture=await parser.loadTexture(index);
      const image=/** @type {ImageBitmap|undefined} */ (texture?.image);
      if(image?.close&&!seen.has(image)){
        seen.add(image);
        if(stopped)image.close();
        else{
          images.add(image);
          texture.addEventListener('dispose',()=>{
            if(images.delete(image))image.close();
          });
        }
      }
      return texture;
    }
  }));
  try{
    const data=await loader.parseAsync(bytes,'');
    signal?.throwIfAborted();
    const {scene,animations}=data;
    if(!joints.every(name=>scene.getObjectByName(name) instanceof THREE.Bone)
      ||!actions.every(name=>animations.some(clip=>clip.name===name&&clip.duration>0&&clip.tracks.length>=14
        &&clip.tracks.every(t=>t instanceof THREE.QuaternionKeyframeTrack&&joints.includes(t.name.split('.')[0])))))throw invalid();
    const near=level(scene,resources),far=level(scene,resources,'distant');
    if(near.geometry.index.count!==17751*3||far.geometry.index.count!==5002*3)throw invalid();
    far.visible=false;
    const slot=data.parser.json.materials.findIndex((/** @type {{name:string}} */ m)=>m.name==='second-skin');
    if(slot<0)throw invalid();
    const second=await data.parser.getDependency('material',slot);
    signal?.throwIfAborted();
    if(!second.map)throw invalid();
    resources.material(second);resources.texture(second.map);
    return {scene,animations,dark:second.map};
  }catch(error){
    signal?.removeEventListener('abort',release);
    release();
    throw error;
  }
}

/** @param {AbortSignal} signal @param {FootballResources} resources */
export async function loadHumanoid(signal,resources){
  const url=new URL('./assets/player.glb',import.meta.url);
  const response=await fetch(url,{signal,credentials:'omit'});
  if(!response.ok)throw invalid();
  const bytes=await response.arrayBuffer();
  signal.throwIfAborted();
  const model=await parseHumanoid(bytes,resources,signal);
  signal.throwIfAborted();
  return model;
}

/** Print the kit after choosing its colour so the crest and numbers retain
 * their original colours. UV islands and all boot surfaces stay independent.
 * @param {Player} player @param {FootballResources} r */
function shirt(player,r,colour=''){
  const keeper=player.role==='keeper';
  const atlas=r.canvasMap(768,384,ctx=>{
    ctx.fillStyle=colour;ctx.fillRect(0,0,768,384);
    for(const x of [192,576]){
      ctx.save();ctx.translate(x,0);
      for(const d of [-1,1]){
        ctx.scale(d,1);
        ctx.strokeStyle=keeper?'#ffffff52':'#ffffff1d';ctx.lineWidth=keeper?7:2;
        for(let y=42;y<426;y+=keeper?25:10){
          ctx.beginPath();ctx.moveTo(0,y);ctx.lineTo(117,y-52);ctx.stroke();
        }
        ctx.fillStyle='#06173060';ctx.fillRect(100,0,36,384);
        ctx.strokeStyle='#101828';ctx.lineWidth=22;
        ctx.beginPath();ctx.moveTo(0,23);ctx.lineTo(38,1);ctx.lineTo(150,63);ctx.stroke();
        ctx.strokeStyle='#ffffffcc';ctx.lineWidth=3;ctx.stroke();
        ctx.scale(d,1);
      }
      ctx.restore();
      for(const d of [-1,1]){
        for(let i=0;i<4;i++){
          const y=295+i*17;
          for(const [dy,col] of [[0,'#00000023'],[3,'#ffffff2b']]){
            ctx.strokeStyle=String(col);ctx.lineWidth=2;
            ctx.beginPath();ctx.moveTo(x+103*d,y+Number(dy));
            ctx.lineTo(x+(38+i*9)*d,y-15+Number(dy));ctx.stroke();
          }
        }
      }
    }
    ctx.fillStyle='#09101a';ctx.fillRect(0,374,768,10);
    ctx.textAlign='center';ctx.textBaseline='middle';ctx.fillStyle='#ffffff';
    ctx.font='900 22px sans-serif';ctx.fillText('ΛΕΥΤΕΡΙΑ',192,151,154);
    ctx.fillText(player.side===1?'ΛΕΥΤΕΡΙΑ FC':'ACADEMY',576,85,158);
    ctx.font='900 91px sans-serif';ctx.fillText(String(player.number),192,225,96);
    ctx.font='900 193px sans-serif';ctx.strokeStyle='#131c37';ctx.lineWidth=6;
    ctx.strokeText(String(player.number),576,210,149);ctx.fillText(String(player.number),576,210,149);
  });
  atlas.map.flipY=false;
  r.brand(img=>{atlas.context.drawImage(img,218,65,48,52);atlas.map.needsUpdate=true;});
  return atlas.map;
}

/** @param {Awaited<ReturnType<typeof parseHumanoid>>} asset @param {FootballResources} r */
export function squadFactory(asset,r){
  const weave=r.canvasMap(64,64,ctx=>{
    ctx.fillStyle='#777';ctx.fillRect(0,0,64,64);ctx.fillStyle='#999';
    for(let i=0;i<64;i+=4)for(let j=0;j<64;j+=4)ctx.fillRect(i+(j%8?1:0),j,2,3);
  },false).map;
  weave.wrapS=weave.wrapT=THREE.RepeatWrapping;weave.repeat.set(14,10);
  // Shared UV trim stays neutral on both teams. The banding and weave
  // follow the original sleeve, stocking and waistband islands.
  const fabric=(item='')=>{
    const {map}=r.canvasMap(128,256,ctx=>{
      ctx.fillStyle='#f9fafb';ctx.fillRect(0,0,128,256);
      const shorts=item==='shorts',sleeve=item==='sleeves';
      ctx.fillStyle='#151d30';
      ctx.fillRect(0,0,128,shorts?42:sleeve?59:25);
      ctx.fillRect(0,shorts?239:sleeve?201:33,128,shorts?17:sleeve?55:7);
      ctx.fillStyle='#e2e8ee';ctx.fillRect(0,sleeve?49:16,128,4);
      if(shorts){
        for(const x of [0,64,128]){
          ctx.fillStyle='#1f2c42';ctx.fillRect(x-4,38,8,212);
          ctx.fillStyle='#aeb8c7';ctx.fillRect(x-1,45,2,193);
        }
      }else if(!sleeve){
        ctx.fillStyle='#abb3bc';ctx.fillRect(0,199,128,14);
        ctx.fillStyle='#141b29';ctx.fillRect(0,213,128,5);
      }
      ctx.fillStyle='#19192022';
      for(let i=0;i<256;i+=4){
        if(sleeve)ctx.fillRect(0,i,128,1);
        else ctx.fillRect(i,0,1,256);
      }
      if(item!=='socks'){ctx.fillStyle='#e0e6ea';ctx.fillRect(0,sleeve?212:244,128,3);}
    });
    map.flipY=false;return map;
  };
  const panels={sleeves:fabric('sleeves'),shorts:fabric('shorts'),socks:fabric('socks')};
  const pores=r.canvasMap(64,64,ctx=>{
    let seed=38172;
    for(let i=0;i<4096;i++){
      seed=(Math.imul(seed,1664525)+1013904223)>>>0;
      const shade=121+(seed>>>28);
      ctx.fillStyle='rgb('+shade+','+shade+','+shade+')';ctx.fillRect(i%64,i>>6,1,1);
    }
  },false).map;
  pores.wrapS=pores.wrapT=THREE.RepeatWrapping;pores.repeat.set(28,28);
  /** @param {Player} p */
  return function create(p){
    const group=SkeletonUtils.clone(asset.scene);
    const mesh=group.getObjectByName('near'),distantMesh=group.getObjectByName('distant');
    if(!(mesh instanceof THREE.SkinnedMesh)||!(distantMesh instanceof THREE.SkinnedMesh))throw invalid();
    group.rotation.order='YXZ';
    distantMesh.skeleton=mesh.skeleton;
    const keeper=p.role==='keeper',id=p.number;
    const colour=p.side===1?(keeper?'#ff6672':teamColours.red):(keeper?'#50b7f4':teamColours.blue);
    const materials=mesh.material.map((/** @type {THREE.MeshStandardMaterial} */ surface)=>{
      const name=surface.name;
      if(name==='skin'||name==='hands'){
        const dark=[1,3].includes(id%5),skin=r.material(surface.clone());
        if(dark)skin.map=asset.dark;
        skin.bumpMap=pores;skin.bumpScale=.00042;
        skin.color.set(dark?'#eee2d5':id%5===4?'#ead9c7':'#ffffff').multiplyScalar(dark?1.24:1.14);
        return skin;
      }
      if(name==='hair'){
        const hair=r.material(surface.clone());
        hair.color.set(['#e8c99e','#f7d8ac','#be977b','#a18e76'][id%4]);return hair;
      }
      if(name==='socks'){
        const sock=r.material(surface.clone());sock.map=panels.socks;
        sock.bumpMap=weave;sock.bumpScale=.0011;return sock;
      }
      if(name!=='jersey'&&name!=='sleeves'&&name!=='shorts')return surface;
      const kit=r.material(surface.clone());
      kit.bumpMap=weave;kit.bumpScale=.0012;
      if(name==='jersey'){
        kit.map=shirt(p,r,colour);
        if(kit instanceof THREE.MeshPhysicalMaterial){
          kit.sheen=.31;kit.sheenColor.set('#e5e3db');kit.sheenRoughness=.88;
        }
      }else{
        kit.map=panels[name];kit.color.set(colour).multiplyScalar(name==='shorts'?.58:.93);
      }
      return kit;
    });
    for(const part of [mesh,distantMesh]){
      part.material=materials;part.castShadow=part.receiveShadow=true;fitFootballer(part,id);
    }
    const bone=(name='')=>{
      const joint=mesh.skeleton.getBoneByName(name);
      if(!joint)throw invalid();
      return joint;
    };
    const arm=(side='')=>({root:bone(side+'-arm'),joint:bone(side+'-elbow'),end:bone(side+'-hand')});
    const leg=(side='')=>({root:bone(side+'-leg'),joint:bone(side+'-knee'),end:bone(side+'-foot')});
    // The existing IK solver uses only the pose fields of the drill actor.
    // Pitch picking uses projection, so there is no capsule or auxiliary mesh.
    const model=/** @type {FootballPlayer} */ ({
      group,mesh,distantMesh,body:bone('body'),head:bone('head'),
      leftArm:arm('left'),rightArm:arm('right'),leftLeg:leg('left'),rightLeg:leg('right'),
      identity:{id,kit:keeper?'keeper':p.side===1?'home':'away'},
      ...p.motion,angle:p.heading,speed:0,kickAt:-10000,receiveAt:-10000
    });
    return {model,neck:bone('neck'),clips:asset.animations};
  };
}
