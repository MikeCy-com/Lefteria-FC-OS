<script lang="ts">
  import {onMount} from 'svelte';
  import AdminTrainingAgePolicy from './AdminTrainingAgePolicy.svelte';
  import AdminFanSubscriptionAge from './AdminFanSubscriptionAge.svelte';
  import AdminTrainingLessonBand from './AdminTrainingLessonBand.svelte';
  import AdminTrainingCurriculum from './AdminTrainingCurriculum.svelte';
  import AdminTrainingEducationalRelease from './AdminTrainingEducationalRelease.svelte';
  import AdminTrainingStaffRelease from './AdminTrainingStaffRelease.svelte';
  import AdminTrainingCohortQueue from './AdminTrainingCohortQueue.svelte';
  import AdminTrainingCohortRelease from './AdminTrainingCohortRelease.svelte';
  import AdminTrainingCohortSchedule from './AdminTrainingCohortSchedule.svelte';
  const endpoint='/api/admin/hub/training-reviews';
  const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  type Result=Record<string,unknown>;
  let enabled=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let mode=$state<'fan'|'legacy'>('fan'),role=$state<'player'|'fan'>('player');
  let identity=$state(''),policy=$state<number|undefined>(1),band=$state('U10');
  let method=$state('in_person_document'),caseReference=$state(''),attested=$state(false);
  let adultReview=$state(false);
  let result=$state<Result|null>(null);
  let generation=0;
  let loadedKey=$state('');
  let lookupKind=$state<'phone'|'roster'>('phone'),lookupValue=$state('');
  let selectedName=$state('');
  const lookupRole=$derived(mode==='fan'?'fan':role);
  const lookupValid=$derived(lookupKind==='roster'&&lookupRole==='player'
    ? lookupValue.trim().length>0&&lookupValue.trim().length<=128
    : /^[1-9][0-9]{7,14}$/.test(lookupValue.trim()));
  const key=$derived([mode,mode==='fan'?'fan':role,identity.trim(),mode==='fan'?policy:''].join('|'));
  const current=$derived(result!==null&&loadedKey===key);
  const targetValid=$derived(uuid.test(identity.trim())&&
    (mode==='legacy'||(typeof policy==='number'&&Number.isInteger(policy)&&policy>0)));
  const caseValid=$derived(uuid.test(caseReference.trim())&&caseReference.trim()!=='00000000-0000-0000-0000-000000000000');
  const canVerify=$derived(enabled&&current&&targetValid&&caseValid&&attested&&
    (mode==='fan'?result?.status==='not_reviewed':result?.status==='snapshot'&&result.has_history===true));
  function clear(){
    result=null;loadedKey='';attested=false;caseReference='';notice='';error='';adultReview=false;
  }
  async function request(body:Record<string,unknown>):Promise<Result>{
    const response=await fetch(endpoint,{method:'POST',credentials:'same-origin',cache:'no-store',
      headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)});
    if(response.status===409&&body.operation==='unit_approve'&&(await response.json()).code==='repeat_lesson')
      throw new Error('repeat_lesson');
    if(!response.ok)throw new Error(response.status===409?'Τα δεδομένα άλλαξαν. Φορτώστε ξανά τον φάκελο.':
      response.status===503?'Η λειτουργία δεν έχει ενεργοποιηθεί.':'Δεν επιβεβαιώθηκε η εξουσιοδότηση ή ο φάκελος.');
    const data:unknown=await response.json();
    if(!data||typeof data!=='object'||Array.isArray(data)||typeof (data as Result).status!=='string')throw new Error();
    return data as Result;
  }
  async function availability(){
    const id=++generation;busy=true;error='';
    try{
      const data=await request({operation:'availability'});
      if(id!==generation)return;
      if(data.status!=='available'&&data.status!=='disabled')throw new Error();
      enabled=data.status==='available';
    }catch{if(id===generation){enabled=false;error='Δεν επιβεβαιώθηκε η διαθεσιμότητα.';}}
    finally{if(id===generation)busy=false;}
  }
  onMount(()=>{void availability();return()=>{generation++;};});
  const base=()=>({identity_id:identity.trim(),role:mode==='fan'?'fan':role,
    ...(mode==='fan'?{policy_version:policy}:{})});
  function resetSubjectForLookup(){clear();identity='';selectedName='';}
  function resetSubject(){
    clear();identity='';selectedName='';lookupValue='';lookupKind='phone';
  }
  async function selectLearner(){
    if(!enabled||busy||!lookupValid)return;
    const id=++generation,requestedRole=lookupRole;
    clear();identity='';selectedName='';busy=true;
    try{
      const data=await request({operation:'select_learner',role:requestedRole,
        lookup_kind:lookupKind,lookup_value:lookupValue.trim()});
      if(id!==generation||lookupRole!==requestedRole)return;
      if(data.status==='not_found'){
        error='Δεν βρέθηκε επιλέξιμος λογαριασμός για τα συγκεκριμένα στοιχεία.';return;
      }
      if(data.status!=='selected'||data.role!==requestedRole||
        typeof data.identity_id!=='string'||!uuid.test(data.identity_id)||
        (requestedRole==='player'?(typeof data.academy_player_id!=='string'||!data.academy_player_id):data.academy_player_id!==null)||
        (data.display_name!==null&&typeof data.display_name!=='string')||
        (data.current_policy_version!==null&&(typeof data.current_policy_version!=='number'||
          !Number.isInteger(data.current_policy_version)||data.current_policy_version<1))||
        typeof data.fan_policy_enabled!=='boolean')throw new Error();
      identity=data.identity_id;selectedName=typeof data.display_name==='string'?data.display_name:'';
      if(mode==='fan'){
        policy=typeof data.current_policy_version==='number'?data.current_policy_version:undefined;
        if(!data.fan_policy_enabled)notice='Δεν υπάρχει ενεργή πολιτική νέας εγγραφής συνδρομητών.';
      }
      lookupValue='';
    }catch(e){if(id===generation)error=e instanceof Error&&e.message?e.message:'Η επιλογή δεν επιβεβαιώθηκε.';}
    finally{if(id===generation)busy=false;}
  }
  async function load(){
    if(!enabled||busy||!targetValid)return;
    const id=++generation,source=key;busy=true;clear();
    try{
      const data=await request({operation:mode==='fan'?'fan_read':'legacy_read',...base()});
      if(id!==generation||source!==key)return;
      if(mode==='fan'){
        if(!['not_reviewed','reviewed','revoked','expired'].includes(String(data.status)))throw new Error();
        if(data.status!=='not_reviewed'&&data.policy_version!==policy)throw new Error();
      }else if(data.status!=='snapshot'||data.source_identity_id!==identity.trim().toLowerCase()||
        data.source_role!==role||typeof data.has_history!=='boolean'||
        typeof data.fingerprint!=='string'||!/^[a-f0-9]{64}$/.test(data.fingerprint)||
        (role==='player'?(typeof data.academy_player_id!=='string'||!data.academy_player_id):data.academy_player_id!==null)||
        typeof data.lesson_count!=='number'||typeof data.attempt_count!=='number')throw new Error();
      result=data;loadedKey=source;
    }catch(e){if(id===generation)error=e instanceof Error&&e.message?e.message:'Αποτυχία ασφαλούς φόρτωσης.';}
    finally{if(id===generation)busy=false;}
  }
  async function submit(revoke=false){
    if(busy||!current||!caseValid||!targetValid||!enabled||
      (revoke?mode!=='fan'||!['reviewed','expired'].includes(String(result?.status)):!canVerify))return;
    if(!window.confirm(revoke?'Ανάκληση του συγκεκριμένου ελέγχου; Το ιστορικό παραμένει.':'Επιβεβαιώνετε τον ανεξάρτητο ανθρώπινο έλεγχο αυτού του φακέλου;'))return;
    const id=++generation,source=key;busy=true;error='';notice='';
    const prior=result;
    try{
      const body={...base(),case_reference:caseReference.trim(),operation:revoke?'fan_revoke':mode==='fan'?(adultReview?'fan_verify_adult':'fan_verify'):'legacy_verify',
        ...(!revoke?(mode==='fan'?{age_band:adultReview?'U18':band,proof_method:adultReview?'in_person_document':method,attested:true}:
          {expected_player_id:prior?.academy_player_id,fingerprint:prior?.fingerprint,attested:true}):{})};
      const data=await request(body);
      if(id!==generation||source!==key)return;
      if(data.status!==(revoke?'revoked':'reviewed'))throw new Error();
      result=null;loadedKey='';attested=false;caseReference='';
      notice=revoke?'Η έγκριση ανακλήθηκε.':'Ο έλεγχος καταχωρίστηκε. Δεν ενεργοποιήθηκε αυτόματα εγγραφή.';
    }catch(e){if(id===generation){result=null;loadedKey='';attested=false;
      error=e instanceof Error&&e.message?e.message:'Ο έλεγχος δεν επιβεβαιώθηκε.';}}
    finally{if(id===generation)busy=false;}
  }
