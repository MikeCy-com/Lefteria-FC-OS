/**
 * One physical gesture may produce at most one pass. Pause, camera changes,
 * cancellation and scene disposal retire the gesture, not just its command.
 * @param {HTMLCanvasElement} canvas
 * @param {AbortSignal} signal
 * @param {()=>boolean} active
 * @param {(dx:number)=>void} pan
 * @param {(x:number,y:number)=>void} tap
 */
export function bindFieldGesture(canvas,signal,active,pan,tap){
  let pointer=-1,startX=0,startY=0,lastX=0,dragged=false;
  function clear(){
    const id=pointer;
    pointer=-1;dragged=false;
    try{if(id>=0&&canvas.hasPointerCapture(id))canvas.releasePointerCapture(id);}catch{/* Detached canvas or ended gesture. */}
  }
  if(signal.aborted)return clear;
  signal.addEventListener('abort',clear,{once:true});
  canvas.addEventListener('pointerdown',e=>{
    if(!active()||pointer!==-1||e.button!==0)return;
    pointer=e.pointerId;startX=lastX=e.clientX;startY=e.clientY;dragged=false;
    try{canvas.setPointerCapture(pointer);}catch{clear();}
  },{signal});
  canvas.addEventListener('pointermove',e=>{
    if(e.pointerId!==pointer)return;
    if(!active()){clear();return;}
    if(Math.hypot(e.clientX-startX,e.clientY-startY)>=9)dragged=true;
    pan(e.clientX-lastX);lastX=e.clientX;
  },{signal});
  canvas.addEventListener('pointerup',e=>{
    if(e.pointerId!==pointer)return;
    const intentional=active()&&!dragged&&Math.hypot(e.clientX-startX,e.clientY-startY)<9;
    clear();
    if(intentional)tap(e.clientX,e.clientY);
  },{signal});
  const cancel=/** @param {PointerEvent} e */e=>{if(e.pointerId===pointer)clear();};
  canvas.addEventListener('pointercancel',cancel,{signal});
  canvas.addEventListener('lostpointercapture',cancel,{signal});
  return clear;
}
