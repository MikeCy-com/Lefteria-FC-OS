<script lang="ts">
  import {onMount} from 'svelte';
  import type {ObjectKind,Position} from './drill-animation.ts';
  import type {TacticalCamera} from './drill-perspective.ts';
  import type {DrillScene,DrillSceneState} from './drill-scene.ts';
  import {parseFootballGraphicsQuality,readFootballGraphicsQuality,saveFootballGraphicsQuality,type FootballGraphicsQuality} from '../football/graphics-quality.ts';
  let {positions,objects,camera,selected=0,editable=false,playing=false,focused=false,zoom=1,frameIndex=0,nextPositions,
    onselect,onposition,onfallback}:{
    positions:Position[];objects:ObjectKind[];camera:TacticalCamera;selected?:number;editable?:boolean;playing?:boolean;
    focused?:boolean;zoom?:number;frameIndex?:number;nextPositions?:Position[];
    onselect?:(index:number)=>void;onposition?:(index:number,point:Position)=>void;onfallback?:()=>void;
  }=$props();
  let canvas:HTMLCanvasElement,surface:HTMLDivElement,scene:DrillScene|null=null;
  let status=$state<'loading'|'ready'|'failed'>('loading'),reducedMotion=$state(false);
  let graphicsQuality=$state<FootballGraphicsQuality>('auto');
  const snapshot=():DrillSceneState=>({positions,objects,camera,selected,editable,playing,focused,zoom,frameIndex,nextPositions,reducedMotion});
  $effect(()=>{const next=snapshot();scene?.update(next);});
  $effect(()=>{const quality=graphicsQuality,ready=status;if(ready==='ready')scene?.setQuality(quality);});
  function chooseQuality(event:Event){
    graphicsQuality=parseFootballGraphicsQuality((event.currentTarget as HTMLSelectElement).value);
    saveFootballGraphicsQuality(graphicsQuality);
  }
  function key(event:KeyboardEvent){
    if(event.key==='Escape'){scene?.cancelDrag();return;}
    if(status!=='ready'||event.target!==surface||!editable||event.altKey||event.ctrlKey||event.metaKey||!positions[selected])return;
    const directions:Record<string,[number,number]>={ArrowLeft:[-1,0],ArrowRight:[1,0],ArrowUp:[0,-1],ArrowDown:[0,1]};
    const direction=directions[event.key];if(!direction)return;
    event.preventDefault();event.stopPropagation();
    const amount=event.shiftKey?5:1,point=positions[selected];
    onposition?.(selected,{x:Math.max(0,Math.min(100,point.x+direction[0]*amount)),y:Math.max(0,Math.min(100,point.y+direction[1]*amount))});
  }
  onMount(()=>{
    let active=true;
    graphicsQuality=readFootballGraphicsQuality();
    const motion=window.matchMedia('(prefers-reduced-motion: reduce)');
    const changeMotion=()=>reducedMotion=motion.matches;changeMotion();motion.addEventListener('change',changeMotion);
    void import('./drill-scene.ts').then(module=>{
      if(!active)return;
      scene=module.createDrillScene(canvas,snapshot(),{
        onSelect:index=>{if(active&&editable)onselect?.(index);},
        onPosition:(index,point)=>{if(active&&editable)onposition?.(index,point);},
        onFailure:()=>{if(active){status='failed';scene?.dispose();scene=null;}},
        quality:graphicsQuality
      });
      if(active){status='ready';scene.update(snapshot());}else{scene.dispose();scene=null;}
    }).catch(()=>{if(active){status='failed';scene?.dispose();scene=null;}});
    return()=>{active=false;motion.removeEventListener('change',changeMotion);scene?.dispose();scene=null;};
  });
</script>

