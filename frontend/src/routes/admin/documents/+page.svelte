<script lang="ts">
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import {getContext,untrack} from 'svelte';
  import {browser} from '$app/env';
  import {page} from '$app/state';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import { scopedAdminOrganization } from '../../../lib/admin/admin-organization.ts';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';

  type Doc={
    id:string;document_type:string;title:string;created_at:string;
    issue_date:string|null;expiry_date:string|null;expires_in_days:number|null;
    status:'no_expiry'|'expired'|'critical'|'warning'|'notice'|'watch'|'valid';
  };
  type Listing={
    organization_id:'lefteria_fc'|'lefteria_fc_academy';
    player_id:string;total:number;documents:Doc[];
  };
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const isUnavailable=$derived($auth.status === 'unavailable');
  type Organization='lefteria_fc'|'lefteria_fc_academy';
  const availableOrgs=$derived($auth.status==='authenticated' && $auth.session &&
    ['manager','super_admin'].includes($auth.session.user.role)
      ? $auth.session.user.organizations.filter(o=>
        o.id==='lefteria_fc'
          ? hasAdminPermission($auth.session!.user.permissions,'teams:read')
          : o.id==='lefteria_fc_academy' &&
            hasAdminPermission($auth.session!.user.permissions,'academy:read')
        ).map(o=>o.id as Organization) : []);
  let organization=$state<Organization>('lefteria_fc_academy');
  $effect(()=>{
    const context=scopedAdminOrganization($auth.session?.user??null,availableOrgs);
    if(context && organization!==context){
      organization=context;
      selected='';
      listing=null;
    }
  });
  const permitted=$derived($auth.status==='authenticated'&&!!$auth.session&&
    ['manager','super_admin'].includes($auth.session.user.role)&&
    availableOrgs.includes(organization));
  let playerId=$state('');
  let selected=$state('');
  let reload=$state(0);
  let listing=$state<Listing|null>(null);
  let expiryFilter=$state<'all'|'expired'|'upcoming'>('all');
  const upcoming=(doc:Doc)=>['critical','warning','notice','watch'].includes(doc.status);
  const visibleDocuments=$derived((listing?.documents??[]).filter(doc=>
    expiryFilter==='all'||(expiryFilter==='expired'?doc.status==='expired':upcoming(doc))));
  let loading=$state(false);
  let error=$state('');
  const canUpload=$derived(permitted&&!!$auth.session&&
    hasAdminPermission($auth.session.user.permissions,
      organization==='lefteria_fc'?'teams:write':'academy:write'));
  let uploadFile=$state<File|null>(null);
  let uploadType=$state('birth_certificate');
  let uploadTitle=$state('');
  let uploadIssueDate=$state('');
  let uploadExpiryDate=$state('');
  let uploadBusy=$state(false);
  let uploadMessage=$state('');
  let uploadRequestId=$state('');
  let uploadInput=$state<HTMLInputElement>();
  function clearUploadDraft(){
    uploadFile=null;uploadMessage='';uploadRequestId='';
    uploadType='birth_certificate';uploadTitle='';uploadIssueDate='';uploadExpiryDate='';
    if(uploadInput)uploadInput.value='';
  }
  const draftScope=$derived(canUpload?organization+'|'+$auth.session?.user.id:'');
  $effect(()=>{
    // Keep a draft across disclosure toggles, never across authorization contexts.
    void draftScope;
    untrack(clearUploadDraft);
  });
  const uploadTypes=[
    {value:'birth_certificate',label:'Πιστοποιητικό γέννησης'},
    {value:'id_passport',label:'Ταυτότητα / διαβατήριο'},
    {value:'photo',label:'Φωτογραφία τύπου διαβατηρίου'},
    {value:'medical_cert',label:'Ιατρικό / Δελτίο Υγείας ΚΟΑ'},
    {value:'registration_form',label:'Αίτηση εγγραφής'}
  ];
  async function uploadDocument(event:SubmitEvent){
    event.preventDefault();
    if(uploadBusy||!canUpload||!validId(selected)||selected!==playerId||!uploadFile)return;
    if(uploadFile.size<1||uploadFile.size>10*1024*1024||
       !['application/pdf','image/jpeg','image/png','image/webp'].includes(uploadFile.type)){
      error='Ανεβάστε PDF, JPG, PNG ή WebP έως 10 MB.';return;
    }
    if(uploadTitle.trim().length<1||uploadTitle.length>200||
       !uploadTypes.some(x=>x.value===uploadType)||
       (['id_passport','medical_cert'].includes(uploadType)&&!uploadExpiryDate)){
      error='Ελέγξτε τον τίτλο, τον τύπο και την ημερομηνία λήξης.';return;
    }
    if(uploadIssueDate&&uploadExpiryDate&&uploadIssueDate>uploadExpiryDate){
      error='Η λήξη πρέπει να είναι μετά την έκδοση.';return;
    }
    const actor=$auth.session?.user.id,owner=organization,player=selected;
    uploadRequestId ||=crypto.randomUUID();
    const payload=new FormData();
    payload.append('file',uploadFile);
    payload.append('request_id',uploadRequestId);
    payload.append('document_type',uploadType);
    payload.append('title',uploadTitle.trim());
    if(uploadIssueDate)payload.append('issue_date',uploadIssueDate);
    if(uploadExpiryDate)payload.append('expiry_date',uploadExpiryDate);
    uploadBusy=true;error='';uploadMessage='';
    try{
      const response=await fetch('/api/admin/club/players/'+encodeURIComponent(player)+
        '/documents?'+new URLSearchParams({organization_id:owner}),{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'X-Lefteria-Admin':'1'},body:payload
      });
      if($auth.session?.user.id!==actor||organization!==owner||selected!==player||!canUpload)
        return;
      if(response.status===401||response.status===403){
        void auth.bootstrap();
        throw new Error('Η εξουσιοδότησή σας έληξε ή άλλαξε.');
      }
      if(!response.ok)
        throw new Error('Η ασφαλής μεταφόρτωση δεν ολοκληρώθηκε. Δοκιμάστε ξανά.');
      const result:unknown=await response.json();
      if(!result||typeof result!=='object'||Array.isArray(result))
        throw new Error('Δεν επιβεβαιώθηκε η αποθήκευση.');
      const data=result as Record<string,unknown>;
      if(data.organization_id!==owner||data.player_id!==player||
         data.scan_status!=='quarantined'||typeof data.id!=='string'||
         !/^[0-9a-f-]{36}$/.test(data.id))
        throw new Error('Δεν επιβεβαιώθηκε το σωστό αρχείο αθλητή.');
      uploadMessage='Το αρχείο αποθηκεύτηκε κρυπτογραφημένο στα ιδιωτικά έγγραφα του αθλητή και παραμένει σε καραντίνα ελέγχου.';
      uploadFile=null;uploadTitle='';uploadIssueDate='';uploadExpiryDate='';
      uploadRequestId='';
      if(uploadInput)uploadInput.value='';
      reload++;
    }catch(e){
      if($auth.session?.user.id===actor&&organization===owner&&selected===player)
        error=e instanceof Error?e.message:'Ασφαλής μεταφόρτωση μη διαθέσιμη.';
    }finally{uploadBusy=false;}
  }

  const validId=(x:unknown):x is string=>typeof x==='string'&&
    x.length>=1&&x.length<=128&&!/[\x00-\x1f\x7f]/.test(x);
  const types=new Set([
    'id_passport','birth_certificate','photo','registration_form',
    'kop_registration','transfer_certificate','medical_cert','vaccination_record',
    'consent_form','gdpr_consent','insurance','school_confirmation','image_rights','other'
  ]);
  const labels:Record<Doc['status'],string>={
    no_expiry:'Χωρίς λήξη',expired:'Ληγμένο',critical:'Λήγει εντός 7 ημερών',
    warning:'Λήγει εντός 30 ημερών',notice:'Λήγει εντός 60 ημερών',
    watch:'Λήγει εντός 90 ημερών',valid:'Σε ισχύ'
  };
  function validDocument(input:unknown):input is Doc{
    if(!input||typeof input!=='object'||Array.isArray(input))return false;
    const x=input as Record<string,unknown>;
    return typeof x.id==='string'&&/^[0-9a-f-]{36}$/.test(x.id)&&
      typeof x.document_type==='string'&&types.has(x.document_type)&&
      typeof x.title==='string'&&x.title.length<=200&&
      typeof x.created_at==='string'&&!Number.isNaN(Date.parse(x.created_at))&&
      (x.issue_date===null||typeof x.issue_date==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(x.issue_date))&&
      (x.expiry_date===null||typeof x.expiry_date==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(x.expiry_date))&&
      (x.expires_in_days===null||Number.isSafeInteger(x.expires_in_days))&&
      typeof x.status==='string'&&Object.hasOwn(labels,x.status);
  }
  function validListing(input:unknown,player:string,owner:Organization):input is Listing{
    if(!input||typeof input!=='object'||Array.isArray(input))return false;
    const x=input as Record<string,unknown>;
    return x.organization_id===owner&&
      x.player_id===player&&Number.isSafeInteger(x.total)&&
      (x.total as number)>=0&&(x.total as number)<=100&&
      Array.isArray(x.documents)&&x.documents.length===(x.total as number)&&
      x.documents.every(validDocument);
  }
  // Staff deep-link from an approved Academy enrollment. The query string
  // only selects the UI; the existing API and DB re-check the current manager
  // and exact player/city/location authority before any metadata/upload.
  $effect(()=>{
    const direct=page.url.searchParams.get('player_id');
    const owner=page.url.searchParams.get('organization_id');
    if(!browser||!permitted||selected||owner!==organization||!validId(direct))return;
    playerId=direct;
    selected=direct;
    reload++;
  });
  function choosePlayer(){
    if(!validId(playerId)){error='Εισάγετε έγκυρο αναγνωριστικό αθλητή.';return;}
    if(selected!==playerId)clearUploadDraft();
    selected=playerId;reload++;
  }
  $effect(()=>{
    const actor=$auth.session?.user.id;
    const allowed=permitted;
    const player=selected;const owner=organization;
    void actor;void reload;
    let active=true;
    listing=null;loading=false;error='';expiryFilter='all';
    if(!browser||!allowed||!validId(player))return;
    loading=true;
    untrack(()=>{void(async()=>{
      try{
        const query=new URLSearchParams({organization_id:owner});
        const response=await fetch('/api/admin/club/players/'+encodeURIComponent(player)+
          '/documents?'+query.toString(),{
          credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'}
        });
        if(!active)return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Η σύνδεση ή η πρόσβασή σας άλλαξε.');
        }
        if(!response.ok)throw new Error('Τα έγγραφα δεν είναι διαθέσιμα.');
        const result:unknown=await response.json();
        if(!validListing(result,player,owner))throw new Error('Μη επαληθευμένα έγγραφα.');
        if(active)listing=result;
      }catch(e){
        if(active){listing=null;error=e instanceof Error?e.message:'Σφάλμα ανάγνωσης.';}
      }finally{if(active)loading=false;}
    })();});
    return()=>{active=false;};
  });
