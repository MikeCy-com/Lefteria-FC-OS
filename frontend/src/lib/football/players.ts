/** Shared footballers for play and coaching. Rendering never owns game rules. */
import * as THREE from 'three';
import {shapeFootballer} from './player-form.ts';
import {fitFootballer} from './player-profiles.ts';
import nearData from './player-mesh.json' with {type:'json'};
import distantData from './player-mesh-low.json' with {type:'json'};
import {FOOTBALL_COLOURS,type FootballResources} from './resources.ts';
import {nextFootballMotion,type FootballMotion} from './motion.ts';
import {animateFootballRig} from './player-pose.ts';
import type {FootballFootwork} from './player-footwork.ts';
export type {FootballFootwork} from './player-footwork.ts';
import {footballKits} from './player-kit.ts';

export type FootballPlayerIdentity={id:number;kit:'home'|'away'|'keeper'};
export type FootballFootwear={
  fit:(geometry:THREE.BufferGeometry,detail:'near'|'distant')=>void;
  material:(r:FootballResources)=>THREE.MeshStandardMaterial;
};
type Limb={root:THREE.Bone;joint:THREE.Bone;end:THREE.Bone};
export type FootballPlayer=FootballMotion&{
  identity:FootballPlayerIdentity;group:THREE.Group;body:THREE.Bone;head:THREE.Bone;face:THREE.Group;
  leftArm:Limb;rightArm:Limb;leftLeg:Limb;rightLeg:Limb;label:THREE.Sprite;pick:THREE.Mesh;
  mesh:THREE.SkinnedMesh;distantMesh:THREE.SkinnedMesh;origin:THREE.Vector3;destination:THREE.Vector3;angle:number;targetAngle:number;
  moving:boolean;speed:number;kickAt:number;receiveAt:number;
};

function bytes(value:string){
  const raw=atob(value),result=new Uint8Array(raw.length);
  for(let i=0;i<raw.length;i++)result[i]=raw.charCodeAt(i);
  return result;
}
function signedAttribute(value:string,scale:number){
  const input=new Int16Array(bytes(value).buffer),result=new Float32Array(input.length);
  for(let i=0;i<input.length;i++)result[i]=input[i]/scale;
  return result;
}

/** Pinned, quantized CC0 topology is decoded once per disposable scene. */
export function createFootballPlayerGeometry(r:FootballResources,detail:'near'|'distant'='near',footwear?:FootballFootwear){
  const data=detail==='distant'?distantData:nearData;
  const geometry=r.geometry(new THREE.BufferGeometry());
  geometry.setAttribute('position',new THREE.BufferAttribute(signedAttribute(data.position,data.positionScale),3));
  geometry.setAttribute('normal',new THREE.BufferAttribute(signedAttribute(data.normal,32767),3));
  geometry.setAttribute('uv',new THREE.BufferAttribute(signedAttribute(data.uv,data.uvScale),2));
  geometry.setAttribute('skinIndex',new THREE.Uint16BufferAttribute(bytes(data.skinIndex),4));
  const weights=bytes(data.skinWeight),normalised=new Float32Array(weights.length);
  for(let i=0;i<weights.length;i++)normalised[i]=weights[i]/255;
  geometry.setAttribute('skinWeight',new THREE.BufferAttribute(normalised,4));
  geometry.setIndex(new THREE.BufferAttribute(new Uint16Array(bytes(data.index).buffer),1));
  data.groups.forEach((group,index)=>geometry.addGroup(group.start,group.count,index));
  footwear?.fit(geometry,detail);
  shapeFootballer(geometry,!!footwear);
  geometry.userData.footballDetail=detail;
  geometry.computeBoundingBox();geometry.computeBoundingSphere();
  return geometry;
}

