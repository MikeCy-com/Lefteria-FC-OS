<script lang="ts">
  import { onDestroy, untrack } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import type { MobileCalendarItem } from '../calendar.ts';
  import type { TrainingClock, TrainingClockAction, TrainingClockCommand } from '../coach-training-clock.ts';
  import { rotationClock } from '../match-timing.ts';
  import MobileRotationWatchPairing from './MobileRotationWatchPairing.svelte';
  let {controller,item}:{controller:MobileAuthController;item:MobileCalendarItem}=$props();
  let open=$state(false), busy=$state(false), problem=$state(false), ending=$state(false);
  let clock=$state.raw<TrainingClock|null>(null);
  let received=0, now=$state(0), generation=0;
  const step=$derived(clock?.steps[clock.step]);
  const next=$derived(clock?.steps[clock.step+1]);
  const remaining=$derived(step && clock ? Math.max(0,step.duration_seconds-clock.elapsed_seconds-
    (clock.status==='running' ? Math.max(0,Math.floor((now-received)/1000)):0)):0);
  async function sync(command:TrainingClockCommand={action:'read'}) {
    if (busy||!open) return;
    const current=++generation;
    busy=true;
    try {
      const updated=await controller.coachTrainingClock(item,command);
      if(current!==generation)return;
      if(clock?.status==='running' && updated.status==='break' && !document.hidden) navigator.vibrate?.([180,100,180]);
      received=performance.now();now=received;clock=updated;problem=false;
      if(command.action!=='read' || updated.status==='finished')ending=false;
    } catch {
      if(current===generation){clock=null;problem=true;ending=false;}
    } finally {if(current===generation)busy=false;}
  }
  function act(action:TrainingClockAction){if(clock)void sync({action,version:clock.version});}
  $effect(()=>{
    if(!open)return;
    untrack(()=>void sync());
    const ticker=setInterval(()=>{now=performance.now();},250);
    const refresh=()=>{if(!document.hidden)void sync();};
    const poll=setInterval(refresh,5000);
    window.addEventListener('online',refresh);
    document.addEventListener('visibilitychange',refresh);
    return ()=>{generation++;busy=false;clock=null;problem=false;ending=false;clearInterval(ticker);clearInterval(poll);
      window.removeEventListener('online',refresh);document.removeEventListener('visibilitychange',refresh);};
  });
  onDestroy(()=>{generation++;});
</script>
<details data-testid="coach-training-clock" ontoggle={event=>open=event.currentTarget.open}>
  <summary>Χρονόμετρο προπόνησης και ρολόι</summary>
  {#if problem}
    <p role="status">Δεν βρέθηκε διαθέσιμο πλήρες πλάνο ή διακόπηκε η σύνδεση.</p>
    <button type="button" disabled={busy} onclick={()=>void sync()}>Δοκιμή ξανά</button>
  {:else if clock && step}
    <p aria-live="polite">{clock.status==='finished'?'Η προπόνηση ολοκληρώθηκε.':clock.status==='break'?'Ώρα για διάλειμμα':clock.status==='paused'?'Σε παύση':clock.status==='ready'?'Έτοιμο πλάνο':step.kind==='recovery'?'Αποκατάσταση':'Σε εξέλιξη'}</p>
    <strong>{clock.step+1}/{clock.steps.length} · {step.title}</strong>
    {#if clock.status!=='finished' && clock.status!=='break'}<output aria-label="Υπόλοιπος χρόνος άσκησης">{rotationClock(remaining)}</output>{/if}
    {#if next && clock.status!=='finished'}<p>Επόμενη άσκηση · {next.title}</p>{/if}
    <div class="actions">
      {#if clock.status==='ready'}<button type="button" disabled={busy} onclick={()=>act('start')}>Έναρξη προπόνησης</button>
      {:else if clock.status!=='finished'}
        {#if clock.status==='running'}<button type="button" disabled={busy} onclick={()=>act('pause')}>Παύση</button>{/if}
        {#if clock.status==='paused'}<button type="button" disabled={busy} onclick={()=>act('resume')}>Συνέχεια</button>{/if}
        <button type="button" disabled={busy} onclick={()=>act('next')}>{clock.status==='break'?(next?'Έναρξη επόμενης άσκησης':'Ολοκλήρωση προπόνησης'):'Τέλος άσκησης · διάλειμμα'}</button>
        {#if next && clock.status!=='break'}<button type="button" disabled={busy} onclick={()=>act('skip')}>Παράλειψη άσκησης</button>{/if}
        {#if !ending}<button type="button" disabled={busy} onclick={()=>ending=true}>Λήξη προπόνησης</button>
        {:else}<button type="button" disabled={busy} onclick={()=>act('finish')}>Επιβεβαίωση λήξης</button><button type="button" onclick={()=>ending=false}>Ακύρωση</button>{/if}
      {/if}
    </div>
    {#if clock.status!=='finished'}
      <MobileRotationWatchPairing matchId={item.id} training={true} allowPair={true}
        request={(action,code)=>controller.pairRotationWatch(item.id,action,code,'training')}/>
    {/if}
  {:else if open}<p role="status">Φόρτωση πλάνου…</p>{/if}
</details>
<style>
  details {margin-block:8px;padding:10px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);}
  summary {cursor:pointer;min-height:44px;align-content:center;font-weight:600;}
  strong,output {display:block;} output {font:700 2rem/1.2 var(--lf-heading);color:var(--lf-accent);font-variant-numeric:tabular-nums;}
  p {margin-block:8px;} .actions {display:flex;flex-wrap:wrap;gap:8px;margin-block:10px;}
  button {min-height:44px;padding:6px 10px;color:inherit;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:4px;}
</style>
