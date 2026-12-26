<script lang="ts">
  import {onMount, type Snippet} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import MobileIcon from './MobileIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {GuardianLearningSummary} from '../guardian-learning-summary.ts';

  let {controller,identityId,playerId,inScope,featuredHeading}:{
    controller:MobileAuthController;identityId:string;playerId:string;
    inScope:(identityId:string,playerId:string)=>boolean;
    featuredHeading?:Snippet<[refresh: boolean]>;
  }=$props();
  let summary=$state<GuardianLearningSummary|null>(null),loading=$state(false),unavailable=$state(false);
  let epoch=0,alive=false;
  let capability:ReturnType<MobileAuthController['guardianLearningSummarySession']>=null;
  const visible=()=>document.visibilityState==='visible';

  function clear(){epoch++;capability=null;summary=null;loading=false;unavailable=false;}
  async function read(){
    const source=controller,identity=identityId,child=playerId;
    if(!alive||!visible()||loading||!inScope(identity,child))return;
    clear();
    const session=source.guardianLearningSummarySession(identity,child);
    if(!session){unavailable=true;return;}
    capability=session;
    const current=++epoch;
    loading=true;
    const data=await session.read();
    if(current!==epoch||!alive||!visible()||source!==controller||!session.isCurrent()||!inScope(identity,child))return;
    loading=false;summary=data;unavailable=!data;
  }

  beforeNavigate(clear);
  onMount(()=>{
    alive=true;
    const unsubscribe=controller.subscribe(()=>{
      if(capability&&(!capability.isCurrent()||!inScope(identityId,playerId)))clear();
    });
    const visibility=()=>{if(!visible())clear();};
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();unsubscribe();document.removeEventListener('visibilitychange',visibility);};
  });
</script>

<section class="app-surface guardian-progress" class:featured={!!featuredHeading} class:idle={!loading && !unavailable && !summary} aria-label="Εκπαιδευτική πρόοδος"
  aria-busy={loading} data-testid="guardian-learning-summary">
  <h2>
    <button type="button" aria-disabled={loading} onclick={()=>void read()}
      data-testid="guardian-learning-summary-read">
      {#if featuredHeading}
        {@render featuredHeading(!!summary || unavailable)}
      {:else}
        <span class="label"><MobileIcon name="book" size={18}/> Εκπαιδευτική πρόοδος</span>
        <span class="read">{loading?'Έλεγχος…':summary||unavailable?'Ανανέωση':'Προβολή'}</span>
      {/if}
    </button>
  </h2>
  <div aria-live="polite">
    {#if loading}<p role="status">Έλεγχος προόδου…</p>
    {:else if unavailable}
      <p data-testid="guardian-learning-summary-unavailable">Η εκπαιδευτική πρόοδος δεν είναι διαθέσιμη.</p>
    {:else if summary}
      <div data-testid="guardian-learning-summary-result">
        {#if summary.status==='available'}
          <p class="unit">Ενότητα {summary.unit_number}</p>
          <dl>
            {#each [{label:'Μάθημα',done:summary.lesson_completed},{label:'Αξιολόγηση',done:summary.assessment_completed}] as item (item.label)}
              <div class:done={item.done}>
                <dt><MobileIcon name={item.done?'check':'clock'} size={18}/>{item.label}</dt>
                <dd>{item.done?'Ολοκληρώθηκε':'Δεν ολοκληρώθηκε'}</dd>
              </div>
            {/each}
          </dl>
        {:else if summary.status==='not_started'}<p>Δεν έχει ξεκινήσει η εκπαιδευτική διαδρομή.</p>
        {:else}<p>Η εκπαιδευτική διαδρομή είναι σε αναμονή.</p>{/if}
      </div>
    {/if}
  </div>
</section>
<style>
  .guardian-progress { min-width:0; padding:0; border:0; overflow-wrap:anywhere; container-type:inline-size; }
  .guardian-progress.idle { background:transparent; }
  .guardian-progress.featured { grid-column:1/-1; background:transparent; }
  h2 { margin:0; }
  button,.label,dt { display:flex; align-items:center; gap:8px; }
  button { width:100%; min-height:48px; flex-wrap:wrap; justify-content:space-between; padding:10px 12px; border:1px solid var(--lf-line); background:var(--lf-bg); color:var(--lf-text); font:700 17px/1.2 var(--lf-heading); text-align:start; cursor:pointer; }
  .featured button { display:block; padding:0; border:0; }
  .label :global(svg),.done dt :global(svg),.read { color:var(--lf-accent); }
  .read { font-size:16px; }
  button:focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  button:hover { border-color:var(--lf-accent); }
  button[aria-disabled=true] { opacity:.65; cursor:default; }
  p { margin:12px 0 0; font:400 16px/1.4 var(--lf-body); }
  .unit { margin:14px 0 8px; color:var(--lf-accent); font:700 20px/1.2 var(--lf-heading); }
  dl { display:grid; gap:8px; margin:0; }
  dl div { display:flex; flex-wrap:wrap; justify-content:space-between; gap:6px; padding:10px; border-inline-start:3px solid var(--lf-line); background:var(--lf-bg); }
  dl div.done { border-color:var(--lf-accent); }
  dt { font:700 17px/1.2 var(--lf-heading); }
  dd { margin:0; font:400 15px/1.3 var(--lf-body); color:var(--lf-muted); }
  .done dd { color:var(--lf-text); }
  @container (max-width:278px) {
    dl div { flex-direction:column; }
    dd,.read { margin-left:26px; }
  }
  @container (min-width:420px) {
    dl { grid-template-columns:repeat(2,minmax(0,1fr)); }
    dl div { flex-direction:column; padding:14px; }
    dd { margin-left:26px; }
  }
</style>