export function createFootballPlayers(r:FootballResources,footwear?:FootballFootwear){
  const {gold,white,ink}=FOOTBALL_COLOURS;
  const geometry=createFootballPlayerGeometry(r,'near',footwear);
  const distantGeometry=createFootballPlayerGeometry(r,'distant',footwear);
  const hitShape=r.geometry(new THREE.CapsuleGeometry(.32,1.12,3,8));
  const hitSurface=r.material(new THREE.MeshBasicMaterial({side:THREE.DoubleSide}));
  const skinFallback=r.canvasMap(64,64,paint=>{
    const gradient=paint.createLinearGradient(0,0,64,64);
    gradient.addColorStop(0,'#bf9075');gradient.addColorStop(.55,'#c7987c');gradient.addColorStop(1,'#b5876e');
    paint.fillStyle=gradient;paint.fillRect(0,0,64,64);
  });
  const skinLight=r.imageMap('/football/players/skin-light.jpg',skinFallback.canvas);
  const darkFallback=r.canvasMap(64,64,paint=>{paint.fillStyle='#77503d';paint.fillRect(0,0,64,64);});
  const skinDark=r.imageMap('/football/players/skin-dark.jpg',darkFallback.canvas);
  const hairFallback=r.canvasMap(32,32,paint=>{paint.fillStyle='#28211d';paint.fillRect(0,0,32,32);});
  const hairMap=r.imageMap('/football/players/hair-short.png',hairFallback.canvas);
  const hair=['#e8c99e','#f7d8ac','#be977b','#a18e76'].map(colour=>
    r.standard(colour,{map:hairMap,vertexColors:true,alphaTest:.33,side:THREE.DoubleSide,roughness:.71}));

  let noise=3721;
  const random=()=>{noise=(Math.imul(noise,1664525)+1013904223)|0;return(noise>>>0)/4294967296;};
  const skinPores=r.canvasMap(128,128,paint=>{
    const image=paint.createImageData(128,128);
    for(let i=0;i<image.data.length;i+=4){const value=123+random()*11;image.data[i]=image.data[i+1]=image.data[i+2]=value;image.data[i+3]=255;}
    paint.putImageData(image,0,0);
  },false).map;
  skinPores.wrapS=skinPores.wrapT=THREE.RepeatWrapping;skinPores.repeat.set(28,28);
  const clothWeave=r.canvasMap(64,64,paint=>{
    paint.fillStyle='#808080';paint.fillRect(0,0,64,64);
    for(let y=0;y<64;y+=4)for(let x=0;x<64;x+=4){
      paint.fillStyle=(x+y)%8?'#727272':'#929292';paint.fillRect(x,y,2,3);
    }
  },false).map;
  clothWeave.wrapS=clothWeave.wrapT=THREE.RepeatWrapping;clothWeave.repeat.set(12,9);
  const eyes=r.canvasMap(128,128,paint=>{
    paint.fillStyle='#c8c0b1';paint.fillRect(0,0,128,128);
    const whiteGradient=paint.createRadialGradient(64,64,6,64,64,71);
    whiteGradient.addColorStop(0,'#e3ddd0');whiteGradient.addColorStop(1,'#b2a898');
    paint.fillStyle=whiteGradient;paint.fillRect(0,0,128,128);
    paint.fillStyle='#4b3b22';paint.beginPath();paint.arc(64,64,24,0,Math.PI*2);paint.fill();
    for(let i=0;i<70;i++){
      const angle=i*Math.PI*2/70;
      paint.strokeStyle=i%3?'#74613c':'#2e2e21';paint.lineWidth=1;
      paint.beginPath();paint.moveTo(64+Math.cos(angle)*9,64+Math.sin(angle)*9);paint.lineTo(64+Math.cos(angle)*22,64+Math.sin(angle)*22);paint.stroke();
    }
    paint.fillStyle='#111719';paint.beginPath();paint.arc(64,64,10,0,Math.PI*2);paint.fill();
    paint.fillStyle='#f8f5e8';paint.beginPath();paint.arc(59,58,3,0,Math.PI*2);paint.fill();
  }).map;
  const eyeMaterial=r.standard('#ffffff',{map:eyes,roughness:.26});
  const kits=footballKits(r,clothWeave);
  const gloveMaterial=r.standard('#d3d9c9',{roughness:.68,bumpMap:clothWeave,bumpScale:.001});

  // The authored boot wraps from the lateral edge past the laces at U=.25
  // to the inside edge. V runs from the raised heel to the tapered toe box.
  function boots(upper:string,heel:string,inset:string){
    const atlas=r.canvasMap(128,256,paint=>{
      const colour=paint.createLinearGradient(0,0,0,256);
      colour.addColorStop(0,upper);colour.addColorStop(.51,upper);
      colour.addColorStop(.75,inset);colour.addColorStop(1,heel);
      paint.fillStyle=colour;paint.fillRect(0,0,128,256);
      paint.fillStyle=heel;paint.fillRect(0,210,128,46);
      paint.fillStyle=inset;paint.fillRect(0,218,128,5);
      paint.fillStyle=ink;paint.fillRect(23,110,18,88);
      for(const dir of [-1,1]){
        // An asymmetric wedge under the arch, with a bright edge above the sole.
        const x=32+dir*25;
        paint.fillStyle=heel;paint.beginPath();paint.moveTo(x,155);
        paint.lineTo(x+dir*22,198);paint.lineTo(x+dir*16,60);paint.fill();
        paint.strokeStyle=inset;paint.lineWidth=4;
        paint.beginPath();paint.moveTo(x,153);paint.lineTo(x+dir*16,65);paint.stroke();
      }
      paint.globalAlpha=.29;paint.strokeStyle=heel;paint.lineWidth=1.6;
      for(let n=0;n<11;n++){
        paint.beginPath();paint.moveTo(0,18+n*7);paint.lineTo(32,32+n*7);paint.lineTo(66,18+n*7);paint.stroke();
      }
    }).map;
    return r.material(new THREE.MeshPhysicalMaterial({
      color:'#ffffff',map:atlas,roughness:.42,metalness:.015,
      clearcoat:.32,clearcoatRoughness:.29,bumpMap:clothWeave,bumpScale:.0005
    }));
  }
  const bootMaterials=footwear?[footwear.material(r)]:[
    boots('#f6f7f1','#162331','#f65c27'),boots('#e95435','#161922','#ffd56b'),boots('#182537','#111920','#88e1ce')
  ];

  return function make(identity:FootballPlayerIdentity):FootballPlayer{
    const group=new THREE.Group(),face=new THREE.Group();group.name='football-player';group.add(face);
    group.userData.playerId=identity.id;group.userData.kit=identity.kit;
    const bones=nearData.bones.map(bone=>{const value=new THREE.Bone();value.name=bone.name;value.position.fromArray(bone.position);return value;});
    nearData.bones.forEach((bone,index)=>{(bone.parent<0?group:bones[bone.parent]).add(bones[index]);});
    const body=bones[0],head=bones[1];
    const dark=identity.id%5===1||identity.id%5===3;
    const skin=r.standard(dark?'#eee2d5':identity.id%5===4?'#ead9c7':'#ffffff',{
      map:dark?skinDark:skinLight,vertexColors:true,roughness:.59,bumpMap:skinPores,bumpScale:.00042,
    });
    skin.color.multiplyScalar(dark?1.24:1.14);
    const {sleeves,socks,jersey,shorts,trim}=kits(identity);
    const materials=[skin,identity.kit==='keeper'?gloveMaterial:skin,jersey,sleeves,shorts,socks,hair[identity.id%hair.length],bootMaterials[identity.id%bootMaterials.length],trim,eyeMaterial];
    const mesh=new THREE.SkinnedMesh(geometry,materials),distantMesh=new THREE.SkinnedMesh(distantGeometry,materials);
    mesh.name='academy-athlete-skinned';distantMesh.name='academy-athlete-distant';
    // A conservative animation envelope avoids CPU rescanning every vertex and
    // keeps raised limbs/boots inside the culling volume throughout a stride.
    for(const level of [mesh,distantMesh]){
      fitFootballer(level,identity.id);
      level.castShadow=true;level.receiveShadow=true;
      level.boundingSphere=new THREE.Sphere(new THREE.Vector3(0,.95,0),1.16);
      level.boundingBox=new THREE.Box3(new THREE.Vector3(-.72,0,-.7),new THREE.Vector3(.72,1.9,.7));
      group.add(level);
    }
    distantMesh.visible=false;group.updateMatrixWorld(true);
    const skeleton=new THREE.Skeleton(bones);mesh.bind(skeleton);distantMesh.bind(skeleton);
    // Bone data is per player; geometry and skin/hair textures are per scene.
    // Register the bone texture with the same scene lifecycle as other GPU data.
    skeleton.computeBoneTexture();if(skeleton.boneTexture)r.texture(skeleton.boneTexture,false);
    const limb=(index:number):Limb=>({root:bones[index],joint:bones[index+1],end:bones[index+2]});
    const badge=r.canvasMap(128,128,paint=>{
      paint.fillStyle=ink;paint.beginPath();paint.arc(64,64,54,0,Math.PI*2);paint.fill();
      paint.strokeStyle=identity.kit==='away'?'#f2b1b8':gold;paint.lineWidth=5;paint.stroke();
      paint.fillStyle=white;paint.font='800 61px sans-serif';paint.textBaseline='middle';paint.textAlign='center';paint.fillText(String(identity.id),64,67,86);
    });
    const label=new THREE.Sprite(r.material(new THREE.SpriteMaterial({map:badge.map,depthTest:true,toneMapped:false,transparent:true})));group.add(label);
    label.position.set(0,2.01,0);label.scale.set(.32,.32,1);label.visible=false;
    const pick=new THREE.Mesh(hitShape,hitSurface);pick.userData.playerId=identity.id;
    return {identity:{...identity},group,body,head,face,mesh,distantMesh,leftArm:limb(2),rightArm:limb(5),leftLeg:limb(8),rightLeg:limb(11),label,pick,
      origin:new THREE.Vector3(),destination:new THREE.Vector3(),angle:Math.PI/2,targetAngle:Math.PI/2,
      moving:false,speed:0,phase:identity.id*.71,stride:0,pace:0,lean:0,turn:0,kickAt:-1000,receiveAt:-1000};
  };
}

export function selectFootballPlayerDetail(model:FootballPlayer,cameraDistance:number,featured=false){
  // The same mesh has a lighter authored topology at distance. Hysteresis keeps
  // camera movement from flickering between levels; kit, pose and picks match.
  if(model.mesh.visible&&!featured&&cameraDistance>13){model.mesh.visible=false;model.distantMesh.visible=true;}
  else if(!model.mesh.visible&&(featured||cameraDistance<11)){model.mesh.visible=true;model.distantMesh.visible=false;}
  model.face.visible=cameraDistance<9;
}

export function poseFootballPlayerMotion(model:FootballPlayer,now:number,delta:number,active:boolean,
  travelled:number,headingChange:number,footwork?:FootballFootwork){
  const motion=nextFootballMotion(model,travelled,delta,headingChange,active);
  Object.assign(model,motion);
  animateFootballRig(model,now,active,footwork,delta);
}

/** Keep the shared drill-facing pose and distance policy together. */
export function poseFootballPlayer(model:FootballPlayer,now:number,delta:number,active:boolean,cameraDistance:number,
  travelled:number,headingChange:number){
  selectFootballPlayerDetail(model,cameraDistance);
  poseFootballPlayerMotion(model,now,delta,active,travelled,headingChange);
}
