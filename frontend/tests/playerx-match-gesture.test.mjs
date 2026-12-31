import test from 'node:test';
import assert from 'node:assert/strict';
import {bindFieldGesture} from '../src/lib/playerx/match/FieldGesture.js';

class Canvas extends EventTarget{
  captured=new Set();
  failCapture=false;
  setPointerCapture(id){if(this.failCapture)throw new Error('ended');this.captured.add(id);}
  hasPointerCapture(id){return this.captured.has(id);}
  releasePointerCapture(id){this.captured.delete(id);}
  pointer(type,id,x=20,y=20,button=0){this.dispatchEvent(Object.assign(new Event(type),{pointerId:id,clientX:x,clientY:y,button}));}
}
function fixture(){
  const canvas=new Canvas(),controller=new AbortController(),passes=[],pans=[];
  let active=false;
  const clear=bindFieldGesture(canvas,controller.signal,()=>active,dx=>pans.push(dx),(x,y)=>passes.push([x,y]));
  const play=()=>{clear();active=true;};
  const pause=()=>{active=false;clear();};
  return {canvas,controller,passes,pans,clear,play,pause};
}
test('ready to kickoff, pause/resume and camera reset retire held gestures',()=>{
  const {canvas,passes,clear,play,pause}=fixture();
  canvas.pointer('pointerdown',1);play();canvas.pointer('pointerup',1);
  canvas.pointer('pointerdown',2);pause();assert.equal(canvas.captured.size,0);
  play();canvas.pointer('pointerup',2);
  canvas.pointer('pointerdown',3);clear();canvas.pointer('pointerup',3);
  assert.deepEqual(passes,[]);
  canvas.pointer('pointerdown',4);canvas.pointer('pointerup',4,22,22);
  assert.deepEqual(passes,[[22,22]]);assert.equal(canvas.captured.size,0);
});
test('unrelated pointer loss cannot cancel the current touch; cancel and drag cannot pass',()=>{
  const {canvas,passes,pans,play}=fixture();play();
  canvas.pointer('pointerdown',4);canvas.pointer('pointerdown',5);
  canvas.pointer('lostpointercapture',5);canvas.pointer('pointercancel',5);
  canvas.pointer('pointerup',4);assert.deepEqual(passes,[[20,20]]);
  canvas.pointer('pointerdown',6);canvas.pointer('pointercancel',6);canvas.pointer('pointerup',6);
  canvas.pointer('pointerdown',7);canvas.pointer('pointermove',7,50,20);
  canvas.pointer('pointermove',7,20,20);canvas.pointer('pointerup',7);
  canvas.pointer('pointerdown',8,20,20,2);canvas.pointer('pointerup',8);
  assert.deepEqual(passes,[[20,20]]);assert.deepEqual(pans,[30,-30]);assert.equal(canvas.captured.size,0);
});
test('abort during loading or active play and failed pointer capture are safe',()=>{
  const a=fixture();a.controller.abort();a.canvas.pointer('pointerdown',1);assert.equal(a.canvas.captured.size,0);
  const b=fixture();b.play();b.canvas.failCapture=true;b.canvas.pointer('pointerdown',2);
  b.canvas.pointer('pointerup',2);b.canvas.failCapture=false;b.canvas.pointer('pointerdown',3);
  b.controller.abort();assert.equal(b.canvas.captured.size,0);b.canvas.pointer('pointerup',3);
  assert.deepEqual(b.passes,[]);
});
