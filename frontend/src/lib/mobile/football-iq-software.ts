/** Lightweight 3D renderer for free play on WebGL-disabled browsers. It
 * shares the real recorded skeletons, hit tests and cameras with WebGL. */
import * as THREE from 'three';
import {createFootballResources} from '../football/resources.ts';
import {footballGoal} from '../football/pitch-goal.ts';
import {BALL_RADIUS} from '../football/ball-size.ts';
import {createFootballAthletes,type FootballAthlete} from './football-iq-athlete.ts';
import {createPlayerRaster} from './football-iq-raster.ts';
import {poseRecordedPlayers,practiceCloseView} from './football-iq-film-pose.ts';
import {practiceGround} from './football-iq-software-ground.ts';
import {lookDelta,turnYaw} from './football-iq-practice-view.ts';
import {practiceCameraPose,scenarioToWorld} from './football-iq-input.ts';
import {trainingHit} from './football-iq-picking.ts';
import {guardTouchline} from './football-iq-tracking.ts';
import type {FootballCamera,FootballScene,FootballSceneOptions} from './football-iq-scene-types.ts';
import type {PassingScenario} from './football-iq-engine.ts';
import type {FilmFrame} from './football-iq-film.ts';
import type {FootballGraphicsQuality} from '../football/graphics-quality.ts';

