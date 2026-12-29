<script lang="ts">
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import {getContext,tick,untrack} from 'svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {page as routePage} from '$app/state';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import {ADMIN_ROLE_NAMES,isAdminRole} from '../../../lib/admin/permissions.ts';
  import {managedAccountAccessLinks} from '../../../lib/admin/managed-account-access.ts';

  type Entry={id:string;name:string;role:string;active:boolean;
    invitation_pending:boolean;organizations:string[]};
  type UserPage={offset:number;limit:number;total:number;accounts:Entry[]};
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const permitted=$derived($auth.status==='authenticated'&&
    $auth.session?.user.role==='super_admin');
  const pageSize=20;
  let offset=$state(0);
  let searchDraft=$state(''),roleDraft=$state('all'),stateDraft=$state('all');
  let appliedSearch=$state(''),appliedRole=$state('all'),appliedState=$state('all');
  const filtered=$derived(!!appliedSearch||appliedRole!=='all'||appliedState!=='all');
  const filtersChanged=$derived(searchDraft.trim()!==appliedSearch||roleDraft!==appliedRole||stateDraft!==appliedState);
  function applyFilters(){if(creating||statusPending||rolePending||resetBusy)return;closeReset();appliedSearch=searchDraft.trim();appliedRole=roleDraft;appliedState=stateDraft;offset=0;revision++;}
  function clearFilters(){searchDraft='';roleDraft='all';stateDraft='all';applyFilters();}
  let revision=$state(0);
  let page=$state<UserPage|null>(null);
  let loading=$state(false);
  let error=$state('');
  let showCreate=$state(false),creating=$state(false);
  let requestedCreateOpened=false;
  let username=$state(''),displayName=$state(''),password=$state(''),confirmPassword=$state('');
  let accountRole=$state('coach'),selectedOwners=$state<string[]>([]);
  let createError=$state(''),createNotice=$state('');
  let statusPending=$state(''),statusError=$state(''),statusNotice=$state('');
  let rolePending=$state(''),roleError=$state(''),roleNotice=$state('');
  let resetTarget=$state<Entry|null>(null),resetCurrent=$state(''),resetNext=$state(''),resetConfirm=$state(''),resetBusy=$state(false),resetError=$state(''),resetNotice=$state('');
  function closeReset(){if(resetBusy)return;resetTarget=null;resetCurrent='';resetNext='';resetConfirm='';resetError='';}
  function openReset(account:Entry){
    if(!permitted||loading||resetBusy||statusPending||rolePending||account.role==='super_admin'||account.invitation_pending||account.id===$auth.session?.user.id)return;
    roleEditor='';roleDrafts={};
    closeReset();resetNotice='';resetTarget=account;
    void tick().then(()=>document.querySelector<HTMLInputElement>('[data-testid="managed-password-reset"] input')?.focus());
  }
  async function resetPassword(){
    const account=resetTarget,actor=$auth.session?.user.id;
    if(!browser||!permitted||!account||resetBusy||loading||statusPending||rolePending||!page?.accounts.some(a=>a.id===account.id&&a.role===account.role&&a.active===account.active))return;
    const bytes=new TextEncoder().encode(resetNext).length;
    if(!resetCurrent||resetNext.length<12||bytes<12||bytes>72||resetNext!==resetConfirm||resetNext===resetCurrent){resetError='Ελέγξτε τον δικό σας κωδικό και τον νέο κωδικό (12–72 bytes).';return;}
    if(!window.confirm('Επαναφορά κωδικού για «'+account.name+'»; Όλες οι συνεδρίες του λογαριασμού θα ανακληθούν.'))return;
    resetBusy=true;resetError='';resetNotice='';
    try{
      const response=await fetch('/api/admin/access/users/password',{method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify({id:account.id,expected_role:account.role,expected_active:account.active,current_password:resetCurrent,next_password:resetNext})});
      if(actor!==$auth.session?.user.id||!permitted)return;
      if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
      if(response.status===403){const raw:unknown=await response.json().catch(()=>null);if(raw&&typeof raw==='object'&&'code' in raw&&raw.code==='current_password_invalid')throw Error('Ο δικός σας κωδικός δεν επαληθεύτηκε.');void auth.bootstrap();throw Error('Η ενέργεια δεν επιτρέπεται.');}
      if(response.status===409){revision++;throw Error('Ο λογαριασμός άλλαξε. Ανανεώστε τον κατάλογο.');}
      if(response.status!==204)throw Error('Η επαναφορά δεν επιβεβαιώθηκε.');
      resetTarget=null;resetNotice='Ο κωδικός άλλαξε και οι συνεδρίες του χρήστη ανακλήθηκαν. Δώστε τον νέο κωδικό με ασφαλή τρόπο.';
      revision++;
    }catch(e){if(actor===$auth.session?.user.id)resetError=e instanceof Error?e.message:'Η επαναφορά απέτυχε.';}
    finally{resetCurrent='';resetNext='';resetConfirm='';resetBusy=false;}
  }
  let roleDrafts=$state<Record<string,string>>({});
  let roleEditor=$state('');
  async function editRole(account:Entry){
    if(!permitted||loading||resetBusy||statusPending||rolePending||account.role==='super_admin'||account.invitation_pending||account.id===$auth.session?.user.id)return;
    closeReset();roleDrafts={};roleEditor=account.id;roleError='';
    await tick();
    document.getElementById('change-role-'+account.id)?.focus();
  }
  async function cancelRole(account:Entry){
    if(rolePending)return;
    roleEditor='';roleDrafts={};roleError='';
    await focusActions(account);
  }
  async function cancelReset(){
    if(resetBusy||!resetTarget)return;
    const account=resetTarget;
    closeReset();
    await focusActions(account);
  }
  async function focusActions(account:Entry){
    await tick();
    document.getElementById('account-actions-'+account.id)?.querySelector<HTMLElement>('[data-record-actions-trigger]')?.focus();
  }
  let provisionedAccountId=$state(''),provisionedOwner=$state(''),provisionedRole=$state('');
  const availableOwners=$derived($auth.session?.user.organizations.filter(o=>
    o.id==='lefteria_fc'||o.id==='lefteria_fc_academy')??[]);
  const roleChoices=[['manager','Manager'],['school_manager','Υπεύθυνος PlayerX'],['coach','Coach'],['editor','Editor'],
    ['footvers_manager','Διαχειριστής FootVers'],['marketing','Marketing'],['matchday_editor','Matchday editor'],['accountant','Accountant'],['cashier','Cashier · ένα ταμείο']] as const;
  $effect(()=>{
    if (accountRole==='footvers_manager' && showCreate) {
      selectedOwners=availableOwners.filter(org=>org.id==='lefteria_fc').map(org=>org.id);
    }
  });
  function ownerToggle(id:string,checked:boolean){
    selectedOwners=checked?[...new Set([...selectedOwners,id])]:selectedOwners.filter(x=>x!==id);
    createError='';createNotice='';
  }
  async function createAccount(){
    if(!browser||!permitted||creating||!showCreate)return;
    const normalized=username.trim().toLowerCase(),name=displayName.trim();
    const bytes=new TextEncoder().encode(password).length;
    if(!/^[a-z0-9][a-z0-9._@+\-]{2,79}$/.test(normalized)||!name||name.length>200||
      password.length<12||password.length>72||bytes>72||password!==confirmPassword||
      selectedOwners.length<1||selectedOwners.length>2||
      (accountRole==='cashier'&&selectedOwners.length!==1)||
      (accountRole==='footvers_manager' && (selectedOwners.length!==1||selectedOwners[0]!=='lefteria_fc'))||
      !selectedOwners.every(id=>availableOwners.some(org=>org.id===id))){
      createError='Ελέγξτε χρήστη, όνομα, οργανισμό και δύο ίδιους ισχυρούς κωδικούς (12–72 χαρακτήρες, έως 72 bytes).';
      return;
    }
    const actor=$auth.session?.user.id;
    const body={username:normalized,name,role:accountRole,password,organizations:selectedOwners};
    creating=true;createError='';createNotice='';
    provisionedAccountId='';provisionedOwner='';provisionedRole='';
    try{
      const response=await fetch('/api/admin/access/users',{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(body)
      });
      if(actor!==$auth.session?.user.id)return;
      if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
      if(response.status===403){void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');}
      if(response.status===409)throw Error('Το όνομα χρήστη χρησιμοποιείται ήδη.');
      if(response.status===503)throw Error('Η ασφαλής δημιουργία λογαριασμών δεν είναι ενεργή σε αυτό το περιβάλλον.');
      if(response.status!==201)throw Error('Η δημιουργία λογαριασμού απέτυχε.');
      const saved:unknown=await response.json();
      if(!saved||typeof saved!=='object'||Array.isArray(saved)||
        !('id' in saved)||typeof saved.id!=='string'||
        !('username' in saved)||saved.username!==normalized||
        !('role' in saved)||saved.role!==accountRole||
        !('organizations' in saved)||!Array.isArray(saved.organizations)||
        saved.organizations.length!==selectedOwners.length||
        !selectedOwners.every(owner=>(saved.organizations as string[]).includes(owner)))
        throw Error('Ο λογαριασμός δεν επιβεβαιώθηκε.');
      createNotice='Ο λογαριασμός δημιουργήθηκε με τον επιλεγμένο ρόλο. Μεταδώστε τον αρχικό κωδικό στον χρήστη μέσω ασφαλούς καναλιού.';
      // A role plus organization does not automatically grant access to a
      // particular city, location or team. Send the Super Admin to the
      // existing independently authorized scope assignment operation.
      provisionedAccountId=saved.id as string;
      provisionedOwner=selectedOwners[0];
      provisionedRole=accountRole;
      username='';displayName='';selectedOwners=[];showCreate=false;offset=0;revision++;
    }catch(e){createError=e instanceof Error?e.message:'Ο λογαριασμός δεν δημιουργήθηκε.';}
    finally{password='';confirmPassword='';creating=false;}
  }


  async function setAccountActive(account:Entry){
    if(!browser||!permitted||statusPending||rolePending||resetBusy||loading||!page ||
      account.id===$auth.session?.user.id||account.role==='super_admin'||
      account.invitation_pending||!page.accounts.some(item=>item.id===account.id))return;
    const actor=$auth.session?.user.id;
    const next=!account.active;
    if(!window.confirm(next
      ? 'Επανενεργοποίηση «'+account.name+'» με τους προηγούμενους ρόλους και οργανισμούς; Οι παλιές συνεδρίες παραμένουν ανακλημένες.'
      : 'Απενεργοποίηση «'+account.name+'»; Όλες οι τρέχουσες συνεδρίες θα ανακληθούν και η σύνδεση θα απαγορευτεί.'))return;
    statusPending=account.id;statusError='';statusNotice='';
    try{
      const response=await fetch('/api/admin/access/users/status',{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({id:account.id,expected_role:account.role,
          expected_active:account.active,active:next})
      });
      if(actor!==$auth.session?.user.id)return;
      if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
      if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε ή ο λογαριασμός δεν επιτρέπεται.');}
      if(response.status===409){revision++;throw Error('Η κατάσταση άλλαξε. Ανανεώστε τον κατάλογο.');}
      if(!response.ok)throw Error('Η αλλαγή κατάστασης δεν αποθηκεύτηκε.');
      const result:unknown=await response.json();
      if(!result||typeof result!=='object'||Array.isArray(result)||
        !('id' in result)||result.id!==account.id||
        !('role' in result)||result.role!==account.role||
        !('active' in result)||result.active!==next)
        throw Error('Η αλλαγή κατάστασης δεν επαληθεύτηκε.');
      statusNotice=next?'Ο λογαριασμός επανενεργοποιήθηκε.':'Ο λογαριασμός απενεργοποιήθηκε και οι συνεδρίες του ανακλήθηκαν.';
      revision++;
    }catch(e){statusError=e instanceof Error?e.message:'Η αλλαγή κατάστασης απέτυχε.';}
    finally{statusPending='';}
  }

  async function changeAccountRole(account:Entry){
    const nextRole=roleDrafts[account.id]??account.role;
    if(!browser||!permitted||rolePending||statusPending||resetBusy||loading||!page ||
      account.id===$auth.session?.user.id||account.role==='super_admin'||
      account.invitation_pending||nextRole===account.role||
      !roleChoices.some(([value])=>value===nextRole)||
      !page.accounts.some(item=>item.id===account.id&&item.role===account.role&&
        item.active===account.active))return;
    const actor=$auth.session?.user.id;
    if(!window.confirm('Αλλαγή ρόλου «'+account.name+'» από '+
      account.role+' σε '+nextRole+'; Οι ενεργές συνεδρίες θα ανακληθούν. '+
      'Εάν υπάρχουν αναθέσεις πόλης, τοποθεσίας, ομάδας, προσωπικού ή ενεργό POS, '+
      'η αλλαγή θα απορριφθεί μέχρι να αφαιρεθούν χωριστά.'))return;
    rolePending=account.id;roleError='';roleNotice='';
    try{
      const response=await fetch('/api/admin/access/users/role',{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({id:account.id,expected_role:account.role,
          expected_active:account.active,next_role:nextRole})
      });
      if(actor!==$auth.session?.user.id)return;
      if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
      if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση δεν επιτρέπεται για αυτόν τον λογαριασμό.');}
      if(response.status===409){
        const body:unknown=await response.json().catch(()=>null);
        if(body&&typeof body==='object'&&'code' in body&&
          body.code==='managed_admin_role_assignments_exist')
          throw Error('Αφαιρέστε τις αναθέσεις πόλης, τοποθεσίας, ομάδας και προσωπικού και ανακαλέστε τυχόν ενεργούς χειριστές POS.');
        revision++;throw Error('Ο λογαριασμός άλλαξε. Ανανεώστε και επιλέξτε ξανά ρόλο.');
      }
      if(response.status===503)throw Error('Η ασφαλής αλλαγή ρόλων δεν είναι διαθέσιμη.');
      if(!response.ok)throw Error('Δεν ήταν δυνατή η αλλαγή ρόλου.');
      const result:unknown=await response.json();
      if(!result||typeof result!=='object'||Array.isArray(result)||
        !('id' in result)||result.id!==account.id||
        !('role' in result)||result.role!==nextRole||
        !('active' in result)||result.active!==account.active)
        throw Error('Ο νέος ρόλος δεν επαληθεύτηκε.');
      roleDrafts={...roleDrafts,[account.id]:nextRole};
      roleNotice='Ο ρόλος άλλαξε. Οι παλιές συνεδρίες ανακλήθηκαν και απαιτείται νέα σύνδεση.';
      revision++;
    }catch(e){roleError=e instanceof Error?e.message:'Η αλλαγή ρόλου απέτυχε.';}
    finally{rolePending='';}
  }

  const organizationName=(id:string)=>id==='lefteria_fc'?'Lefteria FC':
    id==='lefteria_fc_academy'?'Lefteria FC Academy':'Μη επαληθευμένος οργανισμός';
  function isValid(value:unknown,wantedOffset:number):value is UserPage {
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const p=value as Record<string,unknown>;
    if(p.offset!==wantedOffset||p.limit!==pageSize||
      !Number.isSafeInteger(p.total)||(p.total as number)<0||
      !Array.isArray(p.accounts)||p.accounts.length>pageSize)return false;
    const ids=new Set<string>();
    return p.accounts.every((entry:unknown)=>{
      if(!entry||typeof entry!=='object'||Array.isArray(entry))return false;
      const item=entry as Record<string,unknown>;
      if(typeof item.id!=='string'||!/^[0-9a-f]{8}-[0-9a-f-]{27,}$/.test(item.id)||
         ids.has(item.id)||typeof item.name!=='string'||item.name.length>200||
         !isAdminRole(item.role)||typeof item.active!=='boolean'||
         typeof item.invitation_pending!=='boolean'||
         !Array.isArray(item.organizations)||item.organizations.length>2||
         !item.organizations.every((owner:unknown)=>owner==='lefteria_fc'||owner==='lefteria_fc_academy'))return false;
      ids.add(item.id);
      return true;
    });
  }
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  $effect(()=>{
    // The "new staff/account" action is available only to the actual
    // Super Admin; direct navigation does not change authorization.
    if(!browser||!permitted||requestedCreateOpened||
      routePage.url.searchParams.get('new')!=='1')return;
    requestedCreateOpened=true;
    showCreate=true;
  });

  $effect(()=>{
    const authorized=permitted,actor=$auth.session?.user.id,wantedOffset=offset,changed=revision;
    const term=appliedSearch,role=appliedRole,state=appliedState;
    void actor;void changed;
    page=null;roleDrafts={};roleEditor='';
    untrack(()=>closeReset());loading=false;error='';
    if(!browser||!authorized)return;
    const controller=new AbortController();
    loading=true;
    untrack(()=>void(async()=>{
      try {
        const query=new URLSearchParams({offset:String(wantedOffset),limit:String(pageSize)});
        if(term)query.set('search',term);
        if(role!=='all')query.set('role',role);
        if(state!=='all')query.set('state',state);
        const response=await fetch('/api/admin/access/users?'+query,{
          credentials:'same-origin',cache:'no-store',signal:controller.signal,
          headers:{Accept:'application/json'}
        });
        if(controller.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){void auth.bootstrap();throw new Error('Τα δικαιώματα πρόσβασης άλλαξαν.');}
        if(!response.ok)throw new Error('Ο κατάλογος λογαριασμών δεν είναι διαθέσιμος.');
        const raw:unknown=await response.json();
        if(!isValid(raw,wantedOffset)||raw.accounts.some(account=>!account.organizations.length||!account.organizations.every(owner=>availableOwners.some(org=>org.id===owner))||(role!=='all'&&account.role!==role)||(state==='active'&&(!account.active||account.invitation_pending))||(state==='inactive'&&(account.active||account.invitation_pending))||(state==='invited'&&!account.invitation_pending)))throw new Error('Μη επαληθευμένη απάντηση λογαριασμών.');
        if(!controller.signal.aborted)page=raw;
      }catch(e){
        if(!controller.signal.aborted)error=e instanceof Error?e.message:'Σφάλμα καταλόγου.';
      }finally{if(!controller.signal.aborted)loading=false;}
    })());
    return()=>controller.abort();
  });
</script>

<svelte:head>
  <title>Χρήστες & δικαιώματα | Διαχείριση Λευτεριά FC</title>
  <meta name="robots" content="noindex,nofollow"/>
</svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="users"
    busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <section class="access-directory admin-route-workspace" data-testid="admin-users-directory">
      <header class="admin-workspace-intro">
        <h1 class="admin-repeat-title">Χρήστες & δικαιώματα</h1>
      </header>
      {#if !permitted}
        <div class="admin-panel" role="alert" data-testid="admin-users-forbidden">
          Απαιτείται επαληθευμένος ρόλος Super Admin.
        </div>
      {:else}
        <section class="admin-panel access-create-panel" data-testid="admin-managed-user-creation">
          <div class="access-create-head">
            <h2>{showCreate?'Νέος λογαριασμός διαχείρισης':'Κατάλογος λογαριασμών'}</h2>
            <ContextHint label="Πληροφορίες & δικαιώματα" context={$auth.session?.user.id}>
              <p>Ο κατάλογος και τα σύνολα αφορούν λογαριασμούς για τους οποίους έχετε πρόσβαση σε όλους τους οργανισμούς.</p>
              <p>Ορίστε αρχικό κωδικό, ρόλο και οργανισμούς κατά τη δημιουργία. Οι προσκλήσεις δεν είναι διαθέσιμες.</p>
              <p>Μόνο ο Super Admin ενεργοποιεί και απενεργοποιεί λογαριασμούς. Πριν αλλάξετε ρόλο, αφαιρέστε αναθέσεις πόλης, τοποθεσίας, ομάδας και προσωπικού και ανακαλέστε τους ενεργούς χειριστές POS. Η αλλαγή τερματίζει τις συνεδρίες.</p>
            </ContextHint>
            <button type="button" class="admin-secondary" disabled={creating}
              onclick={()=>{showCreate=!showCreate;createError='';if(!showCreate){password='';confirmPassword='';}}}
              aria-expanded={showCreate} data-testid="admin-create-account-toggle">
              {showCreate?'Κλείσιμο':'Νέος λογαριασμός'}
            </button>
          </div>
          {#if createNotice}<p class="access-create-success" role="status" data-testid="admin-created-account">{createNotice}</p>{/if}
          {#if provisionedAccountId &&
            ['manager','coach','editor','matchday_editor'].includes(provisionedRole)}
            <a class="admin-provision-follow-up"
              href={`/admin/territories?organization_id=${encodeURIComponent(provisionedOwner)}&account_id=${encodeURIComponent(provisionedAccountId)}#delegated-access`}
              data-testid="admin-new-account-scope-link">
              Επόμενο βήμα · ανάθεση πόλης, τοποθεσίας ή ομάδας ↗
            </a>
          {/if}
          {#if createError}<p role="alert" class="access-create-error">{createError}</p>{/if}
          {#if showCreate}
            <form class="access-create-form" data-testid="admin-create-account-form" aria-busy={creating}
              onsubmit={e=>{e.preventDefault();void createAccount();}}>
              <h3>Στοιχεία χρήστη</h3>
              <label>Όνομα εμφάνισης
                <input type="text" bind:value={displayName} required maxlength="200" autocomplete="off" disabled={creating}/>
              </label>
              <label>Όνομα χρήστη
                <input type="text" bind:value={username} required minlength="3" maxlength="80"
                  autocomplete="off" autocapitalize="none" spellcheck="false" disabled={creating}/>
                <small>3–80 χαρακτήρες με λατινικά γράμματα ή αριθμούς.</small>
              </label>
              <h3>Πρόσβαση</h3>
              <label>Ρόλος πρόσβασης
                <select bind:value={accountRole} disabled={creating}>
                  {#each roleChoices as [id,label] (id)}<option value={id}>{label}</option>{/each}
                </select>
              </label>
              {#if accountRole==='footvers_manager'}
                <p>Μόνο FootVers · ΛΕΥΤΕΡΙΑ FC. Ο ρόλος δεν περιλαμβάνει πρόσβαση σε άλλες λειτουργίες του συλλόγου.</p>
              {:else}
              <fieldset disabled={creating} class="access-owner-options">
                <legend>{accountRole==='cashier'?'Επιλέξτε έναν οργανισμό':'Επιλέξτε τουλάχιστον έναν οργανισμό'}</legend>
                {#each availableOwners as org (org.id)}
                  <label><input type="checkbox" checked={selectedOwners.includes(org.id)}
                    disabled={accountRole==='cashier'&&selectedOwners.length===1&&!selectedOwners.includes(org.id)}
                    onchange={e=>ownerToggle(org.id,e.currentTarget.checked)}/>{org.name}</label>
                {/each}
                {#if accountRole==='cashier'&&selectedOwners.length>1}
                  <p role="alert" class="admin-error">Για τον ταμία κρατήστε μόνο έναν οργανισμό.</p>
                {/if}
              </fieldset>
              {/if}
              <h3>Αρχικός κωδικός</h3>
              <label>Κωδικός πρόσβασης
                <input type="password" bind:value={password} required minlength="12" maxlength="72"
                  autocomplete="new-password" disabled={creating}/>
                <small>12–72 χαρακτήρες, έως 72 bytes.</small>
              </label>
              <label>Επιβεβαίωση κωδικού
                <input type="password" bind:value={confirmPassword} required minlength="12" maxlength="72"
                  autocomplete="new-password" disabled={creating}/>
              </label>
              <p class="admin-muted">Δώστε τον κωδικό με ασφαλή τρόπο. Δεν θα εμφανιστεί ξανά.</p>
              <button class="admin-primary" type="submit" disabled={creating||selectedOwners.length===0||(accountRole==='cashier'&&selectedOwners.length!==1)}
                data-testid="admin-managed-user-submit">
                {creating?'Δημιουργία…':'Δημιουργία λογαριασμού'}
              </button>
            </form>
          {/if}
        </section>
        {#if roleError}<p role="alert" class="access-create-error" data-testid="admin-account-role-error">{roleError}</p>{/if}
        {#if roleNotice}<p role="status" class="access-create-success" data-testid="admin-account-role-success">{roleNotice}</p>{/if}
        {#if statusError}<p role="alert" class="access-create-error" data-testid="admin-account-status-error">{statusError}</p>{/if}
        {#if statusNotice}<p role="status" class="access-create-success" data-testid="admin-account-status-success">{statusNotice}</p>{/if}
        <form class="access-filters admin-panel" aria-label="Φίλτρα καταλόγου λογαριασμών" data-testid="admin-account-filters" onsubmit={event=>{event.preventDefault();applyFilters();}}>
          <label>Αναζήτηση ονόματος<input type="search" bind:value={searchDraft} maxlength="100" placeholder="Όνομα εμφάνισης" disabled={resetBusy||!!statusPending||!!rolePending||creating}/></label>
          <label>Ρόλος<select bind:value={roleDraft} disabled={resetBusy||!!statusPending||!!rolePending||creating}><option value="all">Όλοι οι ρόλοι</option><option value="super_admin">Super Admin</option>{#each roleChoices as [id,label] (id)}<option value={id}>{label}</option>{/each}</select></label>
          <label>Κατάσταση<select bind:value={stateDraft} disabled={resetBusy||!!statusPending||!!rolePending||creating}><option value="all">Όλες</option><option value="active">Ενεργοί</option><option value="inactive">Ανενεργοί</option><option value="invited">Εκκρεμεί πρόσκληση</option></select></label>
          <div class="access-filter-actions"><button type="submit" class="admin-primary" disabled={resetBusy||!!statusPending||!!rolePending||creating}>Αναζήτηση</button><button type="button" class="admin-secondary" disabled={resetBusy||!!statusPending||!!rolePending||creating} onclick={clearFilters}>Καθαρισμός</button></div>
        </form>
        <div class="access-filter-state" role="status">
          {#if filtersChanged}
            Τα φίλτρα άλλαξαν. Πατήστε «Αναζήτηση» για εφαρμογή.
          {:else if filtered}
            Ενεργά φίλτρα · Πατήστε «Καθαρισμός» για όλους τους λογαριασμούς.
          {/if}
        </div>
        {#if resetNotice}<p role="status" class="access-create-success" data-testid="managed-password-reset-success">{resetNotice}</p>{/if}
        {#if resetTarget}
          <section class="admin-panel" data-testid="managed-password-reset">
            <h2>Επαναφορά κωδικού · {resetTarget.name}</h2>
            <form class="access-create-form" onsubmit={event=>{event.preventDefault();void resetPassword();}}>
              <label>Δικός σας τρέχων κωδικός<input type="password" autocomplete="current-password" bind:value={resetCurrent} maxlength="4096" required disabled={resetBusy}/></label>
              <label>Νέος κωδικός χρήστη<input type="password" autocomplete="new-password" bind:value={resetNext} minlength="12" maxlength="72" required disabled={resetBusy}/></label>
              <label>Επιβεβαίωση νέου κωδικού<input type="password" autocomplete="new-password" bind:value={resetConfirm} minlength="12" maxlength="72" required disabled={resetBusy}/></label>
              {#if resetError}<p role="alert">{resetError}</p>{/if}
              <div class="access-filter-actions"><button type="submit" class="admin-primary" disabled={resetBusy||loading}>Επαναφορά & ανάκληση συνεδριών</button><button type="button" class="admin-secondary" disabled={resetBusy} onclick={cancelReset}>Ακύρωση</button></div>
            </form>
          </section>
        {/if}
        <div class="access-toolbar">
          {#if page}
            <span role="status">{page.total} {filtered?(page.total===1?'αποτέλεσμα':'αποτελέσματα'):(page.total===1?'λογαριασμός':'λογαριασμοί')}</span>
          {/if}
          {#if !error}
            <button type="button" class="admin-secondary" disabled={loading||resetBusy}
              onclick={()=>revision++}>Ανανέωση καταλόγου</button>
          {/if}
        </div>
        {#if loading}
          <div class="admin-panel" role="status">Φόρτωση επαληθευμένων χρηστών…</div>
        {:else if error}
          <div class="admin-panel" role="alert">
            <p>{error}</p>
            <button type="button" class="admin-secondary" onclick={()=>revision++}>Δοκίμασε ξανά</button>
          </div>
        {:else if page}
          <div class="admin-panel">
            {#if page.accounts.length===0}
              <p>{filtered?'Δεν βρέθηκαν λογαριασμοί με αυτά τα φίλτρα.':'Δεν βρέθηκαν λογαριασμοί σε αυτή τη σελίδα.'}</p>
            {:else}
              <ul class="access-list" data-testid="admin-users-list">
                {#each page.accounts as account (account.id)}
                  <li>
                    <div><strong>{account.name || 'Χωρίς εμφανιζόμενο όνομα'}</strong>
                      <span class="admin-role-label">{ADMIN_ROLE_NAMES[account.role as keyof typeof ADMIN_ROLE_NAMES]}</span></div>
                    <div class="access-status">
                      <span>{account.active?'Ενεργός':'Ανενεργός'}</span>
                      {#if account.invitation_pending}<span>Εκκρεμεί πρόσκληση</span>{/if}
                    </div>
                    <div class="access-organizations">
                      {#each account.organizations as org (org)}
                        <span>{organizationName(org)}</span>
                      {/each}
                      {#if !account.organizations.length}<span>Χωρίς οργανισμό</span>{/if}
                    </div>
                    <div class="account-menu" id={'account-actions-'+account.id}>
                      <RecordActions disabled={!!roleEditor||!!resetTarget} label={'Ενέργειες λογαριασμού: '+(account.name||'Χωρίς εμφανιζόμενο όνομα')} context={JSON.stringify([$auth.session.user.id,$auth.session.user.role,availableOwners.map(o=>o.id),account.id,account.role,account.active,account.invitation_pending])}>
                        {#snippet more()}
                          {#if permitted&&$auth.session}
                            {#if account.role!=='super_admin' && !account.invitation_pending && account.id!==$auth.session.user.id}
                              <button type="button" disabled={resetBusy||!!statusPending||!!rolePending||loading} data-testid="admin-role-open"
                                onclick={()=>void editRole(account)}>Αλλαγή ρόλου</button>
                            {/if}
                            {#if !resetTarget&&!resetBusy&&!statusPending&&!rolePending&&!creating}
                              {#each managedAccountAccessLinks(account,$auth.session.user.id,$auth.session.user.role,availableOwners.map(o=>o.id)) as link (link.owner)}
                                <a class="admin-secondary access-assignment-link" href={link.href} data-sveltekit-reload data-testid="managed-account-access-link">Αναθέσεις · {organizationName(link.owner)} ›</a>
                              {/each}
                            {/if}
                            {#if account.role!=='super_admin' && !account.invitation_pending && account.id!==$auth.session.user.id}
                              <button type="button" class="admin-secondary access-status-button"
                                data-danger={account.active?true:undefined} data-testid="admin-account-status-toggle"
                                disabled={resetBusy||!!statusPending||!!rolePending||loading}
                                onclick={()=>void setAccountActive(account)}>
                                {statusPending===account.id?'Αποθήκευση…':account.active?'Απενεργοποίηση':'Επανενεργοποίηση'}
                              </button>
                              <button type="button" class="admin-secondary access-status-button" data-danger data-testid="managed-password-reset-open" disabled={resetBusy||!!statusPending||!!rolePending||loading} onclick={()=>openReset(account)}>Επαναφορά κωδικού</button>
                            {/if}
                          {/if}
                        {/snippet}
                      </RecordActions>
                    </div>
                    {#if roleEditor===account.id && account.role!=='super_admin' && !account.invitation_pending && account.id!==$auth.session.user.id}
                      <div class="access-role-controls">
                        <label for={'change-role-'+account.id}>Αλλαγή ρόλου</label>
                        <select id={'change-role-'+account.id}
                          data-testid="admin-account-role-select"
                          value={roleDrafts[account.id]??account.role}
                          disabled={resetBusy||!!rolePending||!!statusPending||loading}
                          onchange={e=>{
                            roleDrafts={...roleDrafts,[account.id]:e.currentTarget.value};
                            roleError='';roleNotice='';
                          }}>
                          {#each roleChoices as [value,label] (value)}
                            <option value={value}>{label}</option>
                          {/each}
                        </select>
                        <button type="button" class="admin-secondary access-status-button"
                          data-testid="admin-account-role-submit"
                          disabled={resetBusy||!!rolePending||!!statusPending||loading||
                            (roleDrafts[account.id]??account.role)===account.role}
                          onclick={()=>void changeAccountRole(account)}>
                          {rolePending===account.id?'Αποθήκευση…':'Αποθήκευση ρόλου'}
                        </button>
                        <button type="button" class="admin-secondary" disabled={!!rolePending}
                          onclick={()=>void cancelRole(account)}>Άκυρο</button>
                      </div>
                    {/if}
                  </li>
                {/each}
              </ul>
            {/if}
            <nav class="admin-pager access-pages" aria-label="Σελίδες λογαριασμών">
              <span>{page.total===0?0:offset+1}–{Math.min(offset+page.accounts.length,page.total)} από {page.total}</span>
              <button type="button" class="admin-secondary" disabled={loading||resetBusy||offset===0}
                onclick={()=>offset=Math.max(0,offset-pageSize)}>Προηγούμενη</button>
              <button type="button" class="admin-secondary" disabled={loading||resetBusy||offset+pageSize>=page.total}
                onclick={()=>offset+=pageSize}>Επόμενη</button>
            </nav>
          </div>
        {/if}
      {/if}
    </section>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
  .admin-provision-follow-up{display:inline-flex;align-items:center;min-height:44px;padding:10px 15px;margin:5px 0 14px;border:1px solid var(--admin-accent-border);background:var(--admin-tint);color:var(--admin-accent);font-weight:800;text-decoration:none}
  .admin-provision-follow-up:focus-visible{outline:3px solid var(--admin-accent-border);outline-offset:3px}
  .access-directory{width:100%;max-width:none;min-width:0;margin:0}
  .access-directory h1{margin:0 0 6px}
  .access-toolbar,.access-pages{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:12px;margin:18px 0}
  .access-filters{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,180px),1fr));gap:12px;align-items:end}.access-filters label{display:grid;gap:6px;min-width:0}.access-filters :is(input,select){width:100%;box-sizing:border-box;min-height:44px;background:var(--admin-soft);border:1px solid var(--admin-border);color:var(--admin-text);padding:8px;border-radius:6px}.access-filter-actions{display:flex;flex-wrap:wrap;gap:8px}
  .access-list{list-style:none;margin:0;padding:0}
  .access-list li{display:grid;grid-template-columns:minmax(0,1.2fr) minmax(0,1fr) minmax(0,1.5fr) 44px;gap:10px;align-items:center;border-bottom:1px solid var(--admin-line);padding:10px 0}
  .access-list li>.account-menu{grid-column:4;grid-row:1}
  .access-list li>div{display:grid;gap:5px;min-width:0}
  .access-list strong{font-size:16px;overflow-wrap:anywhere}
  .access-list span{font-size:14px;color:var(--admin-muted)}
  .access-status span:first-child{color:var(--admin-accent)}
  .access-status-button{justify-self:start;min-height:44px;font-size:13px}
  .access-list li>.access-role-controls{grid-column:1/-1;display:flex;align-items:center;gap:8px;flex-wrap:wrap}
  .access-role-controls label{color:var(--admin-muted);font-size:13px;font-weight:700}
  .access-role-controls select{width:100%;max-width:250px;min-height:44px;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-border);border-radius:6px;padding:7px}
  .access-assignment-link{display:inline-flex;align-items:center;min-height:44px;text-decoration:none;overflow-wrap:anywhere;white-space:normal;justify-content:start;padding:8px 12px}
  .access-pages span{margin-right:auto}
  @media(max-width:690px){
    .access-list li{grid-template-columns:minmax(0,1fr) minmax(0,.8fr) 44px;gap:4px 8px}
    .access-list li>.account-menu{grid-column:3;grid-row:1/3}
    .access-organizations{grid-column:1/3}
    .access-status span{overflow-wrap:anywhere}
  }

  .access-directory .access-create-panel{margin:0;padding:0 0 12px;background:none;border:0}
  .access-create-head{display:flex;align-items:center;justify-content:space-between;gap:10px;flex-wrap:wrap}
  .access-create-head h2{margin:0}
  .access-create-head button{color:var(--admin-gold);border-color:var(--admin-accent-border);background:var(--admin-tint)}
  .access-directory .access-filters{margin:0;grid-template-columns:repeat(2,minmax(0,1fr));font-size:.875rem}
  .access-filters label:first-child,.access-filters .access-filter-actions{grid-column:1/-1}
  .access-filters .access-filter-actions button{flex:1}
  .access-filter-state{font-size:.875rem;color:var(--admin-gold)}
  .access-filter-state:not(:empty){padding:10px 0 0}
  .access-toolbar span{font:700 1.2rem var(--admin-display)}
  @media(min-width:1200px){
    .access-directory .access-filters{grid-template-columns:1.35fr 1fr 1fr auto}
    .access-filters label:first-child,.access-filters .access-filter-actions{grid-column:auto}
  }
  @media(max-width:480px){.access-create-head button{width:100%}}
  @media(max-width:360px){.access-directory .access-filters{grid-template-columns:1fr}}
  .access-create-form>h3{grid-column:1/-1;margin:0;padding-top:16px;border-top:1px solid var(--admin-line);font-size:1rem}
  .access-create-form>label small{color:var(--admin-muted);font-weight:400;font-size:.8125rem;line-height:1.45}
  .access-create-panel .access-create-form>label :is(input,select){min-width:0;font-size:1rem}
  .access-create-form{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;width:100%;max-width:none;min-width:0;margin-top:12px}
  .access-create-form>label{display:flex;flex-direction:column;gap:7px;color:var(--admin-text);font-size:13px;font-weight:700}
  .access-create-form :is(input,select){min-height:46px;width:100%;background:var(--admin-surface);color:var(--admin-text);
    border:1px solid var(--admin-accent-border);border-radius:4px;padding:9px 12px;font:inherit}
  .access-create-form .access-owner-options{display:grid;min-width:0;gap:0;
    margin:0;border:1px solid var(--admin-line);align-items:center;padding:4px 12px}
  .access-owner-options legend{font-size:13px;color:var(--admin-accent)}
  .access-owner-options label{display:flex;align-items:center;gap:8px;font-size:13px;min-height:44px;overflow-wrap:anywhere;cursor:pointer}
  .access-owner-options input[type="checkbox"]{min-height:20px;width:20px;flex-shrink:0;accent-color:var(--admin-accent)}
  .access-create-form>.admin-muted{grid-column:1/-1;font-size:12px;line-height:1.6}
  .access-create-form>button{grid-column:1/-1;justify-self:start;min-height:46px}
  .access-create-success{margin:16px 0;color:var(--admin-success-ink);border-left:3px solid var(--admin-success-border);padding:12px 15px}
  .access-create-error{margin:16px 0;color:var(--admin-error-ink);border-left:3px solid var(--admin-error-border);padding:12px 15px}
  @media(max-width:730px){
    .access-create-form{grid-template-columns:minmax(0,1fr)}
    .access-create-panel button{width:100%}
  }
</style>
