<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import {onMount,getContext} from 'svelte';
  import {emptyMemberBrief,buildMemberBrief} from './training-member-brief.ts';
  import AdminDrillAnimation from './AdminDrillAnimation.svelte';
  import AdminDrillPreview from './AdminDrillPreview.svelte';
  import AdminInlineDrillCreate from './AdminInlineDrillCreate.svelte';
  import {sessionMinuteTimeline} from './session-presentation.ts';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {validDrillPage,drillCategories,drillAges,type Drill} from './central-academy-drills.ts';
  import {validTrainingDrillPlan,validTrainingDrillSequence,plannedMinutes,snapshotDrill,drillSelections,
    matchingTrainingDrillSave,completeTrainingSession,gameMinutes,drillRemainingSeconds,formatDrillTimer,validTrainingDelivery,matchingTrainingDeliverySave,validMemberTrainingSummary,matchingCompleteTrainingReview,type TrainingDrillSnapshot} from './academy-training-drills.ts';
  import type {TrainingPlanDraft} from './academy-training-plans.ts';
  import {methodologyHref,selectedMethodology,groupMethodologyAge,coachingMethod,inspectMethodologySequence} from './coaching-methodology.ts';
  let {plan,actor,groupName='',canWrite,reviewMode=false,deliveryMode=false,onSaved,onClose}:{plan:TrainingPlanDraft;actor:string;groupName?:string;canWrite:boolean;
    reviewMode?:boolean;deliveryMode?:boolean;onSaved:()=>void;onClose:()=>void}=$props();
  const canEdit=$derived(canWrite&&!reviewMode);
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const scope=()=>actor+':'+plan.group_id+':'+plan.id+':'+plan.version;
  let mounted=false;
  let inlineBusy=$state(false);
  let sequenceVersion=$state(0);
  let sequence=$state<TrainingDrillSnapshot[]>([]),catalogue=$state<Drill[]>([]);
  let loading=$state(true),catalogueLoading=$state(false),saving=$state(false),ready=$state(false);
  let error=$state(''),catalogueError=$state(''),search=$state(''),category=$state('all'),age=$state('any');
  let memberSummary=$state(''),reviewConfirmed=$state(false);
  let brief=$state(emptyMemberBrief());
  const generatedBrief=$derived(buildMemberBrief(brief,plan.start_time));
  function applyBrief(){if(generatedBrief&&!saving){memberSummary=generatedBrief;reviewConfirmed=false;}}
  let offset=$state(0),nextOffset=$state<number|null>(null);
  let planController:AbortController|null=null,catalogueController:AbortController|null=null;
  const categoryLabels:Record<string,string>={technical:'Τεχνική',tactical:'Τακτική',physical:'Φυσική κατάσταση',
    goalkeeping:'Τερματοφύλακες',warmup:'Προθέρμανση',game:'Παιχνίδι',recovery:'Αποκατάσταση',other:'Άλλο'};
  const total=$derived(plannedMinutes(sequence));
  const timeline=$derived(sessionMinuteTimeline(sequence));
  const gameTotal=$derived(gameMinutes(sequence));
  const savedMethodAge=$derived(selectedMethodology(plan.themes));
  const methodAge=$derived(savedMethodAge??groupMethodologyAge(groupName));
  const method=$derived(coachingMethod(methodAge));
  const methodCheck=$derived(methodAge?inspectMethodologySequence(methodAge,plan.duration_minutes,sequence):null);
  const valid=$derived(deliveryMode?completeTrainingSession(sequence,plan.duration_minutes):validTrainingDrillSequence(sequence,plan.duration_minutes));
  let timerIndex=$state(-1),remaining=$state(0),deadline=$state<number|null>(null),dirty=$state(false);
  let ticker:ReturnType<typeof setInterval>|null=null;
  let remainingMs=0;
  const timerDrill=$derived(sequence[timerIndex]);
  const running=$derived(deadline!==null);
  function stopTicker(){if(ticker!==null){clearInterval(ticker);ticker=null;}deadline=null;}
  function tick(){if(deadline===null)return;const now=Date.now();remainingMs=Math.max(0,deadline-now);remaining=drillRemainingSeconds(deadline,now);if(remaining===0)stopTicker();}
  function chooseTimer(index:number){if(!ready||saving||dirty||!valid||!deliveryMode||index<0||index>=sequence.length)return;stopTicker();timerIndex=index;remaining=sequence[index].duration_minutes*60;remainingMs=remaining*1000;}
  function startTimer(){if(!timerDrill||saving||inlineBusy||dirty||!valid||remainingMs<=0||running)return;deadline=Date.now()+remainingMs;ticker=setInterval(tick,200);}
  function pauseTimer(){tick();stopTicker();}
  function resetTimer(){if(timerDrill)chooseTimer(timerIndex);}
  function invalidateTimer(){dirty=true;stopTicker();timerIndex=-1;remaining=0;remainingMs=0;}
  const query=()=>new URLSearchParams({organization_id:'lefteria_fc_academy',group_id:plan.group_id});
  const base=()=>'/api/admin/academy/training/plans/'+encodeURIComponent(plan.id)+(deliveryMode?'/delivery':'/drills');
  function current(owner:string,signal?:AbortSignal){return mounted&&scope()===owner&&!signal?.aborted;}
  function rejectAccess(){stopTicker();timerIndex=-1;remaining=0;ready=false;sequence=[];catalogue=[];void auth.bootstrap();}
  async function loadPlan(){
    planController?.abort();const controller=new AbortController();planController=controller;
    const owner=scope();loading=true;ready=false;error='';sequence=[];stopTicker();timerIndex=-1;remaining=0;dirty=false;
    try{
      const params=query();params.set('version',String(plan.version));
      const response=await fetch(base()+'?'+params,{credentials:'same-origin',cache:'no-store',signal:controller.signal});
      if(!current(owner,controller.signal))return;
      if(response.status===401||response.status===403){rejectAccess();throw Error('Η πρόσβαση στο συγκεκριμένο τμήμα άλλαξε.');}
      if(response.status===409)throw Error('Η έκδοση άλλαξε. Κλείστε τον επεξεργαστή και ανανεώστε την προπόνηση.');
      if(!response.ok)throw Error('Δεν φορτώθηκαν οι ασκήσεις της προπόνησης.');
      const value:unknown=await response.json();
      if(!current(owner,controller.signal))return;
      if(deliveryMode){
        if(!validTrainingDelivery(value,plan))throw Error('Μη επαληθευμένο πλάνο ασκήσεων.');
        sequenceVersion=value.sequence_version;sequence=value.drills;
      }else{
        if(!validTrainingDrillPlan(value,plan,plan.version))throw Error('Μη επαληθευμένο πλάνο ασκήσεων.');
        sequence=value.drills;
      }
      ready=true;
      if(canEdit)void loadCatalogue(0);
    }catch(e){if(current(owner,controller.signal))error=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
    finally{if(current(owner,controller.signal))loading=false;}
  }
  async function loadCatalogue(page:number){
    if(!mounted||!canEdit||!ready||saving)return;
    catalogueController?.abort();const controller=new AbortController();catalogueController=controller;
    const owner=scope();catalogueLoading=true;catalogue=[];nextOffset=null;catalogueError='';
    try{
      const params=new URLSearchParams({search:search.trim(),category,age,status:'approved',offset:String(page)});
      const response=await fetch('/api/admin/academy/drills?'+params,{credentials:'same-origin',cache:'no-store',signal:controller.signal});
      if(!current(owner,controller.signal))return;
      if(response.status===401||response.status===403){rejectAccess();throw Error('Η πρόσβαση στη βιβλιοθήκη άλλαξε.');}
      if(!response.ok)throw Error('Η κεντρική βιβλιοθήκη δεν είναι διαθέσιμη.');
      const value:unknown=await response.json();
      if(!current(owner,controller.signal))return;
      if(!validDrillPage(value,'approved',page))throw Error('Μη επαληθευμένη βιβλιοθήκη.');
      catalogue=value.drills;nextOffset=value.next_offset;offset=page;
    }catch(e){if(current(owner,controller.signal))catalogueError=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
    finally{if(current(owner,controller.signal))catalogueLoading=false;}
  }
  function add(drill:Drill){
    if(!canEdit||!ready||saving||sequence.length>=24||sequence.some(r=>r.drill_id===drill.id))return;
    invalidateTimer();sequence=[...sequence,snapshotDrill(drill)];
  }
  function move(index:number,delta:number){
    if(!canEdit||saving||!ready)return;
    const target=index+delta;if(target<0||target>=sequence.length)return;
    const items=[...sequence];const item=items[index];if(!item)return;
    items.splice(index,1);items.splice(target,0,item);invalidateTimer();sequence=items;
  }
  function remove(id:string){if(canEdit&&ready&&!saving){invalidateTimer();sequence=sequence.filter(row=>row.drill_id!==id);}}
  function minutes(id:string,value:number){
    if(canEdit&&ready&&!saving){invalidateTimer();sequence=sequence.map(row=>row.drill_id===id?{...row,duration_minutes:value}:row);}
  }
  async function save(){
    if(!mounted||!canEdit||!ready||!valid||saving||running||inlineBusy)return;
    const owner=scope();const submitted=sequence.map(row=>({...row}));saving=true;error='';
    try{
      const response=await fetch(base()+'?'+query(),{method:'PUT',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json',Accept:'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(deliveryMode?{schedule_version:plan.version,expected_sequence_version:sequenceVersion,drills:drillSelections(submitted)}:{expected_version:plan.version,drills:drillSelections(submitted)})});
      if(!current(owner)||!canEdit)return;
      if(response.status===401||response.status===403){rejectAccess();throw Error('Η εξουσιοδότηση άλλαξε.');}
      if(response.status===409){ready=false;throw Error('Άλλαξε η προπόνηση ή η έκδοση άσκησης. Κλείστε και ανανεώστε.');}
      if(!response.ok)throw Error('Η νέα έκδοση δεν επιβεβαιώθηκε.');
      const value:unknown=await response.json();
      if(!current(owner)||!canEdit)return;
      if(!(deliveryMode?matchingTrainingDeliverySave(value,plan,sequenceVersion,submitted):matchingTrainingDrillSave(value,plan,submitted))){ready=false;throw Error('Η νέα έκδοση δεν επαληθεύτηκε. Κλείστε και ανανεώστε.');}
      if(deliveryMode){sequenceVersion+=1;dirty=false;error='';saving=false;chooseTimer(0);}else{ready=false;onSaved();}
    }catch(e){if(current(owner)){ready=false;error=e instanceof Error?e.message:'Η αποθήκευση δεν επιβεβαιώθηκε.';}}
    finally{if(current(owner))saving=false;}
  }
  async function approveComplete(){
    if(!mounted||!reviewMode||deliveryMode||!canWrite||!ready||!valid||!sequence.length||saving||!reviewConfirmed||!validMemberTrainingSummary(memberSummary))return;
    const owner=scope(),summary=memberSummary;
    reviewConfirmed=false;saving=true;error='';
    try{
      const response=await fetch(base()+'/approve?'+query(),{method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json',Accept:'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({expected_version:plan.version,member_summary:summary,confirm_human_review:true})});
      if(!current(owner)||!canWrite)return;
      if(response.status===401||response.status===403){rejectAccess();throw Error('Η εξουσιοδότηση άλλαξε.');}
      if(!response.ok)throw Error('Η έγκριση δεν επιβεβαιώθηκε. Κλείστε και ανανεώστε.');
      const value:unknown=await response.json();
      if(!current(owner)||!canWrite)return;
      if(!matchingCompleteTrainingReview(value,plan,summary))throw Error('Η απόκριση έγκρισης δεν επαληθεύτηκε.');
      ready=false;onSaved();
    }catch(e){if(current(owner)){ready=false;error=e instanceof Error?e.message:'Η έγκριση δεν επιβεβαιώθηκε.';}}
    finally{if(current(owner))saving=false;}
  }
  onMount(()=>{mounted=true;void loadPlan();return()=>{mounted=false;stopTicker();planController?.abort();catalogueController?.abort();};});
</script>

<section class="builder" aria-label="Σχεδιασμός ασκήσεων" data-testid="academy-training-drill-builder">
  <header class="builder-header"><div><p class="eyebrow">{reviewMode?'Πλήρης έλεγχος προπόνησης':'Σχεδιασμός προπόνησης'}</p><h3>{plan.title}</h3>
      <p><time datetime={plan.day+'T'+plan.start_time}>{plan.day} · {plan.start_time}</time> · {plan.duration_minutes}′{plan.location?' · '+plan.location:''}</p>
      <small>{deliveryMode?'Έκδοση προγράμματος':'Έκδοση'} {plan.version} {#if deliveryMode}· Σειρά {sequenceVersion}{/if}</small></div>
    <button type="button" disabled={saving||inlineBusy} onclick={onClose}>Κλείσιμο & ανανέωση</button></header>
  {#if error}<p class="error" role="alert">{error}</p>{/if}
  {#if loading}<p role="status">Φόρτωση επαληθευμένης έκδοσης…</p>
  {:else if ready}
    {#if method&&methodCheck}
      <section class="methodology-check" data-testid="training-methodology-check" aria-label="Έλεγχος προπονητικής μεθοδολογίας">
        <header><div><div class="admin-with-hint"><h4>{method.age} · {method.method}</h4>
          <ContextHint label="Ερώτηση και παρατήρηση για τον προπονητή" context={method.age}>
          <p>Ερώτηση: {method.question}</p><p>Παρατήρηση: {method.observe}</p>
        </ContextHint></div><small>{savedMethodAge?'Αποθηκευμένο πρότυπο':'Ενδεικτική πρόταση βάσει ονόματος τμήματος'}</small></div><a href={methodologyHref}>Οδηγός εφαρμογής</a></header>
        {#if method.duration}<p>Προτεινόμενη ροή: {method.duration[0]}′ αρχικό παιχνίδι · {method.duration[1]}′ εξάσκηση · {method.duration[2]}′ τελικό παιχνίδι.</p>{:else}<p>Προοδευτική εξάσκηση και αγωνιστική εφαρμογή· η διάρκεια ορίζεται βάσει του στόχου.</p>{/if}
        {#if methodCheck.matches}<p class="method-success" role="status">Η χρονική δομή και οι ηλικιακές ζώνες συμφωνούν με τον οδηγό.</p>
        {:else}<ul>{#each methodCheck.issues as issue}<li>{issue}</li>{/each}</ul>{/if}
        <small>Συμβουλευτικός έλεγχος, όχι πιστοποίηση ποιότητας ή αλλαγή των υφιστάμενων κανόνων έγκρισης. Επιβεβαιώστε τις ασκήσεις και την ασφάλεια με τον προπονητή.</small>
      </section>
    {:else}
      <p class="hint"><a href={methodologyHref}>Προπονητική μεθοδολογία</a> · Επιλέξτε το κατάλληλο ηλικιακό πρότυπο στις πληροφορίες του πρόχειρου.</p>
    {/if}
    <div class="session-budget" data-testid="training-session-budget">
      <div class="summary" class:over-budget={Number.isFinite(total)&&total>plan.duration_minutes}>
        <div><span class="eyebrow">Χρόνος προπόνησης</span><strong>{Number.isFinite(total)?total:'—'}′ <span>/ {plan.duration_minutes}′</span></strong></div>
        <span class="budget-remaining">{sequence.length} ασκήσεις · {Number.isFinite(total)?total>plan.duration_minutes?(total-plan.duration_minutes)+'′ επιπλέον':(plan.duration_minutes-total)+'′ διαθέσιμα':'Ελέγξτε τα λεπτά'}</span>
        <progress max={plan.duration_minutes} value={Number.isFinite(total)?Math.max(0,Math.min(plan.duration_minutes,total)):0} aria-label="Κατανομή διάρκειας προπόνησης"></progress>
      </div>
      {#if deliveryMode}
        <div class="game-quota" class:met={gameTotal>=20}><span class="eyebrow">Παιχνίδι</span><strong>{Number.isFinite(gameTotal)?gameTotal:'—'}′ <span>/ 20′ ελάχιστο</span></strong>
          <progress value={Number.isFinite(gameTotal)?Math.max(0,Math.min(gameTotal,20)):0} max="20" aria-label="Ελάχιστος χρόνος παιχνιδιού"></progress></div>
      {/if}
    </div>
    {#if deliveryMode}
      {#if !valid}<p class="error" role="alert">Το πλήρες πλάνο πρέπει να καλύπτει ακριβώς {plan.duration_minutes}′ και τουλάχιστον 20′ παιχνιδιού.</p>{/if}
      {#if valid&&dirty}<p class="hint">Αποθηκεύστε το πλήρες πλάνο για να ενεργοποιήσετε το χρονόμετρο.</p>{/if}
      {#if valid&&!dirty&&sequence.length}
        <section class="timer" aria-label="Χρονόμετρο εκτέλεσης άσκησης" data-testid="training-execution-timer">
          <h4>Χρονόμετρο άσκησης</h4>
          {#if timerDrill}
            <strong>{timerIndex+1}. {timerDrill.title}</strong>
            <output aria-label="Υπόλοιπος χρόνος" class="clock">{formatDrillTimer(remaining)}</output>
            {#if remaining===0}<p role="status">Ο χρόνος της άσκησης ολοκληρώθηκε.</p>{/if}
            <div class="actions">
              <button type="button" disabled={running||inlineBusy||remaining===0} onclick={startTimer}>Έναρξη / συνέχεια</button>
              <button type="button" disabled={!running} onclick={pauseTimer}>Παύση</button>
              <button type="button" onclick={resetTimer}>Επαναφορά</button>
              <button type="button" disabled={timerIndex+1>=sequence.length} onclick={()=>chooseTimer(timerIndex+1)}>Επόμενη άσκηση</button>
            </div>
          {:else}<button type="button" onclick={()=>chooseTimer(0)}>Επιλογή πρώτης άσκησης</button>{/if}
        </section>
      {/if}
    {:else if !valid}<p class="error" role="alert">Ελέγξτε τη διάρκεια κάθε άσκησης και το συνολικό χρόνο.</p>{/if}
    <div class="composer-workspace" class:with-library={canEdit}>
      <section class="session-sequence" aria-label="Ροή προπόνησης">
        <header class="section-heading"><h4>Ροή προπόνησης</h4><span class="hint">{sequence.length} / 24 ασκήσεις</span></header>
        {#if !sequence.length}<p class="sequence-empty">Δεν έχουν προστεθεί ασκήσεις.{canEdit?' Επιλέξτε από τη βιβλιοθήκη για να οργανώσετε το πλάνο.':''}</p>{/if}
        <ol class="sequence">
          {#each sequence as row,i (row.drill_id)}
            {@const range=timeline[i]}
            <li class:timer-selected={deliveryMode&&timerIndex===i}>
              <div class="sequence-heading">
                <span class="sequence-number" aria-hidden="true">{String(i+1).padStart(2,'0')}</span>
                <div><h5>{row.title}</h5><small>{categoryLabels[row.category]} · {row.age_band==='all'?'Κάθε ηλικία':row.age_band.toUpperCase()}</small></div>
                <span class="minute-range" data-testid="training-drill-minute-range" aria-label="Χρονική θέση στην προπόνηση">{range&&range.start!==null&&range.end!==null?range.start+'–'+range.end+'′':'—'}</span>
              </div>
              <div class="sequence-overview">
                <div class="sequence-preview"><AdminDrillPreview animation={row.animation} title={row.title} compact/></div>
                <div class="sequence-copy"><p>{row.objective}</p><small>Έκδοση άσκησης {row.drill_version}</small></div>
              </div>
              <div class="sequence-controls">
                {#if canEdit}
                  <label>Λεπτά<input type="number" min="1" max="120" value={row.duration_minutes}
                    disabled={saving} oninput={e=>minutes(row.drill_id,e.currentTarget.valueAsNumber)}/></label>
                  <div class="actions"><button type="button" aria-label={'Μετακίνηση πάνω: '+row.title} disabled={saving||i===0} onclick={()=>move(i,-1)}>↑</button>
                    <button type="button" aria-label={'Μετακίνηση κάτω: '+row.title} disabled={saving||i===sequence.length-1} onclick={()=>move(i,1)}>↓</button>
                    <button type="button" disabled={saving} onclick={()=>remove(row.drill_id)}>Αφαίρεση</button></div>
                {:else}<span class="duration">{row.duration_minutes}′</span>{/if}
                {#if deliveryMode&&valid&&!dirty}<button type="button" onclick={()=>chooseTimer(i)} disabled={running}>Χρονόμετρο {row.duration_minutes}′</button>{/if}
              </div>
              <details open={reviewMode}><summary>Στόχος & οδηγίες</summary><p>{row.objective}</p><p>{row.instructions}</p>{#if row.animation}<AdminDrillAnimation animation={row.animation} readonly/>{/if}</details>
            </li>
          {/each}
        </ol>
        {#if canEdit}
          <div class="session-save">
            <p class="hint">{deliveryMode?'Οι εγκεκριμένες ασκήσεις αποθηκεύονται άμεσα για χρήση του προπονητή. Δεν απαιτείται έγκριση και δεν αλλάζει το δημοσιευμένο πρόγραμμα.':'Η προαιρετική περίληψη για τα μέλη χρειάζεται ξεχωριστό ανθρώπινο έλεγχο.'}</p>
            <button type="button" class="save" disabled={saving||inlineBusy||!valid||running} onclick={()=>void save()}>{saving?'Αποθήκευση…':deliveryMode?'Αποθήκευση πλήρους πλάνου':'Αποθήκευση ιδιωτικής σειράς'}</button>
          </div>
        {/if}
      </section>
      {#if canEdit}
      <aside class="picker library-picker" aria-label="Επιλογή ασκήσεων από τη βιβλιοθήκη">
        <header class="section-heading"><h4>Βιβλιοθήκη ασκήσεων</h4><span class="hint">Εγκεκριμένες</span></header>
        <p class="hint">Κοινές ασκήσεις για όλες τις πόλεις και τοποθεσίες.</p>
        <AdminInlineDrillCreate {actor} disabled={saving||running||sequence.length>=24} onApproved={add} onBusy={value=>inlineBusy=value}/>
        <form class="filters" onsubmit={e=>{e.preventDefault();void loadCatalogue(0);}}>
          <label class="search-field">Αναζήτηση<input type="search" bind:value={search} maxlength="100" disabled={saving} placeholder="Τίτλος ή στόχος"/></label>
          <label>Κατηγορία<select bind:value={category} disabled={saving}><option value="all">Όλες</option>
            {#each drillCategories as c}<option value={c}>{categoryLabels[c]}</option>{/each}</select></label>
          <label>Ηλικία<select bind:value={age} disabled={saving}><option value="any">Όλες</option>
            {#each drillAges as a}<option value={a}>{a==='all'?'Κάθε ηλικία':a.toUpperCase()}</option>{/each}</select></label>
          <button type="submit" disabled={saving}>Αναζήτηση</button>
        </form>
        {#if catalogueError}<p role="alert" class="error">{catalogueError}</p>
        {:else if catalogueLoading}<p role="status">Φόρτωση βιβλιοθήκης…</p>
        {:else if !catalogue.length}<p class="hint">Δεν βρέθηκαν εγκεκριμένες ασκήσεις.</p>{/if}
        <ul class="catalogue">{#each catalogue as drill (drill.id)}
          {@const selected=sequence.some(r=>r.drill_id===drill.id)}
          <li class:selected>
            <div class="catalogue-preview"><AdminDrillPreview animation={drill.coaching_content?.animation} title={drill.title} compact/></div>
            <div class="catalogue-copy"><h5>{drill.title}</h5><small>{drill.duration_minutes}′ · {drill.age_band==='all'?'Κάθε ηλικία':drill.age_band.toUpperCase()}</small>
              <small>{categoryLabels[drill.category]}{drill.difficulty?' · '+({beginner:'Αρχάριοι',intermediate:'Μεσαίο επίπεδο',advanced:'Προχωρημένοι'}[drill.difficulty]):''}</small>
              <p>{drill.coaching_content?.summary||drill.objective}</p>
              <button type="button" disabled={saving||inlineBusy||sequence.length>=24||sequence.some(r=>r.drill_id===drill.id)}
                onclick={()=>add(drill)}>{selected?'Στο πλάνο':'Προσθήκη'}</button>
            </div>
          </li>
        {/each}</ul>
        <nav class="actions" aria-label="Σελίδες κεντρικής βιβλιοθήκης">
          <button type="button" disabled={saving||catalogueLoading||offset===0} onclick={()=>void loadCatalogue(Math.max(0,offset-30))}>Προηγούμενη</button>
          <button type="button" disabled={saving||catalogueLoading||nextOffset===null} onclick={()=>{if(nextOffset!==null)void loadCatalogue(nextOffset);}}>Επόμενη</button>
        </nav>
      </aside>
      {/if}
    </div>
    {#if reviewMode&&canWrite}
      <section class="picker" aria-label="Έλεγχος περιεχομένου και αποδεκτών">
        <h4>Έλεγχος ακριβούς έκδοσης {plan.version}</h4>
        <p>{plan.day} · {plan.start_time} · {plan.duration_minutes}′ · {plan.location||'Χωρίς τοποθεσία'}</p>
        <p>Ιδιωτικές σημειώσεις: {plan.notes||'—'}</p>
        <fieldset class="member-brief" disabled={saving} oninput={()=>reviewConfirmed=false}>
          <legend>Πληροφορίες προπόνησης για μέλη</legend>
          <label>Θέμα προπόνησης<input maxlength="120" bind:value={brief.theme}/></label>
          <label>Ένταση<select bind:value={brief.intensity}><option value="">Χωρίς επιλογή</option><option value="low">Χαμηλή</option><option value="moderate">Μέτρια</option><option value="high">Υψηλή</option></select></label>
          <label>Ώρα προσέλευσης<input type="time" max={plan.start_time.slice(0,5)} bind:value={brief.arrival}/></label>
          <label>Μαθησιακός στόχος<input maxlength="240" bind:value={brief.objective}/></label>
          <label>Εξοπλισμός<input maxlength="180" bind:value={brief.equipment}/></label>
          <label>Οδηγίες για αθλητές<input maxlength="240" bind:value={brief.players}/></label>
          <label>Οδηγίες για γονείς<input maxlength="240" bind:value={brief.parents}/></label>
          <button type="button" disabled={!generatedBrief||saving} onclick={applyBrief}>Χρήση στην περίληψη</button>
          <p class="hint">Συμπληρώστε τα σχετικά πεδία και μεταφέρετε τις πληροφορίες στην περίληψη προς έγκριση. Η ώρα προσέλευσης δεν μπορεί να είναι μετά την έναρξη.</p>
        </fieldset>
        <label>Περίληψη για γονείς και αθλητές
          <textarea rows="5" maxlength="1200" bind:value={memberSummary} disabled={saving}
            oninput={()=>reviewConfirmed=false} placeholder="Περιγράψτε με κατάλληλο τρόπο τις ασκήσεις και τους στόχους της προπόνησης."></textarea>
        </label>
        <p class="hint">Μόνο η εγκεκριμένη περίληψη και τα στοιχεία προγράμματος θα εμφανιστούν στο ημερολόγιο. Μην συμπεριλάβετε προσωπικά στοιχεία, ιδιωτικές σημειώσεις ή ευαίσθητο περιεχόμενο.</p>
        <label class="review"><input type="checkbox" bind:checked={reviewConfirmed} disabled={saving}/>
          Επιβεβαιώνω ότι εξέτασα όλες τις ασκήσεις, τη σειρά, τη διάρκεια, τις ιδιωτικές σημειώσεις και την ακριβή περίληψη για τα μέλη του τμήματος.</label>
        <button type="button" class="save" disabled={saving||!valid||!sequence.length||!reviewConfirmed||!validMemberTrainingSummary(memberSummary)}
          onclick={()=>void approveComplete()}>Έγκριση πλήρους έκδοσης {plan.version} · χωρίς δημοσίευση</button>
      </section>
    {/if}
  {/if}
</section>

<style>
  .methodology-check{display:grid;gap:8px;min-width:0;border:1px solid var(--admin-line);padding:12px;border-radius:8px}.methodology-check header{align-items:flex-start}.methodology-check ul{margin:0;padding-inline-start:18px;font-size:.85rem;line-height:1.55}.methodology-check .method-success{font-weight:700;color:var(--admin-text)}
  .builder{margin:16px 0;min-width:0;border-top:1px solid var(--admin-line);padding:20px 0;display:grid;gap:20px;color:var(--admin-text)}
  header,.actions{display:flex;align-items:center;flex-wrap:wrap;gap:10px;justify-content:space-between}
  .builder-header{align-items:flex-start}.builder-header>div{display:grid;gap:6px;min-width:0;flex:1 1 260px}
  h3,h4,h5,p{margin:0}h3{font-size:1.4rem;line-height:1.25;overflow-wrap:anywhere}h4{font-size:1rem}h5{font-size:.95rem;line-height:1.4;overflow-wrap:anywhere}
  p,.hint,small{font-size:.8rem;color:var(--admin-muted);line-height:1.5}small{display:block}
  .eyebrow{display:block;font-size:.7rem;letter-spacing:.07em;color:var(--admin-accent)}
  .session-budget{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:16px}
  .summary,.game-quota{display:grid;gap:8px;border-block:1px solid var(--admin-line);padding:16px 0;min-width:0}
  .summary>div{display:grid;gap:6px}.summary strong,.game-quota strong{font-size:1.7rem;line-height:1.1;font-variant-numeric:tabular-nums;color:var(--admin-accent)}
  .summary strong span,.game-quota strong span{font-size:.85rem;font-weight:400;color:var(--admin-muted)}
  .budget-remaining{font-size:.8rem;color:var(--admin-muted)}.summary.over-budget strong,.summary.over-budget .budget-remaining{color:var(--admin-error-ink)}
  .game-quota.met{border-bottom-color:var(--admin-accent-border)}
  progress{display:block;width:100%;height:7px;accent-color:var(--admin-accent)}
  .composer-workspace{display:grid;gap:24px;min-width:0;align-items:start}
  .composer-workspace.with-library{grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr))}
  .session-sequence{display:grid;gap:14px;min-width:0}.section-heading{min-height:32px;gap:8px}
  .sequence,.catalogue{list-style:none;margin:0;padding:0;display:grid;min-width:0}
  .sequence>li{display:grid;gap:12px;min-width:0;border-top:1px solid var(--admin-line);padding:16px 0}
  .sequence>li.timer-selected{border-top-color:var(--admin-accent-border)}
  .sequence-heading{display:grid;grid-template-columns:32px minmax(0,1fr) auto;gap:10px;align-items:start}
  .sequence-number{font-variant-numeric:tabular-nums;color:var(--admin-accent);font-weight:700;font-size:1.1rem;padding-top:1px}
  .sequence-heading small{margin-top:3px}.minute-range{color:var(--admin-accent);font-size:.8rem;font-variant-numeric:tabular-nums;white-space:nowrap;padding-top:3px}
  .sequence-overview{display:grid;grid-template-columns:130px minmax(0,1fr);gap:14px;align-items:start}
  .sequence-preview,.catalogue-preview{min-width:0}.sequence-copy{display:grid;gap:8px;min-width:0}.sequence-copy p{overflow-wrap:anywhere;white-space:pre-wrap}
  .sequence-controls{display:flex;gap:10px;align-items:end;justify-content:space-between;flex-wrap:wrap}.sequence-controls .actions{justify-content:flex-start;gap:6px}
  .duration{font-size:1rem;color:var(--admin-accent);font-variant-numeric:tabular-nums}
  .sequence-empty{border-block:1px dashed var(--admin-line);padding:24px 0;line-height:1.7}
  .session-save{display:grid;gap:12px;padding-top:16px;border-top:1px solid var(--admin-line)}.session-save button{justify-self:start}
  details{min-width:0}details p{white-space:pre-wrap;overflow-wrap:anywhere;margin-top:8px}summary{cursor:pointer;color:var(--admin-accent);font-size:.8rem;min-height:32px;align-content:center}
  label{display:grid;gap:5px;min-width:0;font-size:.8rem;color:var(--admin-text)}input,select,button,textarea{min-height:44px;min-width:0;max-width:100%;box-sizing:border-box;font:inherit;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:6px;padding:8px 10px}
  input[type=number]{width:76px}button{cursor:pointer;color:var(--admin-accent);border-color:var(--admin-line);overflow-wrap:anywhere}button:disabled{opacity:.5;cursor:not-allowed}
  .filters{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:10px;align-items:end}.search-field{grid-column:1/-1}.filters button{justify-self:start}
  .picker{display:grid;gap:14px;min-width:0}.library-picker{border-top:1px solid var(--admin-line);padding-top:16px}
  .catalogue>li{display:grid;grid-template-columns:104px minmax(0,1fr);gap:12px;align-items:start;border-top:1px solid var(--admin-line);padding:14px 0;min-width:0}
  .catalogue>li.selected{border-top-color:var(--admin-accent-border)}.catalogue-copy{display:grid;gap:5px;min-width:0}
  .catalogue-copy p{display:-webkit-box;-webkit-line-clamp:3;line-clamp:3;-webkit-box-orient:vertical;overflow:hidden;overflow-wrap:anywhere}
  .catalogue-copy button{justify-self:start;margin-top:4px}.catalogue>li.selected button{color:var(--admin-accent);opacity:1;background:var(--admin-tint)}
  .member-brief{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:10px;border:1px solid var(--admin-line);border-radius:6px;padding:12px;min-width:0}
  .member-brief .hint{grid-column:1/-1}.member-brief input,.member-brief select{width:100%;box-sizing:border-box}
  .review{display:flex;align-items:center;gap:8px}.review input{min-height:18px;accent-color:var(--admin-accent)}textarea{width:100%;resize:vertical}
  .save{background:var(--admin-tint);color:var(--admin-text);border-color:var(--admin-accent-border);font-weight:700}.error{color:var(--admin-error-ink)}
  button:focus-visible,input:focus-visible,select:focus-visible,textarea:focus-visible,summary:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:3px}
  .timer{border:1px solid var(--admin-line);border-radius:8px;padding:16px;display:grid;gap:10px}.timer .actions{justify-content:flex-start}.clock{font-size:2.5rem;font-variant-numeric:tabular-nums;color:var(--admin-accent)}
  @media(max-width:600px){.sequence-overview{grid-template-columns:96px minmax(0,1fr);gap:10px}.catalogue>li{grid-template-columns:96px minmax(0,1fr);gap:10px}.sequence-heading{grid-template-columns:26px minmax(0,1fr);gap:8px}.minute-range{grid-column:2;padding-top:0}.builder-header>button,.session-save button{width:100%}.session-budget{gap:0}}
</style>
