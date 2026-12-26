<script lang="ts">
  import MobileRotationAlerts from './MobileRotationAlerts.svelte';
  import MobileRotationWatchPairing from './MobileRotationWatchPairing.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendarItem} from '../calendar.ts';
  import {rotationClock} from '../match-timing.ts';
  import {displayedClockSeconds,type ClockCommand,type RotationClock} from '../rotation-clock.ts';
  let {controller,item,canStart,shortHanded,attendancePending,onStarted,onWriting}:{
    controller:MobileAuthController;item:MobileCalendarItem;
    canStart:boolean;shortHanded:boolean;attendancePending:boolean;
    onStarted:(started:boolean)=>void;onWriting:(active:boolean)=>void;
  }=$props();
  let clock=$state<RotationClock|null>(null),received=$state(0),now=$state(0),busy=$state(false);
  let fault=$state(''),notice=$state('');
  let ending=$state<number|null>(null),writing=$state(false);
  let cancelButton=$state<HTMLButtonElement>(),endButton=$state<HTMLButtonElement>();
  const states={ready:'Πριν τη σέντρα',running:'Σε εξέλιξη',paused:'Παύση',finished:'Ολοκληρώθηκε'};
  async function showEnd(show:boolean){
    if(writing||!clock)return;
    ending=show?clock.version:null;
    notice='';
    await tick();
    (show?cancelButton:endButton)?.focus();
  }
  let revision=0,alive=false,lastAlert='';
  const elapsed=$derived(clock?displayedClockSeconds(clock,received,now):0);
  const next=$derived(clock?.periods[clock.confirmed_step+1]);
  const due=$derived(!!next&&clock?.status==='running'&&elapsed>=next.start_seconds&&elapsed<clock.duration_seconds);
  const label=(id:string)=>clock?.players.find(p=>p.id===id)?.name??id;
  async function sync(command:ClockCommand={action:'read'}){
    if(!alive||busy)return;
    const token=++revision;
    busy=true;
    writing=command.action!=='read';
    if(writing){onWriting(true);notice='';}
    try{
      const value=await controller.rotationClock(item,command);
      if(!alive||revision!==token)return;
      // A paired watch can advance the match while the confirmation is open.
      if(ending!==null&&value.version!==ending&&!writing){
        notice='Το χρονόμετρο ενημερώθηκε. Έλεγξε ξανά την κατάσταση πριν από τη λήξη.';
        ending=null;
        void tick().then(()=>endButton?.focus({preventScroll:true}));
      }
      clock=value;received=performance.now();now=received;fault='';onStarted(value.status!=='ready');
      if(writing||value.status==='finished')ending=null;
    }catch{
      if(!alive||revision!==token)return;
      clock=null;ending=null;notice='';
      fault='Η σύνδεση με το χρονόμετρο διακόπηκε ή ο αγώνας άλλαξε. Ανανέωσε την κατάσταση για επιβεβαίωση.';
    }finally{if(alive&&revision===token){busy=false;if(writing)onWriting(false);writing=false;}}
  }
  function act(action:ClockCommand['action']){
    if(!clock||busy||attendancePending)return;
    if(action==='finish'?ending!==clock.version:ending!==null)return;
    void sync({action,version:clock.version,...(action==='confirm'?{step:clock.confirmed_step+1}:{})});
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
    const ticker=setInterval(()=>{now=performance.now();},250);
    const poll=setInterval(()=>{if(!document.hidden)void sync();},3000);
    const refresh=()=>{if(!document.hidden)void sync();};
    document.addEventListener('visibilitychange',refresh);window.addEventListener('online',refresh);
    return()=>{alive=false;revision++;if(writing)onWriting(false);clearInterval(ticker);clearInterval(poll);
      document.removeEventListener('visibilitychange',refresh);window.removeEventListener('online',refresh);};
  });
</script>

