<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {engineeringCycle,engineeringCycleBoard,engineeringCycleDispatch,cycleStates,cycleNext,cycleCanCancel,cycleCanRetry,
    engineeringBuildBoard,engineeringBuildResult,matchingBuild,buildImport,cycleBuildHandoff,buildStates,matchingBuildDispatch,dispatchStates,
    engineeringPublicationBoard,engineeringPublicationResult,matchingPublication,ciObservationLabel,
    engineeringPublicationDispatch,matchingPublicationDispatch,publicationDispatchStates,publicationApproval,reconciliationStates,followupCommand,engineeringFollowupResult,followupStates,retestStates,
    type FollowupCommand,type FollowupResult,type CyclePublicationResult,
    type PublicationApprovalCommand,type CyclePublicationBoard,type CyclePublicationCommand,type CycleBuildResult,type PublicationDispatchStatus,
    type CycleBuildBoard,type CycleBuildCommand,type EngineeringCycle,type CycleBoard,type CycleSelection,type CycleControl,type CycleDispatchCommand,type CycleDispatch,type CycleEnqueue} from './zev-engineering-cycle.ts';

  let {auth,selection,onClear}:{auth:AdminAuthController;selection:CycleSelection|null;onClear:()=>void}=$props();
  let board=$state.raw<CycleBoard|null>(null),preview=$state.raw<CycleDispatch|null>(null);
  let builds=$state.raw<CycleBuildBoard|null>(null),buildError=$state('');
  let publications=$state.raw<CyclePublicationBoard|null>(null),publicationError=$state('');
  let followupPreview=$state.raw<FollowupResult|null>(null);
  let priority=$state<0|1>(0),consent=$state(false),autoBuild=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let active:AbortController|undefined;
  let mounted=false,lifecycle=0;
  let sessionGeneration:number|null=null;
  const currentSession=()=>mounted&&auth.isSessionCurrent(sessionGeneration);
  let next=$derived(cycleNext(board));
  const dates=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  function clearDraft(){preview=null;followupPreview=null;consent=false;autoBuild=false;}
  function stop(){
    lifecycle++;
    active?.abort();active=undefined;busy=false;clearDraft();builds=null;publications=null;
  }
  function deny(status:number){
    stop();board=null;notice='';error='Η πρόσβαση στην ουρά χρειάζεται επαλήθευση.';onClear();
    if(status===401)auth.invalidateSession();else void auth.bootstrap();
  }
  type Action={kind:'read'}|{kind:'enqueue';body:CycleEnqueue}|{kind:'dispatch';body:CycleDispatchCommand}|{kind:'control';body:CycleControl}|{kind:'build';body:CycleBuildCommand}|{kind:'publication';body:CyclePublicationCommand}|{kind:'publication-approval';body:PublicationApprovalCommand}|{kind:'follow-up';body:FollowupCommand};
  async function perform(action:Action={kind:'read'}){
    if(!currentSession()||busy||document.hidden)return;
    clearDraft();busy=true;notice='';error='';buildError='';publicationError='';
    const c=new AbortController(),epoch=lifecycle;active=c;
    const live=()=>currentSession()&&epoch===lifecycle&&active===c&&!c.signal.aborted&&!document.hidden;
    const api=createApiClient({baseUrl:location.origin});
    const repair=action.kind==='dispatch'||action.kind==='follow-up';
    const provider=board?.repair_provider??'openai';
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([c.signal,AbortSignal.timeout(repair&&provider==='local'?125000:60000)]),
      headers:{'X-Lefteria-Admin':'1',...(repair?{'X-ZEV-Repair-Provider':provider}:{})}};
    let dispatched:CycleDispatch|null=null,followed:FollowupResult|null=null;
    try{
      if(action.kind!=='read'){
        const r=action.kind==='enqueue'?await api.POST('/api/admin/zev/engineering/cycles',{...options,body:action.body}):
          action.kind==='dispatch'?await api.POST('/api/admin/zev/engineering/cycles/dispatch',{...options,body:action.body}):
          action.kind==='build'?await api.POST('/api/admin/zev/engineering/cycles/builds',{...options,body:action.body}):
          action.kind==='publication'?await api.POST('/api/admin/zev/engineering/cycles/publications',{...options,body:action.body}):
          action.kind==='publication-approval'?await api.POST('/api/admin/zev/engineering/cycles/publication-approvals',{...options,body:action.body}):
          action.kind==='follow-up'?await api.POST('/api/admin/zev/engineering/cycles/follow-up',{...options,body:action.body}):
          await api.POST('/api/admin/zev/engineering/cycles/control',{...options,body:action.body});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        if(!r.response.ok){
          error='Το αίτημα δεν επιβεβαιώθηκε. Έλεγξε την κατάσταση, τη σειρά προτεραιότητας και τα όρια πριν προσπαθήσεις ξανά.';
        }else if(action.kind==='dispatch'){
          dispatched=await engineeringCycleDispatch(r.data,action.body);
          if(!live())return;
          if(!dispatched)throw Error();
          notice=dispatched.claimed?'Η προσπάθεια καταγράφηκε.':'Η προσπάθεια είχε ήδη καταγραφεί· δεν επαναλήφθηκε.';
        }else if(action.kind==='build'){
          const recorded=engineeringBuildResult(r.data);
          if(!recorded||!board?.cycles.some(row=>row.id===recorded.cycle_id&&row.revision===recorded.revision&&row.bundle_sha256===recorded.bundle_sha256))throw Error();
          notice='Η υπογεγραμμένη αναφορά έγινε δεκτή. Δεν αποτελεί έγκριση release.';
        }else if(action.kind==='follow-up'){
          const parent=publications?.publications.find(p=>p.cycle_id===action.body.cycle_id&&p.revision===action.body.revision);
          followed=parent?await engineeringFollowupResult(r.data,action.body,parent):null;
          if(!live())return;
          if(!followed)throw Error();
          notice=followed.status.retest?'Η δεύτερη πρόταση καταγράφηκε στην ουρά απομονωμένης δοκιμής.':followed.bundle_json?
            'Η δεύτερη πρόταση καταγράφηκε. Εξήγαγε το πακέτο για απομονωμένη δοκιμή.':followupStates[followed.status.state]+' — δεν παραδόθηκε νέο πακέτο.';
        }else if(action.kind==='publication-approval'){
          const approved=engineeringPublicationDispatch(r.data);
          if(!approved||approved.cycle_id!==action.body.cycle_id||approved.revision!==action.body.revision||approved.state!=='approved'||
            approved.approved_attestation_sha256!==action.body.attestation_sha256)throw Error();
          notice='Η έγκριση για το συγκεκριμένο build καταγράφηκε. Ο publisher δεν έχει ακόμη επιβεβαιώσει δημιουργία PR.';
        }else if(action.kind==='publication'){
          const recorded=engineeringPublicationResult(r.data);
          if(!recorded||recorded.cycle_id!==action.body.cycle_id||recorded.revision!==action.body.revision||recorded.draft_pull_number!==action.body.draft_pull_number)throw Error();
          notice='Το draft PR επαληθεύτηκε και καταγράφηκε. Δεν αποτελεί ολοκλήρωση CI ή έγκριση release.';
        }else{
          const updated=engineeringCycle(r.data);
          if(!updated||updated.id!==(action.kind==='enqueue'?action.body.request_id:action.body.id))throw Error();
          if(action.kind==='enqueue'&&
            (updated.inspection_id!==action.body.inspection_id||updated.pull_number!==action.body.pull_number||
             updated.check_id!==action.body.check_id||updated.location_index!==action.body.location_index||
             updated.priority!==action.body.priority))throw Error();
          if(action.kind==='enqueue'){onClear();notice='Η εργασία καταγράφηκε στην ουρά.';}
          else notice=action.body.action==='cancel'?'Η κατάσταση ακύρωσης καταγράφηκε.':'Η εργασία επέστρεψε στην ουρά.';
        }
      }
      const r=await api.GET('/api/admin/zev/engineering/cycles',options);
      if(!live())return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      const verified=r.response.ok?engineeringCycleBoard(r.data):null;
      if(!verified)throw Error();
      board=verified;
      builds=null;
      try{
        const br=await api.GET('/api/admin/zev/engineering/cycles/builds',options);
        if(!live())return;
        if(br.response.status===401||br.response.status===403){deny(br.response.status);return;}
        builds=br.response.ok?engineeringBuildBoard(br.data):null;
        if(!builds)buildError='Δεν επιβεβαιώθηκαν οι αναφορές δοκιμής.';
      }catch{if(live())buildError='Δεν επιβεβαιώθηκαν οι αναφορές δοκιμής.';}
      if(!live())return;
      publications=null;
      try{
        const pr=await api.GET('/api/admin/zev/engineering/cycles/publications',options);
        if(!live())return;
        if(pr.response.status===401||pr.response.status===403){deny(pr.response.status);return;}
        publications=pr.response.ok?engineeringPublicationBoard(pr.data):null;
        if(!publications)publicationError='Δεν επιβεβαιώθηκε το ιστορικό draft PR.';
      }catch{if(live())publicationError='Δεν επιβεβαιώθηκε το ιστορικό draft PR.';}
      if(!live())return;
      if(dispatched?.bundle_json&&dispatched.draft&&dispatched.cycle&&verified.cycles.some(row=>
        row.id===dispatched?.cycle?.id&&row.revision===dispatched?.cycle?.revision&&row.state==='awaiting_build'&&row.bundle_sha256===dispatched?.cycle?.bundle_sha256))
        preview=dispatched;
      if(followed?.bundle_json&&followed.draft&&publications?.publications.some(p=>
        p.cycle_id===followed?.status.cycle_id&&p.revision===followed?.status.revision&&p.draft_head_sha===followed?.status.head_sha&&
        p.followup?.request_id===followed?.status.request_id&&p.followup?.bundle_sha256===followed?.status.bundle_sha256)&&
        verified.cycles.some(row=>row.id===followed?.status.cycle_id&&row.revision===followed?.status.revision&&row.state==='awaiting_build'))
        followupPreview=followed;
    }catch{if(live()){board=null;error='Δεν επιβεβαιώθηκε η κατάσταση της ουράς. Ανανέωσε το ιστορικό πριν από νέο αίτημα.';}}
    finally{if(live()){active=undefined;busy=false;}}
  }
  function enqueue(){
    if(!selection||!board?.enabled)return;
    const {request_id,inspection_id,pull_number,check_id,location_index}=selection;
    void perform({kind:'enqueue',body:{request_id,inspection_id,pull_number,check_id,location_index,priority}});
  }
  function dispatch(){
    if(!next||!consent||busy)return;
    void perform({kind:'dispatch',body:{request_id:crypto.randomUUID(),id:next.id,expected_revision:next.revision,consent:true,auto_build:autoBuild&&builds?.dispatch_enabled===true}});
  }
  function control(row:EngineeringCycle,action:'cancel'|'retry'){
    if(action==='retry'&&!board?.enabled)return;
    void perform({kind:'control',body:{id:row.id,expected_revision:row.revision,action}});
  }
  function exportBundle(handoff=false){
    if(!preview?.bundle_json||!preview.cycle||document.hidden||busy)return;
    const text=handoff?cycleBuildHandoff(preview):preview.bundle_json;
    if(!text)return;
    let url:string|undefined;
    try{
      url=URL.createObjectURL(new Blob([text],{type:'application/json'}));
      const link=document.createElement('a');link.href=url;link.download='zev-cycle-'+preview.cycle.id+(handoff?'-handoff':'')+'.json';
      document.body.append(link);try{link.click();}finally{link.remove();}
    }catch{error='Η εξαγωγή απέτυχε.';}
    finally{if(url){const objectUrl=url;window.setTimeout(()=>URL.revokeObjectURL(objectUrl),1000);}}
  }
  async function importBuild(event:Event){
    const target=event.currentTarget as HTMLInputElement,file=target.files?.[0];
    target.value='';
    if(!currentSession()||!file||busy||!builds?.enabled||document.hidden)return;
    if(file.size<1||file.size>65536){buildError='Μη έγκυρο μέγεθος αναφοράς.';return;}
    // Own the operation before File.text(): it is asynchronous and cannot be
    // cancelled by AbortController, so every continuation needs the same fence.
    const c=new AbortController(),epoch=lifecycle;active=c;busy=true;buildError='';
    const live=()=>currentSession()&&epoch===lifecycle&&active===c&&!c.signal.aborted&&!document.hidden;
    try{
      const body=buildImport(await file.text());
      if(!live()||!builds?.enabled)return;
      if(!body){buildError='Μη έγκυρη μορφή υπογεγραμμένης αναφοράς.';return;}
      // This is a local target binding, not signature verification. The API
      // remains responsible for signer trust and current owner/lease checks.
      const payload:unknown=JSON.parse(body.payload);
      if(!payload||typeof payload!=='object'||!('cycle_id' in payload)||!('revision' in payload)||!('bundle_sha256' in payload)||
        !board?.cycles.some(row=>row.state==='awaiting_build'&&row.id===payload.cycle_id&&row.revision===payload.revision&&row.bundle_sha256===payload.bundle_sha256)){
        buildError='Η αναφορά δεν αντιστοιχεί στην τρέχουσα εργασία. Ανανέωσε την ουρά.';return;
      }
      active=undefined;busy=false;
      void perform({kind:'build',body});
    }catch{if(live())buildError='Δεν ήταν δυνατή η ανάγνωση της αναφοράς.';}
    finally{if(live()){active=undefined;busy=false;}}
  }
  function approvePublication(event:SubmitEvent,row:EngineeringCycle,evidence:CycleBuildResult|null,delivery:PublicationDispatchStatus|null){
    event.preventDefault();
    if(busy||!publications?.dispatch_enabled||!event.currentTarget)return;
    const consent=new FormData(event.currentTarget as HTMLFormElement).get('consent')==='yes';
    const body=publicationApproval(row,evidence,delivery,consent);
    if(body)void perform({kind:'publication-approval',body});
  }
  function requestFollowup(event:SubmitEvent,row:EngineeringCycle,publication:CyclePublicationResult){
    event.preventDefault();
    if(busy||!publications?.followup_enabled||!event.currentTarget||document.hidden)return;
    const consent=new FormData(event.currentTarget as HTMLFormElement).get('consent')==='yes';
    const autoBuild=publications.followup_build_enabled&&new FormData(event.currentTarget as HTMLFormElement).get('auto_build')==='yes';
    const body=followupCommand(row,publication,crypto.randomUUID(),consent,Date.now(),autoBuild);
    if(body)void perform({kind:'follow-up',body});
  }
  function exportFollowup(){
    const result=followupPreview;
    if(!result?.bundle_json||busy||document.hidden)return;
    let url:string|undefined;
    try{
      url=URL.createObjectURL(new Blob([result.bundle_json],{type:'application/json'}));
      const link=document.createElement('a');link.href=url;link.download='zev-followup-'+result.status.request_id+'.json';
      document.body.append(link);try{link.click();}finally{link.remove();}
    }catch{error='Η εξαγωγή απέτυχε.';}
    finally{if(url){const objectUrl=url;window.setTimeout(()=>URL.revokeObjectURL(objectUrl),1000);}}
  }
  function recordPublication(event:SubmitEvent,row:EngineeringCycle){
    event.preventDefault();
    if(busy||!publications?.enabled||!event.currentTarget||row.state!=='awaiting_build')return;
    const value=new FormData(event.currentTarget as HTMLFormElement).get('draft_pull_number');
    const n=Number(value);
    if(typeof value!=='string'||!/^[1-9][0-9]{0,9}$/.test(value)||!Number.isSafeInteger(n)||n>2147483647||n===row.pull_number){publicationError='Μη έγκυρος αριθμός draft PR.';return;}
    void perform({kind:'publication',body:{cycle_id:row.id,revision:row.revision,draft_pull_number:n}});
  }
  function stopWaiting(){stop();void perform();}
  onMount(()=>{
    sessionGeneration=auth.captureSessionGeneration();mounted=true;
    const unsubscribe=auth.subscribe(()=>{
      if(!auth.isSessionCurrent(sessionGeneration)){stop();board=null;notice='';error='';buildError='';publicationError='';}
    });
    const visibility=()=>{if(document.hidden)stop();else void perform();};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',stop);
    void perform();
    return()=>{mounted=false;unsubscribe();document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',stop);stop();};
  });
</script>

<section class="cycle-panel" id="zev-cycle-panel" aria-labelledby="zev-cycle-title" aria-busy={busy}>
  <header class="heading"><div><h3 id="zev-cycle-title">Ουρά εργασιών Engineering</h3>
    <p>Μόνιμη καταγραφή προσπαθειών, υπογεγραμμένων δοκιμών και επαληθευμένων draft PR. Η εκτέλεση runner και δημοσίευσης παραμένει εξωτερική.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void perform()}>Ανανέωση ουράς</button>
    {#if busy}<button class="admin-secondary" type="button" onclick={stopWaiting}>Διακοπή αναμονής</button>{/if}
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if board}
    <small>{board.enabled?'Ενεργή χειροκίνητη εκκίνηση':'Η εκκίνηση είναι απενεργοποιημένη στον host'}</small>
    {#if buildError}<p class="admin-error" role="alert">{buildError}</p>{/if}
    {#if publicationError}<p class="admin-error" role="alert">{publicationError}</p>{/if}
    {#if builds}
      <small>{builds.enabled?'Διαθέσιμη επαλήθευση υπογραφών runner':'Η εισαγωγή αναφορών είναι απενεργοποιημένη στον host'}</small>
      {#if builds.enabled}
        <label>Εισαγωγή υπογεγραμμένης αναφοράς (JSON)
          <input type="file" accept=".json,application/json" disabled={busy} onchange={importBuild}/>
        </label>
      {/if}
    {/if}
    {#if selection}
      <div class="job">
        <strong>Νέα εργασία · PR #{selection.pull_number}</strong>
        <code>{selection.path}:{selection.start_line} · {selection.head_sha.slice(0,12)}</code>
        <label>Προτεραιότητα <select bind:value={priority}><option value={0}>Κανονική</option><option value={1}>Υψηλή</option></select></label>
        <div class="actions">
          <button type="button" class="admin-primary" disabled={busy||!board.enabled} onclick={enqueue}>Προσθήκη στην ουρά</button>
          <button type="button" class="admin-secondary" disabled={busy} onclick={onClear}>Ακύρωση επιλογής</button>
        </div>
      </div>
    {/if}
    {#if next}
      <div class="job">
        <strong>Επόμενη εργασία · PR #{next.pull_number}</strong>
        <code>{next.location.path}:{next.location.start_line} · {next.head_sha.slice(0,12)}</code>
        <p>Θα σταλούν στο {board.repair_provider==='local'?'τοπικό μοντέλο Ollama του VPS':'μοντέλο OpenAI'} έως 31 γραμμές ιδιωτικού κώδικα, οι σχετικοί κωδικοί και η περιοχή αλλαγής. Ο έλεγχος ευαίσθητων δεδομένων δεν είναι απόλυτος.</p>
        <label class="consent"><input type="checkbox" bind:checked={consent} disabled={busy}/> Επιτρέπω την αποστολή του αποσπάσματος της συγκεκριμένης εργασίας.</label>
        {#if builds?.dispatch_enabled}
          <label><input type="checkbox" bind:checked={autoBuild} disabled={busy}/> Αυτόματη αποστολή του πακέτου στον απομονωμένο runner μετά τη δημιουργία του draft</label>
          <small>Κρυπτογραφημένη ουρά, περιορισμένη δοκιμή και ανεξάρτητη επαλήθευση. Δεν εγκρίνει δημοσίευση ή merge.</small>
        {/if}
        <button type="button" class="admin-primary" disabled={!consent||busy} onclick={dispatch}>Εκτέλεση επόμενης εργασίας</button>
      </div>
    {/if}
    {#if preview?.draft&&preview.cycle&&preview.bundle_json}
      <div class="job">
        <strong>Πρόταση προς απομονωμένη δοκιμή · PR #{preview.cycle.pull_number}</strong>
        <p>{preview.draft.reason}</p>
        <small>Αρχικές γραμμές</small><pre>{preview.draft.original_lines.join('\n')}</pre>
        <small>Προτεινόμενες γραμμές</small><pre>{preview.draft.replacement_lines.join('\n')}</pre>
        <small>SHA-256 πακέτου: <code>{preview.cycle.bundle_sha256}</code></small>
        <p>Εξήγαγε τώρα το ιδιωτικό πακέτο. Δεν αποθηκεύεται ο κώδικας στον διακομιστή και δεν εκτελέστηκε build.</p>
        <button type="button" class="admin-primary" disabled={busy} onclick={()=>exportBundle()}>Εξαγωγή επαληθευμένου πακέτου (JSON)</button>
        <button type="button" class="admin-secondary" disabled={busy} onclick={()=>exportBundle(true)}>Εξαγωγή εργασίας για runner (JSON)</button>
      </div>
    {/if}
    <h4>Εργασίες ({board.cycles.length}/50)</h4>
    {#if !board.cycles.length}<p>Δεν υπάρχουν εργασίες. Επίλεξε επιλέξιμη αποτυχία στο ιστορικό επιθεώρησης.</p>{/if}
    {#each board.cycles as row (row.id)}
      {@const evidence=matchingBuild(builds,row)}
      {@const runner=matchingBuildDispatch(builds,row)}
      {@const published=matchingPublication(publications,row,evidence)}
      {@const delivery=matchingPublicationDispatch(publications,row)}
      <div class="job">
        <strong>PR #{row.pull_number} · {published&&row.state!=='cancelled'?'Draft PR επαληθευμένο':evidence?buildStates[evidence.state]:cycleStates[row.state]}</strong>
        <code>{row.location.path}:{row.location.start_line} · {row.head_sha.slice(0,12)}</code>
        <small>{row.priority?'Υψηλή':'Κανονική'} προτεραιότητα · {row.attempts}/2 προσπάθειες · {dates.format(new Date(row.updated_at))}</small>
        {#if row.state==='drafting'}<small>Κράτηση έως {dates.format(new Date(row.lease_until!))}. Ανανέωσε για την πραγματική κατάσταση.</small>{/if}
        {#if row.state==='awaiting_build'}<small>Αποτύπωμα εξαγωγής: <code>{row.bundle_sha256}</code>. Δεν αποτελεί επιτυχία CI.</small>{/if}
        {#if runner}
          <strong>{dispatchStates[runner.state]}</strong>
          <small>Runner · {dates.format(new Date(runner.updated_at))}</small>
          {#if runner.lease_until}<small>Κράτηση έως {dates.format(new Date(runner.lease_until))}</small>{/if}
          <small>Η αποστολή ή υποβολή δεν αποδεικνύει επιτυχή δοκιμή.</small>
        {/if}
        {#if evidence}
          <small>Υπογεγραμμένη αναφορά · {evidence.profile} · {dates.format(new Date(evidence.finished_at))}</small>
          <small>Candidate blob: <code>{evidence.candidate_blob_sha}</code></small>
          <small>Runner key: <code>{evidence.signer_sha256}</code></small>
          <p>Η αναφορά συνδέεται με το τρέχον patch. Απαιτούνται ανεξάρτητος έλεγχος και πλήρες CI πριν από release.</p>
        {/if}
        {#if delivery}
          <strong>{published?'Draft PR ανεξάρτητα επαληθευμένο':publicationDispatchStates[delivery.state]}</strong>
          <small>Publisher · {dates.format(new Date(delivery.updated_at))} · κλειδί {delivery.key_sha256.slice(0,12)}</small>
          {#if delivery.reconciliation}
            <small>{reconciliationStates[delivery.reconciliation.state]} · προσπάθεια {delivery.reconciliation.attempt}/4 · {dates.format(new Date(delivery.reconciliation.checked_at))}</small>
          {/if}
          {#if delivery.claimed_at&&!published}<p>Έγινε παραλαβή πακέτου. Πριν από νέα προσπάθεια πρέπει να συμφωνηθεί η κατάσταση στο GitHub.</p>{/if}
          {#if delivery.state==='reported'&&delivery.draft_pull_number&&!published}
            <small>Αναφέρθηκε <a href={"https://github.com/MikeCy-com/Lefteria-FC-OS/pull/"+delivery.draft_pull_number} target="_blank" rel="noopener noreferrer">draft PR #{delivery.draft_pull_number}</a> — μη ανεξάρτητα επαληθευμένο.</small>
            <small>Ο αυτόματος reconciler μπορεί να το επαληθεύσει όταν είναι ενεργός στον host. Η χειροκίνητη επαλήθευση παραμένει διαθέσιμη.</small>
            {#if publications?.enabled&&row.state==='awaiting_build'}
              <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void perform({kind:'publication',body:{cycle_id:row.id,revision:row.revision,draft_pull_number:delivery.draft_pull_number!}})}>Επαλήθευση αναφερθέντος draft στο GitHub</button>
            {/if}
          {/if}
          {#if !published&&delivery.state==='staged'&&evidence?.state==='profile_passed'&&publications?.dispatch_enabled}
            <form class="actions" onsubmit={event=>approvePublication(event,row,evidence,delivery)}>
              <label><input type="checkbox" name="consent" value="yes" required disabled={busy}/> Έλεγξα την ακριβή υποψήφια διόρθωση και εγκρίνω τη δημιουργία draft PR για αυτή την υπογεγραμμένη αναφορά.</label>
              <small>Ο publisher απαιτεί ανεξάρτητα ελεγμένη έκδοση των CI workflows. Η έγκριση δεν επιτρέπει merge ή deployment.</small>
              <button type="submit" class="admin-secondary" disabled={busy}>Έγκριση αυτόματης δημιουργίας draft PR</button>
            </form>
          {/if}
        {/if}
        {#if published}
          <small>Καταγεγραμμένο draft: <a href={"https://github.com/MikeCy-com/Lefteria-FC-OS/pull/"+published.draft_pull_number} target="_blank" rel="noopener noreferrer">PR #{published.draft_pull_number}</a> · {dates.format(new Date(published.recorded_at))}</small>
          <small>Επαληθευμένο head: <code>{published.draft_head_sha}</code></small>
          {#if published.ci_observation}
            {@const ci=published.ci_observation}
            <strong>{ciObservationLabel(ci)}</strong>
            <small>Προσπάθεια {ci.attempt}/12 · {dates.format(new Date(ci.checked_at))}</small>
            {#if ci.state==='observed'}
              <small>Checks: {ci.success}/{ci.total} επιτυχή · {ci.failure} αποτυχίες · {ci.pending} εκκρεμή · {ci.other} λοιπά</small>
              {#if ci.failure_target&&ci.failure_target.path===row.location.path}
                <div class="job">
                  <strong>Εντοπίστηκε συγκεκριμένο σφάλμα compiler</strong>
                  <code>{ci.failure_target.error_code} · {ci.failure_target.path}:{ci.failure_target.start_line}–{ci.failure_target.end_line}</code>
                  <small>Check #{ci.failure_target.check_id} · commit {published.draft_head_sha.slice(0,12)}</small>
                  {#if published.followup}
                    <strong>{followupStates[published.followup.state]}</strong>
                    <small>{dates.format(new Date(published.followup.requested_at))} · μία προσπάθεια ανά επαληθευμένο draft.</small>
                    {#if published.followup.bundle_sha256}<code>{published.followup.bundle_sha256}</code>{/if}
                    {#if published.followup.retest}
                      {@const retest=published.followup.retest}
                      <strong>{retestStates[retest.state]}</strong>
                      <small>Δεύτερη δοκιμή · {dates.format(new Date(retest.updated_at))}</small>
                      {#if retest.lease_until}<small>Κράτηση έως {dates.format(new Date(retest.lease_until))}</small>{/if}
                      {#if retest.evidence}
                        <strong>{buildStates[retest.evidence.state]}</strong>
                        <small>Candidate: <code>{retest.evidence.candidate_blob_sha}</code></small>
                        <small>Αποτύπωμα υπογραφής: <code>{retest.evidence.attestation_sha256}</code></small>
                      {/if}
                      <small>Απομονωμένη δεύτερη δοκιμή μόνο — όχι πλήρες CI, δημοσίευση ή release.</small>
                    {/if}
                    {#if followupPreview?.status.request_id===published.followup.request_id&&followupPreview.draft&&followupPreview.bundle_json}
                      <small>Προτεινόμενη αλλαγή — χωρίς εκτέλεση</small>
                      <pre>{followupPreview.draft.original_lines.map(line=>'- '+line).join('\n')+'\n'+followupPreview.draft.replacement_lines.map(line=>'+ '+line).join('\n')}</pre>
                      <p>{followupPreview.draft.reason}</p>
                      <button type="button" class="admin-secondary" disabled={busy} onclick={exportFollowup}>Εξαγωγή για απομονωμένη δοκιμή</button>
                      <small>Το πακέτο είναι προσωρινά διαθέσιμο στην τρέχουσα προβολή. Αποθήκευσέ το πριν την ανανέωση.</small>
                    {:else if published.followup.state==='proposal'}
                      <small>Η πρόταση καταγράφηκε με αποτύπωμα. Δεν αποθηκεύτηκε ως απλό κείμενο στον server.</small>
                    {/if}
                  {:else if publications?.followup_enabled&&row.state==='awaiting_build'}
                    <form class="actions" onsubmit={event=>requestFollowup(event,row,published)}>
                      <label><input type="checkbox" name="consent" value="yes" required disabled={busy}/> Εγκρίνω μία στοχευμένη πρόταση από το {board.repair_provider==='local'?'τοπικό μοντέλο Ollama του VPS':'μοντέλο OpenAI'} για αυτό το σφάλμα και το ακριβές commit.</label>
                      {#if publications?.followup_build_enabled}
                        <label><input type="checkbox" name="auto_build" value="yes" checked disabled={busy}/> Αποστολή της πρότασης απευθείας στον απομονωμένο runner.</label>
                      {/if}
                      <button type="submit" class="admin-secondary" disabled={busy}>Δημιουργία δεύτερης διόρθωσης</button>
                    </form>
                    <small>Απαιτείται νέα απομονωμένη δοκιμή. Δεν επιτρέπεται αυτόματη δημοσίευση.</small>
                  {:else}
                    <p>Έτοιμο για στοχευμένη επανεξέταση όταν ενεργοποιηθεί η λειτουργία.</p>
                  {/if}
                </div>
              {:else if (ci.failure??0)>0}
                <small>Δεν καταγράφηκε επιλέξιμο σφάλμα στο ίδιο αρχείο. Απαιτείται ανεξάρτητη διάγνωση.</small>
              {/if}
            {/if}
            <small>Η παρατήρηση αφορά το συγκεκριμένο head και δεν αποδεικνύει όλους τους απαιτούμενους ελέγχους ή έγκριση merge.</small>
          {:else}
            <small>Δεν έχει καταγραφεί αυτόματη παρατήρηση CI. Ο worker πρέπει να έχει ενεργοποιηθεί στον host.</small>
          {/if}
          <p>Ιστορική επιβεβαίωση του συγκεκριμένου draft. Απαιτείται νέος έλεγχος CI και έγκριση πριν από release. Η ακύρωση δεν κλείνει το GitHub PR.</p>
        {:else if evidence?.state==='profile_passed'&&publications?.enabled}
          <form class="actions" onsubmit={event=>recordPublication(event,row)}>
            <label>Αριθμός δημοσιευμένου draft PR <input name="draft_pull_number" type="number" min="1" max="2147483647" step="1" required disabled={busy}/></label>
            <button type="submit" class="admin-secondary" disabled={busy}>Επαλήθευση στο GitHub</button>
          </form>
        {/if}
        <div class="actions">
          {#if cycleCanCancel(row)}<button type="button" class="admin-secondary" disabled={busy} onclick={()=>control(row,'cancel')}>Ακύρωση εργασίας</button>{/if}
          {#if board.enabled&&publications&&!delivery?.claimed_at&&!publications.publications.some(p=>p.cycle_id===row.id&&p.revision===row.revision)&&cycleCanRetry(row)}<button type="button" class="admin-secondary" disabled={busy} onclick={()=>control(row,'retry')}>Επιστροφή στην ουρά</button>{/if}
        </div>
      </div>
    {/each}
    <small>Η ακύρωση σταματά τη ροή της ουράς, όχι μια κλήση που έχει ήδη αποσταλεί ή ένα πακέτο που έχει εξαχθεί. Έως δύο προσπάθειες ανά εργασία, χωρίς αυτόματη επανάληψη.</small>
  {:else}<p role="status">{busy?'Ανάγνωση ουράς…':'Η ουρά δεν επιβεβαιώθηκε.'}</p>{/if}
</section>
<style>
  .cycle-panel,.job{display:grid;gap:8px;min-width:0;border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:12px}
  .heading,.actions{display:flex;align-items:flex-start;justify-content:space-between;gap:8px;flex-wrap:wrap}
  .actions{justify-content:flex-start}.notice{color:var(--admin-success-ink)}
  h3,h4,p{margin:0}p,small,label{font-size:.875rem;line-height:1.55;color:var(--admin-muted)}
  code{overflow-wrap:anywhere;font-size:.8rem}pre{margin:0;max-height:14rem;overflow:auto;white-space:pre;font-size:.8rem}
  .consent{display:flex;gap:8px;align-items:flex-start}.consent input{flex:none}
</style>
