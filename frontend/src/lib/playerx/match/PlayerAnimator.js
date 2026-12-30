import * as THREE from 'three';
import {animateFootballRig} from '../../football/player-pose.ts';

/** @import {Match,Player} from './types.ts'
 * @import {FootballPlayer} from '../../football/players.ts' */
const running=['Idle','Jog','Run','Sprint','StrafeLeft','StrafeRight'];
const specials=['Kick','Pass','Tackle','GoalkeeperDive'];
export const actions=[...running,...specials];
export const fadeSeconds=.15;
const tau=Math.PI*2;
const unit=(v=0)=>Math.max(0,Math.min(1,v));
const smooth=(v=0)=>{const a=unit(v);return a*a*(3-2*a);};

/** Continuous local velocity weights. Phase comes from the same metres
 * travelled as foot IK, independently of blend weight and render timing. */
export function locomotion(x=0,z=0){
  const speed=Math.hypot(x,z),moving=smooth(speed/1.45);
  const side=speed?moving*(x/speed)**2:0,straight=moving-side;
  const fast=smooth((speed-2.45)/2.35),sprint=smooth((speed-4.8)/2.75);
  return [1-moving,straight*(1-fast),straight*(fast-sprint),straight*sprint,
    x<0?side:0,x>0?side:0];
}

/** @param {Player} p */
function currentAction(p,now=0){
  if(now-p.diveAt<.86)return {name:'GoalkeeperDive',age:now-p.diveAt};
  if(now-p.tackleAt<.44)return {name:'Tackle',age:now-p.tackleAt};
  const pass=p.kick==='pass';
  if(now-p.kickAt<(pass?.33:.36))return {name:pass?'Pass':'Kick',age:now-p.kickAt};
}

/** @param {THREE.Object3D} root @param {THREE.AnimationClip[]} clips */
export function motionMixer(root,clips){
  const mixer=new THREE.AnimationMixer(root);
  const tracks=actions.map(name=>{
    const clip=clips.find(c=>c.name===name);
    if(!clip)throw Error('Missing motion '+name);
    const action=mixer.clipAction(clip).play();
    action.paused=true; // Explicit sampling avoids drift after a pause or dropped frames.
    return action;
  });
  const weights=running.map((_,i)=>i===0?1:0);
  /** @param {Player} p */
  function sample(p,now=0,yaw=0,dt=0){
    const c=Math.cos(yaw),s=Math.sin(yaw);
    const target=locomotion(p.vel.x*c-p.vel.z*s,p.vel.x*s+p.vel.z*c);
    const blend=1-Math.exp(-18*dt),shot=currentAction(p,now);
    const index=shot?actions.indexOf(shot.name):-1;
    const age=shot?.age??0;
    const mix=shot?smooth(Math.min(age,tracks[index].getClip().duration-age)/fadeSeconds):0;
    for(let i=0;i<tracks.length;i++){
      const a=tracks[i],length=a.getClip().duration;
      if(i<running.length){
        weights[i]+=blend*(target[i]-weights[i]);
        a.setEffectiveWeight(weights[i]*(1-mix));
        const cycle=p.motion.phase/tau*(i>=4?1.75:1);
        a.time=i===0?(now+p.number*.19)%length:(cycle%1)*length;
      }else{
        a.setEffectiveWeight(i===index?mix:0);
        a.time=i===index?Math.max(0,Math.min(age,length)):0;
      }
    }
    mixer.update(0);
    return mix;
  }
  return {sample,tracks,dispose(){mixer.stopAllAction();mixer.uncacheRoot(root);}};
}

/** @param {FootballPlayer} model @param {THREE.Bone} neck @param {THREE.AnimationClip[]} clips */
export function playerAnimator(model,neck,clips){
  // Sample into an independent set of joints. The IK pass must never write
  // into the mixer's cached input pose, even for an unchanged paused frame.
  const source=model.group.getObjectByName('rig');
  if(!source)throw Error('Missing athlete skeleton');
  const pose=source.clone(true),mixer=motionMixer(pose,clips);
  const links=[model.body,...[model.leftArm,model.rightArm].flatMap(a=>[a.root,a.joint,a.end])]
    .map(bone=>({bone,track:pose.getObjectByName(bone.name)}));
  const target=new THREE.Vector3(),eye=new THREE.Vector3(),turn=new THREE.Quaternion();
  const rest=new THREE.Quaternion(),rotation=new THREE.Euler();
  let yaw=0,pitch=0;
  /** @param {Match} m @param {Player} p */
  function update(m,p,dt=0){
    const heading=model.group.rotation.y;
    Object.assign(model,p.motion);
    model.angle=heading;model.speed=p.vel.length();model.kickAt=p.kickAt*1000;model.receiveAt=p.receiveAt*1000;
    const actionWeight=mixer.sample(p,m.time,heading,dt);
    const defending=m.carrier&&m.carrier.side!==p.side;
    const pressure=defending?Math.max(0,1-p.pos.distanceTo(m.ball.pos)/5):0;
    animateFootballRig(model,m.time*1000,true,{
      practice:true,carrying:m.carrier===p,control:m.control===p,ready:m.receiver===p?1:0,
      dx:p.vel.x,dz:p.vel.z,exactDirection:true,pressure,strike:p.kick
    },dt);
    // Keep the live two-link plant, backswing, receiving touch and contact
    // positions. Blend sampled joints into the upper body, away from the boot.
    for(const {bone,track} of links){
      if(!track)continue;
      const weight=bone===model.body?.21:.44;
      bone.quaternion.slerp(track.quaternion,weight+(1-weight)*actionWeight*.85);
    }
    const tackle=(m.time-p.tackleAt)/.44;
    if(tackle>=0&&tackle<1){
      const leg=model.rightLeg;
      for(const bone of [leg.root,leg.joint,leg.end]){
        const sample=pose.getObjectByName(bone.name);
        if(sample)bone.quaternion.slerp(sample.quaternion,actionWeight);
      }
      model.body.position.y-=.095*Math.sin(Math.PI*tackle);
    }
    // Lean builds with speed and the filtered turn rate. It does not roll the
    // planted leg or move the collider.
    turn.setFromAxisAngle(eye.set(0,0,1),-p.motion.turn*.42*unit(model.speed/6));
    model.body.quaternion.multiply(turn);
    neck.quaternion.identity();model.head.quaternion.identity();
    model.head.getWorldPosition(eye);
    target.copy(m.ball.pos).sub(eye);
    model.body.getWorldQuaternion(turn);target.applyQuaternion(turn.invert());
    const range=Math.max(.001,Math.hypot(target.x,target.z));
    const visible=smooth((target.z/range+.75)/.8);
    const aimYaw=THREE.MathUtils.clamp(Math.atan2(target.x,Math.max(.16,target.z)),-.84,.84)*visible;
    const aimPitch=THREE.MathUtils.clamp(Math.atan2(-target.y,range)*.58,-.34,.43)*visible;
    const a=1-Math.exp(-12*dt);
    yaw+=(aimYaw-yaw)*a;pitch+=(aimPitch-pitch)*a;
    turn.setFromEuler(rotation.set(pitch,yaw,0,'YXZ'));
    neck.quaternion.copy(rest).slerp(turn,.35);
    model.head.quaternion.copy(rest).slerp(turn,.65);
  }
  return {update,dispose:mixer.dispose};
}
