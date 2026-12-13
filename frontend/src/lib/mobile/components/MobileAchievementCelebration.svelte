<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {achievementDefinitions,nextAchievement,type AchievementCelebration,type AchievementCollectionEntry,type AchievementCode,type PlayerVerifiedMatchStatistics} from '../matchday.ts';
  import MobileIcon from './MobileIcon.svelte';
  import {formatCalendarDate} from '../calendar.ts';
  import AchievementIcon from './AchievementIcon.svelte';
  let {controller,onOpen,onStatistics}:{
    controller:MobileAuthController;
    onOpen:(code?:AchievementCode)=>void|Promise<void>;
    onStatistics?:(rows:PlayerVerifiedMatchStatistics[]|null)=>void;
  }=$props();
  let dialog=$state<HTMLDialogElement>(),events=$state<AchievementCelebration[]>([]),collection=$state<AchievementCollectionEntry[]>([]);
  let busy=$state(false),error=$state(''),alive=false,loading=false,generation=0;
  let index=$state(0);
  const current=$derived(events[index]??null);
  const next=$derived(current?nextAchievement(collection.filter(item=>item.player_id===current?.player_id)):null);
  let samePlayer=()=>false;
  function active(){return alive&&samePlayer()&&document.visibilityState!=='hidden';}
  function reset(){
    generation++;dialog?.close();events=[];collection=[];index=0;error='';
  }
  async function select(position:number){
    if(!active()||busy||!events[position])return;
    const marker=generation;
    index=position;
    await tick();
    if(active()&&marker===generation)dialog?.querySelector('[aria-pressed=true]')?.scrollIntoView({block:'nearest',inline:'nearest'});
  }
  async function load(){
    if(!active()||busy||loading||events.length)return;
    loading=true;const marker=++generation;
    try{
      const data=await controller.getMatchdayAwards();
      if(!active()||marker!==generation)return;
      onStatistics?.(data.verified_statistics);
      if(!data.celebrations.length)return;
      collection=data.collection;events=data.celebrations;index=0;error='';
      await tick();
      if(active()&&marker===generation&&dialog&&!dialog.open)dialog.showModal();
    }catch{if(active()&&marker===generation)onStatistics?.(null);}
    finally{
      loading=false;
      if(active()&&marker!==generation)void load();
    }
  }
  async function finish(action:'close'|'collection'|'next'){
    if(!active()||busy||!events.length||controller.getState().busy)return;
    const marker=generation;
    const keys=events.map(x=>x.key),code=next?.code;
    busy=true;error='';
    try{
      await controller.acknowledgeAchievementCelebrations(keys);
      if(!active()||marker!==generation)return;
      dialog?.close();events=[];collection=[];index=0;
      if(action!=='close')await onOpen(action==='next'?code:undefined);
    }catch{
      if(!active()||marker!==generation)return;
      error='Η επιβεβαίωση δεν αποθηκεύτηκε. Δοκίμασε ξανά ή κλείσε για τώρα.';
      await tick();
      if(active()&&marker===generation)dialog?.querySelector('[role=alert]')?.scrollIntoView({block:'center'});
    }
    finally{
      busy=false;
      if(active()&&marker!==generation)void load();
    }
  }
  function closeForNow(){if(!busy)reset();}
  function resume(){
    if(document.visibilityState==='visible')void load();
    else{reset();onStatistics?.(null);}
  }
  onMount(()=>{
    const owner=controller,identity=owner.getState().user?.id;
    samePlayer=()=>{
      const state=owner.getState();
      return owner===controller&&state.status==='authenticated'&&state.user?.role==='player'&&
        state.user.id===identity&&state.user.current_role_available;
    };
    alive=true;void load();
    document.addEventListener('visibilitychange',resume);
    return()=>{alive=false;reset();onStatistics?.(null);document.removeEventListener('visibilitychange',resume);};
  });
