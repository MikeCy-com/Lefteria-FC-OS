<script lang="ts">
  import {beforeNavigate} from '$app/navigation';
  import AdminProgress from './AdminProgress.svelte';
  import ContextHint from '../ui/ContextHint.svelte';
  import {getContext,onDestroy,tick} from 'svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {hasAdminPermission} from './permissions.ts';
  import {trainingSeries,trainingSeriesWindows,seriesPlanStatus,type WeeklySlot,type DateOverride} from './academy-training-series.ts';
  import {validTrainingPlanPage,matchingTrainingPlanWrite,matchingTrainingMetadata,type TrainingIntensity,type TrainingPlanForm,type TrainingPlanDraft} from './academy-training-plans.ts';

  let {groupId,groupName='',actor,from,to,allowed,onSaved,onWriting,onClose=()=>{}}:{
    groupName?:string;onWriting?:(active:boolean)=>void;
    groupId:string;actor:string;from:string;to:string;allowed:boolean;onSaved:()=>void;onClose?:()=>void;
  }=$props();
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const owner='lefteria_fc_academy';
  const base='/api/admin/academy/training/plans';
  const days=[{id:1,label:'Δευτέρα'},{id:2,label:'Τρίτη'},{id:3,label:'Τετάρτη'},{id:4,label:'Πέμπτη'},{id:5,label:'Παρασκευή'},{id:6,label:'Σάββατο'},{id:0,label:'Κυριακή'}];
  const cyprusDay=()=>new Intl.DateTimeFormat('sv-SE',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date());
  let today=$state(cyprusDay());
  let start=$state(''),end=$state(''),title=$state('Προπόνηση'),location=$state(''),notes=$state('');
  let intensity=$state<TrainingIntensity>(''),themeText=$state('');
  const themes=$derived(themeText.split(',').map(t=>t.trim()).filter(Boolean));
  let slots=$state(days.map(day=>({weekday:day.id,enabled:false,start_time:'17:00',duration_minutes:60,arrival_time:''})));
  let excludedDays=$state<string[]>([]),exceptionDay=$state('');
  let overrides=$state<DateOverride[]>([]),overrideDay=$state(''),overrideTime=$state('17:00'),overrideDuration=$state(60),overrideLocation=$state(''),overrideArrival=$state('');
  let busy=$state(false),message=$state(''),error=$state(''),confirmed=$state(false);
  let preview=$state<{plan:TrainingPlanForm;status:'new'|'existing'|'conflict'}[]|null>(null);
  let previewKey=$state(''),created=$state(0),attempted=$state('');
  let controller:AbortController|null=null;
  let writing=$state(false),stopping=$state(false),review=$state('all');
  let batchSize=$state(0),rejected=$state(false);
  let progressPanel=$state<HTMLDivElement>();
  const scopeKey=$derived(JSON.stringify([actor,groupId,from,to,$auth.session?.user.id,
    $auth.session?.user.role,$auth.session?.user.permissions,$auth.session?.user.organizations,allowed]));
  const statusNames={new:'Νέες',existing:'Υπάρχουν ήδη',conflict:'Συγκρούσεις'};
  const reviewed=$derived(preview?.filter(row=>review==='all'||row.status===review)??[]);
  const unattempted=$derived(Math.max(0,batchSize-created-(attempted?1:0)));
  const input=$derived({start,end,title,location,notes,intensity,themes,slots:slots.filter(s=>s.enabled).map(({weekday,start_time,duration_minutes,arrival_time}):WeeklySlot=>({weekday,start_time,duration_minutes,arrival_time})),excludedDays,overrides});
  const allCandidates=$derived(start>=today?trainingSeries({...input,excludedDays:[],overrides:[]}):null);
  const canExclude=$derived(!!allCandidates?.some(plan=>plan.day===exceptionDay)&&!excludedDays.includes(exceptionDay)&&!overrides.some(row=>row.day===exceptionDay));
  const overrideBase=$derived(allCandidates?.find(plan=>plan.day===overrideDay));
  const proposedOverride=$derived({day:overrideDay,start_time:overrideTime,duration_minutes:overrideDuration,location:overrideLocation,arrival_time:overrideArrival});
  const canOverride=$derived(!!overrideBase&&!excludedDays.includes(overrideDay)&&!!trainingSeries({...input,overrides:[...overrides.filter(row=>row.day!==overrideDay),proposedOverride]}));
  function selectOverride(day:string){
    if(busy||!permitted)return;
    overrideDay=day;
    const existing=overrides.find(row=>row.day===day)??allCandidates?.find(row=>row.day===day);
    if(existing){overrideTime=existing.start_time;overrideDuration=existing.duration_minutes;overrideLocation=existing.location;overrideArrival=existing.arrival_time??'';}
  }
  function saveOverride(){
    if(busy||!permitted||!canOverride)return;
    overrides=[...overrides.filter(row=>row.day!==overrideDay),{...proposedOverride}].sort((a,b)=>a.day.localeCompare(b.day));
    overrideDay='';
  }
  function removeOverride(day:string){if(!busy&&permitted)overrides=overrides.filter(row=>row.day!==day);}
  function addException(){
    if(busy||!permitted||!canExclude)return;
    excludedDays=[...excludedDays,exceptionDay].sort();exceptionDay='';
  }
  function removeException(day:string){if(!busy&&permitted)excludedDays=excludedDays.filter(value=>value!==day);}
  const candidates=$derived(start>=today?trainingSeries(input):null);
  const key=$derived(JSON.stringify([scopeKey,today,JSON.stringify(input)]));
  const pending=$derived(preview?.filter(row=>row.status==='new')??[]);
  const conflicts=$derived(preview?.filter(row=>row.status==='conflict')??[]);
  const existingCount=$derived(preview?.filter(row=>row.status==='existing').length??0);
  const permitted=$derived(allowed&&$auth.status==='authenticated'&&$auth.session?.user.id===actor&&
    ['manager','super_admin'].includes($auth.session.user.role)&&
    $auth.session.user.organizations.some(org=>org.id===owner)&&hasAdminPermission($auth.session.user.permissions,'training:write'));
  $effect(()=>{
    if(!start)start=from<today?today:from;
    if(!end)end=to<start?start:to;
  });
  $effect(()=>{
    // Any exception no longer matching the selected period or weekday is
    // removed by the operator, not silently ignored.
    if(previewKey&&key!==previewKey){preview=null;confirmed=false;previewKey='';}
  });
  $effect(()=>{
    void scopeKey;
    preview=null;previewKey='';confirmed=false;error='';message='';batchSize=0;
  });
  beforeNavigate(navigation=>{if(writing&&permitted)navigation.cancel();});
  onDestroy(()=>{controller?.abort();if(writing)onWriting?.(false);});
  function sameDay(){
    const day=cyprusDay();
    if(day===today)return true;
    today=day;
    error='Η ημερομηνία στην Κύπρο άλλαξε. Ελέγξτε ξανά το πρόγραμμα.';
    return false;
  }

  function failure(cause:unknown){
    return cause instanceof Error&&cause.constructor===Error?cause.message:'Η απάντηση δεν επιβεβαιώθηκε.';
  }

  async function check(){
    if(!permitted||busy||!sameDay()||!candidates)return;
    const origin=scopeKey;
    batchSize=0;review='all';
    const planned=candidates.map(row=>({...row})),scope=groupId,who=actor,requestedKey=key;
    const windows=trainingSeriesWindows(start,end);
    controller=new AbortController();const signal=controller.signal;
    busy=true;error='';message='';confirmed=false;preview=null;created=0;attempted='';
    try{
      const current:TrainingPlanDraft[]=[];
      for(const window of windows){
        if(signal.aborted||!permitted||scopeKey!==origin||requestedKey!==key||!sameDay())return;
        const params=new URLSearchParams({organization_id:owner,group_id:scope,start:window.start,end:window.end});
        const response=await fetch(base+'?'+params,{credentials:'same-origin',cache:'no-store',signal:AbortSignal.any([signal,AbortSignal.timeout(20000)])});
        if(signal.aborted||scopeKey!==origin||!permitted)return;
        if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
        if(!response.ok)throw Error('Δεν ήταν δυνατός ο έλεγχος του υπάρχοντος προγράμματος.');
        const raw:unknown=await response.json();
        if(!validTrainingPlanPage(raw,scope,window.start,window.end))throw Error('Μη επαληθευμένο πρόγραμμα.');
        current.push(...raw.plans);
      }
      if(!signal.aborted&&permitted&&scope===groupId&&who===actor&&key===requestedKey&&sameDay()){
        preview=planned.map(plan=>({plan,status:seriesPlanStatus(plan,current)}));
        previewKey=requestedKey;
      }
    }catch(e){if(!signal.aborted&&origin===scopeKey)error=failure(e);}
    finally{if(!signal.aborted)busy=false;controller=null;}
  }
  async function save(){
    if(!permitted||busy||!confirmed||!preview||previewKey!==key||!pending.length||conflicts.length||
      (review!=='all'&&review!=='new')||!sameDay())return;
    const origin=scopeKey,checkedKey=key;
    const planned=pending.map(row=>({...row.plan})),scope=groupId,who=actor;
    controller=new AbortController();const signal=controller.signal;
    batchSize=planned.length;rejected=false;stopping=false;writing=true;onWriting?.(true);
    busy=true;confirmed=false;error='';message='';created=0;attempted='';
    // A long preview can leave the stop button far above the confirmation.
    void tick().then(()=>{if(writing&&origin===scopeKey)progressPanel?.focus();});
    try{
      for(const plan of planned){
        if(signal.aborted||!permitted||scopeKey!==origin||scope!==groupId||who!==actor)return;
        if(stopping)throw Error('Η δημιουργία σταμάτησε με δική σας επιλογή.');
        if(key!==checkedKey||!sameDay())throw Error('Το πρόγραμμα ή η ημερομηνία άλλαξε.');
        attempted=plan.day+' '+plan.start_time;
        const response=await fetch(base+'?organization_id='+owner,{
          method:'POST',credentials:'same-origin',cache:'no-store',signal:AbortSignal.any([signal,AbortSignal.timeout(20000)]),
          headers:{'Content-Type':'application/json','Accept':'application/json','X-Lefteria-Admin':'1'},
          body:JSON.stringify({group_id:scope,...plan,expected_version:0,archive:false})
        });
        if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
        if(signal.aborted||!permitted||scopeKey!==origin)return;
        if(response.status===409){rejected=true;throw Error('Σύγκρουση προγράμματος. Δεν συνεχίστηκε η σειρά.');}
        if(!response.ok)throw Error('Δεν επιβεβαιώθηκε η καταχώριση.');
        const raw:unknown=await response.json();
        if(!matchingTrainingPlanWrite(raw,scope,undefined,1,'draft')||
          raw.day!==plan.day||raw.start_time!==plan.start_time||raw.duration_minutes!==plan.duration_minutes||
          raw.title!==plan.title||raw.location!==plan.location||raw.notes!==plan.notes||!matchingTrainingMetadata(raw,plan))
          throw Error('Μη επαληθευμένη καταχώριση.');
        if(signal.aborted||!permitted||scopeKey!==origin||scope!==groupId||who!==actor)return;
        created++;attempted='';
      }
      message='Αποθηκεύτηκαν '+created+' ιδιωτικά πρόχειρα. Δεν δημοσιεύτηκαν.';
    }catch(e){
      if(!signal.aborted&&scopeKey===origin)error=failure(e)+
        ' Κάντε νέο έλεγχο πριν επαναλάβετε.';
    }finally{
      if(!signal.aborted){
        busy=false;writing=false;onWriting?.(false);preview=null;previewKey='';
        if(origin===scopeKey&&(created>0||attempted))onSaved();
      }
      controller=null;
    }
  }
