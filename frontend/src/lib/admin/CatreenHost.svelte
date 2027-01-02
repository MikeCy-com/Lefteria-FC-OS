<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {useZevDock} from './ZevMini.svelte';
  import {createCatreenRenderer,type CatreenStatus,type CatreenPhase} from './catreen-runtime.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import {brainScene} from './zev-neural.ts';

  const dock=useZevDock();
  let host=$state<HTMLElement>(),canvas=$state<HTMLCanvasElement>();
  let keyboardButton=$state<HTMLButtonElement>(),talkButton=$state<HTMLButtonElement>();
  let status=$state<CatreenStatus>('waiting'),visible=$state(false),reducedMotion=$state(false);
  let renderer=$state.raw<ReturnType<typeof createCatreenRenderer>>();
  const phase=$derived<CatreenPhase>(dock?.phase!=='idle'&&dock?.phase?dock.phase:
    dock?.activity==='review'?'review':dock?.activity&&dock.activity!=='idle'?'processing':'idle');
  const activity=$derived(dock?.phase==='listening'?'Το μικρόφωνο είναι ενεργό':
    dock?.playback.speaking?'Μιλάω…':phase==='speaking'?'Φωνητική απάντηση…':
    phase==='processing'?'Επεξεργάζομαι το αίτημα…':phase==='review'?'Περιμένω τον έλεγχό σου':
    phase==='error'?'Έλεγξε τη φωνητική σύνδεση':'Εδώ για σένα');
  const modelStatus=$derived(status==='loading'?'Φορτώνεται η εμφάνιση…':status==='unavailable'?
    'Το μοντέλο δεν είναι ακόμη διαθέσιμο. Η συνομιλία λειτουργεί.':status==='unloaded'?
    'Η εμφάνιση 3D είναι κλειστή.':status==='reload-required'?
    'Η εμφάνιση 3D χρειάζεται επαναφόρτωση της σελίδας. Η συνομιλία λειτουργεί.':'Catreen · powered by ZEV');
  $effect(()=>{
    if(!dock)return;
    dock.button=(dock.immersive?keyboardButton:talkButton)??null;
    dock.rendererStatus=status;dock.rendererMessage=modelStatus;
  });
  async function toggle(){
    if(!dock)return;
    dock.beforeOpen?.();
    await tick();
    if(dock.home){dock.home.querySelector<HTMLElement>('[data-testid="assistant-input"]')?.focus();return;}
    dock.open=!dock.open;
    await tick();
    if(dock.open)document.querySelector<HTMLElement>('#zev-mini-panel [data-testid="assistant-input"]')?.focus({preventScroll:true});
    else dock.button?.focus({preventScroll:true});
  }
  $effect(()=>{
    renderer?.setState({phase,visible,reducedMotion,speaking:dock?.playback.speaking===true,jaw:dock?.playback.jaw??0,\n      visemeA:dock?.playback.visemeA??0,visemeE:dock?.playback.visemeE??0,visemeI:dock?.playback.visemeI??0,\n      visemeO:dock?.playback.visemeO??0,visemeU:dock?.playback.visemeU??0});
  });
  onMount(()=>{
    if(!host||!canvas)return;
    renderer=createCatreenRenderer(window,canvas,value=>{status=value;});
    if(dock)dock.retryRenderer=()=>{if(status==='reload-required')location.reload();else void renderer?.load();};
    const motion=window.matchMedia('(prefers-reduced-motion: reduce)');
    let intersects=false;
    const sync=()=>{
      visible=intersects&&!document.hidden;reducedMotion=motion.matches;
      if(visible&&status==='waiting')void renderer?.load();
    };
    const observer=new IntersectionObserver(entries=>{
      intersects=entries.some(entry=>entry.isIntersecting);sync();
    });
    observer.observe(host);
    const size=new ResizeObserver(entries=>{if(dock)dock.height=Math.ceil(entries[0]?.target.getBoundingClientRect().height??116);});
    size.observe(host);
    document.addEventListener('visibilitychange',sync);motion.addEventListener('change',sync);sync();
    return ()=>{observer.disconnect();size.disconnect();document.removeEventListener('visibilitychange',sync);
      motion.removeEventListener('change',sync);void renderer?.dispose();renderer=undefined;
      if(dock){dock.retryRenderer=undefined;dock.button=null;}
    };
  });
</script>

