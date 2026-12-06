<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {educationalCatalog,type EducationCode} from '../training-achievements.ts';
  import {nextEducationalGoal} from '../training-educational-celebrations.ts';
  import type {MobileAuthController} from '../controller.ts';
  let {controller,learnerName,onAchievements}:{controller:MobileAuthController;learnerName:string;onAchievements:(code?:EducationCode)=>void}=$props();
  let active=$state<EducationCode|null>(null),next=$state<EducationCode|null>(null),busy=$state(false),notice=$state('');
  const meta=$derived(educationalCatalog.find(b=>b.code===active));
  const goal=$derived(educationalCatalog.find(b=>b.code===next));
  let dialog:HTMLDialogElement;
  let alive=false,epoch=0,checking=false,paused=false;
  let capability:ReturnType<MobileAuthController['educationalCelebrationSession']>=null;
  let awards:ReturnType<MobileAuthController['educationalAchievementSession']>=null;
  function clear(){epoch++;active=null;next=null;busy=false;checking=false;notice='';if(dialog?.open)dialog.close();}
  function current(){return alive&&!document.hidden&&capability?.isCurrent()&&awards?.isCurrent();}
  async function refresh(){
    if(!current()||paused||active||checking||busy)return;
    const c=capability,a=awards,id=++epoch;
    if(!c||!a)return;
    checking=true;
    try{
      const queue=await c.read();
      if(!current()||id!==epoch||!queue?.pending.length)return;
      const collection=await a.read();
      if(!current()||id!==epoch||!collection)return;
      const earned=new Set(collection.items.filter(b=>b.earned).map(b=>b.code));
      if(!queue.pending.every(code=>earned.has(code)))return;
      next=nextEducationalGoal(collection)?.code??null;
      active=queue.pending[0];
      await tick();
      if(current()&&id===epoch&&active&&dialog&&!dialog.open)dialog.showModal();
    }catch{if(id===epoch)clear();}
    finally{if(id===epoch)checking=false;}
  }
  async function acknowledge(destination:'close'|'collection'|'next'){
    const c=capability,code=active,id=epoch;
    if(!current()||busy||!code||!c)return;
    busy=true;notice='';
    try{
      const queue=await c.read(code);
      if(!current()||id!==epoch)return;
      if(!queue){notice='Δεν επιβεβαιώθηκε η αναγνώριση. Δοκίμασε ξανά.';return;}
      const target=destination==='next'?next:code;
      clear();paused=true;
      if(destination!=='close')onAchievements(target??undefined);
    }catch{if(current()&&id===epoch)notice='Δεν αποθηκεύτηκε η αναγνώριση. Δοκίμασε ξανά.';}
    finally{if(id===epoch)busy=false;}
  }
  function cancel(event:Event){event.preventDefault();clear();paused=true;}
  function visible(){if(document.hidden)clear();else{paused=false;void refresh();}}
  onMount(()=>{
    alive=true;capability=controller.educationalCelebrationSession();awards=controller.educationalAchievementSession();
    void refresh();
    const unsubscribe=controller.subscribe(()=>{if(!capability?.isCurrent()||!awards?.isCurrent())clear();});
    document.addEventListener('visibilitychange',visible);
    const timer=window.setInterval(()=>void refresh(),30000);
    return()=>{alive=false;clear();unsubscribe();document.removeEventListener('visibilitychange',visible);window.clearInterval(timer);};
  });
</script>
<dialog bind:this={dialog} oncancel={cancel} aria-label="Νέο εκπαιδευτικό επίτευγμα" data-testid="educational-celebration">
  {#if meta}
    <p class="kicker">TRAINING HUB · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ</p>
    <svg viewBox="0 0 64 64" width="88" height="88" aria-hidden="true">
      <path d="M32 3 55 15v31L32 61 9 46V15Z" fill="#22252b" stroke="currentColor" stroke-width="2"/>
      <g stroke="currentColor" stroke-width="2.6" fill="none" stroke-linecap="round" stroke-linejoin="round">
        {#if meta.icon==='book'}<path d="M17 20q10-3 15 3 5-6 15-3v24q-10-3-15 3-5-6-15-3Zm15 3v24"/>
        {:else if meta.icon==='check'}<rect x="20" y="16" width="24" height="34" rx="3"/><path d="m25 33 5 5 9-11M26 16v-3h12v3"/>
        {:else if meta.icon==='calendar'}<rect x="17" y="20" width="30" height="29" rx="3"/><path d="M17 28h30M24 15v10m16-10v10m-15 12 5 5 9-9"/>
        {:else if meta.icon==='scholar'}<path d="m15 25 17-9 17 9-17 9Zm9 5v13q8 6 16 0V30m9-5v17"/>
        {:else if meta.icon==='ball'}<circle cx="32" cy="32" r="15"/><path d="m32 25 7 5-3 8h-8l-3-8Zm0 0v-8m7 13 7-3m-10 11 5 7m-13-7-5 7m2-15-7-3"/>
        {:else if meta.icon==='compass'}<circle cx="32" cy="32" r="15"/><path d="m38 23-5 13-9 5 5-13Z"/>
        {:else}<circle cx="32" cy="27" r="13"/><path d="m23 37-3 14 12-5 12 5-3-14m-9-17 2 5 5 .5-4 3 1 5-4-3-4 3 1-5-4-3 5-.5Z"/>{/if}
      </g>
    </svg>
    <h2>Συγχαρητήρια{learnerName.trim()?', '+learnerName.trim():''}!</h2>
    <p>Ξεκλείδωσες ένα νέο εκπαιδευτικό επίτευγμα.</p>
    <h3>{meta.title}</h3>
    {#if goal}<div class="goal"><strong>Επόμενος στόχος · {goal.title}</strong><p>{goal.instruction}</p></div>
    {:else}<p>Έχεις ολοκληρώσει όλα τα διαθέσιμα εκπαιδευτικά επιτεύγματα.</p>{/if}
    <button class="primary" type="button" disabled={busy} onclick={()=>void acknowledge('collection')}>Δες τα επιτεύγματά σου</button>
    {#if goal}<button type="button" disabled={busy} onclick={()=>void acknowledge('next')}>Πώς θα κερδίσω το επόμενο;</button>{/if}
    <button type="button" disabled={busy} onclick={()=>void acknowledge('close')}>Εντάξει</button>
    {#if notice}<p role="alert">{notice}</p>{/if}
  {/if}
</dialog>
<style>
  dialog{box-sizing:border-box;max-width:min(420px,calc(100vw - 32px));max-height:calc(100dvh - 40px);overflow:auto;border:1px solid var(--lf-accent);border-radius:16px;background:var(--lf-surface);color:var(--lf-text);padding:22px;text-align:center}
  dialog::backdrop{background:#000a}svg{color:var(--lf-accent)}h2{font-size:23px;overflow-wrap:anywhere}h3{font-size:21px;color:var(--lf-accent)}
  .kicker{color:var(--lf-accent);font-size:10px;font-weight:700;letter-spacing:.08em}p{font-size:14px;line-height:1.55}
  .goal{padding:10px;border:1px solid var(--lf-brand-edge);border-radius:8px;margin:12px 0}.goal p{margin:6px 0 0}
  button{font:inherit;width:100%;min-height:44px;background:var(--lf-line);border:1px solid #777;color:inherit;border-radius:8px;margin:5px 0;padding:10px;cursor:pointer}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700;border-color:var(--lf-accent)}button:disabled{opacity:.5}
</style>