export function softwarePractice(canvas:HTMLCanvasElement,pitch:PassingScenario,options:FootballSceneOptions):FootballScene{
  const ctx=canvas.getContext('2d',{alpha:false});
  const layer=document.createElement('canvas'),paint=layer.getContext('2d');
  if(!ctx||!paint)throw Error('Missing canvas');
  const c=ctx,ink=paint;
  const camera=new THREE.PerspectiveCamera(49,1,.065,800);
  const ball=new THREE.Vector3(),look=new THREE.Vector3(),temp=new THREE.Vector3(),joint=new THREE.Vector3();
  const goal=footballGoal(pitch.width/100,pitch.height/100);
  const models=new Map<number,FootballAthlete>();
  let id=0,alive=true,interactive=false,selected:number|null=null,sample:FilmFrame|null=null;
  let mode:FootballCamera='broadcast',quality:FootballGraphicsQuality='auto',zoom=1,yaw=0,tilt=0;
  let drag:{id:number;x:number;y:number}|null=null;
  let runningBudget=920000,slowDraws=0,priorAt=-1;
  let width=0,height=0,background:ImageData,buffer:ImageData,depth:Float32Array,cached='';
  function queue(){if(alive&&!id)id=requestAnimationFrame(draw);}
  const resources=createFootballResources(null,queue);
  const ground=practiceGround(pitch.width/100,pitch.height/100,()=>{cached='';queue();});
  const create=createFootballAthletes(resources),raster=createPlayerRaster();
  for(const a of pitch.actors)models.set(a.id,create(a));
  function resize(){
    const rect=canvas.getBoundingClientRect();
    const budget=quality==='high'?1550000:quality==='economy'?340000:runningBudget;
    const ratio=Math.min(2,Math.max(1,window.devicePixelRatio),Math.sqrt(budget/Math.max(1,rect.width*rect.height)));
    const w=Math.max(1,Math.round(rect.width*ratio)),h=Math.max(1,Math.round(rect.height*ratio));
    if(w===width&&h===height)return;
    width=canvas.width=layer.width=w;height=canvas.height=layer.height=h;
    background=c.createImageData(w,h);buffer=ink.createImageData(w,h);depth=new Float32Array(w*h);
    cached='';queue();
  }
  function position(frame:FilmFrame){
    const owner=models.get(frame.frame.carrier??-1)?.group.position;
    let centre=models.get(frame.focus)!.group.position;
    if(!owner&&mode!=='player')centre=ball;
    const pose=mode==='touchline'?practiceCloseView(frame,pitch,width/height,yaw,tilt):
      practiceCameraPose(mode,pitch,{x:centre.x*100+pitch.width/2,y:centre.z*100+pitch.height/2},width/height,yaw,tilt,zoom);
    camera.position.copy(pose.position);look.copy(pose.target);
    camera.aspect=width/height;camera.fov=pose.fov;camera.updateProjectionMatrix();
    if(mode!=='player'&&mode!=='tactical')guardTouchline(camera.position,look,ball,camera.aspect,pose.fov);
    camera.lookAt(look);camera.updateMatrixWorld();
    const x=look.x-camera.position.x,y=look.z-camera.position.z,d=Math.hypot(x,y)||1;
    options.onViewBasis?.({forward:{x:x/d,y:y/d},right:{x:-y/d,y:x/d}});
    const signature=camera.matrixWorld.elements.join('/')+'/'+camera.fov;
    if(signature!==cached){ground.draw(camera,background);cached=signature;}
    c.putImageData(background,0,0);
  }
  function project(x:number,y:number,z:number){
    const p=temp.set(x,y,z).applyMatrix4(camera.matrixWorldInverse);
    const scale=height*.5*camera.projectionMatrix.elements[5]/-p.z;
    return {x:width/2+p.x*scale,y:height/2-p.y*scale,scale};
  }
  type Pixel=ReturnType<typeof project>;
  function line(a:Pixel,b:Pixel,size:number,colour:string){
    if(a.scale<=0||b.scale<=0||a.scale>height*2||b.scale>height*2)return;
    c.lineWidth=Math.max(.55,(a.scale+b.scale)*.5*size);
    c.strokeStyle=colour;c.beginPath();c.moveTo(a.x,a.y);c.lineTo(b.x,b.y);c.stroke();
  }
  function nets(){
    for(const dir of [-1,1]){
      const x=goal.line*dir,d=1.22*dir,h=goal.height,r=goal.width/2;
      if(Math.abs(camera.position.x-x)<1.8)continue;
      const steel='#eef1e8',net=mode==='goal'?'#ffffff30':'#f8fff8a8';
      for(const side of [-r,r]){
        line(project(x,0,side),project(x,h,side),.085,steel);
        line(project(x,h,side),project(x+d,h*.86,side),.045,steel);
        line(project(x+d,h*.86,side),project(x+d,0,side),.035,steel);
        for(let i=0;i<11;i++)line(project(x,h*i/11,side),project(x+d,h*.86*i/11,side),.009,net);
      }
      line(project(x,h,-r),project(x,h,r),.09,steel);
      for(let i=0;i<=11;i++)line(project(x+d,h*.86*i/11,-r),project(x+d,h*.86*i/11,r),.011,net);
      for(let i=0;i<=30;i++){
        const z=r*(i/15-1);
        line(project(x+d,0,z),project(x+d,h*.86,z),.01,net);
        line(project(x+d,h*.86,z),project(x,h,z),.01,net);
      }
    }
  }
  function shadows(frame:FilmFrame){
    c.lineCap='round';
    for(const model of models.values()){
      if(!model.group.visible)continue;
      model.group.updateMatrixWorld(true);
      const {x,z}=model.group.position,base=project(x,0,z);
      if(base.scale<=0||base.scale>height)continue;
      const shadow=(bone:THREE.Object3D)=>{
        bone.getWorldPosition(joint);
        return project(joint.x+joint.y*.46,.01,joint.z-joint.y*.43);
      };
      c.globalAlpha=.13;
      const hip=shadow(model.body),head=shadow(model.head);
      line(hip,head,.38,'#081820');
      for(const limb of [model.leftArm,model.rightArm,model.leftLeg,model.rightLeg]){
        const mid=shadow(limb.joint);
        line(shadow(limb.root),mid,.155,'#081820');line(mid,shadow(limb.end),.122,'#081820');
      }
      c.globalAlpha=1;
      if(interactive&&(frame.controlled===model.actor.id||selected===model.actor.id)){
        const active=frame.controlled===model.actor.id;
        const radius=Math.max(12,base.scale*.49);
        c.strokeStyle=active?'#51ff32':'#f9df7d';c.lineWidth=Math.max(2,width/550);
        c.beginPath();c.ellipse(base.x,base.y,radius,radius*.57,0,0,Math.PI*2);c.stroke();
      }
    }
    const p=project(ball.x,0,ball.z);
    if(p.scale>0&&p.scale<height){
      const size=Math.max(2,.14*p.scale);
      c.fillStyle='#06121766';c.beginPath();c.ellipse(p.x,p.y,size,size*.46,0,0,Math.PI*2);c.fill();
    }
  }
  const panelGeometry=new THREE.IcosahedronGeometry(1,0),panels=panelGeometry.getAttribute('position');
  const spin=new THREE.Quaternion();
  function football(frame:FilmFrame){
    const p=project(ball.x,ball.y,ball.z);
    if(p.scale<=0||p.scale>height*3)return;
    const radius=Math.max(3.8,BALL_RADIUS*p.scale);
    c.save();c.translate(p.x,p.y);
    const glow=c.createRadialGradient(-radius*.35,-radius*.4,0,0,0,radius);
    glow.addColorStop(0,'white');glow.addColorStop(.64,'#f8f8ef');glow.addColorStop(1,'#839198');
    c.fillStyle=glow;c.beginPath();c.arc(0,0,radius,0,Math.PI*2);c.fill();
    c.strokeStyle='#27313e';c.lineWidth=Math.max(.65,radius*.045);c.stroke();c.clip();
    spin.copy(frame.spin);c.fillStyle='#151b28';
    for(let i=0;i<panels.count;i++){
      const n=temp.fromBufferAttribute(panels,i).applyQuaternion(spin).transformDirection(camera.matrixWorldInverse);
      if(n.z<0)continue;
      c.beginPath();
      for(let j=0;j<5;j++){
        const a=j*2*Math.PI/5;c.lineTo((n.x+.22*Math.cos(a))*radius,(-n.y+.22*Math.sin(a))*radius);
      }
      c.fill();
    }
    c.restore();
  }
  function draw(){
    id=0;
    if(!alive||!sample||!width||document.visibilityState==='hidden')return;
    try{
      const start=performance.now();
      const frame=sample,pos=scenarioToWorld(frame.frame.ball,pitch);
      ball.set(pos.x,frame.height,pos.z);
      poseRecordedPlayers(frame,pitch,models,mode,selected,ball);
      position(frame);nets();shadows(frame);
      buffer.data.fill(0);depth.fill(Infinity);
      for(const a of models.values()){
        const near=mode==='touchline'&&quality!=='economy'&&camera.position.distanceToSquared(a.group.position)<33;
        raster(a,camera,buffer,depth,near);
      }
      ink.putImageData(buffer,0,0);c.drawImage(layer,0,0);
      football(frame);
      if(interactive&&mode!=='touchline'&&mode!=='player'){
        for(const actor of models.values()){
          if(!actor.actor.attacker)continue;
          const {x,z}=actor.group.position,p=project(x,2.1,z);
          if(p.scale<=0||p.scale>height*.55)continue;
          const r=Math.max(10,Math.min(15,width/92));
          c.fillStyle=frame.controlled===actor.actor.id?'#50ff2b':'#09130fe0';
          c.beginPath();c.arc(p.x,p.y,r,0,Math.PI*2);c.fill();
          c.font='bold '+(r*1.12)+'px Arial';c.textAlign='center';c.textBaseline='middle';
          c.fillStyle=frame.controlled===actor.actor.id?'#031303':'#fff';c.fillText(String(actor.actor.id),p.x,p.y+.5);
        }
      }
      // Shed pixels on sustained slow draws, never simulation ticks.
      if(quality==='auto'&&runningBudget>390000&&frame.at!==priorAt&&frame.at>0){
        slowDraws=performance.now()-start>37?slowDraws+1:Math.max(0,slowDraws-1);
        if(slowDraws>=6){runningBudget=Math.round(runningBudget*.63);slowDraws=0;resize();}
      }
      priorAt=frame.at;
    }catch{options.onFailure('render-failed');}
  }
  function down(e:PointerEvent){
    if(!e.isPrimary||e.button!==0||!['follow','touchline','player'].includes(mode))return;
    drag={id:e.pointerId,x:e.clientX,y:e.clientY};canvas.setPointerCapture(e.pointerId);
  }
  function move(e:PointerEvent){
    if(!drag||drag.id!==e.pointerId)return;
    const dx=e.clientX-drag.x;
    yaw=turnYaw(yaw,mode==='player'?lookDelta(dx,canvas.clientWidth):-dx*5/Math.max(200,canvas.clientWidth));
    tilt=Math.max(-.45,Math.min(.5,tilt+(e.clientY-drag.y)*2/Math.max(200,canvas.clientHeight)));
    drag.x=e.clientX;drag.y=e.clientY;queue();
  }
  function clear(){drag=null;}
  const observer=new ResizeObserver(resize);observer.observe(canvas);resize();
  canvas.addEventListener('pointerdown',down);canvas.addEventListener('pointermove',move);
  canvas.addEventListener('lostpointercapture',clear);document.addEventListener('visibilitychange',queue);
  return {
    showFilm(next){if(sample!==next){sample=next;queue();}},
    updateFrame(){/* Free play only. Assessed scenes retain their own fallback. */},
    turnPractice(angle,absolute=false){
      if(!alive||mode!=='player'||sample?.controlled==null)return;
      yaw=turnYaw(absolute?0:yaw,angle);
      if(absolute)tilt=0;
      queue();
    },
    setPracticeZoom(value){if(value!==zoom){clear();zoom=value;queue();}},
    setCamera(next){if(mode!==next){clear();yaw=tilt=0;mode=next;queue();}},
    setQuality(next){if(quality!==next){quality=next;resize();}},
    setInteractive(next){if(interactive!==next){interactive=next;clear();queue();}},
    setSelectedTarget(next){if(selected!==next){selected=next;queue();}},
    setPaused(paused){if(paused)clear();},resize,
    practiceHit(x,y){return trainingHit(x,y,canvas.getBoundingClientRect(),camera,models.values(),pitch);},
    dispose(){
      alive=false;cancelAnimationFrame(id);observer.disconnect();
      canvas.removeEventListener('pointerdown',down);canvas.removeEventListener('pointermove',move);
      canvas.removeEventListener('lostpointercapture',clear);document.removeEventListener('visibilitychange',queue);
      resources.dispose();panelGeometry.dispose();ground.dispose();models.clear();
    }
  };
}
