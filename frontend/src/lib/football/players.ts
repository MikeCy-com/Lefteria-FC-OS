/** Shared footballers for play and coaching. Rendering never owns game rules. */
import * as THREE from 'three';
import nearData from './player-mesh.json' with {type:'json'};
import distantData from './player-mesh-low.json' with {type:'json'};
import {FOOTBALL_COLOURS,type FootballResources} from './resources.ts';
import {footballContactPose,footballFootstep,nextFootballMotion,type FootballMotion} from './motion.ts';

export type FootballPlayerIdentity={id:number;kit:'home'|'away'|'keeper'};
type Limb={root:THREE.Bone;joint:THREE.Bone;end:THREE.Bone};
export type FootballPlayer=FootballMotion&{
  identity:FootballPlayerIdentity;group:THREE.Group;body:THREE.Bone;head:THREE.Bone;face:THREE.Group;
  leftArm:Limb;rightArm:Limb;leftLeg:Limb;rightLeg:Limb;label:THREE.Sprite;pick:THREE.Mesh;
  mesh:THREE.SkinnedMesh;distantMesh:THREE.SkinnedMesh;origin:THREE.Vector3;destination:THREE.Vector3;angle:number;targetAngle:number;
  moving:boolean;speed:number;kickAt:number;receiveAt:number;
};

const clamp=(value:number,min:number,max:number)=>Math.max(min,Math.min(max,value));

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
export function createFootballPlayerGeometry(r:FootballResources,detail:'near'|'distant'='near'){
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
  geometry.userData.footballDetail=detail;
  geometry.computeBoundingBox();geometry.computeBoundingSphere();
  return geometry;
}

