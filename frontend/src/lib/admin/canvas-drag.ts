// Capture only the grip, so content and the preview still scroll normally.
// Native HTML drag remains available to mouse users outside the iframe.
export interface CanvasDrag {
  mouse?: boolean;
  start: () => boolean;
  move: (x:number,y:number,handle:HTMLButtonElement) => void;
  end: (commit:boolean) => void;
  scroll?: (x:number,y:number) => void;
}

export function slotAt(handle: HTMLElement, x:number, y:number) {
  const target=document.elementFromPoint(x,y)?.closest<HTMLElement>('[data-drop-slot]');
  if (!target || target.closest('[data-sort-surface]')!==handle.closest('[data-sort-surface]')) return null;
  const slot=Number(target.dataset.dropSlot);
  return Number.isInteger(slot) && slot>=0 ? slot : null;
}

export function edgeSpeed(point:number, min:number, max:number) {
  if (point<min || point>max) return 0;
  return Math.round(Math.max(0,point-max+44)/4-Math.max(0,min+44-point)/4);
}

function scrollCanvas(node: HTMLElement, x:number, y:number) {
  for (let el=node.parentElement; el; el=el.parentElement) {
    if (el.scrollHeight<=el.clientHeight || !/auto|scroll/.test(getComputedStyle(el).overflowY)) continue;
    const rect=el.getBoundingClientRect();
    if (x<rect.left || x>rect.right) continue;
    const before=el.scrollTop;
    el.scrollTop+=edgeSpeed(y,Math.max(rect.top,0),Math.min(rect.bottom,innerHeight));
    if(el.scrollTop!==before)return;
  }
  const dy=edgeSpeed(y,0,innerHeight);
  if(dy)window.scrollBy(0,dy);
}

export function canvasDrag(node: HTMLButtonElement, options: CanvasDrag) {
  let pointer: number | null=null;
  let dragging=false, suppressClick=false;
  let x=0,y=0,originX=0,originY=0,raf=0;
  function down(event:PointerEvent) {
    if(pointer!==null || !event.isPrimary || event.button!==0 || node.disabled ||
      (event.pointerType==='mouse' && !options.mouse))return;
    suppressClick=false;
    pointer=event.pointerId;
    originX=x=event.clientX;
    originY=y=event.clientY;
    node.setPointerCapture(pointer);
    window.addEventListener('keydown',key);
    window.addEventListener('blur',cancel);
  }
  function draw() {
    if(!dragging)return;
    if(options.scroll)options.scroll(x,y);
    else scrollCanvas(node,x,y);
    options.move(x,y,node);
    raf=requestAnimationFrame(draw);
  }
  function move(event:PointerEvent) {
    if(pointer!==event.pointerId)return;
    x=event.clientX;y=event.clientY;
    if(dragging || Math.hypot(x-originX,y-originY)<7)return;
    if(!options.start()){cancel();return;}
    dragging=true;
    draw();
  }
  function finish(commit:boolean) {
    if(pointer===null)return;
    const id=pointer;
    pointer=null;
    cancelAnimationFrame(raf);
    window.removeEventListener('keydown',key);
    window.removeEventListener('blur',cancel);
    if(node.hasPointerCapture(id))node.releasePointerCapture(id);
    if(!dragging)return;
    dragging=false;
    suppressClick=true;
    options.end(commit && node.isConnected && !node.disabled);
  }
  function up(event:PointerEvent){
    if(pointer!==event.pointerId)return;
    if(dragging)options.move(event.clientX,event.clientY,node);
    finish(true);
  }
  function cancel(){finish(false);}
  function key(event:KeyboardEvent){if(event.key==='Escape')cancel();}
  function click(event:MouseEvent){
    if(suppressClick && event.detail){event.preventDefault();event.stopImmediatePropagation();}
    suppressClick=false;
  }
  function native(event:DragEvent){if(pointer!==null)event.preventDefault();}
  node.addEventListener('pointerdown',down);
  node.addEventListener('pointermove',move);
  node.addEventListener('pointerup',up);
  node.addEventListener('pointercancel',cancel);
  node.addEventListener('lostpointercapture',cancel);
  node.addEventListener('dragstart',native);
  node.addEventListener('click',click,true);
  return {
    update(next:CanvasDrag){options=next;},
    destroy(){
      cancel();
      node.removeEventListener('pointerdown',down);
      node.removeEventListener('pointermove',move);
      node.removeEventListener('pointerup',up);
      node.removeEventListener('pointercancel',cancel);
      node.removeEventListener('lostpointercapture',cancel);
      node.removeEventListener('dragstart',native);
      node.removeEventListener('click',click,true);
    }
  };
}
