import {createMatch,advance,statistics} from './Match.js';
import {STEP} from './BallPhysics.js';
import {pitch3D} from './Pitch3D.js';

/** @import {CameraMode,Format,Action,Input,Match} from './types.ts' */

/** @param {HTMLCanvasElement} radar @param {Match} m */
function drawRadar(radar,m){
  const ctx=radar.getContext('2d');
  if(!ctx)return;
  const w=radar.width,h=radar.height;
  ctx.clearRect(0,0,w,h);
  ctx.strokeStyle='#ffffff92';ctx.lineWidth=2;
  ctx.strokeRect(7,7,w-14,h-14);
  ctx.beginPath();ctx.moveTo(w/2,7);ctx.lineTo(w/2,h-7);ctx.stroke();
  ctx.beginPath();ctx.arc(w/2,h/2,h*.147,0,Math.PI*2);ctx.stroke();
  for(const x of [7,w-7-w*.16])ctx.strokeRect(x,h*.24,w*.16,h*.52);
  const dot=(x=0,z=0,radius=5,colour='',active=false)=>{
    ctx.beginPath();
    ctx.arc(w/2+x*(w-14)/(2*m.field.x),h/2+z*(h-14)/(2*m.field.z),radius,0,Math.PI*2);
    ctx.strokeStyle=active?'#6aff36':'#091508';ctx.lineWidth=active?5:1.75;
    ctx.fillStyle=colour;ctx.fill();ctx.stroke();
  }
  for(const p of m.players)dot(p.pos.x,p.pos.z,p===m.control?7:5.7,p.side===1?'#ff475c':'#559aff',p===m.control);
  dot(m.ball.pos.x,m.ball.pos.z,4.7,'#fff');
}

/** @param {HTMLCanvasElement} canvas @param {HTMLCanvasElement} radar
 * @param {Format} size @param {AbortSignal} signal
 * @param {(state:ReturnType<typeof statistics>)=>void} report
 * @param {()=>void} fail */
export async function bootMatch(canvas,radar,size,signal,report,fail){
  const m=createMatch(size),keys=new Set();
  let running=false,frame=0,last=0,remainder=0,reported=-1;
  let stickX=0,stickZ=0,sprint=false;
  /** @type {Action|undefined} */
  let pending;
  /** @type {number|undefined} */
  let target;
  /** @type {CameraMode} */
  let camera='broadcast';
  /** @type {Awaited<ReturnType<typeof pitch3D>>|undefined} */
  let pitch;
  const request=()=>{
    if(!signal.aborted&&pitch&&!frame)frame=requestAnimationFrame(loop);
  };
  function clear(){
    keys.clear();pending=undefined;target=undefined;
    stickX=stickZ=0;sprint=false;
  }
  function stop(){
    running=false;clear();
    cancelAnimationFrame(frame);frame=0;last=0;
  }
  function play(){
    if(signal.aborted||m.phase==='finished')return;
    running=true;last=performance.now();request();canvas.focus({preventScroll:true});
  }
  /** @param {Action} action @param {number} [id] */
  function command(action,id){
    if(!running)return;
    pending=action;target=id;
  }
  /** @returns {Input} */
  function input(){
    const x=stickX+Number(keys.has('KeyD')||keys.has('ArrowRight'))-Number(keys.has('KeyA')||keys.has('ArrowLeft'));
    const z=stickZ+Number(keys.has('KeyS')||keys.has('ArrowDown'))-Number(keys.has('KeyW')||keys.has('ArrowUp'));
    return {...pitch?.movement(x,z)??{x:0,z:0},sprint:sprint||keys.has('ShiftLeft')||keys.has('ShiftRight'),
      action:pending,target};
  }
  function loop(now=0){
    frame=0;
    if(signal.aborted||!pitch)return;
    try{
      const elapsed=running?Math.max(0,Math.min(.15,(now-last)/1000)):0;
      last=now;remainder+=elapsed;
      if(running&&remainder>=STEP){
        const move=input();
        while(remainder>=STEP){
          advance(m,move);remainder-=STEP;
          pending=move.action=undefined;target=move.target=undefined;
        }
      }
      pitch.draw(elapsed);
      if(m.time-reported>=.08||m.phase==='finished'||!running){
        drawRadar(radar,m);report(statistics(m));reported=m.time;
      }
      if(m.phase==='finished')stop();
      if(running)request();
    }catch{stop();fail();}
  }
  canvas.addEventListener('webglcontextlost',event=>{
    event.preventDefault();stop();fail();
  },{signal});
  signal.addEventListener('abort',stop,{once:true});
  pitch=await pitch3D(canvas,m,request,signal);
  signal.throwIfAborted();

  let pointer=-1,startX=0,startY=0,lastX=0;
  canvas.addEventListener('pointerdown',e=>{
    if(camera==='orbit'||pointer!==-1)return;
    pointer=e.pointerId;canvas.setPointerCapture(pointer);
    startX=lastX=e.clientX;startY=e.clientY;
  },{signal});
  canvas.addEventListener('pointermove',e=>{
    if(e.pointerId===pointer){pitch?.pan(e.clientX-lastX);lastX=e.clientX;}
  },{signal});
  canvas.addEventListener('pointerup',e=>{
    if(e.pointerId!==pointer)return;
    pointer=-1;
    if(Math.hypot(e.clientX-startX,e.clientY-startY)<9){
      const chosen=pitch?.pick(e.clientX,e.clientY);
      if(chosen!==undefined)command('pass',chosen);
    }
  },{signal});
  canvas.addEventListener('lostpointercapture',()=>pointer=-1,{signal});
  canvas.addEventListener('wheel',e=>{
    if(camera==='orbit')return;
    e.preventDefault();pitch?.scale(e.deltaY<0?1.09:1/1.09);
  },{passive:false,signal});
  radar.addEventListener('pointerdown',e=>{
    if(!running||m.carrier!==m.control)return;
    const rect=radar.getBoundingClientRect();
    let best=21,id;
    for(const p of m.players){
      if(p.side!==1||p.role==='keeper'||p===m.control)continue;
      const x=rect.width*(.5+p.pos.x*(1-14/radar.width)/(2*m.field.x));
      const y=rect.height*(.5+p.pos.z*(1-14/radar.height)/(2*m.field.z));
      const d=Math.hypot(e.clientX-rect.left-x,e.clientY-rect.top-y);
      if(d<best){best=d;id=p.number;}
    }
    if(id!==undefined)command('pass',id);
  },{signal});
  const mapping=/** @type {Record<string,Action>} */({Space:'pass',KeyF:'shot',KeyE:'cross',KeyQ:'switch',KeyX:'tackle'});
  window.addEventListener('keydown',e=>{
    if(!running||e.metaKey||e.ctrlKey||e.altKey||e.isComposing||e.defaultPrevented||
      e.target instanceof HTMLSelectElement||e.target instanceof HTMLButtonElement)return;
    if(mapping[e.code]){
      e.preventDefault();
      if(!e.repeat)command(mapping[e.code]);
    }else if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','KeyW','KeyA','KeyS','KeyD','ShiftLeft','ShiftRight'].includes(e.code)){
      e.preventDefault();keys.add(e.code);
    }
  },{signal});
  window.addEventListener('keyup',e=>keys.delete(e.code),{signal});
  pitch.draw();drawRadar(radar,m);report(statistics(m));
  return {play,stop,command,clear,
    steer(x=0,z=0,fast=false){stickX=x;stickZ=z;sprint=fast;},
    /** @param {CameraMode} next */
    camera(next){clear();camera=next;pitch?.setCamera(next);if(running)canvas.focus({preventScroll:true});}
  };
}
