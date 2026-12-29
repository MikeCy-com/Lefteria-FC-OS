<script lang="ts">
  import { onMount } from 'svelte';
  import type { Lens, openArena } from './arena';
  import MobileIcon from '../components/MobileIcon.svelte';

  let {guest=false, backdrop=false, localOnly=false, unavailable}:{
    guest?:boolean; backdrop?:boolean; localOnly?:boolean; unavailable?:()=>void;
  }=$props();
  const views = [
    {key:'Arena', title:'Στάδιο', icon:'M2 9a10 4 0 1 0 20 0a10 4 0 1 0-20 0M2 9l2 8q8 5 16 0l2-8M7 13l1 5m9-5-1 5'},
    {key:'Pitch', title:'Γήπεδο', icon:'M2 5h20v14H2zM12 5v14M2 9h3v6H2m20-6h-3v6h3M12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6'},
    {key:'City', title:'Πόλη', icon:'M3 21V10h5v11m0 0V4h8v17m0-14h5v14M1 21h22M12 8v1m0 3v1m0 3v1'}
  ] as const;
  const title=$props.id();
  let lens=$state<Exclude<Lens,'Map'>>('Arena');
  let canvas:HTMLCanvasElement;
  let arena=$state.raw<ReturnType<typeof openArena>>();
  let failed=$state(false);
  let bearing=$state(0), zoom=$state(1);
  let pointer:{id:number;x:number;bearing:number}|undefined;
  let animation=0;
  let touched=false;
  const rotate=(radians:number)=>{touched=true;bearing+=radians;};
  function aim(next:typeof lens) {
    touched=true;pointer=undefined;bearing=0;zoom=1;lens=next;
  }
  function drag(e:PointerEvent & {currentTarget:HTMLButtonElement}) {
    if(!e.isPrimary || e.button!==0)return;
    touched=true;
    pointer={id:e.pointerId,x:e.clientX,bearing};
    e.currentTarget.setPointerCapture(e.pointerId);
  }
  function turn(e:PointerEvent) {
    if(pointer?.id===e.pointerId)bearing=pointer.bearing+(pointer.x-e.clientX)*.009;
  }
  function key(e:KeyboardEvent) {
    if(e.key==='ArrowLeft')rotate(-Math.PI/8);
    else if(e.key==='ArrowRight')rotate(Math.PI/8);
    else if(e.key==='Home')aim(lens);
    else return;
    e.preventDefault();
  }
  function draw(){arena?.draw(backdrop?'Map':lens,bearing,zoom);}
  $effect(draw);
  onMount(()=>{
    let closed=false;
    const reduced=matchMedia('(prefers-reduced-motion: reduce)');
    const resize=new ResizeObserver(draw);
    const loading=window.setTimeout(fallback,5000);
    function stop() {
      window.clearTimeout(loading);
      cancelAnimationFrame(animation);
      resize.disconnect();arena?.close();arena=undefined;
    }
    function fallback(){
      if(closed||failed)return;
      stop();failed=true;unavailable?.();
    }
    canvas.addEventListener('webglcontextlost',fallback);
    void import('./arena').then(({openArena})=>{
      window.clearTimeout(loading);
      if(closed||failed)return;
      arena=openArena(canvas);
      resize.observe(canvas);
      // A single short camera arrival. No perpetual render loop and no
      // unsolicited movement over map markers or after touching the view.
      if(backdrop||touched||reduced.matches)return;
      const start=performance.now();
      function arrive(now:number){
        if(touched||closed||failed)return;
        const t=reduced.matches||document.hidden ? 1 : Math.min(1,Math.max(0,(now-start)/1600));
        bearing=-.24*(1-t)**3;
        if(t<1)animation=requestAnimationFrame(arrive);
      }
      animation=requestAnimationFrame(arrive);
    }).catch(fallback);
    return ()=>{closed=true;canvas.removeEventListener('webglcontextlost',fallback);stop();};
  });
</script>