</script>

<section class="review-panel" data-testid="training-hub-admin-reviews">
  <h2>Training Hub · Έλεγχοι πρόσβασης</h2>
  <AdminTrainingEducationalRelease/>
  <AdminTrainingStaffRelease/>
  <AdminTrainingCohortRelease/>
  <AdminTrainingCohortSchedule/>
  <AdminTrainingCohortQueue/>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if !enabled}
    <p>Η διαχείριση επαληθεύσεων παραμένει κλειστή μέχρι την έγκριση της πολιτικής προστασίας παιδιών.</p>
    <button type="button" disabled={busy} onclick={()=>void availability()}>Έλεγχος διαθεσιμότητας</button>
  {:else}
    <AdminFanSubscriptionAge/>
    <AdminTrainingAgePolicy {request} onChanged={resetSubject}/>
    <AdminTrainingLessonBand {request}/>
    <AdminTrainingCurriculum {request}/>
    <p>Για τον έλεγχο κηδεμονίας ή παλαιού ιστορικού καταχωρίστε μόνο την αναφορά του ελεγμένου φακέλου.</p>
    <fieldset disabled={busy}>
      <legend>Επιλογή φακέλου</legend>
      <label>Είδος ελέγχου<select bind:value={mode} onchange={resetSubject}><option value="fan">Συνδρομητής · κηδεμόνας</option><option value="legacy">Παλαιό ιστορικό εκπαίδευσης</option></select></label>
      {#if mode==='legacy'}<label>Ρόλος<select bind:value={role} onchange={resetSubject}><option value="player">Αθλητής</option><option value="fan">Συνδρομητής</option></select></label>{/if}
      {#if lookupRole==='player'}
        <label>Αναζήτηση με<select bind:value={lookupKind} onchange={()=>{lookupValue='';resetSubjectForLookup();}}><option value="phone">Πλήρες τηλέφωνο</option><option value="roster">Κωδικός αθλητή CRM</option></select></label>
      {/if}
      <label>{lookupKind==='roster'?'Κωδικός αθλητή CRM':'Τηλέφωνο με κωδικό χώρας, χωρίς +'}
        <input bind:value={lookupValue} oninput={resetSubjectForLookup} maxlength={lookupKind==='roster'?128:15} inputmode={lookupKind==='roster'?'text':'tel'} autocomplete="off"/>
      </label>
      <button type="button" disabled={!lookupValid||busy} onclick={()=>void selectLearner()}>Εύρεση λογαριασμού</button>
      {#if selectedName}<p role="status">Επιλεγμένος λογαριασμός: <strong>{selectedName}</strong></p>{/if}
      <label>Αναγνωριστικό λογαριασμού (UUID)<input bind:value={identity} oninput={()=>{clear();selectedName='';}} maxlength="36" autocomplete="off"/></label>
      {#if mode==='fan'}<label>Έκδοση πολιτικής<input type="number" min="1" step="1" bind:value={policy} oninput={clear}/></label>{/if}
      <button type="button" disabled={!targetValid||busy} onclick={()=>void load()}>Φόρτωση φακέλου</button>
    </fieldset>
    {#if current&&result}
      <p role="status">Κατάσταση: {result.status==='not_reviewed'?'Προς έλεγχο':result.status==='reviewed'?'Επαληθευμένο':result.status==='revoked'?'Ανακλήθηκε':result.status==='expired'?'Έληξε':'Ιστορικό προς έλεγχο'}</p>
      {#if mode==='legacy'}
        <p>Μαθήματα: {result.lesson_count} · Αξιολογήσεις: {result.attempt_count}</p>
        {#if result.academy_player_id}<p>Αναγνωριστικό αθλητή: {result.academy_player_id}</p>{/if}
        <p>Παλαιά έναρξη μαθημάτων: {result.lesson_started_at??'—'} · Παλαιά έναρξη κουίζ: {result.quiz_started_at??'—'}</p>
        <p>Οι βαθμοί και οι ημερομηνίες παραμένουν στα αρχικά αρχεία.</p>
      {:else if result.status==='reviewed'}
        <p>Ηλικιακή κατηγορία: {result.age_band} · Ισχύει έως: {result.valid_until}</p>
        <p>Είδος επαλήθευσης: {result.authorization_kind==='reviewed_adult'?'Ενήλικος':result.authorization_kind==='reviewed_learner'?'Παίκτης 18 ετών (μόνο εκπαίδευση)':'Κηδεμόνας'}</p>
      {/if}
      {#if (mode==='fan'&&['not_reviewed','reviewed','expired'].includes(String(result.status)))||(mode==='legacy'&&result.has_history===true)}
        <fieldset disabled={busy}>
          <legend>Ανεξάρτητη επαλήθευση</legend>
          <label>Αναφορά ελεγμένου φακέλου (UUID)<input bind:value={caseReference} oninput={()=>attested=false} maxlength="36" autocomplete="off"/></label>
          {#if mode==='fan'&&result.status==='not_reviewed'}
            <label>Είδος επαλήθευσης<select bind:value={adultReview} onchange={()=>attested=false}><option value={false}>Επαληθευμένος κηδεμόνας</option><option value={true}>Ενήλικος (18+)</option></select></label>
            {#if adultReview}<p>Απαιτείται προσωπικός έλεγχος πρωτότυπου εγγράφου που αποδεικνύει ηλικία 18+ και αντιστοιχεί στον συγκεκριμένο συνδρομητή. Η έγκριση κοινοποίησης ενηλίκων πρέπει να είναι ενεργή. Μην καταχωρίζετε το έγγραφο ή ημερομηνία γέννησης.</p>{:else}
            <label>Ηλικιακή κατηγορία<select bind:value={band} onchange={()=>attested=false}>{#each ['U6','U8','U10','U12','U14','U16','U18'] as age}<option value={age}>{age}</option>{/each}</select></label>
            <label>Μέθοδος<select bind:value={method} onchange={()=>attested=false}><option value="in_person_document">Προσωπικός έλεγχος εγγράφου</option><option value="court_guardianship_order">Δικαστική απόφαση κηδεμονίας</option></select></label>
            {/if}
          {/if}
          {#if mode==='fan'&&['reviewed','expired'].includes(String(result.status))}
            <button type="button" disabled={!caseValid||busy} onclick={()=>void submit(true)}>Ανάκληση έγκρισης</button>
          {:else}
            <label class="attest"><input type="checkbox" bind:checked={attested}/> {adultReview&&mode==='fan'?'Επιβεβαιώνω με προσωπικό έλεγχο ότι ο συγκεκριμένος συνδρομητής είναι ενήλικος (18+) και το πρωτότυπο έγγραφο αντιστοιχεί στον λογαριασμό του.':'Επιβεβαιώνω ότι έλεγξα ανεξάρτητα τα πρωτότυπα στοιχεία και την ακριβή αντιστοίχιση του φακέλου.'}</label>
            <button type="button" disabled={!canVerify||busy} onclick={()=>void submit()}>Καταχώριση έγκρισης</button>
          {/if}
        </fieldset>
      {/if}
    {/if}
  {/if}
</section>
<style>
  .review-panel{border:1px solid var(--admin-border,var(--admin-line));padding:16px;margin-block:16px;min-width:0}
  h2{margin:0 0 12px;font-size:20px}p{line-height:1.55;overflow-wrap:anywhere}
  fieldset{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:12px;border:0;padding:8px 0;margin:0;min-width:0}
  legend{font-weight:700}label{display:grid;gap:6px;min-width:0;font-size:14px}
  input,select,button{box-sizing:border-box;min-width:0;min-height:44px;font:inherit;padding:9px;border:1px solid var(--admin-border);background:var(--admin-surface,var(--admin-surface));color:inherit}
  button{font-weight:700;cursor:pointer}button:disabled{opacity:.5;cursor:default}
  .attest{grid-column:1/-1;display:flex;align-items:center;gap:10px}.attest input{width:20px;flex-shrink:0}
</style>
