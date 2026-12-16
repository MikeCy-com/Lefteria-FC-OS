/**
 * Lazy, presentation-only Football IQ scene. It reads Rule V1 frames and
 * reports picks. It cannot issue a command, submit a result or advance time.
 * All geometry, textures and animation are original procedural assets.
 */
import * as THREE from 'three';
import type {Actor,PassingFrame,PassingScenario,Point} from './football-iq-engine.ts';
import type {FootballCamera,FootballScene,FootballSceneOptions,FootballSceneFailure} from './football-iq-scene-types.ts';
import {footballCameraPose,normalisedPitchPointer,scenarioToWorld,worldToScenario} from './football-iq-input.ts';

type PlayerModel={
  actor:Actor;group:THREE.Group;label:THREE.Sprite;pick:THREE.Mesh;
  leftArm:THREE.Group;rightArm:THREE.Group;leftLeg:THREE.Group;rightLeg:THREE.Group;
  leftKnee:THREE.Group;rightKnee:THREE.Group;torso:THREE.Group;
  origin:THREE.Vector3;destination:THREE.Vector3;angle:number;targetAngle:number;
  moving:boolean;phase:number;kickUntil:number;
};
const GOLD='#f6c231',WHITE='#f1f0e9',INK='#181d21',RED='#b82940';
const lerp=(a:number,b:number,t:number)=>a+(b-a)*t;
const smooth=(t:number)=>t*t*(3-2*t);

