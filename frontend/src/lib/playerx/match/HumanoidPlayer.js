import * as THREE from 'three';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {clone} from 'three/addons/utils/SkeletonUtils.js';
import {animateFootballRig,focusFootballPlayer} from '../../football/player-pose.ts';
import {selectFootballPlayerDetail} from '../../football/players.ts';

/** @import {Player,Match} from './types.ts'
 * @import {FootballPlayer} from '../../football/players.ts'
 * @import {FootballResources} from '../../football/resources.ts' */

const actions=['Idle','Jog','Run','Sprint','StrafeLeft','StrafeRight','Kick','Pass','Tackle','GoalkeeperDive'];
const axis=new THREE.Vector3(0,1,0),yaw=new THREE.Quaternion();
const oneShot=new Set(['Kick','Pass','Tackle','GoalkeeperDive']);

/** An art pack must be local, pre-scaled to metres, +Z forward and in-place.
 * A bad pack cannot replace the shared rig or require network fallbacks.
 * @param {ArrayBuffer} bytes @param {FootballResources} resources */
export async function loadRig(bytes,resources){
  const manager=new THREE.LoadingManager();
  manager.setURLModifier(url=>{
    if(url.startsWith('blob:')||url.startsWith('data:'))return url;
    throw new Error('Expected a self-contained PlayerX rig');
  });
  const rig=await new GLTFLoader(manager).parseAsync(bytes,'');
  let skinned=false;
  rig.scene.traverse(node=>{
    if(!(node instanceof THREE.Mesh))return;
    if(node instanceof THREE.SkinnedMesh&&node.skeleton.bones.length)skinned=true;
    resources.geometry(node.geometry);
    for(const surface of [node.material].flat()){
      resources.material(surface);
      for(const value of Object.values(surface))if(value instanceof THREE.Texture)
        resources.texture(value,value.colorSpace===THREE.SRGBColorSpace);
    }
    node.castShadow=node.receiveShadow=true;
  });
  if(!skinned||!actions.every(name=>rig.animations.some(c=>c.name===name&&c.duration>0&&c.tracks.length)))
    throw new Error('Incomplete PlayerX rig');
  return rig;
}

/** One mixer per actor. The default clips layer spine and arm accents over
 * the existing ground solver, preserving the exact distance-based leg phase.
 * @param {THREE.Object3D} root @param {THREE.AnimationClip[]} clips */
export function actionMixer(root,clips){
  const mixer=new THREE.AnimationMixer(root);
  const library=new Map(clips.map(clip=>[clip.name,mixer.clipAction(clip)]));
  /** @type {THREE.AnimationAction|undefined} */
  let current;
  function fadeToAction(name='Idle'){
    const next=library.get(name);
    if(!next||current===next)return;
    const instant=oneShot.has(name);
    next.reset().setEffectiveTimeScale(1).setEffectiveWeight(1);
    if(instant){next.setLoop(THREE.LoopOnce,1);next.clampWhenFinished=true;}
    if(current)next.crossFadeFrom(current,instant?.065:.16,false);
    next.play();current=next;
  }
  return {fadeToAction,update:(dt=0)=>mixer.update(dt),dispose(){mixer.stopAllAction();mixer.uncacheRoot(root);}};
}

// Local offsets, separate from the authored plant, boot IK and gaze.
const offsets=[
  [0,0,.012],[.026,0,.024],[.049,0,.039],[.078,0,.068],[.032,.093,.092],
  [.032,-.093,.092],[.11,-.16,.19],[.068,-.1,.12],[.24,.15,.4],[0,0,1.14]
];
const accents=actions.map((name,i)=>{
  const [chest,twist,arm]=offsets[i];
  const duration=[1.9,.75,.53,.42,.69,.69,.32,.28,.44,.86][i];
  const start=oneShot.has(name)?0:.8,finish=oneShot.has(name)?0:.8;
  return new THREE.AnimationClip(name,duration,[new THREE.VectorKeyframeTrack('.position',
    [0,duration*.38,duration],[chest*start,twist*start,arm*start,chest,twist,arm,chest*finish,twist*finish,arm*finish])]);
});

