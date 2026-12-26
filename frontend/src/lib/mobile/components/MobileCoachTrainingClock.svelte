<script lang="ts">
  import { onDestroy, tick, untrack } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import type { MobileCalendarItem } from '../calendar.ts';
  import type { TrainingClock, TrainingClockAction, TrainingClockCommand } from '../coach-training-clock.ts';
  import { rotationClock } from '../match-timing.ts';
  import MobileRotationWatchPairing from './MobileRotationWatchPairing.svelte';
  let {controller,item}:{controller:MobileAuthController;item:MobileCalendarItem}=$props();
  let open=$state(false), busy=$state(false), problem=$state(false), ending=$state(false);
  let clock=$state.raw<TrainingClock|null>(null);
  let planOpen = $state(false);
  let cancel = $state<HTMLButtonElement>();
  let finishing = $state(false);
  let finish = $state<HTMLButtonElement>();
  async function confirmEnd(show: boolean) {
    ending = show;
    await tick();
    (show ? cancel : finish)?.focus();
  }
  let received=0, now=$state(0), generation=0;
  const step=$derived(clock?.steps[clock.step]);
  const next=$derived(clock?.steps[clock.step+1]);
  const remaining=$derived(step && clock ? Math.max(0,step.duration_seconds-clock.elapsed_seconds-
    (clock.status==='running' ? Math.max(0,Math.floor((now-received)/1000)):0)):0);
  async function sync(command:TrainingClockCommand={action:'read'}) {
    if (busy||!open) return;
    const current=++generation;
    finishing = command.action === 'finish';
    busy=true;
    try {
      const updated=await controller.coachTrainingClock(item,command);
      if(current!==generation)return;
      if(clock?.status==='running' && updated.status==='break' && !document.hidden) navigator.vibrate?.([180,100,180]);
      // A paired watch can advance the workout while the confirmation is open.
      if (updated.version !== clock?.version) ending = false;
      received=performance.now();now=received;clock=updated;problem=false;
      if(command.action!=='read' || updated.status==='finished')ending=false;
    } catch {
      if(current===generation){clock=null;problem=true;ending=false;}
    } finally {
      if (current === generation) {
        busy = false;
        finishing = false;
      }
    }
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
    return ()=>{generation++;planOpen=false;finishing=false;busy=false;clock=null;problem=false;ending=false;clearInterval(ticker);clearInterval(poll);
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
    <div class="timer" class:paused={clock.status === 'paused'}>
      <div class="state">
        <p role="status">{clock.status === 'finished' ? 'Η προπόνηση ολοκληρώθηκε.' :
          clock.status === 'break' ? 'Ώρα για διάλειμμα' : clock.status === 'paused' ? 'Σε παύση' :
          clock.status === 'ready' ? 'Έτοιμο πλάνο' : step.kind === 'recovery' ? 'Αποκατάσταση' : 'Σε εξέλιξη'}</p>
        <button type="button" aria-expanded={planOpen} onclick={() => planOpen = !planOpen}>Πλάνο {planOpen ? '−' : '+'}</button>
      </div>
      <strong>{clock.step+1}/{clock.steps.length} · {step.title}</strong>
      {#if clock.status !== 'finished' && clock.status !== 'break'}
        <output aria-live="off" aria-label="Υπόλοιπος χρόνος άσκησης">{rotationClock(remaining)}</output>
        <div class="track" aria-hidden="true"><div style:width={100 * remaining / step.duration_seconds + '%'}></div></div>
      {/if}
      {#if next && clock.status !== 'finished'}
        <p class="next">Στη συνέχεια <b>{next.title}</b> · {rotationClock(next.duration_seconds)}</p>
      {/if}
    </div>
    {#if planOpen}
      <ol aria-label="Πλάνο προπόνησης">
        {#each clock.steps as exercise, i}
          <li aria-current={clock.status !== 'finished' && i === clock.step ? 'step' : undefined}>
            <span>{i+1} · {exercise.title}</span><b>{rotationClock(exercise.duration_seconds)}</b>
          </li>
        {/each}
      </ol>
    {/if}
    {#if clock.status !== 'finished'}
      <div class="actions">
        {#if clock.status === 'ready'}
          <button type="button" class="primary wide" disabled={busy} onclick={() => act('start')}>Έναρξη προπόνησης</button>
        {:else if ending}
          <p class="wide" role="status">Να ολοκληρωθεί όλη η προπόνηση τώρα;</p>
          <button type="button" bind:this={cancel} disabled={finishing} onclick={() => confirmEnd(false)}>Ακύρωση</button>
          <button type="button" class="primary" disabled={busy} onclick={() => act('finish')}>
            {finishing ? 'Ολοκλήρωση…' : 'Επιβεβαίωση λήξης'}
          </button>
        {:else}
          {#if clock.status === 'running' || clock.status === 'paused'}
            <button type="button" class="primary wide" disabled={busy}
              onclick={() => act(clock?.status === 'paused' ? 'resume' : 'pause')}>
              {clock.status === 'paused' ? 'Συνέχεια' : 'Παύση'}
            </button>
          {/if}
          <button type="button" class:wide={clock.status === 'break' || !next} class:primary={clock.status === 'break'}
            disabled={busy} onclick={() => act('next')}>
            {clock.status === 'break' ? (next ? 'Έναρξη επόμενης άσκησης' : 'Ολοκλήρωση προπόνησης') : 'Τέλος άσκησης · διάλειμμα'}
          </button>
          {#if next && clock.status !== 'break'}
            <button type="button" disabled={busy} onclick={() => act('skip')}>Παράλειψη άσκησης</button>
          {/if}
          <button type="button" class="wide end" bind:this={finish} disabled={busy} onclick={() => confirmEnd(true)}>Λήξη προπόνησης</button>
        {/if}
      </div>
      <MobileRotationWatchPairing matchId={item.id} training={true} allowPair={true}
        request={(action,code)=>controller.pairRotationWatch(item.id,action,code,'training')}/>
    {/if}
  {:else if open}<p role="status">Φόρτωση πλάνου…</p>{/if}
</details>

<style>
  details {margin-block:8px;padding:10px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);overflow-wrap:anywhere;min-width:0}
  summary {cursor:pointer;min-height:44px;align-content:center;font-weight:600}
  summary::marker {color:var(--lf-accent)}
  p {margin-block:8px}
  .timer {background:var(--lf-bg);padding:4px 14px 14px;border-top:3px solid var(--lf-accent);font-variant-numeric:tabular-nums}
  .state,li {display:flex;align-items:center;justify-content:space-between;gap:8px}
  .state p {font-weight:700;color:var(--lf-accent)}
  .state button {background:none;border:0;padding:4px 0;white-space:nowrap;text-decoration:underline;text-underline-offset:4px}
  strong {display:block;font:700 21px/1.2 var(--lf-heading)}
  output {display:block;margin-block:8px;font:800 clamp(48px,12vw,68px)/1 var(--lf-heading);color:var(--lf-accent);text-align:center}
  .track {height:6px;background:var(--lf-line)}
  .track div {height:100%;background:var(--lf-accent)}
  .paused output {color:var(--lf-text)}
  .next {margin:12px 0 0;color:var(--lf-muted);line-height:1.4}
  .next b {color:var(--lf-text)}
  ol {padding:0;margin:6px 0}
  li {border-bottom:1px solid var(--lf-line);padding-block:10px}
  li[aria-current] {color:var(--lf-accent);font-weight:700}
  li b {white-space:nowrap;font-variant-numeric:tabular-nums}
  .actions {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;margin-block:10px}
  button {min-height:44px;padding:6px 10px;cursor:pointer;color:inherit;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:4px;font:700 16px/1.2 var(--lf-heading)}
  .primary {min-height:50px;background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent);font-size:18px}
  .wide {grid-column:1/-1}
  .end {border-color:transparent;text-decoration:underline;text-underline-offset:4px}
  button:disabled {opacity:.65;cursor:wait}
  :is(summary,button):focus-visible {outline:2px solid var(--lf-accent);outline-offset:2px}
  @media(max-width:360px){details {padding:6px}.timer{padding-inline:8px}button{padding-inline:5px}}
</style>
