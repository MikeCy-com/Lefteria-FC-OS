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
    <div class="award">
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
    </div>
    <div class="next">
      {#if goal}<div class="goal"><strong>Επόμενος στόχος · {goal.title}</strong><p>{goal.instruction}</p></div>
      {:else}<p>Έχεις ολοκληρώσει όλα τα διαθέσιμα εκπαιδευτικά επιτεύγματα.</p>{/if}
      <button class="primary" type="button" disabled={busy} onclick={()=>void acknowledge('collection')}>Δες τα επιτεύγματά σου</button>
      {#if goal}<button type="button" disabled={busy} onclick={()=>void acknowledge('next')}>Πώς θα κερδίσω το επόμενο;</button>{/if}
      <button type="button" disabled={busy} onclick={()=>void acknowledge('close')}>Εντάξει</button>
      {#if busy}<p role="status">Αποθήκευση…</p>{/if}
      {#if notice}<p role="alert">{notice}</p>{/if}
    </div>
  {/if}
</dialog>
<style>
  dialog { box-sizing:border-box; width:min(440px,calc(100vw - 28px)); max-height:calc(100dvh - 40px); overflow:auto; overscroll-behavior:contain; overflow-wrap:anywhere; border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); padding:0; color:var(--lf-text); background:var(--lf-bg); text-align:center; }
  dialog::backdrop { background:var(--lf-bg); opacity:.82; }
  .award { padding:18px; background:linear-gradient(112deg,transparent 68%,var(--lf-accent-wash) 68% 71%,transparent 71% 74%,var(--lf-accent-wash) 74% 77%,transparent 77%),var(--lf-surface); }
  .award p,.award h2,.award h3 { width:fit-content; margin-inline:auto; }
  svg { display:block; width:clamp(72px,12dvh,108px); height:auto; margin:12px auto; color:var(--lf-accent); }
  h2,h3,p { margin:0; }
  h2 { font:700 clamp(23px,5vw,30px)/1.14 var(--lf-heading); }
  h3 { margin-top:10px; font:700 22px/1.2 var(--lf-heading); color:var(--lf-accent); }
  p { font:400 15px/1.45 var(--lf-body); }
  h2+p { margin-top:6px; }
  .kicker { font:700 14px/1.25 var(--lf-heading); color:var(--lf-accent); letter-spacing:.04em; }
  .next { display:grid; gap:8px; padding:16px; }
  .goal { padding:12px; margin-bottom:8px; border-left:3px solid var(--lf-accent); text-align:start; background:var(--lf-surface); }
  strong { font:700 18px/1.2 var(--lf-heading); }
  .goal p { margin-top:4px; color:var(--lf-muted); }
  button { font:700 17px/1.2 var(--lf-heading); width:100%; min-height:44px; background:var(--lf-surface); border:1px solid var(--lf-line); color:inherit; padding:10px; cursor:pointer; }
  button:focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  .primary { background:var(--lf-accent); color:var(--lf-on-accent); border-color:var(--lf-accent); }
  button:not(:disabled):hover { border-color:var(--lf-accent); }
  button:disabled { opacity:.55; cursor:default; }
  @media(min-width:768px) {
    dialog[open] { width:min(90%,46rem); display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); }
    .award,.next { display:grid; align-content:center; padding:24px; }
    .award { background:linear-gradient(112deg,transparent 70%,var(--lf-accent-wash) 70% 73%,transparent 73% 76%,var(--lf-accent-wash) 76% 79%,transparent 79%),var(--lf-surface); }
  }
  @media(max-height:700px){
    .award,.next { padding:12px; }
    svg { width:64px; margin:8px auto; }
    .goal { padding:10px; margin-bottom:4px; }
  }
</style>
