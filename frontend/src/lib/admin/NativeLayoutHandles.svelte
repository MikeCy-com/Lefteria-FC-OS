<script lang="ts">
  import { canvasDrag, edgeSpeed, type CanvasDrag } from './canvas-drag';
  import { canMove, fixed, nextSlot } from './native-section-order';
  import type { NativeSectionDefinition } from '../public/website-pages';

  let { frame, rows, rendered, onMove, onSelect }: {
    frame: HTMLIFrameElement;
    rows: NativeSectionDefinition[];
    rendered: string[];
    onMove: (from:number,to:number)=>void;
    onSelect: (id:string)=>void;
  }=$props();

  type Box={index:number;left:number;top:number;width:number;height:number};
  let boxes=$state.raw<Box[]>([]);
  let from=$state<number|null>(null);
  let to=$state<number|null>(null);
  let announcement=$state('');
  const target=$derived(boxes.find(box=>box.index===to));

  // Measure only known sections in the anonymous snapshot. No admin controls,
  // links, event listeners on content, or scripts are injected into the frame.
  $effect(()=>{
    const doc=frame.contentDocument, view=frame.contentWindow;
    if(!view||!doc?.body)return;
    const ids=rendered;
    const sections=rows;
    const elements=Array.from(doc.querySelectorAll<HTMLElement>('[data-native-section]'))
      .flatMap(el=>{
        const id=el.dataset.nativeSection??'';
        const index=sections.findIndex(row=>row.id===id);
        return index>=0&&ids.includes(id)?[{el,index}]:[];
      });
    let raf=0;
    function measure(){
      raf=0;
      boxes=elements.flatMap(({el,index})=>{
        // Several page wrappers use display:contents, including editorial slots.
        let rect=el.getBoundingClientRect();
        if(!rect.height || !rect.width){
          const range=el.ownerDocument.createRange();
          range.selectNodeContents(el);
          rect=range.getBoundingClientRect();
        }
        if(!rect.width || !rect.height)return [];
        return [{index,left:rect.left,top:rect.top,width:rect.width,height:rect.height}];
      });
    }
    function schedule(){if(!raf)raf=requestAnimationFrame(measure);}
    const observer=new ResizeObserver(schedule);
    observer.observe(doc.body);
    for(const {el} of elements)observer.observe(el);
    view.addEventListener('scroll',schedule,{passive:true});
    view.addEventListener('resize',schedule);
    doc.addEventListener('load',schedule,true);
    schedule();
    return ()=>{
      cancelAnimationFrame(raf);
      observer.disconnect();
      view.removeEventListener('scroll',schedule);
      view.removeEventListener('resize',schedule);
      doc.removeEventListener('load',schedule,true);
    };
  });

  function place(start:number,end:number){
    if(!canMove(rows,start,end))return;
    const item=rows[start];
    onMove(start,end);
    onSelect(item.id);
    announcement=item.label+' · θέση '+(end+1)+' από '+rows.length;
  }

  function grip(index:number):CanvasDrag {
    return {
      mouse:true,
      start(){
        if(from!==null || !rows[index] || fixed(rows[index]))return false;
        from=index;
        return true;
      },
      scroll(x,y){
        const bounds=frame.getBoundingClientRect();
        if(x<bounds.left||x>bounds.right)return;
        const dy=edgeSpeed(y,Math.max(0,bounds.top),Math.min(innerHeight,bounds.bottom));
        if(dy)frame.contentWindow?.scrollBy(0,dy);
      },
      move(x,y){
        const bounds=frame.getBoundingClientRect();
        if(x<bounds.left||x>bounds.right||y<bounds.top||y>bounds.bottom){to=null;return;}
        const localX=x-bounds.left,localY=y-bounds.top;
        // Nested standings can sit beside a match. Prefer the smaller hit.
        const hit=boxes.filter(b=>localX>=b.left && localX<=b.left+b.width &&
          localY>=b.top && localY<=b.top+b.height)
          .sort((a,b)=>a.width*a.height-b.width*b.height)[0];
        to=hit && from!==null && canMove(rows,from,hit.index)?hit.index:null;
      },
      end(commit){
        const start=from,end=to;
        from=to=null;
        if(commit&&start!==null&&end!==null)place(start,end);
      }
    };
  }

  function key(event:KeyboardEvent,index:number){
    if(event.key!=='ArrowUp'&&event.key!=='ArrowDown')return;
    event.preventDefault();
    place(index,nextSlot(rows,index,event.key==='ArrowUp'?-1:1));
  }
</script>

<div class="markers" class:moving={from!==null}>
  {#if target && from!==null}
    <div class="drop" class:after={target.index>from} style:inset-inline-start={target.left+'px'}
      style:top={target.top+'px'} style:width={target.width+'px'} style:height={target.height+'px'}></div>
  {/if}
  {#each boxes as box (rows[box.index]?.id ?? box.index)}
    {@const row=rows[box.index]}
    {#if row && !fixed(row)}
      <button type="button" class:held={box.index===from} class:over={box.index===to}
        style:left={Math.max(4,box.left+6)+'px'} style:top={box.top+6+'px'}
        style:max-width={Math.max(44,Math.min(box.width-12,252))+'px'}
        aria-label={'Μετακίνηση ενότητας '+row.label+' με σύρσιμο ή βέλη'}
        use:canvasDrag={grip(box.index)} onclick={()=>onSelect(row.id)} onkeydown={e=>key(e,box.index)}>
        <span aria-hidden="true">⠿</span><strong>{row.label}</strong>
      </button>
    {/if}
  {/each}
  <span class="sr-only" aria-live="polite">{announcement}</span>
  {#if from!==null && rows[from]}
    <div class="hint">{rows[from].label} · {target ? 'Θέση '+(target.index+1) : 'Σύρε πάνω σε άλλη ενότητα'}</div>
  {/if}
</div>

<style>
  .markers{position:absolute;inset:0;pointer-events:none;overflow:clip;isolation:isolate}
  button,.hint{background:var(--admin-surface);color:var(--admin-text);border:1px solid var(--admin-gold);border-radius:var(--admin-radius);font:inherit;font-size:.85rem}
  button{position:absolute;pointer-events:auto;min-height:44px;display:flex;align-items:center;gap:8px;
    touch-action:none;user-select:none;cursor:grab;padding:4px 12px}
  button strong{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
  button span{font-size:1.35rem;color:var(--admin-gold)}
  button:focus-visible{outline:2px solid var(--admin-gold);outline-offset:2px}
  .held{opacity:.55;cursor:grabbing}
  .over,.hint{background:var(--admin-gold);color:var(--admin-ink)}
  .over span{color:inherit}
  .hint{position:absolute;bottom:10px;left:50%;transform:translateX(-50%);padding:10px;width:max-content;max-width:90%}
  .drop{position:absolute;box-sizing:border-box;border:2px dashed var(--admin-gold);border-top:6px solid var(--admin-gold);background:color-mix(in srgb,var(--admin-gold) 12%,transparent)}
  .drop.after{border-top:2px dashed var(--admin-gold);border-bottom:6px solid var(--admin-gold)}
  .sr-only{position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%)}
</style>