</script>
<svelte:head><title>Ιδιωτικά έγγραφα αθλητών | Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="documents" busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <section class="admin-record-workspace">
      <header class="admin-page-heading">
        <h1>Έγγραφα αθλητών</h1>
        {#if permitted}<p class="admin-organization-context-label" data-testid="admin-documents-organization">{organization==='lefteria_fc'?'Σύλλογος / Ομάδες':'Ακαδημία'}</p>{/if}
      </header>
      {#if permitted}
        <form class="admin-panel admin-record-filter" onsubmit={e=>{e.preventDefault();choosePlayer();}}>
          <label>
            Αναγνωριστικό αθλητή
            <input bind:value={playerId} required maxlength="128" disabled={uploadBusy} />
          </label>
          <button type="submit" class="admin-primary" disabled={uploadBusy}>Προβολή</button>
        </form>
        {#if loading}<p role="status">Φόρτωση μεταδεδομένων…</p>{/if}
        {#if error}<p role="alert" class="admin-error">{error}</p>{/if}
        {#if validId(selected)&&playerId!==selected}
          <p role="status">Το αναγνωριστικό άλλαξε. Πατήστε «Προβολή» για να ανοίξει ο νέος φάκελος.</p>
        {/if}
        {#if canUpload&&validId(selected)}
          <details class="admin-task-disclosure" data-testid="documents-upload-disclosure" hidden={playerId!==selected}>
            <summary>Μεταφόρτωση εγγράφου</summary>
          <form data-testid="player-private-document-upload" onsubmit={uploadDocument}
            class="admin-panel admin-record-panel">
            <div class="admin-hint-row">
              <h2>Ασφαλής μεταφόρτωση στον φάκελο αθλητή</h2>
              <ContextHint label="Τύποι εγγράφων" context={[$auth.session?.user.id,organization,selected].join(':')}
                text="Καταχωρίστε έγγραφα ταυτότητας, πιστοποιητικά γέννησης και φωτογραφίες μόνο στον επιλεγμένο αθλητή."/>
            </div>
            <p class="admin-muted">Μόνο για τον επιλεγμένο αθλητή. Τα αρχεία είναι κρυπτογραφημένα και σε καραντίνα μέχρι τον απαιτούμενο έλεγχο. Δεν δημοσιεύονται στην ιστοσελίδα ή στην εφαρμογή.</p>
            <div class="admin-record-fields">
              <label>Κατηγορία αρχείου
                <select bind:value={uploadType} disabled={uploadBusy}>
                  {#each uploadTypes as type (type.value)}
                    <option value={type.value}>{type.label}</option>
                  {/each}
                </select>
              </label>
              <label>Τίτλος εγγράφου
                <input bind:value={uploadTitle} maxlength="200" required disabled={uploadBusy}
                  placeholder="π.χ. Πιστοποιητικό γέννησης"/>
              </label>
              <label>Ημερομηνία έκδοσης
                <input type="date" bind:value={uploadIssueDate} disabled={uploadBusy}/>
              </label>
              <label>Ημερομηνία λήξης
                {#if ['id_passport','medical_cert'].includes(uploadType)}<span class="text-amber-400 text-xs">Υποχρεωτική για την επιλεγμένη κατηγορία</span>{/if}
                <input type="date" bind:value={uploadExpiryDate} disabled={uploadBusy}
                  required={['id_passport','medical_cert'].includes(uploadType)}/>
              </label>
            </div>
            <label>Σαρωμένο αρχείο / φωτογραφία (PDF, JPG, PNG, WebP · έως 10 MB)
              <input bind:this={uploadInput} type="file" name="file"
                accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp"
                required disabled={uploadBusy}
                onchange={event=>{uploadFile=event.currentTarget.files?.[0]??null;uploadRequestId='';}}
                class="rounded-lg border border-zinc-600 bg-zinc-950 p-3"/>
            </label>
            <button type="submit" disabled={uploadBusy||!uploadFile||!uploadTitle.trim()}
              class="admin-primary">
              {uploadBusy?'Κρυπτογράφηση και αποθήκευση…':'Αποθήκευση στα έγγραφα του αθλητή'}
            </button>
          </form>
          </details>
          {#if uploadMessage&&selected===playerId}<p role="status" class="text-emerald-300">{uploadMessage}</p>{/if}
        {/if}
        {#if listing&&selected===playerId}
          {#if listing.total}
            <div class="admin-workspace-tabs" role="group" aria-label="Λήξη εγγράφων" data-testid="documents-status-filter">
              <button type="button" aria-pressed={expiryFilter==='all'} onclick={()=>expiryFilter='all'}>Όλα · {listing.total}</button>
              <button type="button" aria-pressed={expiryFilter==='expired'} onclick={()=>expiryFilter='expired'}>Ληγμένα · {listing.documents.filter(doc=>doc.status==='expired').length}</button>
              <button type="button" aria-pressed={expiryFilter==='upcoming'} onclick={()=>expiryFilter='upcoming'}>Λήγουν εντός 90 ημερών · {listing.documents.filter(upcoming).length}</button>
            </div>
            {#if !visibleDocuments.length}
              <p role="status">Δεν υπάρχουν έγγραφα με αυτή την κατάσταση.</p>
            {/if}
          {/if}
          {#each visibleDocuments as document (document.id)}
            <article class="admin-panel admin-record-panel">
              <div class="admin-record-header">
                <div>
                  <h2 class="font-semibold">{document.title}</h2>
                  <p class="admin-muted">{uploadTypes.find(type=>type.value===document.document_type)?.label??document.document_type}</p>
                </div>
                <span class="document-status" class:expired={document.status==='expired'} class:upcoming={upcoming(document)}>{labels[document.status]}</span>
              </div>
              <p class="admin-muted">
                Ημερομηνία λήξης: {document.expiry_date ?? 'Δεν ορίζεται'}
              </p>
            </article>
          {/each}
          {#if listing.total===0}<p>Δεν έχουν καταχωριστεί έγγραφα για αυτόν τον αθλητή.</p>{/if}
        {/if}
      {:else}
        <p>Η προβολή εγγράφων απαιτεί εξουσιοδοτημένο διαχειριστή της ομάδας.</p>
      {/if}
    </section>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={isUnavailable} busy={$auth.busy} error={$auth.error}
    onRetry={() => void auth.bootstrap()} onLogout={() => void auth.logout()}/>
{/if}

<style>
  .admin-record-workspace{grid-template-columns:minmax(0,1fr)}
  .admin-record-workspace .admin-workspace-tabs{margin:0}
  .admin-record-workspace .admin-workspace-tabs button{flex:auto}
  .admin-record-panel{min-width:0;grid-template-columns:minmax(0,1fr);overflow-wrap:anywhere}
  .admin-record-panel .admin-muted{font-size:.875rem}
  .document-status{align-self:start;padding:5px 9px;background:var(--admin-soft);font-weight:700;font-size:.85rem}
  .document-status.expired{background:var(--admin-error-fill);color:var(--admin-error-ink)}
  .document-status.upcoming{background:var(--admin-warning-fill);color:var(--admin-warning-ink)}
</style>