<div class="arena" class:backdrop>
  <canvas bind:this={canvas} aria-hidden="true"></canvas>
  {#if !backdrop}
    <div class="veil"></div>
    <div class="heading">
      <small><span></span> FOOTVERS &nbsp; / &nbsp; 3D</small>
      <h1 id={title}>Η κερκίδα σου</h1>
    </div>
    {#if failed}
      <div class="fallback" role="status">
        <img src="/footvers/logo-512.png" width="104" height="104" alt="FootVers"/>
        <p>Η προβολή 3D δεν είναι διαθέσιμη αυτή τη στιγμή.</p>
        {#if !localOnly}<a href="/app">Επιστροφή στο Feed</a>{/if}
      </div>
    {:else if !arena}
      <div class="fallback" role="status">Ανοίγει το στάδιο…</div>
    {:else}
      <button class="orbit" type="button" aria-label="Περιστροφή με σύρσιμο ή βέλη. Επαναφορά με Enter ή Home."
        onpointerdown={drag} onpointermove={turn} onlostpointercapture={()=>pointer=undefined}
        onkeydown={key} onclick={e=>{if(e.detail===0)aim(lens);}}></button>
      <div class="tools" role="group" aria-label="Κάμερα">
        <button type="button" aria-label="Μεγέθυνση" disabled={zoom>=1.6} onclick={()=>{touched=true;zoom=Math.min(1.6,zoom+.2);}}><MobileIcon name="plus" size={20}/></button>
        <button type="button" aria-label="Σμίκρυνση" disabled={zoom<=.8} onclick={()=>{touched=true;zoom=Math.max(.8,zoom-.2);}}>
          <svg width="20" height="20" viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12h14"/></svg>
        </button>
        <button type="button" aria-label="Επαναφορά κάμερας" onclick={()=>aim(lens)}><MobileIcon name="target" size={19}/></button>
      </div>
    {/if}
    <div class="dock">
      {#if arena}
        <div class="turn">
          <button type="button" aria-label="Περιστροφή αριστερά" onclick={()=>rotate(-Math.PI/8)}><MobileIcon name="back" size={19}/></button>
          <span>Σύρε για περιστροφή</span>
          <button type="button" aria-label="Περιστροφή δεξιά" onclick={()=>rotate(Math.PI/8)}><MobileIcon name="arrow" size={19}/></button>
        </div>
        <div class="angles" role="group" aria-label="Προβολή">
          {#each views as view (view.key)}
            <button type="button" data-angle={view.key} aria-pressed={lens===view.key} onclick={()=>aim(view.key)}>
              <svg width="21" height="21" viewBox="0 0 24 24" aria-hidden="true"><path d={view.icon}/></svg>
              {view.title}
            </button>
          {/each}
        </div>
      {/if}
      {#if !localOnly}
        <a class="meet" href={guest?'/app/login?fv_view=world':'/app?tab=home&channel=community&view=world'}>
          <MobileIcon name="users" size={21}/>{guest?'Συνδέσου για τον χάρτη φίλων':'Άνοιξε τον χάρτη φίλων'}<MobileIcon name="arrow" size={18}/>
        </a>
      {/if}
    </div>
  {/if}
</div>

<style>
  .arena{position:relative;isolation:isolate;overflow:hidden;background:var(--lf-bg);color:var(--lf-text);height:calc(100dvh - var(--app-bar) - var(--app-bottom-bar) - env(safe-area-inset-top,0px) - env(safe-area-inset-bottom,0px));min-height:32rem}
  .arena.backdrop,canvas,.veil,.orbit{position:absolute;inset:0;width:100%;height:100%;min-height:0}
  .backdrop{pointer-events:none}
  canvas{display:block}
  .veil{background:linear-gradient(to bottom,#000c,transparent 30%,transparent 55%,#000b 82%,var(--lf-bg));pointer-events:none}
  .heading{position:absolute;left:clamp(1.25rem,5vw,4rem);top:clamp(1.5rem,5dvh,3rem);pointer-events:none}
  small,.turn,.angles,.meet,button{display:flex;align-items:center;justify-content:center;gap:.45rem}
  small{justify-content:flex-start;font:800 .75rem/1.3 var(--lf-body);letter-spacing:.15em;color:var(--lf-accent)}
  small span{height:.5rem;width:.5rem;border-radius:50%;background:currentColor;box-shadow:0 0 .75rem currentColor}
  .heading{--lf-workspace-title:clamp(2.2rem,7vw,4.5rem)}
  h1{font:800 clamp(2.2rem,7vw,4.5rem)/1.08 var(--lf-heading);letter-spacing:-.02em;margin:.45rem 0 0}
  button,.meet{min-height:44px;min-width:44px;border:0;color:inherit;background:transparent;cursor:pointer;text-decoration:none;font:650 .9375rem/1.2 var(--lf-body);padding:0}
  button:disabled{opacity:.42;cursor:default}
  button:focus-visible,a:focus-visible{outline:2px solid var(--lf-text);outline-offset:-3px}
  button.orbit{touch-action:pan-y pinch-zoom;cursor:grab}
  button.orbit:active{cursor:grabbing}
  .tools,.angles,.turn button{background:color-mix(in srgb,var(--lf-bg) 77%,transparent);border:1px solid #fff3;border-radius:1rem}
  .tools{position:absolute;right:1rem;top:1.25rem;display:grid}
  .tools button+button{border-top:1px solid #fff2}
  svg{stroke:currentColor;stroke-width:1.8;fill:none;stroke-linecap:round;stroke-linejoin:round}
  .dock{position:absolute;bottom:1rem;left:50%;transform:translateX(-50%);width:min(28rem,calc(100% - 2rem));display:grid;gap:.875rem}
  .turn{gap:1rem;font:500 .9rem/1.15 var(--lf-body);text-shadow:0 1px 5px #000}
  .turn button{border-radius:50%}
  .angles{padding:.3rem;display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:.15rem}
  .angles button{border-radius:.75rem}
  .angles [aria-pressed=true]{color:var(--lf-on-accent);background:var(--lf-accent)}
  .meet{gap:.65rem;min-height:48px}
  .meet :global(svg:last-child){color:var(--lf-accent)}
  .fallback{position:absolute;top:45%;left:50%;transform:translate(-50%,-50%);text-align:center;width:min(22rem,90%)}
  .fallback a{color:var(--lf-accent)}
  @media(max-width:365px){.angles button{flex-direction:column;gap:.15rem;font-size:.81rem}.dock{width:calc(100% - 1rem)}}
  @media(max-height:740px){.dock{bottom:.25rem;gap:.375rem}.heading{top:1rem}.tools{right:.625rem;top:.625rem}}
  @media(min-width:1024px){.arena:not(.backdrop){height:calc(100dvh - var(--app-bar))}}
</style>
