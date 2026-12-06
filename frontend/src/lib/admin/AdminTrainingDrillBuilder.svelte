<script lang="ts">
  import {onMount,getContext} from 'svelte';
  import {emptyMemberBrief,buildMemberBrief} from './training-member-brief.ts';
  import AdminDrillAnimation from './AdminDrillAnimation.svelte';
  import AdminInlineDrillCreate from './AdminInlineDrillCreate.svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {validDrillPage,drillCategories,drillAges,type Drill} from './central-academy-drills.ts';
  import {validTrainingDrillPlan,validTrainingDrillSequence,plannedMinutes,snapshotDrill,drillSelections,
    matchingTrainingDrillSave,completeTrainingSession,gameMinutes,drillRemainingSeconds,formatDrillTimer,validTrainingDelivery,matchingTrainingDeliverySave,validMemberTrainingSummary,matchingCompleteTrainingReview,type TrainingDrillSnapshot} from './academy-training-drills.ts';
  import type {TrainingPlanDraft} from './academy-training-plans.ts';
  let {plan,actor,canWrite,reviewMode=false,deliveryMode=false,onSaved,onClose}:{plan:TrainingPlanDraft;actor:string;canWrite:boolean;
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
  const gameTotal=$derived(gameMinutes(sequence));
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
  <header><div><h3>{reviewMode?'Πλήρης έλεγχος προπόνησης':'Ασκήσεις προπόνησης'}</h3><p>{plan.title} · {deliveryMode?'Έκδοση προγράμματος':'Έκδοση'} {plan.version} {#if deliveryMode}· Σειρά {sequenceVersion}{/if} · {plan.duration_minutes}′</p></div>
    <button type="button" disabled={saving||inlineBusy} onclick={onClose}>Κλείσιμο & ανανέωση</button></header>
  <p class="hint">Οι ασκήσεις προέρχονται από την κοινή βιβλιοθήκη όλων των πόλεων και τοποθεσιών.</p>
  {#if error}<p class="error" role="alert">{error}</p>{/if}
  {#if loading}<p role="status">Φόρτωση επαληθευμένης έκδοσης…</p>
  {:else if ready}
    <div class="summary">
      <strong>{total}′ / {plan.duration_minutes}′</strong>
      <span>{sequence.length} ασκήσεις · {Math.max(0,plan.duration_minutes-total)}′ διαθέσιμα</span>
      <progress max={plan.duration_minutes} value={Math.min(plan.duration_minutes,total)} aria-label="Κατανομή διάρκειας προπόνησης"></progress>
    </div>
    {#if deliveryMode}
      <div class="game-quota" class:met={gameTotal>=20}><strong>Παιχνίδι: {gameTotal}′ / 20′ ελάχιστο</strong>
        <progress value={Math.min(gameTotal,20)} max="20" aria-label="Ελάχιστος χρόνος παιχνιδιού"></progress></div>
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
    {#if !sequence.length}<p class="hint">Δεν έχουν προστεθεί ασκήσεις.</p>{/if}
    <ol class="sequence">
      {#each sequence as row,i (row.drill_id)}
        <li><div><strong>{i+1}. {row.title}</strong><small>{categoryLabels[row.category]} · {row.age_band.toUpperCase()} · έκδοση {row.drill_version}</small>
          {#if deliveryMode&&valid&&!dirty}<button type="button" onclick={()=>chooseTimer(i)} disabled={running}>Χρονόμετρο {row.duration_minutes}′</button>{/if}
          <details open={reviewMode}><summary>Στόχος & οδηγίες</summary><p>{row.objective}</p><p>{row.instructions}</p>{#if row.animation}<AdminDrillAnimation animation={row.animation} readonly/>{/if}</details></div>
          {#if canEdit}
            <label>Λεπτά<input type="number" min="1" max="120" value={row.duration_minutes}
              disabled={saving} oninput={e=>minutes(row.drill_id,e.currentTarget.valueAsNumber)}/></label>
            <div class="actions"><button type="button" aria-label={'Μετακίνηση πάνω: '+row.title} disabled={saving||i===0} onclick={()=>move(i,-1)}>↑</button>
              <button type="button" aria-label={'Μετακίνηση κάτω: '+row.title} disabled={saving||i===sequence.length-1} onclick={()=>move(i,1)}>↓</button>
              <button type="button" disabled={saving} onclick={()=>remove(row.drill_id)}>Αφαίρεση</button></div>
          {:else}<span>{row.duration_minutes}′</span>{/if}
        </li>
      {/each}
    </ol>
    {#if canEdit}
      <div class="picker">
        <h4>Επιλογή από την κεντρική βιβλιοθήκη</h4>
        <AdminInlineDrillCreate {actor} disabled={saving||running||sequence.length>=24} onApproved={add} onBusy={value=>inlineBusy=value}/>
        <form class="filters" onsubmit={e=>{e.preventDefault();void loadCatalogue(0);}}>
          <label>Αναζήτηση<input bind:value={search} maxlength="100" disabled={saving}/></label>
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
          <li><div><strong>{drill.title}</strong><small>{drill.duration_minutes}′ · {drill.age_band.toUpperCase()} · {categoryLabels[drill.category]}{drill.difficulty?' · '+({beginner:'Αρχάριοι',intermediate:'Μεσαίο επίπεδο',advanced:'Προχωρημένοι'}[drill.difficulty]):''}</small></div>
            <button type="button" disabled={saving||inlineBusy||sequence.length>=24||sequence.some(r=>r.drill_id===drill.id)}
              onclick={()=>add(drill)}>Προσθήκη</button></li>
        {/each}</ul>
        <nav class="actions" aria-label="Σελίδες κεντρικής βιβλιοθήκης">
          <button type="button" disabled={saving||catalogueLoading||offset===0} onclick={()=>void loadCatalogue(Math.max(0,offset-30))}>Προηγούμενη</button>
          <button type="button" disabled={saving||catalogueLoading||nextOffset===null} onclick={()=>{if(nextOffset!==null)void loadCatalogue(nextOffset);}}>Επόμενη</button>
        </nav>
      </div>
      <p class="hint">{deliveryMode?'Οι εγκεκριμένες ασκήσεις αποθηκεύονται άμεσα για χρήση του προπονητή. Δεν απαιτείται έγκριση και δεν αλλάζει το δημοσιευμένο πρόγραμμα.':'Η προαιρετική περίληψη για τα μέλη χρειάζεται ξεχωριστό ανθρώπινο έλεγχο.'}</p>
      <button type="button" class="save" disabled={saving||inlineBusy||!valid||running} onclick={()=>void save()}>{saving?'Αποθήκευση…':deliveryMode?'Αποθήκευση πλήρους πλάνου':'Αποθήκευση ιδιωτικής σειράς'}</button>
    {/if}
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
  .member-brief{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:10px;border:1px solid var(--admin-line);border-radius:6px;padding:12px;min-width:0}
  .member-brief .hint{grid-column:1/-1}
  .member-brief input,.member-brief select{width:100%;box-sizing:border-box}
  .builder{margin:16px 0;border:1px solid var(--admin-line);background:var(--admin-surface);border-radius:10px;padding:16px;display:grid;gap:12px}
  header,.summary,.actions{display:flex;align-items:center;flex-wrap:wrap;gap:10px;justify-content:space-between}
  h3,h4,p{margin:0}h3{font-size:1.05rem;color:var(--admin-accent)}h4{font-size:.95rem}
  p,.hint,small{font-size:.8rem;color:var(--admin-muted);line-height:1.5}small{display:block}
  .summary{border:1px solid var(--admin-line);padding:10px;border-radius:6px;color:var(--admin-accent)}
  progress{width:100%;height:8px;accent-color:var(--admin-accent)}
  ol,ul{list-style:none;margin:0;padding:0;display:grid;gap:8px}
  li{display:flex;align-items:start;flex-wrap:wrap;gap:10px;justify-content:space-between;border:1px solid var(--admin-line);padding:10px;border-radius:6px}
  li>div:first-child{flex:1;min-width:min(100%,160px)}
  details{margin-top:6px}details p{white-space:pre-wrap;overflow-wrap:anywhere}summary{cursor:pointer;color:var(--admin-accent);font-size:.8rem}
  label{display:grid;gap:4px;font-size:.8rem;color:var(--admin-text)}input,select,button,textarea{min-height:42px;box-sizing:border-box;font:inherit;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:6px;padding:7px}
  input[type=number]{width:76px}button{cursor:pointer;color:var(--admin-accent);border-color:var(--admin-line)}button:disabled{opacity:.5;cursor:not-allowed}
  .filters{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr));gap:8px;align-items:end}
  .review{display:flex;align-items:center;gap:8px}.review input{min-height:18px;accent-color:var(--admin-accent)}textarea{width:100%;resize:vertical}
  .picker{display:grid;gap:10px}.save{background:var(--admin-tint);color:white}.error{color:var(--admin-error-ink)}
  button:focus-visible,input:focus-visible,select:focus-visible,textarea:focus-visible,summary:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:3px}
.game-quota,.timer{border:1px solid var(--admin-line);border-radius:8px;padding:1rem;display:grid;gap:.65rem}.game-quota.met{border-color:var(--admin-accent-border)}.clock{font-size:2.5rem;font-variant-numeric:tabular-nums;color:var(--admin-accent)}.timer button{min-height:44px}
</style>
