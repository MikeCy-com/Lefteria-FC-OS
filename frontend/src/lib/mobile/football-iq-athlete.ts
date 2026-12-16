/** Original academy footballers. The rig follows frames; it has no game rules. */
import * as THREE from 'three';
import type {Actor} from './football-iq-engine.ts';
import {FOOTBALL_COLOURS,type FootballResources,type MeshPiece} from './football-iq-environment.ts';

type Limb={root:THREE.Group;joint:THREE.Group;end:THREE.Group};
export type FootballAthlete={
  actor:Actor;group:THREE.Group;body:THREE.Group;head:THREE.Group;face:THREE.Group;
  leftArm:Limb;rightArm:Limb;leftLeg:Limb;rightLeg:Limb;label:THREE.Sprite;pick:THREE.Mesh;
  origin:THREE.Vector3;destination:THREE.Vector3;angle:number;targetAngle:number;
  moving:boolean;speed:number;phase:number;stride:number;kickAt:number;receiveAt:number;
};

const clamp=(value:number,min:number,max:number)=>Math.max(min,Math.min(max,value));

export function createFootballAthletes(r:FootballResources){
  const {gold,white,ink,red}=FOOTBALL_COLOURS;
  const dark=r.paint(ink),home=r.paint(white),away=r.paint(red),goldPaint=r.paint(gold,.72);
  const sphere=r.geometry(new THREE.SphereGeometry(1,16,12));
  const detail=r.geometry(new THREE.SphereGeometry(1,10,7));
  const foot=r.geometry(new THREE.SphereGeometry(1,14,9));
  const eyeWhite=r.paint('#c4c0af',.65),eyeDark=r.paint('#211d19',.8);
  // Profiles taper toward joints instead of stacking spherical capsules.
  function limb(length:number,points:[number,number][],segments=12){
    return r.geometry(new THREE.LatheGeometry(points.map(([height,radius])=>new THREE.Vector2(radius,-length+height*length)),segments));
  }
  const upperArm=limb(.29,[[0,.045],[.1,.053],[.55,.064],[.85,.069],[1,.048]]);
  const lowerArm=limb(.27,[[0,.029],[.16,.035],[.62,.052],[.9,.05],[1,.044]]);
  const sleeve=limb(.17,[[0,.077],[.16,.081],[.8,.084],[1,.053]]);
  const thigh=limb(.43,[[0,.065],[.2,.079],[.65,.098],[1,.101]]);
  const calf=limb(.42,[[0,.035],[.17,.041],[.55,.066],[.8,.07],[1,.061]]);
  const shortsLeg=limb(.25,[[0,.108],[.16,.112],[.8,.117],[1,.105]]);
  const sock=limb(.31,[[0,.039],[.16,.043],[.65,.066],[1,.071]]);
  const torsoShape=r.geometry(new THREE.LatheGeometry([
    new THREE.Vector2(.14,0),new THREE.Vector2(.153,.06),new THREE.Vector2(.165,.23),
    new THREE.Vector2(.203,.39),new THREE.Vector2(.222,.46),new THREE.Vector2(.186,.515),new THREE.Vector2(.064,.55)
  ],24));
  // Equal-height V keeps printed numbers proportionate across the shoulder.
  const torsoPosition=torsoShape.getAttribute('position'),torsoUv=torsoShape.getAttribute('uv');
  for(let i=0;i<torsoUv.count;i++)torsoUv.setY(i,torsoPosition.getY(i)/.55);
  const hairCap=r.geometry(new THREE.SphereGeometry(1,18,12,0,Math.PI*2,0,Math.PI*.57));
  const collar=r.geometry(new THREE.TorusGeometry(.065,.012,5,18));
  const hitShape=r.geometry(new THREE.CapsuleGeometry(.32,1.12,3,8));
  const hitSurface=r.material(new THREE.MeshBasicMaterial({side:THREE.DoubleSide}));

  function jersey(actor:Actor){
    const shirt=r.canvasMap(1024,512,paint=>{
      paint.fillStyle=actor.attacker?white:red;paint.fillRect(0,0,1024,512);
      if(actor.attacker){
        paint.fillStyle=ink;for(let x=-32;x<1024;x+=128)paint.fillRect(x,0,54,512);
      }else{
        paint.fillStyle='#871d30';paint.fillRect(0,0,1024,44);paint.fillStyle='#e7e4dc';paint.fillRect(0,98,1024,9);
      }
      // Fine woven highlights remain subtle at close range and mip away at distance.
      paint.globalAlpha=.045;paint.strokeStyle='#ffffff';paint.lineWidth=1;
      for(let y=1;y<512;y+=4){paint.beginPath();paint.moveTo(0,y);paint.lineTo(1024,y);paint.stroke();}
      paint.globalAlpha=1;paint.textAlign='center';paint.textBaseline='middle';
      paint.font='700 36px sans-serif';paint.lineWidth=5;paint.strokeStyle=ink;paint.fillStyle=white;
      paint.strokeText(actor.attacker?'LEFTERIA':'ACADEMY',512,133,250);paint.fillText(actor.attacker?'LEFTERIA':'ACADEMY',512,133,250);
      paint.font='800 216px sans-serif';paint.lineWidth=9;paint.strokeText(String(actor.id),512,288,200);paint.fillText(String(actor.id),512,288,200);
      paint.fillStyle=gold;paint.fillRect(0,479,1024,5);
    });
    if(actor.attacker)r.brand(image=>{shirt.context.drawImage(image,52,124,61,61);shirt.map.needsUpdate=true;});
    return r.standard('#ffffff',{map:shirt.map,roughness:.94});
  }

  function make(actor:Actor):FootballAthlete{
    const group=new THREE.Group(),body=new THREE.Group();group.add(body);
    const skin=r.paint(['#c38e67','#805538','#b77b51','#5a3b2b','#d9a77f'][actor.id%5],.9);
    const hair=r.paint(['#241d17','#151613','#453326','#2e241a'][actor.id%4],.94);
    const shirt=actor.attacker?home:away,shorts=actor.attacker?dark:r.paint('#233143');
    const pieces:MeshPiece[]=[];
    r.solid(torsoShape,jersey(actor),body,0,.91,0,1,1,.71);
    // Narrow waist, rounded pelvis and fitted hems keep an athletic silhouette.
    r.batch([{shape:sphere,surface:shorts,position:[0,.9,-.006],scale:[.166,.118,.113]},
      {shape:r.cylinder,surface:skin,position:[0,1.49,0],scale:[.053,.14,.05]},
      {shape:collar,surface:goldPaint,position:[0,1.452,0],scale:[1,1,.88],rotation:[Math.PI/2,0,0]}],body);

    const head=new THREE.Group();body.add(head);head.position.set(0,1.545,0);
    pieces.push({shape:sphere,surface:skin,position:[0,.101,-.008],scale:[.091,.119,.087]});
    pieces.push({shape:sphere,surface:skin,position:[0,.057,.024],scale:[.073,.067,.067]});
    pieces.push({shape:detail,surface:skin,position:[0,.09,.083],scale:[.014,.024,.021]});
    for(const sign of [-1,1])pieces.push({shape:detail,surface:skin,position:[sign*.09,.101,-.005],scale:[.018,.029,.017]});
    r.batch(pieces,head);
    const haircut:MeshPiece[]=[{shape:hairCap,surface:hair,position:[0,.105,-.013],scale:[.094,.12+(actor.id%3)*.005,.091]}];
    if(actor.id%3===0)haircut.push({shape:sphere,surface:hair,position:[.014,.208,-.008],scale:[.078,.025,.069]});
    for(const sign of [-1,1])haircut.push({shape:r.box,surface:hair,position:[sign*.079,.12,.028],scale:[.013,.051,.035],rotation:[0,sign*.15,0]});
    r.batch(haircut,head);
    const face=new THREE.Group();head.add(face);const facePieces:MeshPiece[]=[];
    for(const sign of [-1,1]){
      facePieces.push({shape:detail,surface:eyeWhite,position:[sign*.032,.112,.075],scale:[.014,.0048,.006]});
      facePieces.push({shape:detail,surface:eyeDark,position:[sign*.032,.112,.081],scale:[.004,.0038,.0018]});
      facePieces.push({shape:r.box,surface:eyeDark,position:[sign*.033,.125,.076],scale:[.028,.0045,.004],rotation:[0,0,-sign*.06]});
    }
    facePieces.push({shape:detail,surface:r.paint('#694638'),position:[0,.058,.081],scale:[.023,.003,.003]});
    r.batch(facePieces,face,false);

    function arm(sign:number):Limb{
      const root=new THREE.Group(),joint=new THREE.Group(),end=new THREE.Group();body.add(root);root.add(joint);joint.add(end);
      root.position.set(sign*.216,1.385,0);root.rotation.z=sign*.12;joint.position.set(0,-.29,0);end.position.set(0,-.27,0);
      r.batch([{shape:upperArm,surface:skin,position:[0,0,0],scale:[1,1,.92]},
        {shape:sleeve,surface:shirt,position:[0,.012,0],scale:[1,1,.93]},
        {shape:detail,surface:skin,position:[0,-.29,0],scale:[.048,.052,.045]}],root);
      // One mesh contains forearm, palm, thumb and the grouped fingers.
      r.batch([{shape:lowerArm,surface:skin,position:[0,0,0],scale:[1,1,.94]},
        {shape:detail,surface:skin,position:[0,-.302,.003],scale:[.035,.051,.023]},
        {shape:detail,surface:skin,position:[-sign*.025,-.29,.018],scale:[.012,.03,.013],rotation:[0,0,-sign*.35]},
        {shape:detail,surface:skin,position:[0,-.344,.007],scale:[.031,.02,.02]}],joint);
      return {root,joint,end};
    }
    function leg(sign:number):Limb{
      const root=new THREE.Group(),joint=new THREE.Group(),end=new THREE.Group();group.add(root);root.add(joint);joint.add(end);
      root.position.set(sign*.101,.93,0);joint.position.y=-.43;end.position.y=-.42;
      r.batch([{shape:thigh,surface:skin,position:[0,0,0],scale:[1,1,.94]},
        {shape:shortsLeg,surface:shorts,position:[0,0,0],scale:[1,1,.96]}],root);
      r.batch([{shape:calf,surface:skin,position:[0,0,0],scale:[1,1,.94]},
        {shape:sock,surface:shirt,position:[0,-.11,0],scale:[1,1,.95]}],joint);
      const boot=actor.id%3===0?goldPaint:actor.id%3===1?r.paint('#dfe6dc',.52):dark;
      r.batch([{shape:foot,surface:boot,position:[0,-.035,.06],scale:[.06,.051,.137]},
        {shape:r.box,surface:boot,position:[0,-.071,.063],scale:[.105,.019,.213]},
        {shape:r.box,surface:goldPaint,position:[sign*.053,-.03,.064],scale:[.007,.014,.1],rotation:[0,0,.08]}],end);
      return {root,joint,end};
    }
    const leftArm=arm(-1),rightArm=arm(1),leftLeg=leg(-1),rightLeg=leg(1);
    const badge=r.canvasMap(128,128,paint=>{
      paint.fillStyle=ink;paint.beginPath();paint.arc(64,64,54,0,Math.PI*2);paint.fill();
      paint.strokeStyle=actor.attacker?gold:'#f2b1b8';paint.lineWidth=5;paint.stroke();
      paint.fillStyle=white;paint.font='800 61px sans-serif';paint.textBaseline='middle';paint.textAlign='center';paint.fillText(String(actor.id),64,67,86);
    });
    const label=new THREE.Sprite(r.material(new THREE.SpriteMaterial({map:badge.map,depthTest:true,toneMapped:false,transparent:true})));group.add(label);
    label.position.set(0,2.01,0);label.scale.set(.32,.32,1);label.visible=false;
    const pick=new THREE.Mesh(hitShape,hitSurface);pick.userData.playerId=actor.id;
    return {actor,group,body,head,face,leftArm,rightArm,leftLeg,rightLeg,label,pick,
      origin:new THREE.Vector3(),destination:new THREE.Vector3(),angle:Math.PI/2,targetAngle:Math.PI/2,
      moving:false,speed:0,phase:actor.id*.71,stride:0,kickAt:-1000,receiveAt:-1000};
  }
  return make;
}

