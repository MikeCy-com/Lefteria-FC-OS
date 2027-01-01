<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import ZevEngineeringCyclePanel from './ZevEngineeringCyclePanel.svelte';
  import {cycleSelection,type CycleSelection} from './zev-engineering-cycle.ts';
  import {engineeringBoard,engineeringInspection,engineeringStates,mainCommitLink,pullLink,checkLink,checksSummary,engineeringTriage,engineeringSourceLink,engineeringSourceCommand,engineeringSourceExcerpt,engineeringSourceReadable,
    engineeringDiagnosticCommand,engineeringDiagnostic,engineeringJobLink,engineeringRepairFindings,engineeringRepairAllowed,engineeringRepairCommand,engineeringRepairDraft,engineeringPatchBundle,
    type EngineeringBoard,type EngineeringInspection,type EngineeringCommand,type EngineeringPull,type EngineeringFailure,type EngineeringSourceExcerpt,type EngineeringDiagnostic,type EngineeringRepairDraft} from './zev-engineering.ts';

  let {auth}:{auth:AdminAuthController}=$props();
  let board=$state.raw<EngineeringBoard|null>(null),selected=$state.raw<EngineeringInspection|null>(null);
  let pending=$state.raw<EngineeringCommand|null>(null);
  let selectedCycle=$state.raw<CycleSelection|null>(null);
  function selectForQueue(result:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number){
    selectedCycle=cycleSelection(result,pull,failure,index,crypto.randomUUID());
    if(selectedCycle)document.getElementById('zev-cycle-panel')?.scrollIntoView({block:'start'});
  }
  let busy=$state(false),notice=$state(''),error=$state('');
  let active:AbortController|undefined,sourceRequest:AbortController|undefined;
  let source=$state.raw<EngineeringSourceExcerpt|null>(null),sourceBusy=$state(false),sourceError=$state('');
  let sourceKey=$state('');
  let diagnosticRequest:AbortController|undefined;
  let diagnostic=$state.raw<EngineeringDiagnostic|null>(null),diagnosticBusy=$state(false),diagnosticError=$state(''),diagnosticKey=$state('');
  function clearDiagnostic(){
    diagnosticRequest?.abort();diagnosticRequest=undefined;diagnostic=null;diagnosticBusy=false;diagnosticError='';diagnosticKey='';
  }
  let repairRequest:AbortController|undefined;
  let repairDraft=$state.raw<EngineeringRepairDraft|null>(null),repairBusy=$state(false),repairError=$state(''),repairKey=$state(''),repairConsent=$state(false);
  function clearRepair(){
    repairRequest?.abort();repairRequest=undefined;repairDraft=null;repairBusy=false;repairError='';repairKey='';repairConsent=false;
  }
  function reviewRepair(result:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number){
    if(!board?.repair_enabled||busy||sourceBusy||diagnosticBusy||repairBusy||document.hidden)return;
    clearRepair();
    repairKey=result.id+':'+pull.number+':'+failure.check_id+':'+index;
  }
  async function draftRepair(result:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number){
    const command=engineeringRepairCommand(result,pull,failure,index,repairConsent);
    const location=failure.locations?.[index];
    if(!board?.repair_enabled||busy||sourceBusy||diagnosticBusy||repairBusy||!command||!location||document.hidden||
      repairKey!==result.id+':'+pull.number+':'+failure.check_id+':'+index)return;
    repairConsent=false;repairError='';repairDraft=null;
    const c=new AbortController();repairRequest=c;repairBusy=true;
    const live=()=>repairRequest===c&&!c.signal.aborted&&!document.hidden;
    try{
      const api=createApiClient({baseUrl:window.location.origin});
      const r=await api.POST('/api/admin/zev/engineering/repair',{
        credentials:'same-origin',cache:'no-store',redirect:'error',
        headers:{'X-Lefteria-Admin':'1','X-ZEV-Repair-Provider':board.repair_provider??'openai'},
        signal:AbortSignal.any([c.signal,AbortSignal.timeout(board.repair_provider==='local'?125000:28000)]),body:command});
      if(!live())return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      const verified=r.response.ok?engineeringRepairDraft(r.data,pull.head_sha,failure,location):null;
      if(!verified){repairError='Δεν επιβεβαιώθηκε κατάλληλη πρόταση ή εξαντλήθηκε το όριο. Δεν έγινε καμία αλλαγή.';return;}
      repairDraft=verified;
    }catch{if(live())repairError='Η πρόταση δεν είναι διαθέσιμη. Δεν έγινε καμία αλλαγή.';}
    finally{if(repairRequest===c){repairRequest=undefined;repairBusy=false;}}
  }
  function exportPatch(result:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number){
    const location=failure.locations?.[index];
    if(!board?.repair_enabled||!location||!repairDraft||busy||repairBusy||document.hidden||
      repairKey!==result.id+':'+pull.number+':'+failure.check_id+':'+index)return;
    const bundle=engineeringPatchBundle(repairDraft,pull.head_sha,failure,location);
    if(!bundle)return;
    let url:string|undefined;
    try{
      url=URL.createObjectURL(new Blob([JSON.stringify(bundle,null,2)+'\n'],{type:'application/json'}));
      const link=document.createElement('a');
      link.href=url;link.download='zev-repair-'+bundle.head_sha.slice(0,12)+'-'+bundle.check_id+'.json';
      document.body.append(link);
      try{link.click();}finally{link.remove();}
    }catch{repairError='Δεν ήταν δυνατή η εξαγωγή του αρχείου.';}
    finally{if(url){const objectUrl=url;window.setTimeout(()=>URL.revokeObjectURL(objectUrl),1000);}}
  }
  function clearPreviews(){clearSource();clearDiagnostic();clearRepair();selectedCycle=null;}
  async function diagnose(result:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,aiReview=false){
    const command=engineeringDiagnosticCommand(result,pull,failure,aiReview);
    if(!board?.diagnostics_enabled||(aiReview&&!board.ai_review_enabled)||busy||sourceBusy||diagnosticBusy||repairBusy||!command||document.hidden)return;
    clearDiagnostic();diagnosticKey=result.id+':'+pull.number+':'+failure.check_id;
    const c=new AbortController();diagnosticRequest=c;diagnosticBusy=true;
    const live=()=>diagnosticRequest===c&&!c.signal.aborted&&!document.hidden;
    try{
      const api=createApiClient({baseUrl:window.location.origin});
      const r=await api.POST('/api/admin/zev/engineering/diagnose',{
        credentials:'same-origin',cache:'no-store',redirect:'error',headers:{'X-Lefteria-Admin':'1'},
        signal:AbortSignal.any([c.signal,AbortSignal.timeout(aiReview?24000:15000)]),body:command});
      if(!live())return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      const verified=r.response.ok?engineeringDiagnostic(r.data,pull.head_sha,failure):null;
      if(!verified){diagnosticError='Δεν επιβεβαιώθηκε το GitHub Actions job ή εξαντλήθηκε το όριο ανάγνωσης.';return;}
      diagnostic=verified;
    }catch{if(live())diagnosticError='Η διάγνωση CI δεν είναι διαθέσιμη.';}
    finally{if(diagnosticRequest===c){diagnosticRequest=undefined;diagnosticBusy=false;}}
  }
  function clearSource(){
    sourceRequest?.abort();sourceRequest=undefined;source=null;sourceBusy=false;sourceError='';sourceKey='';
  }
  async function preview(result:EngineeringInspection,pull:EngineeringPull,failure:EngineeringFailure,index:number){
    const command=engineeringSourceCommand(result,pull,failure,index);
    const location=failure.locations?.[index];
    if(!board?.source_enabled||busy||sourceBusy||diagnosticBusy||repairBusy||!command||!location||document.hidden)return;
    clearSource();sourceKey=result.id+':'+pull.number+':'+failure.check_id+':'+index;
    const c=new AbortController();sourceRequest=c;sourceBusy=true;
    const live=()=>sourceRequest===c&&!c.signal.aborted&&!document.hidden;
    try{
      const api=createApiClient({baseUrl:window.location.origin});
      const r=await api.POST('/api/admin/zev/engineering/source',{
        credentials:'same-origin',cache:'no-store',redirect:'error',headers:{'X-Lefteria-Admin':'1'},
        signal:AbortSignal.any([c.signal,AbortSignal.timeout(15000)]),body:command});
      if(!live())return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      const verified=r.response.ok?engineeringSourceExcerpt(r.data,pull.head_sha,location):null;
      if(!verified){sourceError='Το απόσπασμα δεν επιβεβαιώθηκε ή εξαντλήθηκε το όριο ανάγνωσης.';return;}
      source=verified;
    }catch{if(live())sourceError='Το απόσπασμα δεν είναι διαθέσιμο.';}
    finally{if(sourceRequest===c){sourceRequest=undefined;sourceBusy=false;}}
  }
  const dates=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const status=(value:string)=>engineeringStates[value as keyof typeof engineeringStates]??'Μη επιβεβαιωμένη κατάσταση';
  function deny(code:number){
    clearPreviews();board=null;selected=null;pending=null;notice='';error='Η πρόσβαση στο Engineering Engine χρειάζεται επαλήθευση.';
    if(code===401)auth.invalidateSession();else void auth.bootstrap();
  }
  async function sync(action:'read'|'inspect'='read'){
    if(busy||action==='inspect'&&(!board?.enabled||board.total>=1000&&!pending))return;
    clearPreviews();
    if(action==='inspect'&&!pending)pending={request_id:crypto.randomUUID()};
    const c=new AbortController();active=c;busy=true;notice='';error='';
    const live=()=>active===c&&!c.signal.aborted;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([c.signal,AbortSignal.timeout(30000)])};
    let committed=false;
    try{
      if(action==='inspect'&&pending){
        const command=pending;
        const r=await api.POST('/api/admin/zev/engineering/inspect',{...options,headers:{'X-Lefteria-Admin':'1'},body:command});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        if(r.response.status===409||r.response.status===422){
          pending=null;error='Το αίτημα δεν έγινε δεκτό. Έλεγξε τη ρύθμιση ή τα ημερήσια όρια.';return;
        }
        const result=r.response.ok?engineeringInspection(r.data):null;
        if(!result||result.id!==command.request_id)throw Error();
        selected=result;pending=null;committed=true;
        notice=result.state==='completed'?'Η επιθεώρηση GitHub καταγράφηκε.':
          result.state==='failed'?'Δεν επιβεβαιώθηκαν τα στοιχεία του repository.':
          'Η κράτηση βρέθηκε, αλλά δεν επιβεβαιώθηκε το αποτέλεσμα. Το ίδιο αίτημα δεν θα αποσταλεί ξανά.';
      }
      const r=await api.GET('/api/admin/zev/engineering',options);
      if(!live())return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      const next=r.response.ok?engineeringBoard(r.data):null;
      if(!next)throw Error();
      board=next;
      if(pending){
        const recovered=next.inspections.find(i=>i.id===pending?.request_id);
        if(recovered){selected=recovered;pending=null;notice='Η προηγούμενη επιθεώρηση βρέθηκε στο ιστορικό.';}
      }
      if(selected)selected=next.inspections.find(i=>i.id===selected?.id)??null;
      else if(next.inspections.length)selected=next.inspections[0];
    }catch{
      if(!live())return;
      board=null;selected=null;
      error=committed?'Η επιθεώρηση καταγράφηκε, αλλά το ιστορικό δεν ανανεώθηκε.':
        action==='inspect'?'Το αποτέλεσμα δεν επιβεβαιώθηκε. Ανανέωσε το ιστορικό πριν επαναλάβεις το ίδιο αίτημα.':
        'Δεν επιβεβαιώθηκε το ιστορικό επιθεώρησης.';
    }finally{if(active===c){active=undefined;busy=false;}}
  }
  onMount(()=>{
    const visibility=()=>{if(document.hidden)clearPreviews();};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',clearPreviews);
    void sync();
    return()=>{document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',clearPreviews);
      clearPreviews();active?.abort();active=undefined;};
  });
