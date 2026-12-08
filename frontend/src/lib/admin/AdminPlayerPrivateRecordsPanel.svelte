<script lang="ts">
  import {browser} from '$app/env';
  import {onDestroy,untrack} from 'svelte';
  import {profileEditState,mayLeaveProfile,type ProfileEditState} from './player360-edit-guard.ts';
  import {buildEvaluationFields} from './player-evaluation-fields';
  import PlayerEvaluationFields from './PlayerEvaluationFields.svelte';
  import PlayerEvaluationReadout from './PlayerEvaluationReadout.svelte';
  import AdminHomepageBirthday from './AdminHomepageBirthday.svelte';
  import AdminPlayerBirthdayPreferences from './AdminPlayerBirthdayPreferences.svelte';
  import AdminPlayerDevelopmentGoals from './AdminPlayerDevelopmentGoals.svelte';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type ScoreSection='technical'|'tactical'|'physical'|'character';
  type Evaluation={id:string;revision:number;summary:string|null;notes:string|null;
    created_at:string;technical:Record<string,number>;tactical:Record<string,number>;
    physical:Record<string,number>;character:Record<string,number>;overall:Record<string,unknown>};
  type Document={id:string;document_type:string;title:string;
    expiry_date:string|null;status:string};
  let {owner,playerId,playerName,actorId,allowCreate,allowGoalManagement=false,section='all',onEditState,onExpired,onRevoked}:{
    owner:Owner;playerId:string;playerName:string;actorId:string;allowCreate:boolean;
    allowGoalManagement?:boolean;
    section?:'all'|'documents'|'development';
    onEditState:(state:ProfileEditState)=>void;onExpired:()=>void;onRevoked:()=>void;
  }=$props();

  let evaluations=$state<Evaluation[]>([]);
  let documents=$state<Document[]>([]);
  let loading=$state(false);
  let error=$state('');
  let generation=$state(0);
  let showCreate=$state(false);
  let summary=$state('');
  let notes=$state('');
  let scoreInputs=$state<Record<string,string>>({});
  let overallInputs=$state<Record<string,string>>({});
  let creating=$state(false);
  let showUpload=$state(false);
  let documentFiles=$state<FileList>();
  const documentFile=$derived(documentFiles?.item(0)??null);
  let documentType=$state('registration_form');
  let documentTitle=$state('');
  let issuedAt=$state('');
  let expiresAt=$state('');
  let uploadRequestId=$state('');
  let uploading=$state(false);
  let uploadError=$state('');
  let uploadNotice=$state('');
  const protectedTypes=[
    {id:'id_passport',label:'Ταυτότητα / Διαβατήριο'},
    {id:'birth_certificate',label:'Πιστοποιητικό γέννησης'},
    {id:'photo',label:'Φωτογραφία'},
    {id:'registration_form',label:'Αίτηση εγγραφής'},
    {id:'kop_registration',label:'Εγγραφή ΚΟΠ'},
    {id:'transfer_certificate',label:'Πιστοποιητικό μεταγραφής'},
    {id:'medical_cert',label:'Ιατρικό πιστοποιητικό'},
    {id:'vaccination_record',label:'Καρτέλα εμβολίων'},
    {id:'consent_form',label:'Γονική συγκατάθεση'},
    {id:'gdpr_consent',label:'Συγκατάθεση GDPR'},
    {id:'insurance',label:'Ασφάλιση'},
    {id:'school_confirmation',label:'Σχολική βεβαίωση'},
    {id:'image_rights',label:'Δικαιώματα εικόνας'},
    {id:'other',label:'Άλλο έγγραφο'}
  ] as const;
  let documentQuery=$state('');
  let documentFilter=$state<'all'|'registration'|'attention'>('all');
  const attentionStatuses=['expired','critical','warning'];
  const documentStatusLabels:Record<string,string>={no_expiry:'Χωρίς ημερομηνία λήξης',expired:'Έληξε',critical:'Άμεση ανανέωση',warning:'Λήγει σύντομα',notice:'Ειδοποίηση λήξης',watch:'Παρακολούθηση',valid:'Σε ισχύ'};
  const visibleDocuments=$derived(documents.filter(doc=>{
    const term=documentQuery.trim().toLocaleLowerCase('el-CY');
    const label=protectedTypes.find(type=>type.id===doc.document_type)?.label??doc.document_type;
    return (documentFilter==='all'||(documentFilter==='registration'&&doc.document_type==='registration_form')||
      (documentFilter==='attention'&&attentionStatuses.includes(doc.status)))&&
      (!term||[doc.title,label].some(value=>value.toLocaleLowerCase('el-CY').includes(term)));
  }).slice().sort((a,b)=>{
    const rank=(doc:Document)=>doc.document_type==='registration_form'?0:attentionStatuses.includes(doc.status)?1:2;
    return rank(a)-rank(b)||(a.expiry_date??'9999-12-31').localeCompare(b.expiry_date??'9999-12-31')||a.title.localeCompare(b.title,'el-CY');
  }));
  const requiresExpiry=(type:string)=>
    ['id_passport','kop_registration','medical_cert','insurance',
      'school_confirmation'].includes(type);
  function resetUploadRequest(){uploadRequestId='';uploadError='';uploadNotice='';}
  async function uploadDocument(){
    if(!browser||!allowCreate||!documentFile||uploading||loading)return;
    const chosenFile=documentFile;
    if(chosenFile.size<1||chosenFile.size>10485760||
       !documentTitle.trim()||documentTitle!==documentTitle.trim()||
       documentTitle.length>200||
       (requiresExpiry(documentType)&&!expiresAt)||
       (issuedAt&&expiresAt&&expiresAt<issuedAt)){
      uploadError='Ελέγξτε μέγεθος αρχείου (έως 10 MB), τίτλο και ημερομηνίες.';
      return;
    }
    if(!uploadRequestId)uploadRequestId=crypto.randomUUID();
    const expectedOwner=owner,expectedPlayer=playerId,expectedActor=actorId;
    const isCurrentUpload=()=>!disposed&&allowCreate&&owner===expectedOwner&&playerId===expectedPlayer&&actorId===expectedActor;
    const data=new FormData();
    data.set('request_id',uploadRequestId);
    data.set('document_type',documentType);
    data.set('title',documentTitle);
    if(issuedAt)data.set('issue_date',issuedAt);
    if(expiresAt)data.set('expiry_date',expiresAt);
    data.set('file',chosenFile);
    uploading=true;uploadError='';uploadNotice='';
    try{
      const response=await fetch('/api/admin/club/players/'+encodeURIComponent(expectedPlayer)+
        '/documents?'+new URLSearchParams({organization_id:expectedOwner}),{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'X-Lefteria-Admin':'1'},body:data
      });
      if(!isCurrentUpload())return;
      if(response.status===401){onExpired();return;}
      if(response.status===403){onRevoked();return;}
      if(!response.ok)throw new Error(response.status===503?
        'Η προστατευμένη αποθήκευση δεν έχει ενεργοποιηθεί.':
        'Το έγγραφο δεν καταχωρίστηκε.');
      const raw:unknown=await response.json();
      if(!isCurrentUpload())return;
      if(!raw||typeof raw!=='object'||Array.isArray(raw)||
        (raw as Record<string,unknown>).organization_id!==expectedOwner||
        (raw as Record<string,unknown>).player_id!==expectedPlayer||
        (raw as Record<string,unknown>).scan_status!=='quarantined'||
        typeof (raw as Record<string,unknown>).id!=='string')
        throw new Error('Μη επαληθευμένη αποθήκευση εγγράφου.');
      documentFiles=undefined;documentTitle='';issuedAt='';expiresAt='';
      uploadRequestId='';showUpload=false;generation++;
      uploadNotice='Το κρυπτογραφημένο αρχείο μπήκε σε καραντίνα και δεν είναι διαθέσιμο για λήψη.';
    }catch(e){if(isCurrentUpload())uploadError=e instanceof Error?e.message:'Αποτυχία αποθήκευσης.';}
    finally{if(isCurrentUpload())uploading=false;}
  }
  let createError=$state('');
  let createNotice=$state('');
  let requestId=$state('');
  const hasDraft=$derived(summary!=='' || notes!=='' ||
    Object.values(scoreInputs).some(value=>value!=='') ||
    Object.values(overallInputs).some(value=>value!==''));
  const editState=$derived(profileEditState(allowCreate,showCreate&&hasDraft,creating));
  $effect(()=>{const state=editState;untrack(()=>onEditState(state));});

  let disposed=false;
  onDestroy(()=>{disposed=true;});

  function changeDraft(){requestId='';createError='';createNotice='';}
  function clearEvaluation(){
    showCreate=false;summary='';notes='';scoreInputs={};overallInputs={};
    requestId='';createError='';
  }
  // The workspace confirms leaving a dirty evaluation before switching sections.
  $effect(()=>{if(section==='documents')clearEvaluation();});
  function closeEvaluation(){
    if(!mayLeaveProfile(editState,()=>window.confirm('Να απορριφθεί η μη αποθηκευμένη αξιολόγηση;')))return false;
    clearEvaluation();
    return true;
  }
  function toggleEvaluation(){
    if(showCreate){closeEvaluation();return;}
    showUpload=false;createNotice='';showCreate=true;
  }

  async function createEvaluation(){
    if(!browser||!allowCreate||!showCreate||creating||loading||!idValid(playerId))return;
    if(!summary.trim()||summary!==summary.trim()||summary.length>500||notes.length>4000){
      createError='Απαιτείται σύνοψη έως 500 χαρακτήρες χωρίς κενά στην αρχή ή στο τέλος.';return;
    }
    let fields:ReturnType<typeof buildEvaluationFields>;
    try{fields=buildEvaluationFields(scoreInputs,overallInputs);}
    catch(e){createError=e instanceof Error?e.message:'Ελέγξτε τα πεδία αξιολόγησης.';return;}
    if(!requestId)requestId=crypto.randomUUID();
    const expectedOwner=owner,expectedPlayer=playerId,expectedActor=actorId,expectedSection=section;
    const isCurrent=()=>!disposed&&allowCreate&&owner===expectedOwner&&playerId===expectedPlayer&&
      actorId===expectedActor&&section===expectedSection;
    const payload={request_id:requestId,summary,notes,...fields};
    creating=true;createError='';createNotice='';
    try{
      const response=await fetch('/api/admin/club/players/'+encodeURIComponent(expectedPlayer)+
        '/evaluations?'+new URLSearchParams({organization_id:expectedOwner}),{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(payload)
      });
      if(!isCurrent())return;
      if(response.status===401){onExpired();return;}
      if(response.status===403){onRevoked();return;}
      if(response.status===409)throw new Error('Υπάρχει σύγκρουση καταχώρισης. Ελέγξτε τα στοιχεία.');
      if(response.status===413||response.status===422)
        throw new Error('Ελέγξτε τις βαθμολογίες και το συνολικό μήκος των σχολίων πριν δοκιμάσετε ξανά.');
      if(!response.ok)throw new Error('Η αξιολόγηση δεν αποθηκεύτηκε.');
      const saved:unknown=await response.json();
      if(!isCurrent())return;
      if(!saved||typeof saved!=='object'||Array.isArray(saved))
        throw new Error('Μη επαληθευμένη αποθήκευση.');
      const receipt=saved as Record<string,unknown>;
      if(receipt.organization_id!==expectedOwner||receipt.player_id!==expectedPlayer||
        typeof receipt.id!=='string'||!/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(receipt.id)||
        !(receipt.replay===true||receipt.replay===false&&receipt.revision===1))
        throw new Error('Μη επαληθευμένη αποθήκευση.');
      clearEvaluation();generation++;
      createNotice='Η αξιολόγηση καταχωρίστηκε. Η λίστα ανανεώνεται.';
    }catch(e){if(isCurrent())createError=e instanceof Error?e.message:'Σφάλμα καταχώρισης.';}
    finally{if(isCurrent())creating=false;}
  }
  const sections:ScoreSection[]=['technical','tactical','physical','character'];
  const idValid=(id:string)=>id.length>0&&id.length<=128&&!/[\x00-\x1f\x7f]/.test(id);

  function verifiedList(value:unknown,type:'evaluations'|'documents',expectedOwner:Owner,expectedPlayer:string):value is Record<string,unknown> {
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const x=value as Record<string,unknown>;
    if(x.organization_id!==expectedOwner||x.player_id!==expectedPlayer||
      !Number.isSafeInteger(x.total)||!Array.isArray(x[type])||
      (x.total as number)!==x[type].length||x[type].length>(type==='documents'?100:200))return false;
    return x[type].every((entry:unknown)=>{
      if(!entry||typeof entry!=='object'||Array.isArray(entry))return false;
      const row=entry as Record<string,unknown>;
      if(typeof row.id!=='string'||!/^[0-9a-f-]{36}$/.test(row.id))return false;
      if(type==='documents')return typeof row.title==='string'&&row.title.length<=200&&
        typeof row.document_type==='string'&&row.document_type.length<=32&&
        (row.expiry_date===null||typeof row.expiry_date==='string')&&
        ['no_expiry','expired','critical','warning','notice','watch','valid'].includes(String(row.status));
      return typeof row.created_at==='string'&&
        Number.isInteger(row.revision)&&(row.revision as number)>0&&
        (row.summary===null||typeof row.summary==='string'&&row.summary.length<=500)&&
        (row.notes===null||typeof row.notes==='string'&&row.notes.length<=4000)&&
        sections.every(s=>row[s]!==null&&typeof row[s]==='object'&&!Array.isArray(row[s]))&&
        row.overall!==null&&typeof row.overall==='object'&&!Array.isArray(row.overall);
    });
  }
  $effect(()=>{
    const currentOwner=owner,currentPlayer=playerId,currentActor=actorId,currentSection=section;
    const resources:('evaluations'|'documents')[]=currentSection==='documents'?['documents']:currentSection==='development'?['evaluations']:['evaluations','documents'];
    void generation;
    evaluations=[];documents=[];loading=false;error='';
    if(!browser||!idValid(currentPlayer)||!currentActor)return;
    const controller=new AbortController();
    loading=true;
    void (async()=>{
      try{
        const query=new URLSearchParams({organization_id:currentOwner});
        const prefix='/api/admin/club/players/'+encodeURIComponent(currentPlayer);
        const responses=await Promise.all(resources.map(resource=>
          fetch(prefix+'/'+resource+'?'+query.toString(),{
            credentials:'same-origin',cache:'no-store',signal:controller.signal,
            headers:{Accept:'application/json'}
          })));
        if(controller.signal.aborted)return;
        if(responses.some(response=>response.status===401)){onExpired();return;}
        if(responses.some(response=>response.status===403)){onRevoked();return;}
        if(responses.some(response=>!response.ok))
          throw new Error('Οι ιδιωτικοί φάκελοι δεν είναι διαθέσιμοι.');
        const payloads:unknown[]=await Promise.all(responses.map(r=>r.json()));
        const verifiedPayloads:Record<string,unknown>[]=[];
        for(let i=0;i<resources.length;i++){
          const payload=payloads[i];
          if(!verifiedList(payload,resources[i],currentOwner,currentPlayer))
            throw new Error('Μη επαληθευμένη απόκριση ιδιωτικού φακέλου.');
          verifiedPayloads.push(payload);
        }
        if(!controller.signal.aborted&&owner===currentOwner&&playerId===currentPlayer&&actorId===currentActor&&section===currentSection){
          resources.forEach((resource,i)=>{
            if(resource==='evaluations')evaluations=verifiedPayloads[i].evaluations as Evaluation[];
            else documents=verifiedPayloads[i].documents as Document[];
          });
        }
      }catch{
        if(!controller.signal.aborted){
          evaluations=[];documents=[];error='Η προβολή ιδιωτικού φακέλου απέτυχε.';
        }
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return()=>controller.abort();
  });
</script>

<section class="private-player-card" aria-label={'Ιδιωτικός φάκελος '+playerName}
  data-testid="admin-player-private-records">
  <div class="private-player-card-heading">
    <h3>Ιδιωτικός φάκελος · {playerName}</h3>
    <button type="button" class="admin-secondary" onclick={()=>generation++} disabled={loading}>
      Ανανέωση
    </button>
  </div>
  <p class="admin-muted">{section==='documents'?'Προστατευμένα έγγραφα του αθλητή.':section==='development'?'Αξιολογήσεις, στόχοι και πορεία ανάπτυξης του αθλητή.':'Ιδιωτικές αξιολογήσεις και προστατευμένα έγγραφα του επιλεγμένου αθλητή.'}</p>
  <div class="private-player-card-sections" aria-label="Σύνοψη φακέλου">
    {#if section!=='development'}<div><h4>Έγγραφα</h4><p>{loading?'Φόρτωση…':error?'Μη διαθέσιμα':documents.length+' καταχωρίσεις'}</p></div>{/if}
    {#if section!=='documents'}<div><h4>Αξιολογήσεις</h4><p>{loading?'Φόρτωση…':error?'Μη διαθέσιμες':evaluations.length+' καταχωρίσεις'}</p></div>{/if}
  </div>
  {#if section!=='documents'}
  {#if allowCreate}
    <button type="button" class="admin-secondary" onclick={toggleEvaluation} disabled={creating||uploading}>
      {showCreate?'Κλείσιμο φόρμας':'Νέα αξιολόγηση'}
    </button>
    {#if showCreate}
      <form class="private-evaluation-form" data-testid="admin-evaluation-create"
        onsubmit={event=>{event.preventDefault();void createEvaluation();}}>
        <label>Σύνοψη
          <input required maxlength="500" disabled={creating} bind:value={summary} oninput={changeDraft}/>
        </label>
        <label>Σημειώσεις
          <textarea maxlength="4000" rows="3" disabled={creating} bind:value={notes} oninput={changeDraft}></textarea>
        </label>
        <PlayerEvaluationFields bind:scoreInputs bind:overallInputs disabled={creating} onchange={changeDraft}/>
        {#if createError}<p role="alert">{createError}</p>{/if}
        <button type="submit" class="admin-secondary" disabled={creating||loading}>
          {creating?'Καταχώριση…':'Αποθήκευση αξιολόγησης'}
        </button>
      </form>
    {/if}
  {/if}
  {#if createNotice}<p role="status">{createNotice}</p>{/if}
  {/if}
  {#if section!=='development'}
  {#if allowCreate}
    <button type="button" class="admin-secondary" disabled={uploading||creating}
      onclick={()=>{if(!showCreate||closeEvaluation())showUpload=!showUpload;}}>
      {showUpload?'Κλείσιμο μεταφόρτωσης':'Μεταφόρτωση προστατευμένου εγγράφου'}
    </button>
    {#if showUpload}
      <form class="private-evaluation-form" data-testid="admin-document-quarantine-form"
        onsubmit={e=>{e.preventDefault();void uploadDocument();}}>
        <p class="admin-muted">Τα αρχεία κρυπτογραφούνται και τίθενται σε καραντίνα. Δεν διατίθενται λήψεις χωρίς έλεγχο ασφαλείας.</p>
        <label>Τύπος
          <select bind:value={documentType} onchange={resetUploadRequest}>
            {#each protectedTypes as type}
              <option value={type.id}>{type.label}</option>
            {/each}
          </select>
        </label>
        <label>Τίτλος <input bind:value={documentTitle} oninput={resetUploadRequest}
          maxlength="200" required/></label>
        <label>Ημερομηνία έκδοσης
          <input type="date" bind:value={issuedAt} onchange={resetUploadRequest}/>
        </label>
        <label>Λήξη
          <input type="date" bind:value={expiresAt}
            required={requiresExpiry(documentType)} onchange={resetUploadRequest}/>
        </label>
        <label>Αρχείο (PDF, JPEG, PNG ή WebP, έως 10 MB)
          <input type="file" accept=".pdf,.jpg,.jpeg,.png,.webp"
            required bind:files={documentFiles} onchange={resetUploadRequest}/>
        </label>
        {#if uploadError}<p role="alert">{uploadError}</p>{/if}
        <button type="submit" class="admin-secondary" disabled={uploading}>
          {uploading?'Κρυπτογράφηση και αποθήκευση…':'Αποθήκευση σε καραντίνα'}
        </button>
      </form>
    {/if}
  {/if}
  {/if}
  {#if section!=='documents'}
  {#if allowGoalManagement}
    <AdminPlayerDevelopmentGoals {owner} {playerId} {playerName} {actorId}
      assessments={evaluations.map(e=>({id:e.id,summary:e.summary,created_at:e.created_at}))}
      {onExpired} {onRevoked}/>
  {/if}
  {/if}
  {#if section!=='documents'}{#key JSON.stringify([owner,playerId,actorId])}<AdminHomepageBirthday {owner} {playerId} {onExpired} {onRevoked}/>{/key}<AdminPlayerBirthdayPreferences {owner} {playerId} {playerName} {actorId} {onExpired} {onRevoked}/>{/if}
  {#if section!=='development' && uploadNotice}<p role="status">{uploadNotice}</p>{/if}
  {#if loading}<p role="status">Ανάκτηση προστατευμένων στοιχείων…</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if !loading&&!error}
    <div class="private-player-card-sections">
      {#if section!=='documents'}<div>
        <h4>Αξιολογήσεις ({evaluations.length})</h4>
        {#each evaluations as evaluation (evaluation.id)}
          <details id={'academy-evaluation-'+evaluation.id}>
            <summary>{evaluation.summary??'Αξιολόγηση'} · {new Date(evaluation.created_at).toLocaleDateString('el-CY')}</summary>
            {#if evaluation.notes}<p>{evaluation.notes}</p>{/if}
            <PlayerEvaluationReadout {evaluation}/>
          </details>
        {/each}
        {#if evaluations.length===0}<p>Δεν υπάρχουν αξιολογήσεις.</p>{/if}
      </div>{/if}
      {#if section!=='development'}<div>
        <h4>Έγγραφα ({documents.length})</h4>
        <div class="player-document-filters" data-testid="admin-player-document-filters">
          <label>Αναζήτηση εγγράφων <input type="search" bind:value={documentQuery} placeholder="Τίτλος ή τύπος"/></label>
          <div class="document-filter-buttons" role="group" aria-label="Φίλτρο εγγράφων">
            <button type="button" class="admin-secondary" aria-pressed={documentFilter==='all'} onclick={()=>documentFilter='all'}>Όλα ({documents.length})</button>
            <button type="button" class="admin-secondary" aria-pressed={documentFilter==='registration'} onclick={()=>documentFilter='registration'}>Εγγραφές ({documents.filter(doc=>doc.document_type==='registration_form').length})</button>
            <button type="button" class="admin-secondary" aria-pressed={documentFilter==='attention'} onclick={()=>documentFilter='attention'}>Χρειάζονται ανανέωση ({documents.filter(doc=>attentionStatuses.includes(doc.status)).length})</button>
          </div>
        </div>
        {#each visibleDocuments as doc (doc.id)}
          <article class="player-document-row">
            <div>
              <strong>{doc.title}</strong>
              <p>{protectedTypes.find(type=>type.id===doc.document_type)?.label??doc.document_type}</p>
              {#if doc.expiry_date}<small>Λήξη: {doc.expiry_date}</small>{/if}
            </div>
            <span class:document-attention={attentionStatuses.includes(doc.status)}>{documentStatusLabels[doc.status]??doc.status}</span>
          </article>
        {/each}
        {#if documents.length===0}<p>Δεν έχουν καταχωριστεί έγγραφα.</p>
        {:else if !visibleDocuments.length}<p>Δεν βρέθηκαν έγγραφα για αυτό το φίλτρο.</p>{/if}
        <p class="admin-muted">Προβάλλονται μόνο τα στοιχεία των εγγράφων. Δεν επιτρέπεται λήψη αρχείων από αυτή την οθόνη.</p>
      </div>{/if}
    </div>
  {/if}
</section>
<style>
  .private-player-card{grid-column:1/-1;display:grid;gap:10px;border:1px solid var(--admin-line);border-radius:12px;padding:16px;background:var(--admin-soft)}
  .private-player-card-heading{display:flex;justify-content:space-between;align-items:center;gap:12px}
  .private-player-card h3,.private-player-card h4{margin:0;color:var(--admin-accent)}
  .private-player-card p,.private-player-card summary{font-size:13px;overflow-wrap:anywhere}
  .private-player-card-sections{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:18px}
  .private-player-card details{padding:8px 0;border-bottom:1px solid var(--admin-line)}
  .private-evaluation-form{display:grid;gap:10px;padding:15px;border:1px solid var(--admin-line);border-radius:9px}
  .private-evaluation-form label{display:grid;gap:5px;font-size:13px}
  .private-evaluation-form input,.private-evaluation-form textarea,.private-evaluation-form select{padding:8px;color:white;background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:7px}
  .player-document-filters{display:grid;gap:8px;margin:12px 0}
  .player-document-filters label{display:grid;gap:5px}
  .player-document-filters input{min-width:0;width:100%;padding:8px;color:inherit;background:var(--admin-surface,var(--admin-surface));border:1px solid var(--admin-border,var(--admin-line));border-radius:8px}
  .document-filter-buttons{display:flex;flex-wrap:wrap;gap:6px}
  .document-filter-buttons button[aria-pressed=true]{border-color:var(--admin-accent,var(--admin-accent-border));color:var(--admin-accent,var(--admin-accent))}
  .player-document-row{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:8px;padding:12px 0;border-bottom:1px solid var(--admin-border,var(--admin-line));overflow-wrap:anywhere}
  .player-document-row p{margin:4px 0}
  .player-document-row>span{font-size:12px;color:var(--admin-muted,var(--admin-muted))}
  .player-document-row>span.document-attention{color:var(--admin-error,var(--admin-error-ink))}
</style>