export function createFootballPlayers(r:FootballResources){
  const {gold,white,ink,red}=FOOTBALL_COLOURS;
  const geometry=createFootballPlayerGeometry(r);
  const distantGeometry=createFootballPlayerGeometry(r,'distant');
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
  const hairMaterial=r.standard('#d3c4b8',{map:hairMap,alphaTest:.42,side:THREE.DoubleSide,roughness:.92});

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
  const shortsMaterial=r.standard('#141a20',{roughness:.86,bumpMap:clothWeave,bumpScale:.0012});
  const gloveMaterial=r.standard('#d3d9c9',{roughness:.68,bumpMap:clothWeave,bumpScale:.001});

  function jersey(identity:FootballPlayerIdentity){
    const home=identity.kit==='home',keeper=identity.kit==='keeper';
    const atlas=r.canvasMap(1024,512,paint=>{
      paint.fillStyle=home?white:keeper?'#16886b':red;paint.fillRect(0,0,1024,512);
      if(home){
        paint.fillStyle=ink;for(let x=-32;x<1024;x+=128)paint.fillRect(x,0,54,512);
      }else{
        paint.fillStyle=keeper?'#096448':'#771b2d';paint.fillRect(0,0,1024,37);
        paint.fillStyle=keeper?'#c4ddba':'#eadbd6';paint.fillRect(0,81,1024,5);
      }
      paint.globalAlpha=.045;paint.strokeStyle='#ffffff';paint.lineWidth=1;
      for(let y=1;y<512;y+=3){paint.beginPath();paint.moveTo(0,y);paint.lineTo(1024,y);paint.stroke();}
      // Subtle side-panels and stitched hems retain form in direct sunlight.
      const shading=paint.createLinearGradient(0,0,128,0);
      shading.addColorStop(0,'rgba(0,0,0,.15)');shading.addColorStop(.5,'rgba(255,255,255,.02)');shading.addColorStop(1,'rgba(0,0,0,.15)');
      paint.globalAlpha=1;
      for(let x=0;x<1024;x+=128){paint.save();paint.translate(x,0);paint.fillStyle=shading;paint.fillRect(0,0,128,512);paint.restore();}
      paint.textAlign='center';paint.textBaseline='middle';paint.fillStyle=white;paint.strokeStyle=ink;
      paint.font='700 31px sans-serif';paint.lineWidth=3;
      paint.strokeText('LEFTERIA',256,228,190);paint.fillText('LEFTERIA',256,228,190);
      paint.font='700 30px sans-serif';paint.lineWidth=4;
      paint.strokeText(home?'LEFTERIA':'ACADEMY',768,136,208);paint.fillText(home?'LEFTERIA':'ACADEMY',768,136,208);
      paint.font='800 216px sans-serif';paint.lineWidth=9;
      paint.strokeText(String(identity.id),768,284,190);paint.fillText(String(identity.id),768,284,190);
      paint.fillStyle=gold;paint.fillRect(0,493,1024,4);
    });
    r.brand(image=>{atlas.context.drawImage(image,304,108,58,58);atlas.map.needsUpdate=true;});
    atlas.map.wrapS=atlas.map.wrapT=THREE.RepeatWrapping;
    // Woven jerseys scatter highlights across the fabric instead of reflecting
    // like glossy plastic. This is shared by the player game and drill editor.
    return r.material(new THREE.MeshPhysicalMaterial({
      color:'#ffffff',map:atlas.map,roughness:.88,metalness:0,
      bumpMap:clothWeave,bumpScale:.0014,
      sheen:.34,sheenColor:new THREE.Color(home?'#e4e6df':keeper?'#91bda8':'#d7c4c6'),sheenRoughness:.87
    }));
  }

  const kitMaterialCache=new Map<string,THREE.MeshStandardMaterial[]>();
  function kitMaterials(identity:FootballPlayerIdentity){
    const key=identity.kit;
    let result=kitMaterialCache.get(key);
    if(result)return result;
    const colour=key==='home'?white:key==='keeper'?'#16886b':red;
    const socks=r.canvasMap(64,256,paint=>{
      paint.fillStyle=colour;paint.fillRect(0,0,64,256);
      paint.fillStyle=key==='home'?ink:'#e9e9da';paint.fillRect(0,11,64,8);paint.fillRect(0,25,64,5);
      paint.globalAlpha=.12;paint.fillStyle='#1b2724';
      for(let x=1;x<64;x+=4)paint.fillRect(x,0,1,256);
    }).map;socks.wrapS=socks.wrapT=THREE.RepeatWrapping;
    const sockMaterial=r.standard('#ffffff',{map:socks,roughness:.9,bumpMap:clothWeave,bumpScale:.0011});
    const sleeveMaterial=r.standard(colour,{roughness:.87,bumpMap:clothWeave,bumpScale:.0014});
    result=[sleeveMaterial,sockMaterial];kitMaterialCache.set(key,result);return result;
  }

  function boots(id:number){
    const atlas=r.canvasMap(128,256,paint=>{
      paint.fillStyle=id%3===0?'#d8b640':id%3===1?'#e1e6d9':'#252d31';paint.fillRect(0,0,128,256);
      const gradient=paint.createLinearGradient(0,0,128,0);gradient.addColorStop(0,'rgba(0,0,0,.25)');gradient.addColorStop(.4,'rgba(255,255,255,.09)');gradient.addColorStop(1,'rgba(0,0,0,.24)');
      paint.fillStyle=gradient;paint.fillRect(0,0,128,256);
      paint.strokeStyle=id%3===2?gold:'#313c36';paint.lineWidth=7;
      for(const x of [10,72]){paint.beginPath();paint.moveTo(x,42);paint.lineTo(x+17,145);paint.lineTo(x+11,208);paint.stroke();}
      paint.globalAlpha=.14;paint.strokeStyle='#121919';paint.lineWidth=1;
      for(let y=105;y<246;y+=9){paint.beginPath();paint.moveTo(0,y);paint.lineTo(128,y+7);paint.stroke();}
    }).map;
    // Coated football boots have a small, tight specular highlight over a
    // mostly matte upper; keep the material shared by jersey-number variation.
    return r.material(new THREE.MeshPhysicalMaterial({
      color:'#ffffff',map:atlas,roughness:.5,metalness:.015,
      clearcoat:.26,clearcoatRoughness:.35,bumpMap:clothWeave,bumpScale:.0005
    }));
  }
  const bootMaterials=[boots(0),boots(1),boots(2)];

  return function make(identity:FootballPlayerIdentity):FootballPlayer{
    const group=new THREE.Group(),face=new THREE.Group();group.name='football-player';group.add(face);
    group.userData.playerId=identity.id;group.userData.kit=identity.kit;
    const bones=nearData.bones.map(bone=>{const value=new THREE.Bone();value.name=bone.name;value.position.fromArray(bone.position);return value;});
    nearData.bones.forEach((bone,index)=>{(bone.parent<0?group:bones[bone.parent]).add(bones[index]);});
    const body=bones[0],head=bones[1];
    const dark=identity.id%5===1||identity.id%5===3;
    const skin=r.standard(dark?'#eee2d5':identity.id%5===4?'#ead9c7':'#ffffff',{
      map:dark?skinDark:skinLight,roughness:.74,bumpMap:skinPores,bumpScale:.00032,
    });
    const [sleeves,socks]=kitMaterials(identity);
    const trim=r.standard(identity.kit==='away'?'#e9dfc9':gold,{roughness:.72});
    const materials=[skin,identity.kit==='keeper'?gloveMaterial:skin,jersey(identity),sleeves,shortsMaterial,socks,hairMaterial,bootMaterials[identity.id%3],trim,eyeMaterial];
    const mesh=new THREE.SkinnedMesh(geometry,materials),distantMesh=new THREE.SkinnedMesh(distantGeometry,materials);
    mesh.name='academy-athlete-skinned';distantMesh.name='academy-athlete-distant';
    // A conservative animation envelope avoids CPU rescanning every vertex and
    // keeps raised limbs/boots inside the culling volume throughout a stride.
    for(const level of [mesh,distantMesh]){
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

/** Planted stance and a lifted swing foot solve hip/knee angles anatomically. */
function footPose(leg:Limb,phase:number,pace:number,stride:number,hipHeight:number,forwardContact=0,liftContact=0){
  const step=footballFootstep(phase,pace,stride);
  const down=hipHeight-.085-step.lift-liftContact;
  const reach=Math.sqrt(Math.max(0,.849*.849-down*down));
  const forward=clamp(step.forward+forwardContact,-reach,reach);
  const length=clamp(Math.hypot(down,forward),.13,.849);
  const hip=-Math.atan2(forward,down)-Math.acos(clamp((.43*.43+length*length-.42*.42)/(2*.43*length),-1,1));
  const knee=Math.PI-Math.acos(clamp((.43*.43+.42*.42-length*length)/(2*.43*.42),-1,1));
  leg.root.position.y=hipHeight;leg.root.rotation.x=hip;leg.joint.rotation.x=knee;
  leg.end.rotation.x=-(hip+knee)+step.toe;
}

export function selectFootballPlayerDetail(model:FootballPlayer,cameraDistance:number){
  // The same mesh has a lighter authored topology at distance. Hysteresis keeps
  // camera movement from flickering between levels; kit, pose and picks match.
  if(model.mesh.visible&&cameraDistance>13){model.mesh.visible=false;model.distantMesh.visible=true;}
  else if(!model.mesh.visible&&cameraDistance<11){model.mesh.visible=true;model.distantMesh.visible=false;}
  model.face.visible=cameraDistance<9;
}

export function poseFootballPlayerMotion(model:FootballPlayer,now:number,delta:number,active:boolean,
  travelled:number,headingChange:number){
  const motion=nextFootballMotion(model,travelled,delta,headingChange,active);
  Object.assign(model,motion);
  const {stride,pace}=model,hipHeight=.915-stride*(.055+pace*.015)+Math.cos(model.phase*2)*.009*stride;
  const contact=footballContactPose(now-model.kickAt,now-model.receiveAt,active);
  footPose(model.leftLeg,model.phase,pace,stride,hipHeight);
  footPose(model.rightLeg,model.phase+Math.PI,pace,stride,hipHeight,
    contact.kick*.18+contact.follow*.3+contact.receive*.09,contact.kick*.015+contact.follow*.12);
  model.rightLeg.root.rotation.y=-contact.kick*.2-contact.receive*.24;
  model.leftLeg.root.rotation.y=contact.kick*.05;
  // Skin weights keep waist, shoulders and neck continuous. The torso now
  // pivots around the pelvis rather than around a point beneath the grass.
  model.body.position.y=hipHeight;
  model.body.rotation.set(.025+model.lean+contact.receive*.045,
    Math.sin(model.phase)*stride*.045-contact.kick*.12,-Math.sin(model.phase)*stride*.018-model.turn);
  model.head.rotation.set(-model.lean*.4,-Math.sin(model.phase)*stride*.025+contact.kick*.07,model.turn*.35);
  for(const [arm,sign] of [[model.leftArm,-1],[model.rightArm,1]] as const){
    arm.root.rotation.x=Math.sin(model.phase)*stride*(.22+pace*.27)*sign-.12;
    arm.root.rotation.z=sign*(.1+stride*.045)+model.turn*.5;
    arm.joint.rotation.x=-.25-stride*(.22+pace*.4)-Math.max(0,Math.sin(model.phase)*sign)*stride*.14;
  }
  model.leftArm.root.rotation.z-=contact.kick*.3+contact.receive*.09;
  model.rightArm.root.rotation.x-=contact.kick*.2;
}

/** Keep the shared drill-facing pose and distance policy together. */
export function poseFootballPlayer(model:FootballPlayer,now:number,delta:number,active:boolean,cameraDistance:number,
  travelled:number,headingChange:number){
  selectFootballPlayerDetail(model,cameraDistance);
  poseFootballPlayerMotion(model,now,delta,active,travelled,headingChange);
}