</script>

{#if permitted}
<section class="admin-panel training-series" data-testid="admin-training-series">
  <header class="series-header"><div class="admin-with-hint"><h3>Πρόγραμμα σεζόν</h3><ContextHint label="Δημιουργία προγράμματος σεζόν" text="Δημιουργούνται ιδιωτικά πρόχειρα προς έγκριση και δημοσίευση."/></div><button type="button" class="admin-secondary" disabled={busy} onclick={onClose}>‹ Προπονήσεις</button></header>
  <fieldset disabled={busy}>
    <div class="series-grid">
      <label>Έναρξη σεζόν <input type="date" min={today} bind:value={start}/></label>
      <label>Λήξη σεζόν <input type="date" min={start} bind:value={end}/></label>
      <label>Τίτλος <input bind:value={title} maxlength="180"/></label>
      <label>Γήπεδο <input bind:value={location} maxlength="200"/></label>
      <label>Ένταση <select bind:value={intensity}><option value="">Δεν ορίστηκε</option><option value="low">Χαμηλή</option><option value="medium">Μέτρια</option><option value="high">Υψηλή</option></select></label>
      <label class="series-wide">Θέματα <input bind:value={themeText} maxlength="972" placeholder="Πάσα, πρώτη επαφή, κατοχή"/><small>Έως 12 θέματα, χωρισμένα με κόμμα.</small></label>
      <label class="series-wide">Σημειώσεις <textarea bind:value={notes} maxlength="2000" rows="2"></textarea></label>
    </div>
    <div class="series-slots">
      {#each slots as slot,i (slot.weekday)}
        <div>
          <label><input type="checkbox" bind:checked={slot.enabled}/> {days[i].label}</label>
          {#if slot.enabled}
            <label>Ώρα <input type="time" bind:value={slot.start_time}/></label>
            <label>Προσέλευση <input type="time" max={slot.start_time} bind:value={slot.arrival_time}/></label>
            <label>Λεπτά <input type="number" min="20" max="240" bind:value={slot.duration_minutes}/></label>
          {/if}
        </div>
      {/each}
    </div>
    <div class="series-exceptions" data-testid="training-series-exceptions">
      <h4>Ημερομηνίες χωρίς προπόνηση</h4>
      <p class="admin-muted">Εξαιρέστε αργίες, τουρνουά ή ημέρες ανάπαυσης πριν από τη δημιουργία. Δεν ακυρώνονται υπάρχουσες προπονήσεις.</p>
      <div class="series-exception-picker">
        <label>Ημερομηνία εξαίρεσης <input type="date" min={start} max={end} bind:value={exceptionDay}/></label>
        <button type="button" class="admin-secondary" disabled={!canExclude||busy} onclick={addException}>Προσθήκη εξαίρεσης</button>
      </div>
      {#if excludedDays.length}
        <ul class="series-exception-list">{#each excludedDays as day (day)}
          <li><span>{day}</span><button type="button" class="admin-secondary" onclick={()=>removeException(day)} aria-label={'Αφαίρεση εξαίρεσης '+day}>Αφαίρεση</button></li>
        {/each}</ul>
        <p role="status">{excludedDays.length} εξαιρέσεις · {candidates?.length??0} προγραμματισμένες προπονήσεις</p>
        {#if !candidates}<p role="alert">Ελέγξτε τις εξαιρέσεις μετά την αλλαγή ημερομηνιών ή ημερών. Απαιτείται τουλάχιστον μία προπόνηση.</p>{/if}
      {/if}
    </div>
    <div class="series-exceptions" data-testid="training-series-overrides">
      <h4>Αλλαγές μεμονωμένων ημερομηνιών</h4>
      <p class="admin-muted">Ορίστε διαφορετική ώρα, διάρκεια ή γήπεδο για μία προπόνηση χωρίς να αλλάξετε το εβδομαδιαίο πρόγραμμα. Οι αλλαγές εφαρμόζονται μόνο στα νέα πρόχειρα.</p>
      <div class="series-grid">
        <label>Ημερομηνία <input type="date" min={start} max={end} value={overrideDay} onchange={event=>selectOverride(event.currentTarget.value)}/></label>
        <label>Ώρα <input type="time" bind:value={overrideTime}/></label>
        <label>Προσέλευση <input type="time" max={overrideTime} bind:value={overrideArrival}/></label>
        <label>Λεπτά <input type="number" min="20" max="240" bind:value={overrideDuration}/></label>
        <label>Γήπεδο <input maxlength="200" bind:value={overrideLocation}/></label>
      </div>
      <button type="button" class="admin-secondary" disabled={!canOverride||busy} onclick={saveOverride}>Αποθήκευση αλλαγής ημερομηνίας</button>
      {#if overrides.length}
        <ul class="series-exception-list">{#each overrides as row (row.day)}
          <li><span>{row.day} · {row.start_time} · {row.duration_minutes}′{row.arrival_time?' · Προσέλευση '+row.arrival_time:''} · {row.location||'—'}</span><button type="button" class="admin-secondary" onclick={()=>selectOverride(row.day)}>Επεξεργασία</button><button type="button" class="admin-secondary" onclick={()=>removeOverride(row.day)} aria-label={'Αφαίρεση αλλαγής '+row.day}>Αφαίρεση</button></li>
        {/each}</ul>
      {/if}
    </div>
    <button type="button" class="admin-secondary" disabled={!candidates||busy} onclick={()=>void check()}>Έλεγχος & προεπισκόπηση {candidates?.length??0} προπονήσεων</button>
    {#if !candidates}<p class="admin-muted">Επιλέξτε έγκυρες ημερομηνίες και ημέρες (έως 180 προπονήσεις σε 366 ημέρες).</p>{/if}
  </fieldset>
  {#if busy&&!writing}<p role="status">Έλεγχος προγράμματος…</p>{/if}
  {#if batchSize}
    <div class="batch" data-testid="series-result" bind:this={progressPanel} tabindex="-1" role="group" aria-label="Αποθήκευση προπονήσεων">
      <AdminProgress label="Επιβεβαιωμένα πρόχειρα" value={created} total={batchSize}/>
      <p role="status">Χωρίς προσπάθεια · {unattempted}
        {#if attempted} · {writing?'Σε εξέλιξη':rejected?'Απορρίφθηκε':'Δεν επιβεβαιώθηκε'} · {attempted}{/if}
      </p>
      {#if writing&&unattempted}
        <button type="button" class="admin-secondary" disabled={stopping} onclick={()=>stopping=true}>
          {stopping?'Ολοκληρώνεται η τρέχουσα αποθήκευση…':'Διακοπή μετά την τρέχουσα αποθήκευση'}
        </button>
      {/if}
    </div>
  {/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if message}<p role="status">{message}</p>{/if}
  {#if preview&&previewKey===key}
    <h4>{groupName||'Προεπισκόπηση'} · {preview.length} προπονήσεις</h4>
    <div class="series-filters" role="group" aria-label="Έλεγχος προπονήσεων">
      <button type="button" class="admin-secondary" disabled={busy} aria-pressed={review==='all'} onclick={()=>{review='all';confirmed=false;}}>Όλες · {preview.length}</button>
      {#each Object.entries(statusNames) as [status,label]}
        <button type="button" class="admin-secondary" aria-pressed={review===status} disabled={busy}
          onclick={()=>{review=status;confirmed=false;}}>{label} · {status==='new'?pending.length:status==='existing'?existingCount:conflicts.length}</button>
      {/each}
    </div>
    <details open><summary>Αναλυτικές ημερομηνίες · {reviewed.length} από {preview.length}</summary>
      <ul class="series-preview">{#each reviewed as row (row.plan.day)}
        <li>{row.plan.day} · {row.plan.start_time} · {row.plan.duration_minutes}′ · {row.plan.location||'—'}{row.plan.arrival_time?' · Προσέλευση '+row.plan.arrival_time:''}{row.plan.intensity?' · '+({low:'Χαμηλή',medium:'Μέτρια',high:'Υψηλή'}[row.plan.intensity]):''}{row.plan.themes?.length?' · '+row.plan.themes.join(', '):''} — {row.status==='new'?'Νέα':row.status==='existing'?'Υπάρχει':'Σύγκρουση'}</li>
      {:else}<li>Δεν υπάρχουν προπονήσεις με αυτό το φίλτρο.</li>{/each}</ul>
    </details>
    {#if conflicts.length}<p role="alert">Αλλάξτε τις ώρες ή τις ημερομηνίες που συγκρούονται και κάντε νέο έλεγχο.</p>{/if}
    {#if pending.length&&!conflicts.length&&(review==='all'||review==='new')&&!writing}
      <label><input type="checkbox" bind:checked={confirmed} disabled={busy}/> Επιβεβαιώνω τη δημιουργία {pending.length} ιδιωτικών πρόχειρων.</label>
      <button type="button" class="admin-primary" disabled={!confirmed||busy} onclick={()=>void save()}>Δημιουργία {pending.length} προπονήσεων</button>
      <p class="admin-muted">Οι καταχωρίσεις γίνονται διαδοχικά. Σε σφάλμα σταματούν και εμφανίζεται ο αριθμός επιβεβαιωμένων αποθηκεύσεων.</p>
    {/if}
  {/if}
</section>
{/if}
<style>
.series-header{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}
.training-series{display:grid;grid-template-columns:minmax(0,1fr);gap:12px;margin:12px 0;overflow-wrap:anywhere}
.series-filters{display:flex;flex-wrap:wrap;gap:8px}
.series-filters button{min-height:44px}
.series-filters [aria-pressed=true]{border-color:var(--admin-accent);color:var(--admin-accent)}
.batch{display:grid;gap:8px;padding:12px;background:var(--admin-soft);border-radius:var(--admin-radius)}
.batch:focus{outline:2px solid var(--admin-accent);outline-offset:3px;scroll-margin-block:6rem}
.batch p,.training-series h4{margin:0}
.training-series :is(input,textarea,select,label,button){min-width:0;max-width:100%}
.training-series summary{cursor:pointer;font-weight:700;min-height:44px}
.training-series fieldset{border:0;min-width:0;padding:0;display:grid;gap:12px}
.series-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:10px}
.series-grid label,.series-slots label{display:grid;gap:5px}
.series-wide{grid-column:1/-1}
.series-slots{display:grid;gap:6px}
.series-slots>div{display:flex;flex-wrap:wrap;align-items:end;gap:12px;padding:8px;border:1px solid var(--admin-line);border-radius:8px}
.series-slots>div>label:first-child{display:flex;align-items:center;min-width:120px}
.series-preview{max-height:300px;overflow:auto}
.series-exceptions{display:grid;gap:8px;padding:12px;border:1px solid var(--admin-line);border-radius:8px}
.series-exceptions h4,.series-exceptions p{margin:0}
.series-exception-picker,.series-exception-list li{display:flex;align-items:end;gap:10px;flex-wrap:wrap}
.series-exception-picker label{display:grid;gap:5px}
.series-exception-list{display:grid;gap:6px;list-style:none;padding:0;margin:0;max-height:200px;overflow:auto}
.series-exception-list li{justify-content:space-between;align-items:center}
</style>
