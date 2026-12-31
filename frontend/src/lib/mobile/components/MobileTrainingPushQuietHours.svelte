<script lang="ts">
  import ChoiceSearch from '../../ui/ChoiceSearch.svelte';
  import {onMount} from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {trainingPushQuietMinute,trainingPushQuietTime,validTrainingPushQuietTimezone,
    type TrainingPushQuietHours,type TrainingPushQuietHoursRequest} from '../training-push-quiet-hours.ts';

  let {track,hash,isCurrent,operate}:{
    track:'academy'|'fan';hash:string;isCurrent:(hash:string)=>boolean;
    operate:(hash:string,request:TrainingPushQuietHoursRequest)=>Promise<TrainingPushQuietHours|null>;
  }=$props();

  const zones=[
    {name:'Asia/Nicosia',label:'Κύπρος (προτεινόμενη)'},
    {name:'UTC',label:'UTC'},
    {name:'Europe/Athens',label:'Ελλάδα'},
    {name:'Europe/London',label:'Ηνωμένο Βασίλειο'},
    {name:'Europe/Berlin',label:'Γερμανία'},
    {name:'Europe/Sofia',label:'Βουλγαρία'},
    {name:'America/New_York',label:'Νέα Υόρκη'}
  ];
  let supportedZones=$state<string[]>([]);
  let zone=$state(''),start=$state('19:30'),end=$state('08:00');
  let savedZone=$state(''),savedStart=$state('19:30'),savedEnd=$state('08:00');
  let available=$state(false),configured=$state(false),cleared=$state(false);
  let busy=$state(false),unavailable=$state(false),error=$state(false);
  let alive=false,epoch=0;
  const startMinute=$derived(trainingPushQuietMinute(start));
  const endMinute=$derived(trainingPushQuietMinute(end));
  const valid=$derived(validTrainingPushQuietTimezone(zone)&&startMinute!==null&&endMinute!==null&&startMinute!==endMinute);
  const dirty=$derived(zone!==savedZone||start!==savedStart||end!==savedEnd);
  function availableZones(){
    try{
      const intl=Intl as typeof Intl&{supportedValuesOf?:(key:'timeZone')=>string[]};
      const names=intl.supportedValuesOf?.('timeZone')??[];
      return [...new Set(names)].filter(name=>validTrainingPushQuietTimezone(name)&&!zones.some(entry=>entry.name===name));
    }catch{return [];}
  }

  function hidden():boolean{return document.visibilityState==='hidden';}
  function wipe(){epoch++;zone='';start='19:30';end='08:00';savedZone='';savedStart='19:30';savedEnd='08:00';available=false;
    configured=false;cleared=false;busy=false;unavailable=false;error=false;}
  async function run(request:TrainingPushQuietHoursRequest){
    const target=hash;
    if(!alive||busy||hidden()||!isCurrent(target))return;
    const id=++epoch;
    const current=()=>alive&&id===epoch&&!hidden()&&hash===target&&isCurrent(target);
    busy=true;error=false;unavailable=false;
    try{
      const response=await operate(target,request);
      if(!current())return;
      if(response===null){wipe();unavailable=true;return;}
      available=true;configured=response.configured;cleared=request.operation==='clear';
      if(response.configured){
        savedZone=response.timezone_name;zone=response.timezone_name;
        start=savedStart=trainingPushQuietTime(response.quiet_start_minute)??'';
        end=savedEnd=trainingPushQuietTime(response.quiet_end_minute)??'';
      }else{
        savedZone='';zone='';start=savedStart='19:30';end=savedEnd='08:00';
      }
    }catch{if(current())error=true;}
    finally{if(current())busy=false;}
  }
  function save(event:SubmitEvent){
    event.preventDefault();
    if(!available||!valid||startMinute===null||endMinute===null)return;
    void run({operation:'set',timezone_name:zone,quiet_start_minute:startMinute,quiet_end_minute:endMinute});
  }
  function reset(){
    if(!available||busy||hidden()||!isCurrent(hash))return;
    zone=savedZone;start=savedStart;end=savedEnd;error=false;
  }
  function visible(){if(hidden())wipe();}
  onMount(()=>{
    alive=true;supportedZones=availableZones();void run({operation:'read'});
    document.addEventListener('visibilitychange',visible);
    return()=>{alive=false;wipe();document.removeEventListener('visibilitychange',visible);};
  });
</script>

