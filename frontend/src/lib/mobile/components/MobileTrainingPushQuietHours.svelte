<script lang="ts">
  import {onMount} from 'svelte';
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
  function visible(){if(hidden())wipe();}
  onMount(()=>{
    alive=true;supportedZones=availableZones();void run({operation:'read'});
    document.addEventListener('visibilitychange',visible);
    return()=>{alive=false;wipe();document.removeEventListener('visibilitychange',visible);};
  });
</script>

<section class="quiet" data-testid="training-push-quiet-hours" data-track={track} aria-busy={busy}>
  <h4>Ώρες ησυχίας</h4>
  <p>Όρισε πότε δεν θέλεις να αποστέλλονται εκπαιδευτικές ειδοποιήσεις σε αυτή τη συσκευή. Η ρύθμιση δεν αλλάζει τη συγκατάθεσή σου.</p>
  {#if busy&&!available}
    <p role="status">Έλεγχος ωρών ησυχίας…</p>
  {:else if unavailable}
    <p role="status" data-testid="training-push-quiet-status">Οι ώρες ησυχίας δεν είναι διαθέσιμες αυτή τη στιγμή.</p>
  {/if}
  {#if available}
    <p role="status" data-testid="training-push-quiet-status">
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
      <div class="actions">
        <button type="submit" disabled={busy||!valid} data-testid="training-push-quiet-save">Αποθήκευση ωρών ησυχίας</button>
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
  .quiet{border-top:1px solid #665e43;padding-top:12px;margin-top:12px;min-width:0}
  h4{margin:0;font-size:15px}p,label{font-size:13px;line-height:1.55;overflow-wrap:anywhere}
  form,label{display:grid;min-width:0;gap:6px}form{gap:10px}
  .times{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,115px),1fr));gap:8px}
  .actions{display:flex;flex-wrap:wrap;gap:8px}
  select,input,button{box-sizing:border-box;font:inherit;min-height:44px;min-width:0;max-width:100%;
    padding:8px;border:1px solid #e4bd67;border-radius:8px;background:#252525;color:inherit}
  select:focus-visible,input:focus-visible,button:focus-visible{outline:2px solid #f8cf78;outline-offset:2px}
  button:disabled{opacity:.55}
</style>