/** Planted stance and a lifted swing foot solve hip/knee angles anatomically. */
function footPose(leg:Limb,phase:number,stride:number,hipHeight:number,kick:number){
  const cycle=((phase/(Math.PI*2))%1+1)%1,stance=.61;
  const step=.19+stride*.27;
  const progress=cycle<stance?cycle/stance:(cycle-stance)/(1-stance);
  let forward=cycle<stance?step*(1-2*progress):-step*Math.cos(Math.PI*progress);
  let lift=cycle<stance?0:Math.sin(progress*Math.PI)*(.06+stride*.12);
  forward*=stride;lift*=stride;
  if(kick>0){forward+=Math.sin(kick*Math.PI)*.52;lift+=Math.sin(kick*Math.PI)*.13;}
  const down=hipHeight-.085-lift,length=clamp(Math.hypot(down,forward),.13,.849);
  const hip=-Math.atan2(forward,down)-Math.acos(clamp((.43*.43+length*length-.42*.42)/(2*.43*length),-1,1));
  const knee=Math.PI-Math.acos(clamp((.43*.43+.42*.42-length*length)/(2*.43*.42),-1,1));
  leg.root.position.y=hipHeight;leg.root.rotation.x=hip;leg.joint.rotation.x=knee;
  leg.end.rotation.x=-(hip+knee)+(cycle>=stance?Math.sin(progress*Math.PI)*.18*stride:0);
}