{#if dock}<section class="catreen" class:ready={status==='ready'} bind:this={host} aria-label="Catreen · προσωπική βοηθός" data-testid="catreen-host"
  data-phase={dock.phase} data-scene={brainScene(dock.phase,dock.activity)}>
  <button class="catreen-text-fallback" type="button" bind:this={keyboardButton}
    aria-label={dock.open?'Κλείσιμο πεδίου κειμένου':'Άνοιγμα πεδίου κειμένου'} aria-expanded={dock.open}
    aria-controls="zev-mini-panel"
    onclick={toggle} data-testid="catreen-text-fallback">
    <svg viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
      <rect x="3" y="4" width="18" height="16" rx="2"/><path d="M7 9h2m3 0h2m3 0h0M7 13h2m3 0h2m3 0h0M7 17h10"/>
    </svg>
  </button>
  <div class="stage" class:unavailable={status!=='ready'}>
    <canvas bind:this={canvas} width="240" height="220" aria-label="Εμφάνιση Catreen" data-testid="catreen-canvas" aria-hidden="true"></canvas>
    {#if status!=='ready'}<div class="identity" aria-hidden="true">C<span>CATREEN</span></div>{/if}
    {#if status==='ready'}<button class="unload" type="button" title="Κλείσιμο εμφάνισης 3D" aria-label="Κλείσιμο εμφάνισης 3D"
      onclick={()=>void renderer?.unload()}><PublicIcon name="close" size={14}/></button>{/if}
  </div>
  <div class="content">
    <button class="talk" type="button" bind:this={talkButton} data-testid="catreen-toggle"
      aria-controls={dock?.home?'overview-assistant':'zev-mini-panel'} aria-expanded={!!dock?.home||dock?.open}
      aria-label={dock?.open&&!dock.home?'Κλείσιμο Catreen και διακοπή ακρόασης':'Συνομιλία με την Catreen'} onclick={toggle}>
      <span><strong>Catreen</strong><small role="status">{activity}</small></span><PublicIcon name="mail" size={18}/>
    </button>
    <p class="model-status" role="status" data-testid="catreen-model-status">{modelStatus}</p>
    {#if status==='unloaded'||status==='unavailable'}<button class="retry" type="button" onclick={()=>void renderer?.load()}>Φόρτωση 3D</button>{/if}
    {#if status==='reload-required'}<button class="retry" type="button" onclick={()=>location.reload()}>Επαναφόρτωση σελίδας</button>{/if}
    <a class="team-link" href="/admin/zev/settings#catreen-team">Η ομάδα μου</a>
  </div>
</section>{/if}

<style>
  .catreen-text-fallback{display:none}
  .catreen{position:relative;display:grid;grid-template-columns:64px minmax(0,1fr);align-items:center;min-width:0;gap:8px;padding:10px;
    border-block-start:1px solid var(--admin-line);background:var(--admin-rail);color:var(--admin-text)}
  .catreen.ready{grid-template-columns:minmax(0,1fr);gap:0}
  .stage{position:relative;min-width:0;height:72px;overflow:hidden;border-radius:12px;background:radial-gradient(ellipse at bottom,#c6a95722,transparent 70%)}
  .ready .stage{height:210px}
  canvas{display:block;width:100%;height:100%;pointer-events:none}
  .unavailable canvas{visibility:hidden}
  .identity{position:absolute;inset:0;display:grid;place-content:center;text-align:center;font:600 2.2rem/1 var(--admin-display);color:var(--admin-gold)}
  .identity span{font:650 .5rem/1.6 var(--admin-type);letter-spacing:.13em}
  .content{min-width:0}.talk{display:flex;align-items:center;justify-content:space-between;gap:8px;width:100%;min-height:48px;
    border:0;background:transparent;color:inherit;padding:4px;text-align:start;cursor:pointer;font:inherit}
  .talk span{display:grid;min-width:0;gap:3px}.talk strong{font:650 1.05rem/1.2 var(--admin-display)}
  .talk small{font-size:.72rem;color:var(--admin-gold);line-height:1.35}.talk :global(svg){flex:none;color:var(--admin-gold)}
  .talk:focus-visible,.retry:focus-visible,.unload:focus-visible{outline:2px solid var(--admin-gold);outline-offset:2px}
  .model-status{font-size:.65rem;line-height:1.4;margin:2px 4px;color:var(--admin-muted)}
  .retry{font:600 .6875rem/1.4 var(--admin-type);color:var(--admin-gold);background:transparent;border:0;padding:6px 4px;cursor:pointer;text-decoration:underline}
  .team-link{display:inline-block;font:600 .6875rem/1.4 var(--admin-type);color:var(--admin-gold);padding:6px 4px;text-decoration:none}
  .unload{position:absolute;top:3px;right:3px;display:grid;place-items:center;width:30px;height:30px;border:1px solid var(--admin-border);
    border-radius:50%;background:var(--admin-canvas);color:var(--admin-muted);cursor:pointer}
  @media(max-width:1023px){
    .catreen,.catreen.ready{grid-template-columns:48px minmax(0,1fr);padding:6px 10px;gap:7px;border:1px solid var(--admin-border);border-radius:16px;box-shadow:0 6px 24px #0006}
    .stage,.ready .stage{height:70px}.talk{min-height:44px}.model-status{max-width:22em}.retry{padding-block:3px}.unload{width:24px;height:24px;top:0;right:0}
    .identity{font-size:1.8rem}.identity span{font-size:.4rem}
  }

  :global(body.catreen-immersive) .catreen-text-fallback {
    position:fixed; z-index:100; top:16px; right:18px; width:42px; height:42px;
    display:grid; place-items:center; border:1px solid #ffffff35; border-radius:50%;
    color:#fff; background:#17191dcc; backdrop-filter:blur(12px); cursor:pointer;
  }
  :global(body.catreen-immersive) .catreen-text-fallback:focus-visible { outline:2px solid #d6b85b; outline-offset:3px; }
  :global(body.catreen-immersive .catreen-mobile-anchor) { position:fixed !important; inset:0 !important; z-index:20 !important; display:block !important; padding:0 !important; margin:0 !important; }
  :global(body.catreen-immersive .catreen-mobile-anchor > .catreen-slot) {
    position:absolute !important; inset:0 !important; width:100% !important; height:100% !important;
    min-height:100dvh !important; padding:0 !important; border:0 !important; border-radius:0 !important; background:#090a0b !important;
  }
  @media(max-width:1023px) { :global(body.catreen-immersive) .catreen-text-fallback { top:12px; right:12px; } }
</style>