</script>
{#if current}
  <dialog bind:this={dialog} class="celebration" aria-busy={busy} aria-labelledby="achievement-congratulations" data-testid="achievement-celebration"
    oncancel={e=>{e.preventDefault();void finish('close');}}>
    <div class="top">
      <span>ΛΕΥΤΕΡΙΑ FC · ΑΓΩΝΙΣΤΙΚΕΣ ΔΙΑΚΡΙΣΕΙΣ</span>
      <button type="button" class="dismiss" aria-label="Κλείσιμο" disabled={busy} onclick={()=>void finish('close')}><MobileIcon name="close" size={20}/></button>
    </div>
    <div class="contents">
      <h2 id="achievement-congratulations">Συγχαρητήρια, {current.player_name}!</h2>
      <div class="feature" aria-live="polite" aria-atomic="true">
        <AchievementIcon code={current.code} size={90}/>
        <div>
          <strong>{achievementDefinitions[current.code].title}</strong>
          <p>{current.context}</p>
          <time datetime={current.event_date}>{formatCalendarDate(current.event_date)}</time>
        </div>
      </div>
      {#if events.length>1}
        <div class="carousel">
          <button type="button" disabled={index===0||busy} onclick={()=>select(index-1)} aria-label="Προηγούμενο βραβείο"><MobileIcon name="back" size={18}/></button>
          <div class="mini-awards" role="group" aria-label="Νέες διακρίσεις">
            {#each events as event,i (event.key)}
              <button type="button" disabled={busy} aria-label={achievementDefinitions[event.code].title+', '+(i+1)+' από '+events.length} aria-pressed={i===index} onclick={()=>select(i)}>
                <AchievementIcon code={event.code} size={34}/>
              </button>
            {/each}
          </div>
          <button type="button" disabled={index===events.length-1||busy} onclick={()=>select(index+1)} aria-label="Επόμενο βραβείο"><MobileIcon name="arrow" size={18}/></button>
        </div>
        <p class="counter">{index+1} / {events.length} · Με το κλείσιμο ή τη μετάβαση στη συλλογή επιβεβαιώνεις όλες τις νέες διακρίσεις.</p>
      {/if}
      <button type="button" class="primary" disabled={busy} onclick={()=>void finish('collection')}>Τα βραβεία μου</button>
      {#if next}
        <div class="next">
          <AchievementIcon code={next.code} size={46}/>
          <div>
            <small>Επόμενη διάκριση</small>
            <strong>{achievementDefinitions[next.code].title}</strong>
            <span>{Math.min(next.progress,next.target)} / {next.target} {achievementDefinitions[next.code].unit}</span>
          </div>
        </div>
        <button type="button" disabled={busy} onclick={()=>void finish('next')}>Πώς ξεκλειδώνω το επόμενο βραβείο;</button>
      {/if}
      {#if busy}<p role="status">Αναμονή επιβεβαίωσης…</p>{/if}
      {#if error}<p role="alert">{error}</p><button type="button" disabled={busy} onclick={closeForNow}>Κλείσιμο για τώρα</button>{/if}
    </div>
  </dialog>
{/if}
<style>
  dialog{width:min(450px,calc(100vw - 28px));max-height:calc(100dvh - 28px);box-sizing:border-box;overflow:auto;overscroll-behavior:contain;padding:0;background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);margin:auto;overflow-wrap:anywhere}
  dialog::backdrop{background:#000b;backdrop-filter:blur(4px)}
  .contents{display:grid;grid-template-columns:minmax(0,1fr);gap:12px;padding:18px}
  .top{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:10px 18px;font:700 14px/1.3 var(--lf-heading);letter-spacing:.04em;color:var(--lf-accent);background:var(--lf-surface);border-bottom:1px solid var(--lf-line)}
  button{display:flex;align-items:center;justify-content:center;min-height:44px;min-width:44px;padding:10px;border:1px solid var(--lf-brand-edge);background:var(--lf-elevated);color:var(--lf-text);font:700 17px/1.2 var(--lf-heading);cursor:pointer}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  button:disabled{opacity:.5;cursor:default}
  button:hover,button[aria-pressed=true]{border-color:var(--lf-accent)}
  button[aria-pressed=true]{background:var(--lf-accent-wash)}
  .dismiss{border-color:var(--lf-line);background:transparent}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent)}
  h2,p{margin:0}h2{font:700 25px/1.2 var(--lf-heading)}
  p,time,small,.next span{font:400 15px/1.4 var(--lf-body);color:var(--lf-muted)}
  .feature,.next{display:flex;align-items:center;gap:12px;padding:12px;background:var(--lf-surface)}
  .feature :global(svg),.next :global(svg){flex:none}
  .feature{background:linear-gradient(112deg,transparent 71%,var(--lf-accent-wash) 71% 75%,transparent 75% 78%,var(--lf-accent-wash) 78% 82%,transparent 82%),var(--lf-surface);border-left:3px solid var(--lf-accent)}
  .feature div,.next div{display:grid;gap:4px;min-width:0}
  .feature strong{color:var(--lf-accent);font:700 24px/1.1 var(--lf-heading)}
  .feature p{color:var(--lf-text)}
  time,.counter,.next span,small{font-size:14px}
  .next strong{font:700 19px/1.2 var(--lf-heading)}
  .carousel{display:grid;grid-template-columns:auto minmax(0,1fr) auto;align-items:center;gap:6px}
  .carousel button{padding:4px;flex:none}
  .mini-awards{display:flex;justify-content:safe center;gap:6px;overflow-x:auto;padding:4px}
  [role=alert]{border-left:2px solid #ffb4a9;padding-inline-start:10px;color:#ffb4a9}
  @media(max-width:380px){
    .contents{padding:12px;gap:8px}.top{padding:6px 12px}
    .feature :global(svg){width:64px;height:64px}.feature{padding:8px;gap:8px}
    .feature strong{font-size:21px}
  }
  @media(prefers-reduced-motion:reduce){dialog::backdrop{backdrop-filter:none}}
</style>