<div class="drill-scene" data-testid="drill-perspective-pitch" data-renderer={status} data-camera={camera} data-focused={focused}>
  <!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions (The diagram is an application region with equivalent object buttons and X/Y inputs immediately below.) -->
  <div class="surface" bind:this={surface} role="application" aria-label="Τρισδιάστατο γήπεδο άσκησης. Επιλέξτε παίκτη και πατήστε θέση ή σύρετέ τον. Τα βέλη αλλάζουν τη θέση, Shift και βέλος κατά πέντε μονάδες."
    aria-busy={status==='loading'} tabindex="0" onkeydown={key} onpointerdown={event=>{if(event.target===canvas)surface?.focus({preventScroll:true});}} data-testid="drill-3d-surface">
    <canvas bind:this={canvas} aria-label="Παίκτες και εξοπλισμός άσκησης σε 3D" data-testid="drill-3d-canvas"></canvas>
    {#if status==='ready'}
      <label class="graphics-quality">
        <span>Γραφικά</span>
        <select aria-label="Ποιότητα γραφικών γηπέδου" value={graphicsQuality} onchange={chooseQuality} data-testid="drill-3d-graphics-quality">
          <option value="auto">Auto</option>
          <option value="economy">Eco</option>
          <option value="high">HD</option>
        </select>
      </label>
    {/if}
    {#if status==='loading'}
      <div class="cover" role="status"><span class="mark" aria-hidden="true">LF</span><strong>Ετοιμάζουμε το γήπεδο…</strong></div>
    {:else if status==='failed'}
      <div class="cover failure" role="alert"><strong>Η 3D προβολή δεν είναι διαθέσιμη.</strong><p>Οι θέσεις και τα βήματά σας παραμένουν στο διάγραμμα.</p>
        <button type="button" onclick={()=>onfallback?.()}>Συνέχεια στην κάτοψη 2D</button>
      </div>
    {:else if editable}
      <span class="hint" aria-hidden="true">Επίλεξε · πάτησε θέση · σύρε</span>
    {/if}
  </div>
</div>

<style>
  .drill-scene{min-width:0;border:1px solid var(--admin-border);border-radius:var(--admin-radius);overflow:hidden;background:var(--admin-ink)}
  .surface{position:relative;width:100%;height:clamp(360px,55svh,620px);min-width:0;isolation:isolate;overflow:hidden;touch-action:none}
  .surface:focus-visible{outline:2px solid var(--admin-gold);outline-offset:-3px}
  canvas{display:block;width:100%;height:100%;touch-action:none}
  .cover{position:absolute;inset:0;display:flex;flex-direction:column;justify-content:center;align-items:center;text-align:center;gap:12px;padding:24px;box-sizing:border-box;background:var(--admin-soft);color:var(--admin-text)}
  .mark{display:grid;place-items:center;width:56px;height:56px;border:1px solid var(--admin-border);color:var(--admin-gold);font-size:24px;font-weight:800;border-radius:var(--admin-radius)}
  .cover strong{font-size:1rem}.cover p{font-size:.875rem;line-height:1.5;margin:0;color:var(--admin-muted);max-width:35ch}
  .cover button{min-height:44px;background:var(--admin-gold);color:var(--admin-ink);border:0;border-radius:var(--admin-radius);padding:10px 14px;font:inherit;font-weight:700;cursor:pointer}
  .cover button:focus-visible{outline:2px solid var(--admin-text);outline-offset:3px}
  .graphics-quality{position:absolute;bottom:12px;right:12px;z-index:2;display:flex;align-items:center;gap:7px;padding:4px 7px;border-radius:8px;border:1px solid var(--admin-border);background:var(--admin-ink);color:var(--admin-text);font-size:.75rem;font-weight:600}
  .graphics-quality select{min-height:44px;padding:7px 8px;min-width:80px;color:var(--admin-gold);border:1px solid var(--admin-border);border-radius:7px;background:var(--admin-soft);font:inherit;cursor:pointer}
  .graphics-quality select:focus-visible{outline:2px solid var(--admin-gold);outline-offset:2px}
  .hint{position:absolute;left:50%;top:12px;transform:translateX(-50%);max-width:calc(100% - 24px);width:max-content;padding:6px 12px;border:1px solid var(--admin-border);border-radius:24px;background:var(--admin-soft);color:var(--admin-text);font-size:.75rem;line-height:1.4;text-align:center;pointer-events:none}
  @media(max-width:600px){.surface{height:clamp(380px,56svh,520px)}.hint{font-size:.6875rem;padding:6px 10px}}
</style>