export function createFootballScene(canvas:HTMLCanvasElement,scenario:PassingScenario,options:FootballSceneOptions):FootballScene{
  let renderer:THREE.WebGLRenderer;
  try{
    renderer=new THREE.WebGLRenderer({canvas,antialias:true,alpha:false,powerPreference:'low-power'});
  }catch{
    options.onFailure('webgl-unavailable');
    throw new Error('Football IQ 3D is unavailable.');
  }
  const geometries=new Set<THREE.BufferGeometry>(),materials=new Set<THREE.Material>(),textures=new Set<THREE.Texture>();
  const scene=new THREE.Scene(),camera=new THREE.PerspectiveCamera(58,1,.08,800);
  const raycaster=new THREE.Raycaster(),ground=new THREE.Plane(new THREE.Vector3(0,1,0),0);
  const point=new THREE.Vector3(),desiredCamera=new THREE.Vector3(),desiredLook=new THREE.Vector3(),cameraLook=new THREE.Vector3();
  const models=new Map<number,PlayerModel>();
  const fieldWidth=scenario.width/100,fieldDepth=scenario.height/100;
  const fieldScale=Math.max(fieldWidth,fieldDepth);
  let alive=true,failed=false,paused=false,interactive=true,mode:FootballCamera='follow';
  let yaw=0,pitch=0,previousTime=0,transitionAt=0,lastTick=-1,activeCarrier=scenario.initial_carrier;
  let currentFrame:PassingFrame|null=null,frameTime=0,ballCarrier:number|null=scenario.initial_carrier;
  let visible=document.visibilityState!=='hidden',cameraSettled=false;
  let drag:{id:number;x:number;y:number;lastX:number;lastY:number;moved:boolean}|null=null;
  let observer:ResizeObserver|undefined;
  let ball:THREE.Group,ballOrigin=new THREE.Vector3(),ballDestination=new THREE.Vector3();
  let possession:THREE.Mesh,targetMarker:THREE.Group,targetVisibleUntil=0;
  const previousTouchAction=canvas.style.touchAction;
  const previousCursor=canvas.style.cursor;
  const geometry=<T extends THREE.BufferGeometry>(value:T):T=>{geometries.add(value);return value;};
  const material=<T extends THREE.Material>(value:T):T=>{materials.add(value);return value;};
  const standard=(color:string,values:THREE.MeshStandardMaterialParameters={})=>material(new THREE.MeshStandardMaterial({color,roughness:.78,metalness:0,...values}));
  const texture=(value:THREE.Texture)=>{textures.add(value);value.colorSpace=THREE.SRGBColorSpace;return value;};
  const makeMesh=(shape:THREE.BufferGeometry,surface:THREE.Material,parent:THREE.Object3D=scene)=>{
    const mesh=new THREE.Mesh(shape,surface);parent.add(mesh);return mesh;
  };
  const box=geometry(new THREE.BoxGeometry(1,1,1));
  const cylinder=geometry(new THREE.CylinderGeometry(1,1,1,10));
  const sphere=geometry(new THREE.SphereGeometry(1,16,12));
  const capsule=geometry(new THREE.CapsuleGeometry(1,1,4,10));
  const white=standard(WHITE),black=standard(INK),gold=standard(GOLD),red=standard(RED);
  const concrete=standard('#8e989e'),standDark=standard('#263b46'),metal=standard('#c2c9ca',{roughness:.35,metalness:.55});

  function solid(shape:THREE.BufferGeometry,surface:THREE.Material,parent:THREE.Object3D,
    x:number,y:number,z:number,sx:number,sy:number,sz:number,shadow=true){
    const mesh=makeMesh(shape,surface,parent);mesh.position.set(x,y,z);mesh.scale.set(sx,sy,sz);
    mesh.castShadow=shadow;mesh.receiveShadow=shadow;return mesh;
  }
  function panelTexture(text:string,background=INK,foreground=WHITE,width=1024,height=160){
    const image=document.createElement('canvas');image.width=width;image.height=height;
    const paint=image.getContext('2d');
    if(!paint)throw new Error('Football IQ texture unavailable.');
    paint.fillStyle=background;paint.fillRect(0,0,width,height);
    paint.fillStyle=GOLD;paint.fillRect(0,height-8,width,8);
    paint.fillStyle=foreground;paint.textAlign='center';paint.textBaseline='middle';
    paint.font=`800 ${Math.round(height*.46)}px sans-serif`;
    paint.fillText(text,width/2,height*.48,width-40);
    return texture(new THREE.CanvasTexture(image));
  }
  function wordPanel(text:string,width:number,height:number,x:number,y:number,z:number,rotation:number){
    const map=panelTexture(text);
    const surface=material(new THREE.MeshBasicMaterial({map,toneMapped:false,side:THREE.DoubleSide}));
    const panel=makeMesh(geometry(new THREE.PlaneGeometry(width,height)),surface);
    panel.position.set(x,y,z);panel.rotation.y=rotation;return panel;
  }
  function pitchLines(){
    const positions:number[]=[],normals:number[]=[],uvs:number[]=[];
    function segment(x1:number,z1:number,x2:number,z2:number,width=.065){
      const length=Math.hypot(x2-x1,z2-z1),dx=-(z2-z1)/length*width/2,dz=(x2-x1)/length*width/2;
      const corners=[[x1+dx,.025,z1+dz],[x1-dx,.025,z1-dz],[x2+dx,.025,z2+dz],[x2-dx,.025,z2-dz]];
      for(const i of [0,2,1,2,3,1]){positions.push(...corners[i]);normals.push(0,1,0);uvs.push(0,0);}
    }
    function rectangle(left:number,top:number,right:number,bottom:number){
      segment(left,top,right,top);segment(right,top,right,bottom);segment(right,bottom,left,bottom);segment(left,bottom,left,top);
    }
    const x=fieldWidth/2-.28,z=fieldDepth/2-.28;
    rectangle(-x,-z,x,z);segment(0,-z,0,z);
    const penalty=fieldDepth*.24,boxDepth=fieldWidth*.16;
    rectangle(-x,-penalty,-x+boxDepth,penalty);rectangle(x-boxDepth,-penalty,x,penalty);
    rectangle(-x,-penalty*.58,-x+boxDepth*.37,penalty*.58);rectangle(x-boxDepth*.37,-penalty*.58,x,penalty*.58);
    const data=geometry(new THREE.BufferGeometry());
    data.setAttribute('position',new THREE.Float32BufferAttribute(positions,3));
    data.setAttribute('normal',new THREE.Float32BufferAttribute(normals,3));
    data.setAttribute('uv',new THREE.Float32BufferAttribute(uvs,2));
    makeMesh(data,white);
    const ring=makeMesh(geometry(new THREE.RingGeometry(fieldDepth*.15-.035,fieldDepth*.15+.035,80)),white);
    ring.rotation.x=-Math.PI/2;ring.position.y=.027;
    for(const x of [0,-fieldWidth*.34,fieldWidth*.34]){
      const dot=makeMesh(geometry(new THREE.CircleGeometry(.085,16)),white);dot.rotation.x=-Math.PI/2;dot.position.set(x,.03,0);
    }
  }
  function grass(){
    const image=document.createElement('canvas');image.width=128;image.height=128;
    const paint=image.getContext('2d');if(!paint)throw new Error('Football IQ texture unavailable.');
    const data=paint.createImageData(128,128);let seed=71;
    for(let i=0;i<data.data.length;i+=4){
      seed=(Math.imul(seed,1664525)+1013904223)|0;
      const noise=((seed>>>16)&255)/255;
      data.data[i]=28+noise*14;data.data[i+1]=88+noise*33;data.data[i+2]=41+noise*17;data.data[i+3]=255;
    }
    paint.putImageData(data,0,0);
    const map=texture(new THREE.CanvasTexture(image));map.wrapS=map.wrapT=THREE.RepeatWrapping;
    map.repeat.set(fieldWidth*.5,fieldDepth*.5);map.anisotropy=Math.min(4,renderer.capabilities.getMaxAnisotropy());
    const field=makeMesh(geometry(new THREE.PlaneGeometry(fieldWidth+16,fieldDepth+16)),standard('#ffffff',{map}));
    field.rotation.x=-Math.PI/2;field.receiveShadow=true;
    const stripe=standard('#b7c588',{transparent:true,opacity:.07,depthWrite:false});
    for(let index=0;index<10;index+=2){
      const mesh=makeMesh(geometry(new THREE.PlaneGeometry(fieldWidth/10,fieldDepth)),stripe);
      mesh.rotation.x=-Math.PI/2;mesh.position.set(-fieldWidth/2+fieldWidth/10*(index+.5),.008,0);
    }
    pitchLines();
  }
  function goal(side:number){
    const group=new THREE.Group();scene.add(group);group.position.x=side*(fieldWidth/2-.27);
    const width=Math.min(5.2,fieldDepth*.33),height=1.95,depth=1.1;
    for(const z of [-width/2,width/2]){
      solid(cylinder,white,group,0,height/2,z,.046,height,.046);
      const support=solid(cylinder,white,group,side*depth,height*.43,z,.032,height*.86,.032);
      support.rotation.z=-side*.13;
    }
    const bar=solid(cylinder,white,group,0,height,0,.046,width,.046);bar.rotation.x=Math.PI/2;
    const back=solid(cylinder,white,group,side*depth,height*.86,0,.028,width,.028);back.rotation.x=Math.PI/2;
    const lines:number[]=[];
    const line=(a:number[],b:number[])=>lines.push(...a,...b);
    for(let i=0;i<=24;i++){
      const z=-width/2+width*i/24;
      line([side*depth,0,z],[side*depth,height*.86,z]);line([0,height,z],[side*depth,height*.86,z]);
    }
    for(let i=0;i<=12;i++){
      const y=height*.86*i/12;
      line([side*depth,y,-width/2],[side*depth,y,width/2]);
      for(const z of [-width/2,width/2])line([0,y,z],[side*depth,y,z]);
    }
    for(let i=1;i<=5;i++){
      const x=side*depth*i/5;
      for(const z of [-width/2,width/2])line([x,0,z],[x,height-height*.14*i/5,z]);
    }
    const net=geometry(new THREE.BufferGeometry());net.setAttribute('position',new THREE.Float32BufferAttribute(lines,3));
    group.add(new THREE.LineSegments(net,material(new THREE.LineBasicMaterial({color:'#e4e6dc',transparent:true,opacity:.48}))));
  }
  function stadium(){
    // Compact stands and repeated seats use one instanced draw, not a crowd.
    const margin=fieldDepth/2+4.4,rows=3,columns=Math.max(16,Math.floor(fieldWidth/.7));
    const endColumns=Math.max(12,Math.floor(fieldDepth/.7));
    const seats=new THREE.InstancedMesh(box,standDark,rows*(columns+endColumns)*2);geometries.add(box);scene.add(seats);
    const transform=new THREE.Object3D();let index=0;
    for(const side of [-1,1]){
      for(let row=0;row<rows;row++){
        solid(box,concrete,scene,0,.2+row*.36,side*(margin+row*.65),fieldWidth+3,.32,.76,false);
        for(let column=0;column<columns;column++){
          transform.position.set((column-(columns-1)/2)*.7,.58+row*.36,side*(margin+row*.65));
          transform.scale.set(.5,.2,.48);transform.rotation.set(0,0,0);transform.updateMatrix();
          seats.setMatrixAt(index++,transform.matrix);
        }
      }
      const roof=solid(box,black,scene,0,3.8,side*(margin+.6),fieldWidth+4,.15,3.2);
      roof.castShadow=false;
      for(const x of [-fieldWidth/2-1,0,fieldWidth/2+1])solid(cylinder,metal,scene,x,1.9,side*(margin+1.6),.07,3.8,.07);
      const z=side*(fieldDepth/2+1.8);
      solid(box,black,scene,0,.45,z,fieldWidth+5,.9,.13,false);
      wordPanel('LEFTERIA FC',8,.65,-fieldWidth*.24,.48,z-side*.08,side<0?0:Math.PI);
      wordPanel('ONE TEAM · ONE DREAM',8,.65,fieldWidth*.24,.48,z-side*.08,side<0?0:Math.PI);
    }
    seats.instanceMatrix.needsUpdate=true;
    for(const side of [-1,1]){
      const x=side*(fieldWidth/2+2.7);
      solid(box,standDark,scene,x,.5,0,.12,1,fieldDepth+4,false);
      wordPanel('LEFTERIA · FOOTBALL SCHOOL',Math.min(11,fieldDepth),.7,x-side*.08,.5,0,side<0?Math.PI/2:-Math.PI/2);
      const end=side*(fieldWidth/2+4.5);
      for(let row=0;row<rows;row++){
        solid(box,concrete,scene,end+side*row*.65,.2+row*.36,0,.76,.32,fieldDepth+3,false);
        for(let column=0;column<endColumns;column++){
          transform.position.set(end+side*row*.65,.58+row*.36,(column-(endColumns-1)/2)*.7);
          transform.scale.set(.48,.2,.5);transform.rotation.set(0,0,0);transform.updateMatrix();
          seats.setMatrixAt(index++,transform.matrix);
        }
      }
      solid(box,black,scene,end+side*.6,3.8,0,3.2,.15,fieldDepth+4,false);
      for(const z of [-fieldDepth/2-1,0,fieldDepth/2+1])solid(cylinder,metal,scene,end+side*1.6,1.9,z,.07,3.8,.07);
    }
    seats.instanceMatrix.needsUpdate=true;
    const lamp=material(new THREE.MeshBasicMaterial({color:'#fff5cc',toneMapped:false}));
    for(const x of [-fieldWidth/2-3,fieldWidth/2+3])for(const z of [-fieldDepth/2-3,fieldDepth/2+3]){
      solid(cylinder,metal,scene,x,4.2,z,.095,8.4,.095,false);
      solid(box,black,scene,x,8.35,z,1.8,.65,.25,false);
      for(const offset of [-.6,0,.6])solid(box,lamp,scene,x+offset,8.35,z+(z>0?-.14:.14),.45,.42,.045,false);
    }
  }
  function jerseyTexture(actor:Actor){
    const image=document.createElement('canvas');image.width=512;image.height=512;
    const paint=image.getContext('2d');if(!paint)throw new Error('Football IQ texture unavailable.');
    paint.fillStyle=actor.attacker?WHITE:RED;paint.fillRect(0,0,512,512);
    if(actor.attacker){
      paint.fillStyle=INK;for(const x of [44,176,292,424])paint.fillRect(x,0,44,512);
      paint.fillRect(192,95,128,330);
      paint.fillStyle=GOLD;paint.fillRect(7,78,22,18);
    }else{
      paint.fillStyle=WHITE;paint.fillRect(0,100,512,15);
    }
    paint.fillStyle=WHITE;paint.textAlign='center';paint.textBaseline='middle';
    paint.font='900 160px sans-serif';paint.fillText(String(actor.id),256,252,116);
    return texture(new THREE.CanvasTexture(image));
  }
  function footballer(actor:Actor){
    const group=new THREE.Group();scene.add(group);
    const point=scenarioToWorld(actor.start,scenario);group.position.set(point.x,0,point.z);group.rotation.y=Math.PI/2;
    const torso=new THREE.Group();group.add(torso);
    const skin=standard(['#dba67a','#885636','#c3875a','#65412e','#e7b994'][actor.id%5]);
    const hair=standard(['#251c18','#161414','#423127'][actor.id%3]);
    const shirt=actor.attacker?white:red,shorts=actor.attacker?black:standard('#192a41');
    const shirtShape=geometry(new THREE.LatheGeometry([
      new THREE.Vector2(.18,0),new THREE.Vector2(.20,.05),new THREE.Vector2(.245,.43),
      new THREE.Vector2(.27,.53),new THREE.Vector2(.20,.61),new THREE.Vector2(.09,.64)
    ],16));
    // Lathe's default V uses profile-point indexes; equal-height UVs prevent
    // a printed shirt number being squeezed by the close shoulder vertices.
    const shirtPositions=shirtShape.getAttribute('position'),shirtUv=shirtShape.getAttribute('uv');
    for(let i=0;i<shirtUv.count;i++)shirtUv.setY(i,shirtPositions.getY(i)/.64);
    shirtUv.needsUpdate=true;
    const top=solid(shirtShape,standard('#ffffff',{map:jerseyTexture(actor)}),torso,0,.91,0,1,1,.72);
    top.castShadow=true;
    solid(box,shorts,group,0,.88,0,.4,.24,.31);
    solid(cylinder,skin,torso,0,1.57,0,.073,.15,.073);
    solid(sphere,skin,torso,0,1.7,.012,.127,.148,.122);
    solid(sphere,hair,torso,0,1.784,-.008,.13,.075,.124);
    for(const sign of [-1,1]){
      solid(sphere,skin,torso,sign*.123,1.71,0,.022,.035,.024);
      solid(sphere,black,torso,sign*.047,1.728,.123,.009,.009,.006,false);
    }
    solid(sphere,skin,torso,0,1.693,.133,.019,.027,.019,false);
    const neck=solid(geometry(new THREE.TorusGeometry(.09,.018,6,18)),black,torso,0,1.535,0,1,1,1,false);neck.rotation.x=Math.PI/2;
    function arm(sign:number){
      const shoulder=new THREE.Group();torso.add(shoulder);shoulder.position.set(sign*.255,1.42,0);shoulder.rotation.z=sign*.12;
      solid(capsule,shirt,shoulder,0,-.095,0,.077,.10,.079);
      solid(capsule,skin,shoulder,0,-.245,0,.061,.16,.061);
      const elbow=new THREE.Group();shoulder.add(elbow);elbow.position.y=-.34;elbow.rotation.x=-.16;
      solid(capsule,skin,elbow,0,-.13,0,.051,.14,.052);
      solid(sphere,skin,elbow,0,-.29,0,.049,.073,.044);
      return shoulder;
    }
    function leg(sign:number){
      const hip=new THREE.Group();group.add(hip);hip.position.set(sign*.115,.79,0);
      solid(capsule,shorts,hip,0,-.105,0,.107,.115,.105);
      solid(capsule,skin,hip,0,-.25,0,.077,.12,.077);
      const knee=new THREE.Group();hip.add(knee);knee.position.y=-.34;
      solid(capsule,skin,knee,0,-.12,0,.064,.13,.064);
      solid(capsule,actor.attacker?white:red,knee,0,-.235,0,.066,.09,.066);
      solid(sphere,black,knee,0,-.355,.075,.083,.061,.17);
      solid(box,gold,knee,sign*.075,-.348,.09,.012,.023,.14,false);
      return {hip,knee};
    }
    const leftArm=arm(-1),rightArm=arm(1),left=leg(-1),right=leg(1);
    const badge=panelTexture('#'+actor.id,actor.attacker?'#11191e':'#84243b',actor.attacker?GOLD:WHITE,256,128);
    const label=new THREE.Sprite(material(new THREE.SpriteMaterial({map:badge,depthTest:true,toneMapped:false})));group.add(label);
    label.position.set(0,2.1,0);label.scale.set(.48,.24,1);
    // Whole-body hit targets are separate from render meshes and never draw.
    const pick=new THREE.Mesh(geometry(new THREE.CapsuleGeometry(.34,1.18,4,8)),material(new THREE.MeshBasicMaterial({side:THREE.DoubleSide})));
    pick.userData.playerId=actor.id;
    const model:PlayerModel={actor,group,label,pick,leftArm,rightArm,leftLeg:left.hip,rightLeg:right.hip,
      leftKnee:left.knee,rightKnee:right.knee,torso,origin:group.position.clone(),destination:group.position.clone(),
      angle:Math.PI/2,targetAngle:Math.PI/2,moving:false,phase:actor.id*.7,kickUntil:0};
    models.set(actor.id,model);
  }
  function makeBall(){
    const group=new THREE.Group();scene.add(group);
    const image=document.createElement('canvas');image.width=1024;image.height=512;
    const paint=image.getContext('2d');if(!paint)throw new Error('Football IQ texture unavailable.');
    paint.fillStyle='#fbfaf1';paint.fillRect(0,0,1024,512);paint.fillStyle='#1b2024';paint.strokeStyle='#65706b';paint.lineWidth=1.5;
    const phi=(1+Math.sqrt(5))/2;
    const axes=[[0,1,phi],[0,-1,phi],[0,1,-phi],[0,-1,-phi],[1,phi,0],[-1,phi,0],[1,-phi,0],[-1,-phi,0],[phi,0,1],[phi,0,-1],[-phi,0,1],[-phi,0,-1]];
    for(const axis of axes){
      const centre=new THREE.Vector3(axis[0],axis[1],axis[2]).normalize();
      const tangent=new THREE.Vector3(0,1,0).cross(centre).normalize(),other=centre.clone().cross(tangent).normalize();
      const u=(Math.atan2(centre.z,-centre.x)/(2*Math.PI)+1)%1,vertices:{x:number;y:number}[]=[];
      for(let n=0;n<5;n++){
        const value=centre.clone().addScaledVector(tangent,Math.cos(n*Math.PI*2/5)*.36).addScaledVector(other,Math.sin(n*Math.PI*2/5)*.36).normalize();
        let x=(Math.atan2(value.z,-value.x)/(2*Math.PI)+1)%1;
        if(x-u>.5)x-=1;else if(x-u<-.5)x+=1;
        vertices.push({x:x*1024,y:Math.acos(value.y)/Math.PI*512});
      }
      for(const offset of [-1024,0,1024]){
        paint.beginPath();vertices.forEach((v,index)=>index?paint.lineTo(v.x+offset,v.y):paint.moveTo(v.x+offset,v.y));
        paint.closePath();paint.fill();paint.stroke();
      }
    }
    const map=texture(new THREE.CanvasTexture(image));map.anisotropy=Math.min(4,renderer.capabilities.getMaxAnisotropy());
    solid(geometry(new THREE.SphereGeometry(1,28,20)),standard('#ffffff',{map,roughness:.5}),group,0,0,0,.116,.116,.116);
    return group;
  }
  function markers(){
    possession=makeMesh(geometry(new THREE.RingGeometry(.35,.39,40)),material(new THREE.MeshBasicMaterial({color:GOLD,transparent:true,opacity:.78,side:THREE.DoubleSide,depthWrite:false})));
    possession.rotation.x=-Math.PI/2;possession.position.y=.04;
    targetMarker=new THREE.Group();scene.add(targetMarker);targetMarker.visible=false;
    const surface=material(new THREE.MeshBasicMaterial({color:'#d9eff5',transparent:true,opacity:.8,depthWrite:false}));
    for(const angle of [0,Math.PI/2]){
      const part=makeMesh(geometry(new THREE.PlaneGeometry(.42,.055)),surface,targetMarker);
      part.rotation.set(-Math.PI/2,0,angle);part.position.y=.045;
    }
  }
  function cameraTarget(){
    const actor=models.get(activeCarrier);
    if(!actor)return;
    const focus={x:actor.group.position.x*100+scenario.width/2,y:actor.group.position.z*100+scenario.height/2};
    const pose=footballCameraPose(mode,scenario,focus,camera.aspect,yaw,pitch);
    desiredCamera.set(pose.position.x,pose.position.y,pose.position.z);
    desiredLook.set(pose.target.x,pose.target.y,pose.target.z);
    if(camera.fov!==pose.fov){camera.fov=pose.fov;camera.updateProjectionMatrix();}
    if(!cameraSettled||options.reducedMotion){camera.position.copy(desiredCamera);cameraLook.copy(desiredLook);cameraSettled=true;}
  }
  function render(now=performance.now()){
    if(!alive||failed||!visible)return;
    try{
      const delta=Math.min(.05,Math.max(0,(now-previousTime)/1000));previousTime=now;
      const amount=options.reducedMotion||paused?1:Math.min(1,Math.max(0,(now-transitionAt)/100));
      const eased=smooth(amount);
      for(const model of models.values()){
        model.group.position.lerpVectors(model.origin,model.destination,eased);
        const speed=model.moving&&now-frameTime<140&&!paused?1:0;
        if(!paused&&!options.reducedMotion)model.phase+=delta*(speed?11:1.8);
        const movement=!options.reducedMotion&&speed?Math.sin(model.phase)*.42:0;
        model.leftLeg.rotation.x=movement;model.rightLeg.rotation.x=-movement;
        model.leftKnee.rotation.x=Math.max(0,-movement)*.72;model.rightKnee.rotation.x=Math.max(0,movement)*.72;
        model.leftArm.rotation.x=-movement*.7;model.rightArm.rotation.x=movement*.7;
        if(!paused&&!options.reducedMotion&&now<model.kickUntil){
          model.rightLeg.rotation.x=-.75;model.rightKnee.rotation.x=.15;model.leftArm.rotation.x=-.3;
        }
        model.torso.position.y=options.reducedMotion||paused?0:Math.abs(Math.sin(model.phase))*(speed?.018:.004);
        const turn=Math.atan2(Math.sin(model.targetAngle-model.angle),Math.cos(model.targetAngle-model.angle));
        model.angle+=turn*(options.reducedMotion?1:Math.min(1,delta*14));model.group.rotation.y=model.angle;
        model.group.visible=!(mode==='player'&&model.actor.id===activeCarrier);
        model.pick.position.copy(model.group.position);model.pick.position.y=.94;model.pick.updateMatrixWorld();
      }
      if(ball){
        ball.position.lerpVectors(ballOrigin,ballDestination,eased);
        if(!paused&&!options.reducedMotion&&amount<1){ball.rotation.z-=delta*5;ball.rotation.x+=delta*1.8;}
      }
      const owner=models.get(ballCarrier??-1);
      possession.visible=!!owner&&ballCarrier!==null&&mode!=='player';
      if(owner)possession.position.set(owner.group.position.x,.04,owner.group.position.z);
      targetMarker.visible=now<targetVisibleUntil&&mode!=='player';
      cameraTarget();
      if(!options.reducedMotion){
        const alpha=1-Math.exp(-delta*(mode==='player'?20:10));
        camera.position.lerp(desiredCamera,alpha);cameraLook.lerp(desiredLook,alpha);
      }
      camera.lookAt(cameraLook);camera.updateMatrixWorld();renderer.render(scene,camera);
      if(paused)renderer.setAnimationLoop(null);
    }catch{fail('render-failed');}
  }
  function runLoop(){
    if(!alive||failed||!visible)return;
    previousTime=performance.now();
    if(paused){render(previousTime);return;}
    renderer.setAnimationLoop(render);
  }
  function updateFrame(frame:PassingFrame){
    if(!alive||failed||frame===currentFrame&&frame.tick===lastTick)return;
    const now=performance.now(),previousCarrier=ballCarrier;
    currentFrame=frame;lastTick=frame.tick;frameTime=now;transitionAt=now;ballCarrier=frame.carrier;
    if(frame.carrier!==null&&models.get(frame.carrier)?.actor.attacker)activeCarrier=frame.carrier;
    for(const actor of frame.actors){
      const model=models.get(actor.id);if(!model)continue;
      const pos=scenarioToWorld(actor.position,scenario);
      model.origin.copy(model.group.position);model.destination.set(pos.x,0,pos.z);
      const dx=model.destination.x-model.origin.x,dz=model.destination.z-model.origin.z;
      model.moving=Math.hypot(dx,dz)>.005;
      if(model.moving)model.targetAngle=Math.atan2(dx,dz);
      else if(model.actor.id!==frame.carrier){
        const ballPos=scenarioToWorld(frame.ball,scenario);model.targetAngle=Math.atan2(ballPos.x-pos.x,ballPos.z-pos.z);
      }
      if(options.reducedMotion||paused)model.group.position.copy(model.destination);
    }
    const pos=scenarioToWorld(frame.ball,scenario);
    ballOrigin.copy(ball.position);ballDestination.set(pos.x,.12,pos.z);
    const owner=models.get(frame.carrier??-1);
    if(owner){ballDestination.x+=Math.sin(owner.targetAngle)*.22;ballDestination.z+=Math.cos(owner.targetAngle)*.22;}
    if(previousCarrier!==null&&frame.carrier===null){
      const kicker=models.get(previousCarrier);
      if(kicker){kicker.kickUntil=now+180;kicker.targetAngle=Math.atan2(pos.x-kicker.group.position.x,pos.z-kicker.group.position.z);}
    }
    if(options.reducedMotion||paused)ball.position.copy(ballDestination);
    runLoop();
  }
  function resize(){
    if(!alive||failed)return;
    const rect=canvas.getBoundingClientRect();if(rect.width<1||rect.height<1)return;
    renderer.setPixelRatio(Math.min(window.devicePixelRatio||1,rect.width<768?1.5:1.75));
    renderer.setSize(Math.round(rect.width),Math.round(rect.height),false);
    camera.aspect=rect.width/rect.height;camera.updateProjectionMatrix();cameraSettled=false;
    cameraTarget();render();runLoop();
  }
  function pick(clientX:number,clientY:number){
    if(!alive||failed||!interactive)return;
    const ndc=normalisedPitchPointer(clientX,clientY,canvas.getBoundingClientRect());if(!ndc)return;
    raycaster.setFromCamera(new THREE.Vector2(ndc.x,ndc.y),camera);
    const targets=[...models.values()].filter(model=>model.group.visible&&model.actor.id!==ballCarrier).map(model=>model.pick);
    const hit=raycaster.intersectObjects(targets,false)[0];
    if(hit){options.onPick({kind:'player',id:hit.object.userData.playerId as number});return;}
    if(!raycaster.ray.intersectPlane(ground,point)||Math.abs(point.x)>fieldWidth/2||Math.abs(point.z)>fieldDepth/2)return;
    const destination=worldToScenario(point,scenario);if(!destination)return;
    targetMarker.position.set(point.x,0,point.z);targetVisibleUntil=performance.now()+900;
    options.onPick({kind:'ground',point:destination});
  }
  function releasePointer(){
    if(!drag)return;
    const id=drag.id;drag=null;
    try{if(canvas.hasPointerCapture(id))canvas.releasePointerCapture(id);}catch{/* Detached canvas. */}
  }
  function down(event:PointerEvent){
    if(!alive||failed||!event.isPrimary||event.button!==0||drag)return;
    drag={id:event.pointerId,x:event.clientX,y:event.clientY,lastX:event.clientX,lastY:event.clientY,moved:false};
    try{canvas.setPointerCapture(event.pointerId);}catch{/* Pointer may already be released. */}
  }
  function move(event:PointerEvent){
    if(!drag||drag.id!==event.pointerId||!alive||failed)return;
    if(Math.hypot(event.clientX-drag.x,event.clientY-drag.y)>8)drag.moved=true;
    if(drag.moved&&mode!=='tactical'){
      const rect=canvas.getBoundingClientRect();
      yaw-=(event.clientX-drag.lastX)/Math.max(200,rect.width)*Math.PI*1.6;
      yaw=Math.atan2(Math.sin(yaw),Math.cos(yaw));
      pitch=Math.max(-.45,Math.min(.5,pitch+(event.clientY-drag.lastY)/Math.max(200,rect.height)*Math.PI*.65));
      cameraSettled=false;cameraTarget();render();
    }
    drag.lastX=event.clientX;drag.lastY=event.clientY;
  }
  function up(event:PointerEvent){
    if(!drag||drag.id!==event.pointerId)return;
    const moved=drag.moved||Math.hypot(event.clientX-drag.x,event.clientY-drag.y)>8;
    releasePointer();if(!moved)pick(event.clientX,event.clientY);
  }
  function cancel(){releasePointer();}
  function onVisibility(){
    visible=document.visibilityState!=='hidden';releasePointer();
    if(!visible){renderer.setAnimationLoop(null);return;}
    cameraSettled=false;runLoop();
  }
  function fail(reason:FootballSceneFailure){
    if(!alive||failed)return;
    failed=true;releasePointer();renderer.setAnimationLoop(null);options.onFailure(reason);
  }
  function contextLost(event:Event){event.preventDefault();fail('context-lost');}
  function dispose(){
    if(!alive)return;alive=false;releasePointer();
    observer?.disconnect();document.removeEventListener('visibilitychange',onVisibility);
    canvas.removeEventListener('webglcontextlost',contextLost);
    canvas.removeEventListener('pointerdown',down);canvas.removeEventListener('pointermove',move);
    canvas.removeEventListener('pointerup',up);canvas.removeEventListener('pointercancel',cancel);canvas.removeEventListener('lostpointercapture',cancel);
    canvas.style.touchAction=previousTouchAction;canvas.style.cursor=previousCursor;
    renderer.setAnimationLoop(null);
    for(const value of geometries)value.dispose();for(const value of materials)value.dispose();for(const value of textures)value.dispose();
    geometries.clear();materials.clear();textures.clear();models.clear();scene.clear();
    renderer.renderLists.dispose();renderer.dispose();renderer.forceContextLoss();
  }
  try{
    renderer.outputColorSpace=THREE.SRGBColorSpace;renderer.toneMapping=THREE.ACESFilmicToneMapping;renderer.toneMappingExposure=1.18;
    renderer.shadowMap.enabled=true;renderer.shadowMap.type=THREE.PCFShadowMap;
    renderer.setClearColor('#b4cbd3');
    const sky=document.createElement('canvas');sky.width=16;sky.height=256;
    const skyPaint=sky.getContext('2d');if(!skyPaint)throw new Error('Football IQ texture unavailable.');
    const skyGradient=skyPaint.createLinearGradient(0,0,0,256);skyGradient.addColorStop(0,'#83adc7');skyGradient.addColorStop(.7,'#c7dae0');skyGradient.addColorStop(1,'#e1e9e4');
    skyPaint.fillStyle=skyGradient;skyPaint.fillRect(0,0,16,256);scene.background=texture(new THREE.CanvasTexture(sky));
    scene.fog=new THREE.Fog('#c7dae0',fieldScale*2,fieldScale*5);
    scene.add(new THREE.HemisphereLight('#edf4fc','#57734c',2.45));
    const sun=new THREE.DirectionalLight('#fff0d6',3.3);scene.add(sun);sun.position.set(-fieldWidth*.4,24,fieldDepth*.4);
    sun.castShadow=true;sun.shadow.mapSize.set(1024,1024);sun.shadow.camera.left=-fieldWidth*.7;sun.shadow.camera.right=fieldWidth*.7;
    sun.shadow.camera.top=fieldDepth*.9;sun.shadow.camera.bottom=-fieldDepth*.9;sun.shadow.camera.far=80;sun.shadow.normalBias=.035;sun.shadow.bias=-.0002;
    scene.add(sun.target);sun.target.position.set(0,0,0);
    grass();goal(-1);goal(1);stadium();for(const actor of scenario.actors)footballer(actor);
    ball=makeBall();markers();
    const initial:PassingFrame={tick:0,carrier:scenario.initial_carrier,ball:{...scenario.actors.find(a=>a.id===scenario.initial_carrier)!.start},
      actors:scenario.actors.map(actor=>({id:actor.id,position:{...actor.start}})),finished:false};
    canvas.style.touchAction='none';canvas.style.cursor='crosshair';
    canvas.addEventListener('pointerdown',down);canvas.addEventListener('pointermove',move);canvas.addEventListener('pointerup',up);
    canvas.addEventListener('pointercancel',cancel);canvas.addEventListener('lostpointercapture',cancel);
    canvas.addEventListener('webglcontextlost',contextLost);document.addEventListener('visibilitychange',onVisibility);
    observer=new ResizeObserver(resize);observer.observe(canvas);
    updateFrame(initial);ball.position.copy(ballDestination);resize();
    return {updateFrame,resize,dispose,
      setCamera(next){
        if(!alive||failed||next===mode)return;
        mode=next;yaw=0;pitch=0;releasePointer();cameraSettled=false;cameraTarget();render();runLoop();
      },
      setPaused(value){
        if(!alive||failed||paused===value)return;
        paused=value;releasePointer();
        if(paused){renderer.setAnimationLoop(null);render();}else runLoop();
      },
      setInteractive(value){if(!alive)return;interactive=value;canvas.style.cursor=value?'crosshair':'grab';}
    };
  }catch{
    fail('render-failed');dispose();throw new Error('Football IQ 3D is unavailable.');
  }
}