<section class="quiet" data-testid="training-push-quiet-hours" data-track={track} aria-busy={busy}>
  <header>
    <h4><MobileIcon name="clock" size={20}/>Ώρες ησυχίας</h4>
    {#if available&&valid}
      <p class="range" data-testid="quiet-hours-preview">
        <strong>{start} – {end}</strong>
        {#if startMinute!==null&&endMinute!==null&&endMinute<startMinute}<span>Λήξη την επόμενη ημέρα</span>{/if}
      </p>
    {/if}
  </header>
  <p>Η παύση αφορά μόνο αυτή τη συσκευή. Η συγκατάθεσή σου δεν αλλάζει.</p>
  {#if busy&&!available}
    <p role="status">Έλεγχος ωρών ησυχίας…</p>
  {:else if unavailable}
    <p role="status" data-testid="training-push-quiet-status">Οι ώρες ησυχίας δεν είναι διαθέσιμες αυτή τη στιγμή.</p>
  {/if}
  {#if available}
    <p class="status" class:dirty role="status" data-testid="training-push-quiet-status">
      {#if dirty}
        Οι αλλαγές δεν έχουν αποθηκευτεί.
      {:else if configured}
        Οι ώρες ησυχίας έχουν αποθηκευτεί για αυτή τη συσκευή.
      {:else if cleared}
        Οι ώρες ησυχίας καταργήθηκαν. Η αποστολή εκπαιδευτικών ειδοποιήσεων σε αυτή τη συσκευή παραμένει σε παύση μέχρι να ορίσεις νέες ώρες. Η συγκατάθεσή σου δεν άλλαξε.
      {:else}
        Δεν έχουν οριστεί ώρες ησυχίας. Οι προτεινόμενες ώρες δεν αποθηκεύονται αυτόματα.
      {/if}
    </p>
    <form onsubmit={save}>
      <ChoiceSearch title="Ζώνη ώρας">
        <label>Ζώνη ώρας
          <select bind:value={zone} disabled={busy} required data-testid="training-push-quiet-timezone">
            <option value="">Επίλεξε ζώνη ώρας</option>
            {#each zones as entry (entry.name)}<option value={entry.name}>{entry.label}</option>{/each}
            {#if savedZone&&!zones.some(entry=>entry.name===savedZone)&&!supportedZones.includes(savedZone)}
              <option value={savedZone}>{savedZone}</option>
            {/if}
            {#if supportedZones.length}
              <optgroup label="Περισσότερες ζώνες ώρας">
                {#each supportedZones as name (name)}<option value={name}>{name}</option>{/each}
              </optgroup>
            {/if}
          </select>
        </label>
      </ChoiceSearch>
      <div class="times">
        <label>Έναρξη
          <input type="time" bind:value={start} disabled={busy} required data-testid="training-push-quiet-start" />
        </label>
        <label>Λήξη
          <input type="time" bind:value={end} disabled={busy} required data-testid="training-push-quiet-end" />
        </label>
      </div>
      {#if startMinute!==null&&endMinute!==null&&startMinute===endMinute}
        <p role="status">Η ώρα έναρξης πρέπει να διαφέρει από την ώρα λήξης.</p>
      {/if}
      {#if configured}
        <p>Με την κατάργηση, η αποστολή σταματά μέχρι να ορίσεις νέες ώρες.</p>
      {/if}
      <div class="actions">
        <button type="submit" disabled={busy||!valid} data-testid="training-push-quiet-save">Αποθήκευση ωρών ησυχίας</button>
        {#if dirty}
          <button type="button" disabled={busy} onclick={reset} data-testid="quiet-hours-reset">Αναίρεση αλλαγών</button>
        {/if}
        {#if configured}
          <button type="button" disabled={busy} onclick={()=>void run({operation:'clear'})}
            data-testid="training-push-quiet-clear">Κατάργηση ωρών ησυχίας</button>
        {/if}
      </div>
    </form>
  {/if}
  {#if error}
    <p role="alert" data-testid="training-push-quiet-error">Δεν επιβεβαιώθηκε η ρύθμιση των ωρών ησυχίας. Δοκίμασε ξανά.</p>
    {#if !available}<button type="button" disabled={busy} onclick={()=>void run({operation:'read'})}
      data-testid="training-push-quiet-retry">Επανάληψη ελέγχου</button>{/if}
  {/if}
</section>

<style>
  .quiet { min-width:0; color:var(--lf-text); container-type:inline-size; overflow-wrap:anywhere; }
  header,h4,.range,.actions { display:flex; align-items:center; gap:8px; }
  header { flex-wrap:wrap; justify-content:space-between; border-top:1px solid var(--lf-line); padding-top:12px; }
  h4 { margin:0; font:700 19px/1.2 var(--lf-heading); }
  h4 :global(svg) { color:var(--lf-accent); }
  p { margin:8px 0; color:var(--lf-muted); font:400 15px/1.4 var(--lf-body); }
  .range { margin:0; flex-wrap:wrap; }
  .range strong { color:var(--lf-accent); font:700 19px/1.1 var(--lf-heading); font-variant-numeric:tabular-nums; }
  .range span { font-size:14px; }
  .status { padding:8px 10px; border-left:3px solid var(--lf-line); color:var(--lf-text); background:var(--lf-bg); }
  .status.dirty { border-color:var(--lf-accent); }
  form,label { display:grid; min-width:0; gap:6px; }
  form { margin-top:12px; gap:12px; }
  form p { margin:0; }
  label { font:700 16px/1.25 var(--lf-heading); }
  .times { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,115px),1fr)); gap:10px; }
  .actions { flex-wrap:wrap; }
  select,input,button { box-sizing:border-box; min-height:44px; min-width:0; max-width:100%; padding:8px; border:1px solid var(--lf-line); border-radius:0; background:var(--lf-bg); color:var(--lf-text); font:400 16px/1.2 var(--lf-body); }
  select,input { width:100%; color-scheme:dark; }
  button { flex:auto; font:700 16px/1.2 var(--lf-heading); cursor:pointer; padding-inline:12px; }
  button[type=submit] { background:var(--lf-accent); color:var(--lf-on-accent); }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  :is(button,input,select):hover { border-color:var(--lf-accent); }
  button:disabled { opacity:.55; cursor:default; }
  [role="alert"] { color:#ffd2c7; }
  @container (max-width:379px){
    form { margin-top:8px; gap:8px; }
    p { margin:6px 0; font-size:14px; }
    .status { padding:6px 8px; }
    .actions button { padding-inline:8px; }
  }
  @container (min-width:380px) {
    header { border:0; padding-top:0; }
    .times { gap:14px; }
  }
</style>