export function poseFootballAthlete(model:FootballAthlete,now:number,delta:number,reducedMotion:boolean,paused:boolean,cameraDistance:number){
  const target=model.moving&&!paused?clamp(model.speed/4.3,0,1):0;
  model.stride+=((reducedMotion?0:target)-model.stride)*Math.min(1,delta*16);
  if(reducedMotion)model.stride=0;
  if(!paused&&!reducedMotion)model.phase+=delta*(model.stride>.03?7.2+model.stride*5.2:1.6);
  const stride=model.stride,hipHeight=.925-stride*.075+Math.cos(model.phase*2)*.012*stride;
  const kickTime=(now-model.kickAt)/260,kick=!paused&&!reducedMotion&&kickTime>=0&&kickTime<=1?kickTime:0;
  footPose(model.leftLeg,model.phase,stride,hipHeight,0);footPose(model.rightLeg,model.phase+Math.PI,stride,hipHeight,kick);
  model.body.position.y=hipHeight-.925;
  model.body.rotation.set(stride*.11,Math.sin(model.phase)*stride*.055,-Math.sin(model.phase)*stride*.02);
  model.head.rotation.set(-stride*.05,-Math.sin(model.phase)*stride*.025,0);
  for(const [arm,sign] of [[model.leftArm,-1],[model.rightArm,1]] as const){
    arm.root.rotation.x=Math.sin(model.phase)*stride*.49*sign-.08;
    arm.root.rotation.z=sign*(.09+stride*.055);
    arm.joint.rotation.x=-.19-stride*.62-Math.max(0,Math.sin(model.phase)*sign)*stride*.17;
  }
  if(kick){model.leftArm.root.rotation.z=-.42*Math.sin(kick*Math.PI);model.rightArm.root.rotation.x=-.24*Math.sin(kick*Math.PI);model.body.rotation.y=-.11*Math.sin(kick*Math.PI);}
  const reception=clamp(1-(now-model.receiveAt)/210,0,1);
  if(!reducedMotion&&!paused&&reception>0){model.body.rotation.x+=reception*.045;model.rightLeg.joint.rotation.x+=reception*.11;}
  // Eye detail costs no calls in normal broadcast/tactical distance.
  model.face.visible=cameraDistance<9;
}
