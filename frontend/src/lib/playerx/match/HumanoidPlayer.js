import * as THREE from 'three';
import {playerAnimator} from './PlayerAnimator.js';

/** @import {Player,Match} from './types.ts'
 * @import {squadFactory} from './HumanoidLoader.js' */
const up=new THREE.Vector3(0,1,0),yaw=new THREE.Quaternion();

/** @param {Player} p @param {ReturnType<ReturnType<typeof squadFactory>>} athlete */
export function humanoidPlayer(p,{model,neck,clips}){
  const {group,mesh,distantMesh}=model;
  const animation=playerAnimator(model,neck,clips);
  const orientation=new THREE.Quaternion().setFromAxisAngle(up,p.heading);
  /** @param {Match} m @param {THREE.Camera} camera */
  function render(m,camera,dt=0){
    group.position.copy(p.pos);
    orientation.slerp(yaw.setFromAxisAngle(up,p.heading),1-Math.exp(-22*dt));
    group.quaternion.copy(orientation);
    const distance=camera.position.distanceTo(group.position);
    if(m.control===p||m.carrier===p||distance<11)mesh.visible=true;
    else if(distance>13)mesh.visible=false;
    distantMesh.visible=!mesh.visible;
    const t=(m.time-p.diveAt)/.86;
    if(t>=0&&t<1){
      const tilt=1.18*Math.sin(Math.PI*t)*p.side*p.diveSide;
      group.rotateZ(tilt);
      group.position.y=.83*(1-Math.cos(tilt))+Math.max(0,p.diveHeight-1.42)*Math.sin(Math.PI*Math.min(1,t*1.25));
    }
    animation.update(m,p,dt);
  }
  return {model,render,dispose(){animation.dispose();mesh.skeleton.dispose();}};
}
