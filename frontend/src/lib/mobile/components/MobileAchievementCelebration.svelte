<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {achievementDefinitions,nextAchievement,type AchievementCelebration,type AchievementCollectionEntry,type AchievementCode,type PlayerVerifiedMatchStatistics} from '../matchday.ts';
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
  const next=$derived(nextAchievement(collection));
  async function load(){
    if(!alive||loading||events.length||document.visibilityState==='hidden')return;
    loading=true;const marker=++generation;
    try{
      const data=await controller.getMatchdayAwards();
      if(!alive||marker!==generation)return;
      onStatistics?.(data.verified_statistics);
      if(!data.celebrations.length)return;
      collection=data.collection;events=data.celebrations;index=0;error='';
      await tick();
      if(alive&&marker===generation&&dialog&&!dialog.open)dialog.showModal();
    }catch{if(alive&&marker===generation)onStatistics?.(null);}
    finally{loading=false;}
  }
  async function finish(action:'close'|'collection'|'next'){
    if(busy||!events.length)return;
    const keys=events.map(x=>x.key),code=next?.code;
    busy=true;error='';
    try{
      await controller.acknowledgeAchievementCelebrations(keys);
      if(!alive)return;
      dialog?.close();events=[];collection=[];index=0;
      if(action!=='close')await onOpen(action==='next'?code:undefined);
    }catch{if(alive)error='Η επιβεβαίωση δεν αποθηκεύτηκε. Δοκίμασε ξανά ή κλείσε για τώρα.';}
    finally{if(alive)busy=false;}
  }
  function closeForNow(){dialog?.close();events=[];collection=[];index=0;}
  onMount(()=>{
    alive=true;void load();
    const resume=()=>{if(document.visibilityState==='visible')void load();};
    document.addEventListener('visibilitychange',resume);
    return()=>{alive=false;generation++;onStatistics?.(null);document.removeEventListener('visibilitychange',resume);dialog?.close();};
  });
</script>
{#if current}
  <dialog bind:this={dialog} class="celebration" aria-labelledby="achievement-congratulations" data-testid="achievement-celebration"
    oncancel={e=>{e.preventDefault();void finish('close');}}>
    <div class="contents">
      <div class="top"><span>LEFTERIA FC · ACHIEVEMENTS</span><button type="button" class="dismiss" aria-label="Κλείσιμο" disabled={busy} onclick={()=>void finish('close')}>×</button></div>
      <h2 id="achievement-congratulations">Συγχαρητήρια, {current.player_name}!</h2>
      <p>Κέρδισες {events.length===1?'ένα νέο βραβείο!':events.length+' νέες διακρίσεις!'}</p>
      <div class="hero-icon"><AchievementIcon code={current.code} size={108}/></div>
      <strong class="award-title">{achievementDefinitions[current.code].title}</strong>
      <p class="context">{current.context}</p>
      {#if events.length>1}
        <div class="pages"><button type="button" disabled={index===0||busy} onclick={()=>index--} aria-label="Προηγούμενο βραβείο">‹</button><span>{index+1} / {events.length}</span><button type="button" disabled={index===events.length-1||busy} onclick={()=>index++} aria-label="Επόμενο βραβείο">›</button></div>
        <div class="mini-awards">{#each events as event,i (event.key)}<button type="button" aria-label={achievementDefinitions[event.code].title} aria-pressed={i===index} onclick={()=>index=i}><AchievementIcon code={event.code} size={34}/></button>{/each}</div>
      {/if}
      <p class="encouragement">Συνέχισε με προσπάθεια, χαρά και ομαδικό πνεύμα!</p>
      <button type="button" class="primary" disabled={busy} onclick={()=>void finish('collection')}>Τα βραβεία μου</button>
      {#if next}
        <div class="next"><AchievementIcon code={next.code} size={45}/><div><small>Επόμενη διάκριση</small><strong>{achievementDefinitions[next.code].title}</strong><span>{Math.min(next.progress,next.target)} / {next.target}</span></div></div>
        <button type="button" class="secondary" disabled={busy} onclick={()=>void finish('next')}>Πώς ξεκλειδώνω το επόμενο βραβείο;</button>
      {/if}
      {#if error}<p role="alert">{error}</p><button class="secondary" type="button" onclick={closeForNow}>Κλείσιμο για τώρα</button>{/if}
    </div>
  </dialog>
{/if}
<style>
  .celebration{width:min(360px,calc(100vw - 28px));max-height:calc(100dvh - 28px);padding:0;overflow:auto;background:#171717;color:#fff;border:1px solid #d5ad5c;border-radius:20px;box-shadow:0 12px 55px #0009;margin:auto}
  .celebration::backdrop{background:#0009;backdrop-filter:blur(3px)}
  .contents{display:grid;gap:12px;padding:20px;text-align:center}
  .top{display:flex;align-items:center;justify-content:space-between;font-size:10px;letter-spacing:1.5px;color:#edc775}
  .dismiss{font-size:25px;border:0;background:transparent;color:#fff;min-width:40px;min-height:40px}
  h2,p{margin:0}h2{font-size:22px;line-height:1.2;overflow-wrap:anywhere}
  p{font-size:13px;color:#d0d0d0}.hero-icon{display:grid;place-items:center;background:radial-gradient(circle,#dfb34c35,transparent 65%);filter:drop-shadow(0 0 10px #d4a84d66)}
  .award-title{font-size:21px;color:#f8d477}.context{overflow-wrap:anywhere}.encouragement{font-size:12px}
  button{cursor:pointer;min-height:44px;font:inherit}button:disabled{opacity:.5;cursor:default}
  .primary,.secondary{padding:10px;border-radius:9px;font-weight:700;font-size:13px}
  .primary{background:#f2cc75;color:#19130a;border:0}.secondary{background:transparent;color:#f2cc75;border:1px solid #716040}
  .next{display:flex;align-items:center;gap:10px;text-align:left;background:#25211a;padding:10px;border-radius:10px}.next>div{display:grid;gap:4px}.next small,.next span{font-size:11px;color:#ccc}.next strong{font-size:13px}
  .pages{display:flex;justify-content:center;align-items:center;gap:12px;font-size:12px}.pages button,.mini-awards button{background:#242424;color:#fff;border:1px solid #5b5140;border-radius:6px;min-width:40px}
  .mini-awards{display:flex;justify-content:center;gap:4px;flex-wrap:wrap}.mini-awards button[aria-pressed=true]{border-color:#f8d477}
</style>
