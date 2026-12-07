<script lang="ts">
  import MobileRotationAlerts from './MobileRotationAlerts.svelte';
  import MobileRotationWatchPairing from './MobileRotationWatchPairing.svelte';
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendarItem} from '../calendar.ts';
  import {rotationClock} from '../match-timing.ts';
  import {displayedClockSeconds,type ClockCommand,type RotationClock} from '../rotation-clock.ts';
  let {controller,item,canStart,onStarted}:{controller:MobileAuthController;item:MobileCalendarItem;canStart:boolean;onStarted:(started:boolean)=>void}=$props();
  let clock=$state<RotationClock|null>(null),received=$state(0),now=$state(0),busy=$state(false);
  let fault=$state(''),ending=$state(false);
  let revision=0,alive=false,lastAlert='';
  const elapsed=$derived(clock?displayedClockSeconds(clock,received,now):0);
  const next=$derived(clock?.periods[clock.confirmed_step+1]);
  const due=$derived(!!next&&clock?.status==='running'&&elapsed>=next.start_seconds&&elapsed<clock.duration_seconds);
  const label=(id:string)=>clock?.players.find(p=>p.id===id)?.name??id;
  async function sync(command:ClockCommand={action:'read'}){
    if(!alive||busy)return;
    const token=++revision; busy=true;
    try{
      const value=await controller.rotationClock(item,command);
      if(!alive||revision!==token)return;
      clock=value;received=performance.now();now=received;fault='';onStarted(value.status!=='ready');
      if(command.action!=='read')ending=false;
    }catch{
      if(!alive||revision!==token)return;
      clock=null;ending=false;
      fault='Η σύνδεση με το χρονόμετρο διακόπηκε ή ο αγώνας άλλαξε. Ανανέωσε την κατάσταση για επιβεβαίωση.';
    }finally{if(alive&&revision===token)busy=false;}
  }
  function act(action:ClockCommand['action']){
    if(clock)void sync({action,version:clock.version,...(action==='confirm'?{step:clock.confirmed_step+1}:{})});
  }
  $effect(()=>{
    if(!due||!clock||!next)return;
    const tag=item.id+'-'+clock.confirmed_step;
    if(lastAlert===tag)return;
    lastAlert=tag;
    if(!document.hidden)navigator.vibrate?.([180,100,180]);
  });
  onMount(()=>{
    alive=true;void sync();
    const tick=setInterval(()=>{now=performance.now();},250);
    const poll=setInterval(()=>{if(!document.hidden)void sync();},3000);
    const refresh=()=>{if(!document.hidden)void sync();};
    document.addEventListener('visibilitychange',refresh);window.addEventListener('online',refresh);
    return()=>{alive=false;revision++;clearInterval(tick);clearInterval(poll);
      document.removeEventListener('visibilitychange',refresh);window.removeEventListener('online',refresh);};
  });
</script>

<section aria-labelledby="rotation-clock-title" data-testid="match-rotation-clock" class="clock">
  <h3 id="rotation-clock-title">Χρονόμετρο αλλαγών</h3>
  {#if fault}<p role="alert">{fault}</p><button type="button" disabled={busy} onclick={()=>void sync()}>Ανανέωση</button>{/if}
  {#if clock}
    <p><strong class="time">{rotationClock(elapsed)}</strong> / {rotationClock(clock.duration_seconds)}
      · {{ready:'Πριν τη σέντρα',running:'Σε εξέλιξη',paused:'Παύση',finished:'Ολοκληρώθηκε'}[clock.status]}</p>
    {#if canStart&&clock.status!=='finished'}<MobileRotationAlerts {controller} {item}/>{/if}
    {#if clock.status==='ready'}
      <p>Αρχική ομάδα: {clock.periods[0].on_field.map(label).join(', ')}</p>
      {#if canStart}<button type="button" disabled={busy} onclick={()=>act('start')}>Έναρξη στη σέντρα</button>{/if}
    {:else if clock.status!=='finished'}
      {#if elapsed>=clock.duration_seconds}
        <p role="status">Ο προβλεπόμενος χρόνος του αγώνα ολοκληρώθηκε.</p>
      {:else if next}
        <div class:due role="status"><strong>{due?'Ώρα για αλλαγή':'Επόμενη αλλαγή'} · {rotationClock(next.start_seconds)}</strong>
          <p>Μπαίνουν: {next.enter.map(label).join(', ')}<br/>Βγαίνουν: {next.leave.map(label).join(', ')}</p></div>
        {#if due}<button type="button" class="confirm" disabled={busy} onclick={()=>act('confirm')}>Έγινε η αλλαγή</button>{/if}
      {:else}<p>Ολοκληρώθηκαν οι προγραμματισμένες αλλαγές.</p>{/if}
      {#if elapsed<clock.duration_seconds}
        <button type="button" disabled={busy} onclick={()=>act(clock?.status==='running'?'pause':'resume')}>
          {clock.status==='running'?'Παύση χρονομέτρου':'Συνέχεια χρονομέτρου'}</button>
      {/if}
      {#if ending}<p>Σφύριξες τη λήξη του αγώνα; Με την επιβεβαίωση ανοίγουν οι αναφορές παικτών και γονέων για 48 ώρες.</p>
        <button type="button" disabled={busy} onclick={()=>act('finish')}>Επιβεβαίωση λήξης</button>
        <button type="button" onclick={()=>ending=false}>Επιστροφή</button>
      {:else}<button type="button" onclick={()=>ending=true}>Λήξη αγώνα</button>{/if}
    {:else}
      <p>Οι παίκτες που αγωνίστηκαν και οι συνδεδεμένοι γονείς τους έχουν 48 ώρες από τη λήξη για να υποβάλουν αναφορά.</p>
    {/if}
    {#if (canStart && clock.status==='ready') || clock.status==='running' || clock.status==='paused'}
      {#key item.id}<MobileRotationWatchPairing matchId={item.id} allowPair={canStart}
        request={(action,code)=>controller.pairRotationWatch(item.id,action,code)}/>{/key}
    {/if}
  {/if}
</section>
<style>
  .clock{margin-block:1rem;padding:1rem;border:1px solid var(--lf-brand-edge,#876037);border-radius:.65rem}
  .time{font-size:2rem;font-variant-numeric:tabular-nums}
  .clock button{min-height:44px;margin:.2rem .4rem .2rem 0}
  .due{border-inline-start:4px solid #ffa631;padding-inline-start:.6rem}
  .confirm{font-weight:700}
</style>