</script>

<section class="admin-panel engineering" aria-labelledby="zev-engineering-title" aria-busy={busy} data-testid="zev-engineering-panel">
  <header class="heading"><div><p class="eyebrow">ZEV ENGINEERING ENGINE</p><h2 id="zev-engineering-title">Επιθεώρηση GitHub</h2>
    <p>MikeCy-com/Lefteria-FC-OS · Κοινό repository για ΛΕΥΤΕΡΙΑ FC OS, PlayerX και FootVers.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void sync()}>Ανανέωση</button>
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if board}
    <ZevEngineeringCyclePanel {auth} selection={selectedCycle} onClear={()=>selectedCycle=null}/>
    <div class="summary">
      <strong>{board.enabled?'GitHub adapter ρυθμισμένος στον host':'GitHub adapter απενεργοποιημένος στον host'}</strong>
      <small>{board.total} καταγεγραμμένες επιθεωρήσεις του λογαριασμού σου</small>
      <small>{board.source_enabled?'Ενεργή περιορισμένη προεπισκόπηση κώδικα':'Προεπισκόπηση κώδικα απενεργοποιημένη στον host'}</small>
      <small>{board.diagnostics_enabled?'Ενεργή διάγνωση GitHub Actions':'Διάγνωση GitHub Actions απενεργοποιημένη στον host'}</small>
      <small>{board.ai_review_enabled?'Προαιρετική οικονομική αξιολόγηση AI διαθέσιμη':'Τοπική αξιολόγηση χωρίς κλήση AI'}</small>
      <small>{board.repair_enabled?'Διαθέσιμες προτάσεις κώδικα AI με ρητή συγκατάθεση':'Προτάσεις κώδικα AI απενεργοποιημένες'}</small>
      <p>Μόνο ανάγνωση: commit του main, έως 5 παλαιότερα ανοικτά PRs προς main και έως 20 checks ανά ακριβές head SHA.</p>
      <div class="actions">
        <button class="admin-primary" type="button" disabled={busy||!board.enabled||board.total>=1000&&!pending} onclick={()=>void sync('inspect')}>
          {pending?'Επανάληψη ίδιου αιτήματος':'Επιθεώρηση repository'}
        </button>
        {#if pending}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>{pending=null;}}>Νέο αίτημα</button>{/if}
      </div>
    </div>
    {#snippet reportCard(result:EngineeringInspection)}
      <article class="result">
        <header class="heading"><div><h3>{status(result.state)}</h3><small>{dates.format(new Date(result.requested_at))} · Κύπρος</small></div></header>
        {#if result.state==='completed'&&result.main_sha}
          <div class="commit"><small>Παρατηρημένο main commit</small><a href={mainCommitLink(result.main_sha)??undefined} target="_blank" rel="noopener noreferrer"><code>{result.main_sha}</code></a></div>
          <p>Επιστράφηκαν {result.pulls.length} παλαιότερα ανοικτά PRs προς main{result.pulls.length===5?' (περιορισμένη πρώτη σελίδα)':''}.</p>
          {#each result.pulls as pull (pull.number)}
            {@const assessment=engineeringTriage(pull)}
            {@const failures=pull.checks?.failure_details??[]}
            <div class="pull">
              <strong>#{pull.number} · {pull.title}</strong>
              <small>{pull.draft?'Προσχέδιο':'Ανοικτό'} · Δημιουργία {dates.format(new Date(pull.created_at))}</small>
              <code>{pull.head_sha.slice(0,12)}</code>
              {#if pull.checks}
                <div class="counts" aria-label="Παρατηρημένοι έλεγχοι">
                  <div><small>Επιτυχία</small><strong>{pull.checks.success}</strong></div>
                  <div><small>Αποτυχία</small><strong>{pull.checks.failure}</strong></div>
                  <div><small>Εκκρεμή</small><strong>{pull.checks.pending}</strong></div>
                  <div><small>Λοιπά</small><strong>{pull.checks.other}</strong></div>
                </div>
              {/if}
              <p>{checksSummary(pull.checks)}</p>
              <div class="triage" data-kind={assessment.kind}>
                <strong>{assessment.label}</strong>
                <p>{assessment.next}</p>
                <small>Πρόταση βάσει της καταγεγραμμένης επιθεώρησης, όχι αυτόματη ενέργεια.</small>
              </div>
              {#if failures.length}
                <details class="diagnostics">
                  <summary>Στοιχεία αποτυχημένων checks ({failures.length})</summary>
                  {#each failures as failure (failure.check_id)}
                    <div class="diagnostic">
                      <strong>{failure.name??'Check χωρίς επιβεβαιωμένο όνομα'}</strong>
                      <small>#{failure.check_id} · {failure.conclusion}</small>
                      {#if board?.diagnostics_enabled}
                        <button type="button" class="admin-secondary" disabled={busy||sourceBusy||diagnosticBusy||repairBusy}
                          onclick={()=>void diagnose(result,pull,failure)}>Διάγνωση CI</button>
                        {#if board.ai_review_enabled}
                          <button type="button" class="admin-secondary" disabled={busy||sourceBusy||diagnosticBusy||repairBusy}
                            onclick={()=>void diagnose(result,pull,failure,true)}>Διάγνωση + προτεραιότητα AI</button>
                          <small>Προαιρετική κλήση οικονομικού μοντέλου μόνο με αναγνωρισμένους κωδικούς. Δεν αποστέλλονται κώδικας ή logs.</small>
                        {/if}
                        {#if diagnosticKey===result.id+':'+pull.number+':'+failure.check_id}
                          {#if diagnosticBusy}<p role="status">Επαλήθευση job και βημάτων…</p>{/if}
                          {#if diagnosticError}<p class="admin-error" role="alert">{diagnosticError}</p>{/if}
                          {#if diagnostic}
                            <div class="source-preview">
                              <strong>{diagnostic.job_name??'Επιβεβαιωμένο GitHub Actions job'}</strong>
                              <small>Commit {diagnostic.head_sha.slice(0,12)} · Job #{diagnostic.job_id}</small>
                              <a href={engineeringJobLink(diagnostic.run_id,diagnostic.job_id)??undefined} target="_blank" rel="noopener noreferrer">Άνοιγμα πλήρων logs στο GitHub</a>
                              {#if diagnostic.failed_steps.length}
                                <strong>Αποτυχημένα βήματα</strong>
                                {#each diagnostic.failed_steps as step (step.number)}
                                  <small>{step.number}. {step.name??'Βήμα χωρίς επιβεβαιωμένο όνομα'} · {step.conclusion}</small>
                                {/each}
                                {#if diagnostic.steps_truncated}<small>Εμφανίζονται έως 10 βήματα.</small>{/if}
                              {:else}<p>Δεν καταγράφηκε συγκεκριμένο αποτυχημένο βήμα.</p>{/if}
                              {#if diagnostic.error_codes===null}<p>Δεν επιβεβαιώθηκαν κωδικοί από τα annotations.</p>
                              {:else if diagnostic.error_codes.length}
                                <strong>Κωδικοί από τα annotations</strong>
                                <div class="error-codes">{#each diagnostic.error_codes as code}<code>{code}</code>{/each}</div>
                                {#if diagnostic.analysis_mode==='ai_prioritized'}
                                  <p>AI · Προτεινόμενη πρώτη διερεύνηση: <strong>{diagnostic.priority_code}</strong>. Δεν αποτελεί επιβεβαίωση αιτίας.</p>
                                {:else if diagnostic.analysis_mode==='ai_inconclusive'}
                                  <p>AI · Δεν υπάρχουν επαρκή στοιχεία για ασφαλή προτεραιοποίηση.</p>
                                {:else if diagnostic.analysis_mode==='ai_unavailable'}
                                  <p>AI · Δεν επιβεβαιώθηκε αποτέλεσμα ή έφτασε το όριο. Χρησιμοποιούνται οι τοπικοί κανόνες.</p>
                                {:else}<p>Τοπικοί κανόνες · Χωρίς κλήση AI.</p>{/if}
                                <strong>Πιθανές αιτίες και σχέδιο επαλήθευσης</strong>
                                {#each engineeringRepairFindings(diagnostic) as finding (finding.code)}
                                  <div class="repair-finding">
                                    <strong>{finding.code}{finding.prioritized?' · Πρώτη διερεύνηση':''}</strong>
                                    <p>{finding.cause}</p>
                                    <dl>
                                      <dt>Έλεγχος</dt><dd>{finding.inspect}</dd>
                                      <dt>Προτεινόμενη προσέγγιση</dt><dd>{finding.change}</dd>
                                      <dt>Επαλήθευση</dt><dd>{finding.verify}</dd>
                                    </dl>
                                  </div>
                                {/each}
                              {:else}<p>Δεν βρέθηκε αναγνωρισμένος κωδικός στα περιορισμένα annotations.</p>{/if}
                              <small>Διαγνωστικές ενδείξεις, όχι επιβεβαιωμένη αιτία. Τα πλήρη logs παραμένουν στο GitHub.</small>
                              <button type="button" class="admin-secondary" onclick={clearDiagnostic}>Κλείσιμο διάγνωσης</button>
                            </div>
                          {/if}
                        {/if}
                      {/if}
                      {#if failure.locations===null}
                        <p>Δεν επιβεβαιώθηκαν θέσεις στον κώδικα για αυτό το check.</p>
                      {:else if !failure.locations.length}
                        <p>Δεν βρέθηκαν έγκυρες σχετικές θέσεις στην περιορισμένη απάντηση.</p>
                      {:else}
                        {#each failure.locations as location,index}
                          <div class="source-location">
                            <a href={engineeringSourceLink(pull.head_sha,location)??undefined} target="_blank" rel="noopener noreferrer">
                              <code>{location.path}:{location.start_line}{location.end_line!==location.start_line?'–'+location.end_line:''}</code>
                            </a>
                            <small>{location.level}</small>
                            {#if board?.repair_enabled&&failure.conclusion==='failure'&&engineeringRepairAllowed(location)}
                              <button type="button" class="admin-secondary" disabled={busy||sourceBusy||diagnosticBusy||repairBusy}
                                onclick={()=>selectForQueue(result,pull,failure,index)}>Επιλογή για ουρά Engineering</button>
                              <button type="button" class="admin-secondary" disabled={busy||sourceBusy||diagnosticBusy||repairBusy}
                                onclick={()=>reviewRepair(result,pull,failure,index)}>Πρόταση διόρθωσης AI</button>
                              {#if repairKey===result.id+':'+pull.number+':'+failure.check_id+':'+index}
                                <div class="source-preview">
                                  {#if repairBusy}<p role="status">Επαλήθευση κώδικα και δημιουργία πρότασης…</p>
                                  {:else if repairDraft}
                                    <strong>{repairDraft.state==='proposal'?'Μη δοκιμασμένη πρόταση':'Ανεπαρκές πλαίσιο για πρόταση'}</strong>
                                    <small>Commit {repairDraft.head_sha.slice(0,12)} · Γραμμή {repairDraft.start_line} · {repairDraft.error_codes.join(', ')}</small>
                                    <p>{repairDraft.reason}</p>
                                    {#if repairDraft.state==='proposal'}
                                      <strong>Υπάρχων κώδικας</strong>
                                      <pre tabindex="0" aria-label="Υπάρχων κώδικας">{repairDraft.original_lines.join('\n')}</pre>
                                      <strong>Προτεινόμενος κώδικας</strong>
                                      <pre tabindex="0" aria-label="Προτεινόμενος κώδικας">{repairDraft.replacement_lines.join('\n')}</pre>
                                      <p>Το αρχείο εξαγωγής περιέχει ιδιωτικό κώδικα και το ακριβές commit. Χρησιμοποίησέ το μόνο σε έμπιστο απομονωμένο περιβάλλον. Δεν αποτελεί έγκριση εφαρμογής ή release.</p>
                                      {#if repairError}<p class="admin-error" role="alert">{repairError}</p>{/if}
                                      <button type="button" class="admin-secondary" disabled={busy||repairBusy}
                                        onclick={()=>exportPatch(result,pull,failure,index)}>Εξαγωγή πακέτου patch (JSON)</button>
                                    {/if}
                                    <small>Δεν εφαρμόστηκε καμία αλλαγή και δεν εκτελέστηκαν tests. Απαιτείται έλεγχος σε απομονωμένο branch.</small>
                                  {:else}
                                    {#if repairError}<p class="admin-error" role="alert">{repairError}</p>{/if}
                                    <p>Θα σταλούν στο {board.repair_provider==='local'?'τοπικό μοντέλο Ollama του VPS':'μοντέλο OpenAI'} έως 31 γραμμές του ιδιωτικού κώδικα, οι κωδικοί σφαλμάτων και η επιλεγμένη περιοχή αλλαγής. Δεν στέλνονται πλήρη logs ή διαπιστευτήρια. Ο αυτόματος έλεγχος ευαίσθητων δεδομένων δεν είναι απόλυτος.</p>
                                    <label class="repair-consent"><input type="checkbox" bind:checked={repairConsent}/> Επιτρέπω την αποστολή αυτού του αποσπάσματος στο μοντέλο.</label>
                                    <button type="button" class="admin-secondary" disabled={!repairConsent||busy||sourceBusy||diagnosticBusy}
                                      onclick={()=>void draftRepair(result,pull,failure,index)}>Δημιουργία προσχεδίου</button>
                                  {/if}
                                  <button type="button" class="admin-secondary" onclick={clearRepair}>Κλείσιμο πρότασης</button>
                                </div>
                              {/if}
                            {/if}
                            {#if board?.source_enabled&&engineeringSourceReadable(location.path)}
                              <button type="button" class="admin-secondary" disabled={busy||sourceBusy||diagnosticBusy||repairBusy}
                                onclick={()=>void preview(result,pull,failure,index)}>Προεπισκόπηση κώδικα</button>
                              {#if sourceKey===result.id+':'+pull.number+':'+failure.check_id+':'+index}
                                {#if sourceBusy}<p role="status">Ανάγνωση συγκεκριμένου commit…</p>{/if}
                                {#if sourceError}<p class="admin-error" role="alert">{sourceError}</p>{/if}
                                {#if source}
                                  <div class="source-preview">
                                    <small>Commit {source.head_sha.slice(0,12)} · Γραμμές {source.start_line}–{source.start_line+source.lines.length-1}</small>
                                    <pre tabindex="0" aria-label="Απόσπασμα κώδικα">{#each source.lines as line,i}{source.start_line+i}{'  '}{line}{'\n'}{/each}</pre>
                                    <button type="button" class="admin-secondary" onclick={clearSource}>Κλείσιμο αποσπάσματος</button>
                                    <small>Προσωρινή ανάγνωση. Δεν εκτελείται ούτε αποστέλλεται σε μοντέλο AI.</small>
                                  </div>
                                {/if}
                              {/if}
                            {/if}
                          </div>
                        {/each}
                      {/if}
                    </div>
                  {/each}
                  <small>Έως 5 αποτυχημένα checks ανά commit και 5 θέσεις ανά επιλεγμένο check. Οι θέσεις είναι ενδείξεις του GitHub, όχι επιβεβαιωμένη αιτία σφάλματος.</small>
                </details>
              {:else if pull.checks?.failure}
                <p>Η επιθεώρηση δεν περιέχει αναλυτικά στοιχεία αποτυχιών.</p>
              {/if}
              <div class="actions">
                <a href={pullLink(pull.number)??undefined} target="_blank" rel="noopener noreferrer">Άνοιγμα PR</a>
                <a href={checkLink(pull.head_sha)??undefined} target="_blank" rel="noopener noreferrer">Checks συγκεκριμένου commit</a>
              </div>
            </div>
          {/each}
          {#if !result.pulls.length}<p>Η συγκεκριμένη αναζήτηση δεν επέστρεψε ανοικτά PRs προς main.</p>{/if}
        {:else}<p>Δεν υπάρχουν επιβεβαιωμένα στοιχεία repository από αυτό το αίτημα.</p>{/if}
      </article>
    {/snippet}
    {#if selected}{@render reportCard(selected)}{/if}
    <h3>Ιστορικό επιθεωρήσεων</h3>
    {#if !board.inspections.length}<p>Δεν υπάρχει ακόμη ιστορικό.</p>{/if}
    {#each board.inspections.filter(i=>i.id!==selected?.id) as result (result.id)}
      <details><summary>{dates.format(new Date(result.requested_at))} · {status(result.state)}</summary>{@render reportCard(result)}</details>
    {/each}
    <p>Παρατηρήσεις σε συγκεκριμένη χρονική στιγμή, όχι επιβεβαίωση ετοιμότητας για merge. Ακόμη και αν όλα τα εμφανιζόμενα checks πέρασαν, απαιτούνται έλεγχος του τρέχοντος commit, απαιτούμενα CI, εγκρίσεις και πολιτική release.</p>
  {:else}
    <p role="status">{busy?'Έλεγχος ιστορικού…':'Δεν υπάρχει επιβεβαιωμένο ιστορικό.'}</p>
  {/if}
</section>
<style>
  .engineering,.summary,.result,.pull,.commit{display:grid;gap:10px;min-width:0}
  .heading,.actions{display:flex;align-items:flex-start;justify-content:space-between;gap:10px;flex-wrap:wrap}
  .eyebrow{font-size:.7rem;letter-spacing:.13em;color:var(--admin-gold);font-weight:650}
  h2,h3,p{margin:0}h2{font:650 1.15rem/1.35 var(--admin-type)}h3{font:650 1rem/1.35 var(--admin-type)}
  p,small{font-size:.875rem;line-height:1.55;color:var(--admin-muted)}
  .summary,.result{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:12px}
  .pull{border-top:1px solid var(--admin-line);padding:12px 0;overflow-wrap:anywhere}
  code{overflow-wrap:anywhere;font-size:.8rem}
  .counts{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:8px}
  .counts>div{display:grid;gap:4px;padding:8px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);min-width:0}
  .triage{display:grid;gap:4px;padding:10px;border:1px solid var(--admin-line);border-radius:var(--admin-radius)}
  .triage[data-kind='failed']{border-inline-start:3px solid var(--admin-gold)}
  .diagnostic{display:grid;gap:6px;border-top:1px solid var(--admin-line);padding:10px 0;overflow-wrap:anywhere}
  .diagnostics summary{font-weight:600}
  .error-codes{display:flex;flex-wrap:wrap;gap:6px}
  .error-codes code{padding:4px 8px;border:1px solid var(--admin-line);border-radius:var(--admin-radius)}
  .repair-finding{display:grid;gap:6px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px}
  .repair-finding dl{display:grid;gap:4px;margin:0;font-size:.875rem;line-height:1.55}
  .repair-finding dt{font-weight:600}.repair-finding dd{margin:0 0 6px;color:var(--admin-muted)}
  .repair-consent{display:flex;align-items:flex-start;gap:8px;font-size:.875rem;line-height:1.55}.repair-consent input{flex:none}
  .source-location,.source-preview{display:grid;gap:6px;min-width:0}
  .source-preview{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px}
  .source-preview pre{margin:0;max-height:24rem;overflow:auto;white-space:pre;font-size:.78rem;line-height:1.55}
  .actions{justify-content:flex-start;align-items:center}.notice{color:var(--admin-success-ink)}
  details{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px}summary{cursor:pointer;min-height:32px}
  @media(max-width:600px){.counts{grid-template-columns:repeat(2,minmax(0,1fr))}}
</style>
