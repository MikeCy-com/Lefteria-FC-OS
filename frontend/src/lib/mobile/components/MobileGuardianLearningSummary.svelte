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
        <MobileIcon name="book" size={16}/> Εκπαιδευτική πρόοδος
        {#if summary || unavailable}<span>Ανανέωση</span>{/if}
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
          <p>Ενότητα {summary.unit_number}</p>
          <dl>
            <dt>Μάθημα</dt><dd>{summary.lesson_completed?'Ολοκληρώθηκε':'Δεν ολοκληρώθηκε'}</dd>
            <dt>Αξιολόγηση</dt><dd>{summary.assessment_completed?'Ολοκληρώθηκε':'Δεν ολοκληρώθηκε'}</dd>
          </dl>
        {:else if summary.status==='not_started'}<p>Δεν έχει ξεκινήσει η εκπαιδευτική διαδρομή.</p>
        {:else}<p>Η εκπαιδευτική διαδρομή είναι σε αναμονή.</p>{/if}
      </div>
    {/if}
  </div>
</section>
<style>
  .guardian-progress{padding:14px;min-width:0}
  .guardian-progress.idle{padding:0;border:0;background:transparent}
  .guardian-progress.featured{grid-column:1/-1;padding:0;border:0;background:transparent}
  .featured button{display:block;width:100%;padding:0;border-radius:6px}
  .featured [aria-live]:not(:empty){padding:12px 14px;border:1px solid var(--lf-line);border-radius:6px;background:var(--lf-surface)}
  h2{margin:0}
  button{display:inline-flex;align-items:center;gap:8px;min-height:44px;max-width:100%;padding:4px 8px;border:0;background:transparent;color:var(--lf-text);font:600 13px/1.45 var(--lf-body);text-align:left;cursor:pointer}
  button :global(svg),button span{color:var(--lf-accent)}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  button[aria-disabled=true]{opacity:.6;cursor:default}
  dl{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:4px 12px;margin:0}
  dd{margin:0;overflow-wrap:anywhere}
</style>