/** @param {Player} p */
function action(p,now=0){
  if(now-p.diveAt<.86)return 'GoalkeeperDive';
  if(now-p.tackleAt<.44)return 'Tackle';
  if(now-p.kickAt<.31)return p.kick==='pass'?'Pass':'Kick';
  const lateral=p.vel.x*Math.cos(p.heading)-p.vel.z*Math.sin(p.heading);
  const speed=p.vel.length();
  if(speed<.25)return 'Idle';
  if(Math.abs(lateral)>speed*.69)return lateral<0?'StrafeLeft':'StrafeRight';
  return speed>6.1?'Sprint':speed>3.7?'Run':'Jog';
}

/** @param {Player} p @param {FootballPlayer} model
 * @param {Awaited<ReturnType<typeof loadRig>>|undefined} rig */
export function humanoidPlayer(p,model,rig){
  const {group}=model;
  const layer=new THREE.Group(),custom=rig&&clone(rig.scene);
  if(custom){
    group.add(custom);
    model.mesh.visible=model.distantMesh.visible=false;
  }
  const animation=actionMixer(custom??layer,rig?.animations??accents);
  group.rotation.order='YXZ';
  const orientation=new THREE.Quaternion().setFromAxisAngle(axis,p.heading);
  /** @param {Match} m @param {THREE.Camera} camera */
  function render(m,camera,dt=0){
    group.position.copy(p.pos);
    const turn=yaw.setFromAxisAngle(axis,p.heading);
    orientation.slerp(turn,1-Math.exp(-22*dt));group.quaternion.copy(orientation);
    const distance=camera.position.distanceTo(group.position);
    const name=action(p,m.time);
    animation.fadeToAction(name);animation.update(dt);
    if(custom)return;
    selectFootballPlayerDetail(model,distance,m.control===p||m.carrier===p);
    Object.assign(model,p.motion);
    model.angle=p.heading;model.speed=p.vel.length();
    model.kickAt=p.kickAt*1000;model.receiveAt=p.receiveAt*1000;
    const defending=m.carrier&&m.carrier.side!==p.side;
    const pressure=defending?Math.max(0,1-p.pos.distanceTo(m.ball.pos)/5):0;
    animateFootballRig(model,m.time*1000,true,{
      practice:true,carrying:m.carrier===p,control:m.control===p,ready:m.receiver===p?1:0,
      dx:p.vel.x*dt,dz:p.vel.z*dt,exactDirection:true,pressure,strike:p.kick
    },dt);
    const extra=layer.position;
    model.body.rotation.x+=extra.x;
    model.body.rotation.y+=extra.y;
    model.leftArm.root.rotation.z-=extra.z;
    model.rightArm.root.rotation.z+=extra.z;
    if(name==='Tackle'){
      const extend=Math.sin(Math.PI*(m.time-p.tackleAt)/.44);
      model.rightLeg.root.rotation.x-=.83*extend;
      model.rightLeg.joint.rotation.x*=1-.8*extend;
      model.body.position.y-=.095*extend;
    }
    if(name==='GoalkeeperDive'){
      const t=(m.time-p.diveAt)/.86;
      const stretch=Math.sin(Math.PI*Math.min(1,t*1.25));
      const roll=Math.sin(Math.PI*t)*p.side*p.diveSide;
      // Rotate the rig around a point at hip height, not around the boots.
      const tilt=1.18*roll;
      group.rotateZ(tilt);
      group.position.y=.83*(1-Math.cos(tilt))+Math.max(0,p.diveHeight-1.42)*stretch;
      for(const arm of [model.leftArm,model.rightArm]){
        arm.root.rotation.x-=1.4*stretch;
        arm.joint.rotation.x*=1-stretch;
      }
    }
    focusFootballPlayer(model,m.ball.pos,dt,true);
  }
  return {model,render,dispose(){
    animation.dispose();
    custom?.traverse(node=>{if(node instanceof THREE.SkinnedMesh)node.skeleton.dispose();});
    model.mesh.skeleton.dispose();
  }};
}
