import * as THREE from 'three';
import {OrbitControls} from 'three/addons/controls/OrbitControls.js';
import {configureFootballRenderer,footballPixelRatio} from '../../football/renderer.ts';
import {readFootballGraphicsQuality} from '../../football/graphics-quality.ts';
import {createFootballResources} from '../../football/resources.ts';
import {createFootballEnvironment} from '../../football/environment.ts';
import {addFootballConcourse} from '../../mobile/football-iq-concourse.ts';
import {createFootballPlayers} from '../../football/players.ts';
import {createFootballBall} from '../../football/equipment.ts';
import {createGroundContact} from '../../football/ground-contact.ts';
import {humanoidPlayer,loadRig} from './HumanoidPlayer.js';
import {clamp} from './TeamAI.js';

/** @import {CameraMode,Match} from './types.ts' */

/** @param {HTMLCanvasElement} canvas @param {Match} m
 * @param {()=>void} invalidate @param {AbortSignal} signal */
export async function pitch3D(canvas,m,invalidate,signal){
  const renderer=new THREE.WebGLRenderer({canvas,antialias:true,alpha:false});
  // Current Three uses filtered PCF. The old PCFSoft alias logs a removal warning.
  configureFootballRenderer(renderer);
  const scene=new THREE.Scene(),camera=new THREE.PerspectiveCamera(43,1,.075,440);
  const quality=readFootballGraphicsQuality(),r=createFootballResources(renderer,invalidate);
  const orbit=new OrbitControls(camera,canvas);
  orbit.enabled=false;orbit.enablePan=false;orbit.minDistance=4;orbit.maxDistance=64;
  orbit.minPolarAngle=.13;orbit.maxPolarAngle=Math.PI*.46;
  orbit.addEventListener('change',invalidate);
  const target=new THREE.Vector3(),eye=new THREE.Vector3(),look=new THREE.Vector3();
  const axis=new THREE.Vector3();
  /** @type {ReturnType<typeof humanoidPlayer>[]} */
  const actors=[];
  let closed=false;
  function dispose(){
    if(closed)return;
    closed=true;orbit.removeEventListener('change',invalidate);orbit.dispose();
    for(const a of actors)a.dispose();
    scene.traverse(node=>{
      if(node instanceof THREE.InstancedMesh)node.dispose();
      if(node instanceof THREE.DirectionalLight)node.shadow.dispose();
    });
    r.dispose();scene.clear();renderer.dispose();renderer.forceContextLoss();
  }
  signal.addEventListener('abort',dispose,{once:true});
  try{
    const f=m.field;
    const visibility=createFootballEnvironment(scene,r,{width:f.x*200+54,height:f.z*200+56},
      {upperDeck:true,matchGoal:{width:f.goal*2,height:f.bar}});
    addFootballConcourse(scene,r,f.x*2+.54,f.z*2+.56);
    // Keep the sun above the playing surface on the larger grounds.
    scene.traverse(node=>{
      if(node instanceof THREE.DirectionalLight&&node.castShadow){
        node.position.set(-f.x*.82,Math.max(26,f.x*1.1),-f.z*1.16);
        node.shadow.camera.far=f.x*4+100;
        node.shadow.camera.updateProjectionMatrix();
        if(quality==='economy')node.shadow.mapSize.set(1024,1024);
      }
    });
    const make=createFootballPlayers(r),ball=createFootballBall(r,scene);
    const contact=createGroundContact(scene,r,m.players.length);
    // Only reviewed local, self-contained packs are eligible. No fetch when
    // absent. A full set is required so both sides remain distinguishable.
    const files=import.meta.glob('./models/*.glb',{query:'?url',import:'default',eager:true});
    const kits=['home','away','keeper'];
    /** @type {Map<string,Awaited<ReturnType<typeof loadRig>>>} */
    const rigs=new Map();
    if(kits.every(k=>files['./models/'+k+'.glb'])){
      try{
        for(const kit of kits){
          const res=await fetch(String(files['./models/'+kit+'.glb']),{signal,credentials:'omit'});
          if(!res.ok)throw Error();
          const bytes=await res.arrayBuffer();
          signal.throwIfAborted();
          rigs.set(kit,await loadRig(bytes,r));
        }
      }catch{rigs.clear();}
      signal.throwIfAborted();
    }
    for(const p of m.players){
      const kit=p.role==='keeper'?'keeper':p.side===1?'home':'away';
      const actor=humanoidPlayer(p,make({id:p.number,kit}),rigs.get(kit));
      actors.push(actor);scene.add(actor.model.group);
    }
    const bodies=actors.map(a=>a.model);
    const marker=r.mesh(r.geometry(new THREE.RingGeometry(.52,.61,64)),r.material(
      new THREE.MeshBasicMaterial({color:'#86ff49',toneMapped:false,side:THREE.DoubleSide})),scene);
    marker.rotation.x=-Math.PI/2;
    const arrow=r.mesh(r.geometry(new THREE.ConeGeometry(.145,.26,4)),marker.material,scene);
    arrow.rotation.z=Math.PI;
    const pos=new THREE.Vector3(),direction=new THREE.Vector3();
    /** @type {CameraMode} */
    let mode='broadcast';
    let snapped=false,yaw=0,zoom=1,behind=Math.PI/2;
    const reduced=window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    function resize(){
      const w=Math.max(1,canvas.clientWidth),h=Math.max(1,canvas.clientHeight);
      renderer.setPixelRatio(footballPixelRatio(w,h,window.devicePixelRatio,quality));
      renderer.setSize(w,h,false);camera.aspect=w/h;
      camera.updateProjectionMatrix();snapped=false;invalidate();
    }
    const observer=new ResizeObserver(resize);observer.observe(canvas);
    signal.addEventListener('abort',()=>observer.disconnect(),{once:true});
    resize();
    /** @param {CameraMode} next */
    function setCamera(next){
      mode=next;orbit.enabled=next==='orbit';snapped=false;yaw=0;
      behind=m.control.heading;
      if(orbit.enabled){
        orbit.target.copy(m.ball.pos);
        camera.position.copy(orbit.target).add(eye.set(-10,9,14));
        camera.fov=52;camera.updateProjectionMatrix();orbit.update();
      }
      invalidate();
    }
    function frame(dt=0){
      const b=m.ball.pos,v=m.ball.vel,hero=m.control.pos;
      if(mode==='orbit'){
        orbit.update();
      }else{
        const narrow=Math.max(1,Math.min(1.63,1.10/camera.aspect));
        const alpha=!snapped||reduced?1:1-Math.exp(-7.3*dt);
        let fov=43;
        if(mode==='broadcast'){
          const speed=v.length(),lead=reduced?0:.19;
          const range=(f.size===11?1.18:f.size===7?1.06:.93)*narrow/zoom;
          target.set(clamp(b.x+v.x*lead,-f.x+1,f.x-1),.2+b.y*.42,
            clamp(b.z+v.z*lead,-f.z+.6,f.z-.6));
          eye.set(target.x*.83,14.2*range,target.z+19.2*range);
          fov=41+Math.min(10,speed*.46)+Math.min(5,b.y);
        }else{
          // A separate look offset lets a second thumb scan while steering.
          const diff=m.control.heading-behind;
          if(m.control.vel.length()>.32){
            behind+=Math.atan2(Math.sin(diff),Math.cos(diff))*alpha*.51;
            yaw*=Math.exp(-4*dt);
          }
          const a=behind+yaw;
          direction.set(Math.sin(a),0,Math.cos(a));
          target.copy(hero).addScaledVector(direction,3.8);target.y=1.02;
          eye.copy(hero).addScaledVector(direction,-5.7*narrow/zoom);eye.y=3.15*narrow;
          fov=60;
        }
        camera.position.lerp(eye,alpha);look.lerp(target,alpha);
        camera.fov+=(fov-camera.fov)*alpha;camera.updateProjectionMatrix();
        camera.lookAt(look);snapped=true;
      }
      camera.updateMatrixWorld();visibility(camera.position);
    }
    function draw(dt=0){
      if(closed)return;
      frame(dt);
      for(const actor of actors)actor.render(m,camera,dt);
      marker.position.copy(m.control.pos);marker.position.y=.024;
      arrow.position.copy(m.control.pos);arrow.position.y=2.13;
      ball.position.copy(m.ball.pos);
      const spin=m.ball.spin,omega=spin.length();
      if(omega>.001&&m.phase==='playing')ball.rotateOnWorldAxis(axis.copy(spin).normalize(),omega*dt);
      contact(bodies,ball);
      renderer.render(scene,camera);
    }
    function movement(x=0,z=0){
      camera.getWorldDirection(direction);direction.y=0;direction.normalize();
      return {x:-direction.z*x-direction.x*z,z:direction.x*x-direction.z*z};
    }
    function pick(x=0,y=0){
      const rect=canvas.getBoundingClientRect();
      let best=34,id;
      for(const p of m.players){
        if(p.side!==1||p.role==='keeper'||p===m.control)continue;
        pos.copy(p.pos);pos.y=.98;pos.project(camera);
        if(Math.abs(pos.z)>1)continue;
        const d=Math.hypot((pos.x+1)*rect.width/2+rect.left-x,(1-pos.y)*rect.height/2+rect.top-y);
        if(d<best){best=d;id=p.number;}
      }
      return id;
    }
    return {draw,setCamera,movement,pick,dispose,
      pan(dx=0){if(mode==='pro'){yaw-=dx*.009;invalidate();}},
      scale(factor=1){zoom=clamp(zoom*factor,.8,1.45);snapped=false;invalidate();}};
  }catch(error){dispose();throw error;}
}