<section aria-labelledby="rotation-clock-title" data-testid="match-rotation-clock" class="clock">
  <h3 id="rotation-clock-title"><MobileIcon name="clock" size={18}/> Χρονόμετρο αλλαγών</h3>
  {#if fault}
    <p role="alert">{fault}</p>
    <button type="button" disabled={busy} onclick={()=>void sync()}>Ανανέωση</button>
  {:else if clock}
    {@const ready=clock.status==='ready'}
    {@const finished=clock.status==='finished'}
    {@const expired=elapsed>=clock.duration_seconds}
    <div class="board">
      <div class="timer">
        <p class="state" role="status">Αγώνας · {states[clock.status]}</p>
        <div class="elapsed" role="timer" aria-label="Χρόνος αγώνα">
          <strong>{rotationClock(elapsed)}</strong> / {rotationClock(clock.duration_seconds)}
        </div>
        <div class="track" aria-hidden="true">
          <div style:width={100*elapsed/clock.duration_seconds+'%'}></div>
        </div>
        {#if !ready&&!finished}
          <p>Απομένουν {rotationClock(clock.duration_seconds-elapsed)}</p>
        {/if}
      </div>
      <div class="phase" class:due>
        {#if ready}
          <p><b>Αρχική ομάδα:</b> {clock.periods[0].on_field.map(label).join(', ')}</p>
          {#if attendancePending}<p role="status">Επιβεβαίωσε πρώτα τις αλλαγές στις παρουσίες.</p>{/if}
        {:else if finished}
          <strong>Αναφορές αγώνα</strong>
          <p>Οι παίκτες που αγωνίστηκαν και οι συνδεδεμένοι γονείς τους έχουν 48 ώρες από τη λήξη για να υποβάλουν αναφορά.</p>
        {:else if expired}
          <p role="status">Ο προβλεπόμενος χρόνος του αγώνα ολοκληρώθηκε.</p>
        {:else if next}
          <div role="status" aria-atomic="true">
            <strong>{due?'Ώρα για αλλαγή':'Επόμενη αλλαγή'} · {rotationClock(next.start_seconds)}</strong>
            <p class="player"><span aria-hidden="true">↑</span> Μπαίνουν: {next.enter.map(label).join(', ')||'—'}</p>
            <p class="player"><span aria-hidden="true">↓</span> Βγαίνουν: {next.leave.map(label).join(', ')||'—'}</p>
          </div>
        {:else}
          <p role="status">Ολοκληρώθηκαν οι προγραμματισμένες αλλαγές.</p>
        {/if}
      </div>
    </div>
    {#if notice&&!finished}<p role="status">{notice}</p>{/if}
    {#if ready}
      {#if shortHanded}
        <p role="alert" class="warning">Οι παρόντες είναι λιγότεροι από τη μορφή αγώνα. Αποφάσισε αν μπορεί να ξεκινήσει ο αγώνας.</p>
      {/if}
      {#if canStart}
        <button type="button" class="primary" disabled={busy||attendancePending} onclick={()=>act('start')}>Έναρξη στη σέντρα</button>
      {/if}
    {:else if !finished}
      {#if ending!==null}
        <div class="finish" role="group" aria-labelledby="finish-question">
          <strong id="finish-question">Σφύριξες τη λήξη του αγώνα;</strong>
          <p>Η επιβεβαίωση ανοίγει τις αναφορές παικτών και γονέων για 48 ώρες.</p>
          <div class="actions">
            <button type="button" disabled={writing} bind:this={cancelButton} onclick={()=>showEnd(false)}>Επιστροφή</button>
            <button type="button" disabled={busy} class="primary" onclick={()=>act('finish')}>Επιβεβαίωση λήξης</button>
          </div>
        </div>
      {:else}
        {#if due}
          <button type="button" class="primary" disabled={busy} onclick={()=>act('confirm')}>Έγινε η αλλαγή</button>
        {/if}
        <div class="actions">
          {#if !expired}
            <button type="button" disabled={busy} onclick={()=>act(clock?.status==='running'?'pause':'resume')}>
              {clock.status==='running'?'Παύση χρονομέτρου':'Συνέχεια χρονομέτρου'}</button>
          {/if}
          <button type="button" bind:this={endButton} class:primary={expired} disabled={writing} onclick={()=>showEnd(true)}>Λήξη αγώνα</button>
        </div>
      {/if}
    {/if}
    {#if writing}<p role="status">Αναμονή επιβεβαίωσης…</p>{/if}
    {#if !ready&&!finished}
      <details>
        <summary>Στο γήπεδο · {clock.periods[clock.confirmed_step].on_field.length}</summary>
        <p>{clock.periods[clock.confirmed_step].on_field.map(label).join(', ')}</p>
      </details>
    {/if}
    {#if !finished&&(!ready||canStart)}
      <MobileRotationWatchPairing matchId={item.id} allowPair={canStart}
        request={(action,code)=>controller.pairRotationWatch(item.id,action,code)}/>
    {/if}
    {#if canStart&&!finished}<MobileRotationAlerts {controller} {item}/>{/if}
  {:else}
    <p role="status">Συγχρονισμός χρονομέτρου…</p>
  {/if}
</section>
<style>
  .clock{container-type:inline-size;display:grid;min-width:0;gap:10px;padding:12px;background:var(--lf-bg);border-top:3px solid var(--lf-accent);overflow-wrap:anywhere}
  h3{display:flex;align-items:center;gap:8px;font:700 20px/1.2 var(--lf-heading);margin:0;scroll-margin-top:100px}
  .board{display:grid;background:var(--lf-surface);font-variant-numeric:tabular-nums}
  .timer,.phase,.finish{padding:12px;min-width:0}
  .timer{background:repeating-linear-gradient(115deg,transparent 0 7px,var(--lf-elevated) 7px 10px) right top / 26% 40% no-repeat;text-align:center}
  p{margin:0;line-height:1.45}
  .state,.phase strong,.finish strong{font:700 19px/1.2 var(--lf-heading);color:var(--lf-accent)}
  .elapsed{font:600 19px/1.2 var(--lf-heading);color:var(--lf-muted)}
  .elapsed strong{font:800 clamp(44px,14cqi,64px)/1.15 var(--lf-heading);color:var(--lf-text)}
  .timer>p:last-child{color:var(--lf-muted);font-size:14px}
  .track{height:5px;margin:6px 0;background:var(--lf-line)}
  .track div{height:100%;background:var(--lf-accent)}
  .phase{align-content:center;border-block-start:1px solid var(--lf-line)}
  .due,.finish,.warning{border-inline-start:3px solid var(--lf-accent);background:var(--lf-accent-wash)}
  .warning{padding:10px}
  .player{margin-top:5px;font-weight:600}
  .player span{display:inline-block;width:1em;font-size:18px}
  .player:first-of-type span{color:var(--lf-accent)}
  .actions{display:flex;gap:8px;flex-wrap:wrap}
  button{flex:1 1 105px;cursor:pointer;min-height:46px;padding:9px 6px;font:700 16px/1.2 var(--lf-heading);color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius)}
  .primary{color:var(--lf-on-accent);background:var(--lf-accent);border-color:var(--lf-accent);font-size:18px}
  .finish p{margin-block:8px}
  summary{cursor:pointer;min-height:44px;align-content:center;font-weight:600}
  summary::marker{color:var(--lf-accent)}
  summary:focus-visible{outline:2px solid var(--lf-accent)}
  @container (min-width:500px){
    .board{grid-template-columns:1fr 1fr}
    .phase{border-block-start:0;border-inline-start:2px solid var(--lf-brand-edge)}
    .timer,.phase{padding:18px}
  }
</style>
