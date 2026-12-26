<script lang="ts">
  import RecordActions from '../../public/RecordActions.svelte';
  import { tick, untrack } from 'svelte';
  import { childProfileHref } from '../parent-child-progress.ts';
  import MobileIcon from './MobileIcon.svelte';
  import type { components } from '../../api/schema';
  import './mobile-theme.css';

  type Family = components['schemas']['ParentFamilyResult'];
  type OutgoingInvitations = components['schemas']['ParentOutgoingInvitationsResult'];
  type ActiveDelegations = components['schemas']['ParentActiveDelegationsResult'];
  type GuardianPermission = {
    id:string;player_id:string;organization_id:string;kind:'guardian';
    status:'granted';expires_at:null;recipient_hint:string
  };
  type GuardianPermissions = {items:GuardianPermission[]};

  interface Props {
    family: Family | null;
    parentName?: string;
    parentPhone?: string;
    settingsPage?: boolean;
    guardianPermissions?: GuardianPermissions|null;
    guardianStatus?: 'idle'|'loading'|'ready'|'error';
    guardianError?: string|null;
    guardianPending?: boolean;
    guardianRevokingId?: string|null;
    onLoadGuardianPermissions?: ()=>boolean|Promise<boolean>;
    onCreatePermission?: (playerId:string,kind:'player'|'guardian',
      phone:string,requestId:string)=>boolean|Promise<boolean>;
    onCreateManyGuardian?: (children:Array<{player_id:string;request_id:string}>,
      phone:string)=>boolean|Promise<boolean>;
    onRevokeGuardianPermission?: (id:string)=>boolean|Promise<boolean>;
    status: 'idle' | 'loading' | 'ready' | 'error';
    error: string | null;
    busy?: boolean;
    onLoad: () => boolean | Promise<boolean>;
    onCalendar: (playerId: string) => void | Promise<void>;
    onNavigate?: (href:string) => void | Promise<void>;
    outgoingInvitations?: OutgoingInvitations | null;
    outgoingStatus?: 'idle' | 'loading' | 'ready' | 'error';
    outgoingError?: string | null;
    onLoadOutgoing?: () => boolean | Promise<boolean>;
    onCancelOutgoing?: (invitationId: string) => boolean | Promise<boolean>;
    outgoingCancellingId?: string | null;
    outgoingCancelError?: string | null;
    onRevokeDelegation?: (playerId: string) => boolean | Promise<boolean>;
    revokingPlayerId?: string | null;
    revokeError?: string | null;
    revokeSuccess?: string | null;
    activeDelegations?: ActiveDelegations | null;
    activeStatus?: 'idle' | 'loading' | 'ready' | 'error';
    activeError?: string | null;
    onLoadActive?: () => boolean | Promise<boolean>;
  }

  let { family, parentName, parentPhone, settingsPage = false, status, error, busy = false, onLoad, onCalendar, onNavigate,
    guardianPermissions=null,guardianStatus='idle',guardianError=null,
    guardianPending=false,guardianRevokingId=null,onLoadGuardianPermissions,
    onCreatePermission,onCreateManyGuardian,onRevokeGuardianPermission,
    outgoingInvitations = null, outgoingStatus = 'idle', outgoingError = null,
    onLoadOutgoing, onCancelOutgoing, outgoingCancellingId = null,
    outgoingCancelError = null, onRevokeDelegation,
    revokingPlayerId = null, revokeError = null, revokeSuccess = null,
    activeDelegations = null, activeStatus = 'idle', activeError = null,
    onLoadActive }: Props = $props();
  let permissionType=$state<'player'|'guardian'>('player');
  let permissionChild=$state('');
  let permissionPhone=$state('');
  let showParentPhone = $state(false);
  let permissionInput = $state<HTMLInputElement>();
  let requestId=$state('');
  let bulkRequest=$state<{
    key:string;items:Array<{player_id:string;request_id:string}>
  }|null>(null);
  function clearPermissionDraft(){
    requestId='';bulkRequest=null;permissionNotice='';
  }
  let permissionNotice=$state('');
  let confirmingGuardianId=$state<string|null>(null);
  let confirmingId = $state<string | null>(null);
  let confirmingRevokeId = $state<string | null>(null);

  function refreshFamily() {
    permissionChild='';
    permissionPhone='';
    clearPermissionDraft();
    confirmingId=null;
    confirmingGuardianId=null;
    confirmingRevokeId=null;
    showParentPhone=false;
    return onLoad();
  }

  function followLink(event:MouseEvent & {currentTarget:HTMLAnchorElement}, open?:()=>void|Promise<void>) {
    if ((!open && !onNavigate) || event.button!==0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    if (open) void open();
    else void onNavigate?.(event.currentTarget.pathname + event.currentTarget.search);
  }

  // One child is automatically selected. Each additional child can
  // be granted separately, or all children can be selected together for
  // the same second parent. Individual records remain revocable.
  const resolvedChild=$derived(family?.children.length===1
    ? family.children[0].id : permissionChild);
  const childById=$derived(new Map(family?.children.map(child=>[child.id,child])));
  const linkedInvitations=$derived(outgoingStatus==='ready'
    ? outgoingInvitations?.items.filter(item=>childById.get(item.player_id)?.organization_id===item.organization_id) ?? [] : []);
  const linkedGuardians=$derived(guardianStatus==='ready'
    ? guardianPermissions?.items.filter(item=>childById.get(item.player_id)?.organization_id===item.organization_id) ?? [] : []);
  let submitting=$state(false);
  async function editChildAccess(childId:string) {
    if (!onCreatePermission || busy || submitting || guardianPending ||
        !family?.children.some(child=>child.id===childId)) return;
    if (permissionType!=='player' || resolvedChild!==childId) {
      permissionPhone='';
      clearPermissionDraft();
    }
    permissionType='player';
    permissionChild=childId;
    await tick();
    permissionInput?.focus();
  }
  async function createPermission() {
    if (!onCreatePermission || guardianPending || submitting || busy || !family ||
      !/^\+?[0-9 ()-]{8,24}$/.test(permissionPhone)) return;
    const children=permissionType==='guardian'&&resolvedChild==='all'
      ?family.children
      :family.children.filter(child=>child.id===resolvedChild);
    if(children.length===0)return;
    submitting=true;permissionNotice='';
    try{
      if(children.length>1){
        if(!onCreateManyGuardian||permissionType!=='guardian')return;
        const key=permissionPhone.trim()+':'+children.map(ch=>ch.id).join(',');
        if(bulkRequest?.key!==key)bulkRequest={
          key,items:children.map(child=>({
            player_id:child.id,request_id:crypto.randomUUID()
          }))
        };
        const ok=await onCreateManyGuardian(bulkRequest.items,permissionPhone);
        if(ok){
          permissionPhone='';clearPermissionDraft();
          permissionNotice='Η άδεια καταχωρίστηκε για όλα τα παιδιά. Ο παραλήπτης συνδέεται με επαληθευμένο κινητό.';
        }
      }else{
        const id=requestId||crypto.randomUUID();
        requestId=id;
        const ok=await onCreatePermission(children[0].id,permissionType,permissionPhone,id);
        if(ok){
          permissionPhone='';requestId='';
          permissionNotice=permissionType==='player'
            ?'Η πρόσκληση καταχωρίστηκε για το επιλεγμένο παιδί. Εκκρεμεί η αποδοχή της.'
            :'Η άδεια κηδεμόνα αποθηκεύτηκε. Ο παραλήπτης συνδέεται με επαληθευμένο κινητό.';
        }
      }
    }finally{submitting=false;}
  }
  async function returnToChildAfterRemoval(origin:Element|null, childId:string) {
    await tick();
    if (origin && !origin.isConnected && document.activeElement===document.body) {
      document.getElementById(id+'-calendar-'+childId)?.focus();
    }
  }
  async function confirmGuardianRevoke(permission:GuardianPermission) {
    if(!onRevokeGuardianPermission||guardianRevokingId)return;
    const origin = document.activeElement;
    if(await onRevokeGuardianPermission(permission.id)){
      confirmingGuardianId=null;
      permissionNotice='Η άδεια ανακλήθηκε.';
      await returnToChildAfterRemoval(origin,permission.player_id);
    }
  }
  async function confirmCancel(invitationId:string, childId:string) {
    if (!onCancelOutgoing || outgoingCancellingId) return;
    const origin = document.activeElement;
    if (await onCancelOutgoing(invitationId)) {
      confirmingId = null;
      await returnToChildAfterRemoval(origin,childId);
    }
  }
  async function confirmRevoke(childId: string) {
    if (!onRevokeDelegation || revokingPlayerId) return;
    const origin = document.activeElement;
    if (await onRevokeDelegation(childId)) {
      confirmingRevokeId = null;
      await returnToChildAfterRemoval(origin,childId);
    }
  }
  const id = $props.id();

  // A newly mounted parent view refreshes the canonical server relationship.
  // No locally cached player or browser-provided child ID is treated as a grant.
  $effect(() => {
    if (status === 'idle' && !busy) untrack(() => { void onLoad(); });
  });

  $effect(() => {
    if (status === 'ready' && family && activeStatus === 'idle' && onLoadActive && !busy) {
      untrack(() => { void onLoadActive(); });
    }
  });

  $effect(()=>{
    if(status==='ready'&&family&&guardianStatus==='idle'&&
      onLoadGuardianPermissions&&!busy){
      untrack(()=>{void onLoadGuardianPermissions();});
    }
  });

  // Never load outgoing records while the guardian-child source is missing.
  // Recheck the current parent identity and guardian role in the controller.
  $effect(() => {
    if (status === 'ready' && family && outgoingStatus === 'idle' && onLoadOutgoing && !busy) {
      untrack(() => { void onLoadOutgoing(); });
    }
  });

  function organizationLabel(value: string): string {
    return value === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC';
  }
  function teamTypeLabel(value: string): string {
    return value === 'Academy' ? 'Ακαδημία' : 'Πρώτη ομάδα';
  }
</script>

<section class="family-page app-destination" aria-labelledby={id + '-title'} data-testid="mobile-family">
  <header class="family-heading">
    <div>{#if settingsPage}<p class="eyebrow" lang="en">Family Settings</p>{/if}
      <h1 id={id + '-title'}>{settingsPage ? 'Οικογενειακές ρυθμίσεις' : 'Τα παιδιά μου'}</h1>
      <p>{settingsPage ? 'Πρόσβαση παιδιών, στοιχεία επικοινωνίας και ενημερώσεις της οικογένειας.' : 'Πρόγραμμα παιδιών και διαχείριση των οικογενειακών αδειών πρόσβασης.'}</p>
    </div>
    <button type="button" class="family-refresh" aria-label="Ανανέωση οικογένειας"
      disabled={busy || submitting || guardianPending || !!guardianRevokingId || !!revokingPlayerId || !!outgoingCancellingId || status==='loading' || status==='idle'} onclick={()=>void refreshFamily()}><MobileIcon name="refresh" size={16}/></button>
  </header>

  {#if status === 'loading' || status === 'idle'}
    <div class="family-notice" role="status" data-testid="family-loading">Φόρτωση οικογενειακών στοιχείων…</div>
  {:else if status === 'error'}
    <div class="family-notice family-error" role="alert" data-testid="family-unavailable">
      <p>{error ?? 'Τα οικογενειακά στοιχεία δεν είναι προσωρινά διαθέσιμα.'}</p>
      <button type="button" disabled={busy} onclick={() => void onLoad()}>Δοκιμή ξανά</button>
    </div>
  {:else if family}
    <section class="family-panel" aria-labelledby={id+'-children'}>
    <h2 class="panel-title" class:visually-hidden={!settingsPage} id={id+'-children'}><MobileIcon name="users" size={18}/>Τα παιδιά μου <small>{family.children.length}</small></h2>
    {#if family.children.length === 0}
      <p class="family-notice" data-testid="family-empty">Δεν υπάρχουν επαληθευμένες συνδέσεις παιδιών για αυτόν τον λογαριασμό.</p>
    {:else}
      <div class="family-children" data-testid="family-children">
        {#each family.children as child (child.id)}
          {@const active = activeStatus === 'ready' && activeDelegations?.items.some(item =>
            item.player_id === child.id && item.organization_id === child.organization_id)}
          {@const pending = linkedInvitations.find(item=>item.player_id===child.id)}
          <article class="family-child" id={id+'-access-'+child.id} tabindex="-1" data-testid="family-child">
            <a class="child-identity" id={id+'-calendar-'+child.id} href={busy ? undefined : '/app?'+new URLSearchParams({tab:'calendar',player_id:child.id})}
              aria-label={`Πρόγραμμα για ${child.name}`} aria-disabled={busy}
              onclick={(event)=>{ if (!busy) followLink(event,()=>onCalendar(child.id)); }} data-testid="family-child-calendar">
              <span class="family-child-avatar" aria-hidden="true"><MobileIcon name="user" size={22}/></span>
              <div><h3>{child.name}</h3><p>{#if child.team_type==='Academy' && child.organization_id==='lefteria_fc_academy'}{organizationLabel(child.organization_id)}{:else}{teamTypeLabel(child.team_type)} · {organizationLabel(child.organization_id)}{/if}</p></div>
              <span class="child-schedule"><MobileIcon name="calendar" size={15}/><span>Πρόγραμμα</span></span>
            </a>
            <div class="family-child-body">
              <a class="family-calendar-link" href={busy ? undefined : childProfileHref(child.id)} aria-disabled={busy}
                onclick={followLink} data-testid="family-child-profile"><MobileIcon name="user" size={15}/>Προφίλ παίκτη</a>
              {#if active}
                <p class="active-access"><MobileIcon name="shield" size={15}/>Ενεργή πρόσβαση παίκτη</p>
              {/if}
              {#if pending}
                <a class="pending-access" href={'#'+id+'-pending-'+pending.id}>Προβολή εκκρεμούς καταχώρισης για {child.name}<MobileIcon name="arrow" size={14}/></a>
              {:else if !active && onCreatePermission}
                <p>Προσθέστε το δικό του κινητό για πρόσβαση στο προφίλ παίκτη με κωδικό επιβεβαίωσης.</p>
              {/if}
              <RecordActions label={'Πρόσβαση παιδιού: '+child.name} context={`${id}:${child.id}:${!!active}:${!!pending}:${!!onCreatePermission}:${!!onRevokeDelegation}`}>
                {#snippet more()}
              {#if onCreatePermission}
                {@const actionLabel = active || pending ? 'Νέα πρόσκληση παίκτη' : 'Προσθήκη κινητού παιδιού'}
                <button type="button" class="family-access" disabled={busy||submitting||guardianPending}
                  aria-label={actionLabel+' · '+child.name} onclick={()=>void editChildAccess(child.id)}>
                  <MobileIcon name="phone" size={15}/>{actionLabel}
                </button>
              {/if}
                {#if onRevokeDelegation&&active&&confirmingRevokeId!==child.id}
                  <button type="button" class="family-cancel-start"
                    disabled={busy || !!revokingPlayerId} data-testid="family-revoke-start"
                    aria-label={'Ανάκληση οικογενειακής πρόσβασης για ' + child.name}
                    onclick={() => { confirmingRevokeId = child.id; }}>Ανάκληση οικογενειακής πρόσβασης</button>
                {/if}
                {/snippet}
              </RecordActions>
              {#if onRevokeDelegation && active}
                {#if confirmingRevokeId === child.id}
                  <div class="family-cancel-confirm" data-testid="family-revoke-confirm">
                    <p>Να ανακληθεί η ενεργή πρόσβαση οικογενειακής σύνδεσης για {child.name};</p>
                    <div class="family-cancel-actions">
                      <button type="button" disabled={busy || !!revokingPlayerId}
                        data-testid="family-revoke-back" onclick={() => { confirmingRevokeId = null; }}>Όχι</button>
                      <button type="button" disabled={busy || !!revokingPlayerId}
                        data-testid="family-revoke-submit" onclick={() => void confirmRevoke(child.id)}>
                        {revokingPlayerId === child.id ? 'Ανάκληση…' : 'Ναι, ανάκληση'}
                      </button>
                    </div>
                  </div>
                {/if}
              {/if}
            </div>
          </article>
        {/each}
      </div>
    {/if}
    </section>
    {#if settingsPage && parentName}
      <section class="family-panel family-account" aria-labelledby={id+'-account'}>
        <h2 class="panel-title" id={id+'-account'}><MobileIcon name="user" size={17}/>Στοιχεία γονέα</h2>
        <p>{parentName}</p>
        {#if parentPhone}
          <details class="account-contact" bind:open={showParentPhone}><summary>Κινητό επικοινωνίας</summary>
            {#if showParentPhone}<p dir="ltr">{parentPhone}</p>{/if}
          </details>
        {/if}
        <a class="family-calendar-link" href="/app?tab=profile" onclick={followLink}><MobileIcon name="settings" size={15}/>Ρυθμίσεις λογαριασμού <MobileIcon name="arrow" size={14}/></a>
      </section>
      <a class="family-panel family-destination" href="/app?tab=profile&settings=notifications" onclick={followLink}>
        <MobileIcon name="bell" size={19}/><span><strong>Ειδοποιήσεις &amp; ενημερώσεις</strong><small>Διαχειριστείτε τις υπάρχουσες προτιμήσεις του λογαριασμού σας.</small></span><MobileIcon name="arrow" size={16}/>
      </a>
      <nav class="family-panel" aria-labelledby={id+'-management'}>
        <h2 class="panel-title" id={id+'-management'}>Διαχείριση οικογένειας</h2>
        <p class="management-hint">Η πρόσβαση σε παιδιά και οικονομικά ακολουθεί τις συνδέσεις που έχει ορίσει ο σύλλογος.</p>
        <a class="family-destination" href="/app?tab=children" onclick={followLink}><MobileIcon name="users" size={18}/><span><strong>Πρόγραμμα &amp; πρόσβαση παιδιών</strong><small>Άνοιξε το πρόγραμμα και τις άδειες για κάθε παιδί.</small></span><MobileIcon name="arrow" size={15}/></a>
        <a class="family-destination" href="/app?tab=financials" onclick={followLink}><MobileIcon name="wallet" size={18}/><span><strong>Οικονομικά &amp; αποδείξεις</strong><small>Δίδακτρα, ιστορικό πληρωμών και παραστατικά.</small></span><MobileIcon name="arrow" size={15}/></a>
        <a class="family-destination" href="/app?tab=chat" onclick={followLink}><MobileIcon name="messages" size={18}/><span><strong>Επικοινωνία οικογένειας</strong><small>Άνοιξε τις συνομιλίες της ομάδας σου.</small></span><MobileIcon name="arrow" size={15}/></a>
      </nav>
    {:else if parentName}
      <a class="family-panel family-destination" href="/app?tab=family" onclick={followLink}>
        <MobileIcon name="settings" size={18}/><span><strong>Οικογενειακές ρυθμίσεις</strong></span><MobileIcon name="arrow" size={15}/>
      </a>
    {/if}
    {#if family.children.length>0}
      <div class="app-split-pane">
      <section class="family-invitations app-surface family-permission-editor"
        aria-labelledby={id+'-permissions'} data-testid="family-permission-editor">
        <h2 id={id+'-permissions'}>Δώσε άδεια πρόσβασης</h2>
        <p>Πρόσθεσε ξεχωριστή πρόσβαση για παιδί ή δεύτερο γονέα / κηδεμόνα.</p>
        <form class="family-permission-fields"
          onsubmit={(e)=>{e.preventDefault();void createPermission();}}>
          <label>Δώσε άδεια σε
            <select bind:value={permissionType} disabled={busy||guardianPending||submitting}
              onchange={()=>{permissionChild='';clearPermissionDraft();}}>
              <option value="player">Παίκτη — μόνο το δικό του προφίλ</option>
              <option value="guardian">Γονέα / Κηδεμόνα</option>
            </select>
          </label>
          {#if family.children.length===1}
            <p class="family-single-child">Παιδί: <strong>{family.children[0].name}</strong></p>
          {:else}
            <label>Επίλεξε παιδί
              <select bind:value={permissionChild} disabled={busy||guardianPending||submitting}
                required onchange={()=>{clearPermissionDraft();}}>
                <option value="">Επίλεξε παιδί</option>
                {#if permissionType==='guardian'}
                  <option value="all">Όλα τα παιδιά μου</option>
                {/if}
                {#each family.children as child (child.id)}
                  <option value={child.id}>{child.name}</option>
                {/each}
              </select>
            </label>
          {/if}
          <label>Αριθμός κινητού με κωδικό χώρας
            <input type="tel" autocomplete="tel" inputmode="tel"
              bind:this={permissionInput} bind:value={permissionPhone} maxlength="24" required
              placeholder="+357 99 123456" disabled={busy||guardianPending||submitting}
              oninput={()=>{clearPermissionDraft();}}/>
          </label>
          <button type="submit" disabled={busy||guardianPending||submitting||
            !resolvedChild||!permissionPhone.trim()}>
            {guardianPending||submitting?'Καταχώριση…':'Δώσε άδεια'}
          </button>
        </form>
        <p>Ο παίκτης βλέπει μόνο το δικό του προφίλ. Η άδεια γονέα
          αφορά μόνο τα παιδιά που επιλέχθηκαν. Το κινητό του παραλήπτη
          επαληθεύεται κατά τη σύνδεσή του στην εφαρμογή.</p>
        {#if permissionNotice}<p role="status">{permissionNotice}</p>{/if}
        {#if childById.has(permissionChild)}
          <a class="return-to-child" href={'#'+id+'-access-'+permissionChild}>Επιστροφή στην κάρτα · {childById.get(permissionChild)?.name}</a>
        {/if}
        {#if guardianError}<p role="alert">{guardianError}</p>{/if}
      </section>
      <section class="family-invitations app-surface" data-testid="family-guardian-permissions">
        <h2>Άδειες γονέων και κηδεμόνων</h2>
        {#if guardianStatus==='idle'||guardianStatus==='loading'}
          <p role="status">Έλεγχος αδειών…</p>
        {:else if guardianStatus==='error'}
          <p role="alert">{guardianError||'Η λίστα αδειών δεν είναι διαθέσιμη.'}</p>
          {#if onLoadGuardianPermissions}
            <button type="button" onclick={()=>void onLoadGuardianPermissions()}>
              Επανάληψη
            </button>
          {/if}
        {:else if guardianPermissions && linkedGuardians.length===0}
          <p>Δεν υπάρχουν ενεργές ή εκκρεμείς άδειες άλλου κηδεμόνα.</p>
        {:else if guardianPermissions}
          <div class="family-outgoing-list">
            {#each linkedGuardians as permission (permission.id)}
              {@const child=childById.get(permission.player_id)}
              <article class="family-outgoing-row" data-testid="family-guardian-permission">
                <strong>{child?.name??'Παιδί'} · Γονέας / Κηδεμόνας · {permission.recipient_hint}</strong>
                <p>{'Άδεια στο κινητό · απαιτείται επαληθευμένη σύνδεση'}</p>
                {#if onRevokeGuardianPermission}
                  {#if confirmingGuardianId===permission.id}
                    <p>Να ανακληθεί η πρόσβαση για αυτό το παιδί;</p>
                    <div class="family-cancel-actions">
                      <button type="button" onclick={()=>confirmingGuardianId=null}>
                        Όχι
                      </button>
                      <button type="button" disabled={!!guardianRevokingId}
                        onclick={()=>void confirmGuardianRevoke(permission)}>
                        Ναι, ανάκληση
                      </button>
                    </div>
                  {:else}
                    <RecordActions label={'Άδεια κηδεμόνα: '+(child?.name??'Παιδί')} context={`${id}:${permission.organization_id}:${permission.id}`}>
                      {#snippet more()}                    <button type="button" class="family-cancel-start"
                      onclick={()=>confirmingGuardianId=permission.id}>
                      Διαγραφή άδειας
                    </button>{/snippet}
                    </RecordActions>
                  {/if}
                {/if}
              </article>
            {/each}
          </div>
        {/if}
      </section>
      </div>
    {/if}
    {#if onLoadActive && (activeStatus === 'loading' || activeStatus === 'idle')}
      <p role="status" class="family-outgoing-status" data-testid="family-active-loading">Έλεγχος ενεργών οικογενειακών συνδέσεων…</p>
    {:else if onLoadActive && activeStatus === 'error'}
      <div class="family-outgoing-error" role="alert" data-testid="family-active-error">
        <p>{activeError || 'Δεν ήταν δυνατός ο έλεγχος ενεργών συνδέσεων.'}</p>
        <button type="button" disabled={busy} onclick={() => void onLoadActive()}>Δοκιμή ξανά</button>
      </div>
    {/if}
    {#if revokeError}
      <p class="family-notice family-error" role="alert" data-testid="family-revoke-error">{revokeError}</p>
    {/if}
    {#if revokeSuccess}
      <p class="family-notice" role="status" data-testid="family-revoke-success">{revokeSuccess}</p>
    {/if}
    {#if onLoadOutgoing || (outgoingStatus === 'ready' && outgoingInvitations)}
      <section class="family-invitations app-surface" aria-labelledby={id + '-outgoing'} data-testid="family-outgoing-invitations">
        <h2 id={id + '-outgoing'}>Εκκρεμείς προσκλήσεις</h2>
        {#if outgoingStatus === 'idle' || outgoingStatus === 'loading'}
          <p class="family-outgoing-status" role="status" data-testid="family-outgoing-loading">Έλεγχος εκκρεμών αιτημάτων…</p>
        {:else if outgoingStatus === 'error'}
          <div class="family-outgoing-error" role="alert" data-testid="family-outgoing-error">
            <p>{outgoingError || 'Δεν είναι δυνατή η φόρτωση των προσκλήσεων.'}</p>
            <button type="button" disabled={busy} onclick={() => void onLoadOutgoing?.()}>Δοκιμή ξανά</button>
          </div>
        {:else if outgoingInvitations}
          {#if linkedInvitations.length === 0}
            <p class="family-outgoing-status" data-testid="family-outgoing-empty">Δεν υπάρχουν εκκρεμείς καταχωρίσεις.</p>
          {:else}
            <div class="family-outgoing-list" data-testid="family-outgoing-list">
              {#each linkedInvitations as item (item.id)}
                {@const child = childById.get(item.player_id)}
                <article class="family-outgoing-row" id={id+'-pending-'+item.id} tabindex="-1" data-testid="family-outgoing-row">
                  <strong>{child?.name ?? 'Παιδί'}</strong>
                  <p>Καταχώριση σε αναμονή · {new Intl.DateTimeFormat('el-CY', { dateStyle: 'medium', timeZone: 'Asia/Nicosia' }).format(new Date(item.expires_at))}</p>
                  <span>Δεν έχει αποσταλεί πρόσκληση ή SMS.</span>
                  {#if onCancelOutgoing}
                    {#if confirmingId === item.id}
                      <div class="family-cancel-confirm" data-testid="family-cancel-confirm">
                        <p>Να ακυρωθεί η εκκρεμής καταχώριση για {child?.name ?? 'το παιδί'};</p>
                        <div class="family-cancel-actions">
                          <button type="button" disabled={busy || !!outgoingCancellingId}
                            onclick={() => { confirmingId = null; }} data-testid="family-cancel-back">Όχι</button>
                          <button type="button" disabled={busy || !!outgoingCancellingId}
                            onclick={() => void confirmCancel(item.id,item.player_id)} data-testid="family-cancel-submit">
                            {outgoingCancellingId === item.id ? 'Ακύρωση…' : 'Ναι, ακύρωση'}
                          </button>
                        </div>
                      </div>
                    {:else}
                      <RecordActions label={'Πρόσκληση: '+(child?.name??'Παιδί')} context={`${id}:${item.id}:${item.player_id}`}>
                        {#snippet more()}                      <button type="button" class="family-cancel-start"
                        disabled={busy || !!outgoingCancellingId}
                        onclick={() => { confirmingId = item.id; }}
                        aria-label={'Ακύρωση εκκρεμούς πρόσκλησης για ' + (child?.name ?? 'παιδί')}
                        data-testid="family-cancel-start">Ακύρωση καταχώρισης</button>{/snippet}
                      </RecordActions>
                    {/if}
                  {/if}
                </article>
              {/each}
            </div>
          {/if}
        {/if}
        {#if outgoingCancelError}
          <div class="family-outgoing-error" role="alert" data-testid="family-cancel-error">{outgoingCancelError}</div>
        {/if}
        <div class="family-invitations-pending">
          <span>Οι εκκρεμείς προσκλήσεις δεν παρέχουν πρόσβαση έως ότου ο παραλήπτης ολοκληρώσει την προβλεπόμενη επαλήθευση.</span>
        </div>
      </section>
    {:else}
      <div class="family-invitations" data-testid="family-invitations-unavailable">
        <h2>Οικογενειακές ρυθμίσεις</h2>
        <p>Οι οικογενειακές ρυθμίσεις δεν είναι ακόμη διαθέσιμες.</p>
        <span>Οι προσκλήσεις, η σύνδεση νέου παιδιού και η ανάκληση πρόσβασης θα ενεργοποιηθούν μετά τον έλεγχο ταυτότητας και ασφάλειας.</span>
      </div>
    {/if}
  {/if}
</section>

<style>
  .family-permission-fields{display:grid;gap:12px;margin:14px 0}
  .family-permission-fields label{display:grid;gap:6px;color:#eee}
  .family-permission-fields input,.family-permission-fields select{
    min-height:44px;max-width:100%;padding:10px;border-radius:6px;
    border:1px solid var(--lf-line);background:var(--lf-bg);color:var(--lf-text)}
  .family-permission-fields button{min-height:44px;padding:10px;border-radius:6px;
    background:var(--lf-accent);color:var(--lf-on-accent);border:1px solid var(--lf-accent);font-weight:700;cursor:pointer}
  .family-page { width:100%; max-width:1180px; color:var(--lf-text); }
  .visually-hidden { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
  .family-heading { display:flex; justify-content:space-between; align-items:start; gap:12px; }
  .family-heading h1 { margin:0; font:700 var(--lf-workspace-title)/1.2 var(--lf-heading); }
  .family-heading p { margin:4px 0 0; color:var(--lf-muted); font-size:13px; line-height:1.625; }
  .family-heading .eyebrow { margin:0 0 6px; color:var(--lf-accent); font-weight:600; }
  .family-refresh,.family-access,.family-destination,.family-calendar-link { display:inline-flex; gap:8px; align-items:center; justify-content:center; }
  .family-refresh,.family-access { min-height:44px; border-radius:8px; cursor:pointer; font:600 13px/20px var(--lf-body); }
  .family-refresh { flex:none; width:44px; border:1px solid var(--lf-line); color:var(--lf-text); background:transparent; }
  .family-refresh:disabled,.family-access:disabled { opacity:.55; cursor:wait; }
  .family-access { padding:8px 12px; border:1px solid transparent; background:var(--lf-accent); color:var(--lf-on-accent); }
  .family-panel { display:grid; gap:12px; align-content:start; padding:16px; border:1px solid var(--lf-line); border-radius:12px; background:var(--lf-surface); }
  .panel-title,.child-identity h3 { margin:0; font:700 18px/1.2 var(--lf-heading); }
  .panel-title { display:flex; align-items:center; gap:8px; }
  .panel-title :global(svg),.family-destination > :global(svg:first-child) { color:var(--lf-accent); }
  .panel-title small,.account-contact summary,.family-destination small,.child-identity p { color:var(--lf-muted); }
  .panel-title small,.account-contact summary { font:400 12px/1.45 var(--lf-body); }
  .account-contact summary { position:relative; width:fit-content; cursor:pointer; }
  .account-contact summary::after { content:""; position:absolute; inset:-6px 0; }
  .family-account p { margin:0; font-size:14px; line-height:1.45; }
  .account-contact p { margin:8px 0 0; }
  .family-account a { justify-self:start; }
  .family-destination { display:flex; justify-content:space-between; gap:12px; text-decoration:none; color:var(--lf-text); }
  .family-destination span { flex:1; min-width:0; }
  .family-destination strong,.family-destination small { display:block; font-size:12px; line-height:16px; }
  .family-destination small { margin-top:4px; font-size:11px; line-height:1.625; }
  .family-destination :global(svg) { flex:none; }
  .family-destination :global(svg:last-child) { color:var(--lf-muted); }
  nav.family-panel { gap:8px; }
  nav.family-panel h2 { margin-bottom:4px; }
  .management-hint { margin:0 0 4px; color:var(--lf-muted); font-size:13px; line-height:1.4; }
  nav.family-panel a { min-height:56px; padding:12px; border:1px solid var(--lf-line); border-radius:8px; }
  .family-notice { margin:0; padding: 18px; border: 1px solid var(--lf-line); border-radius: var(--lf-radius); background: var(--lf-surface); color: var(--lf-muted); }
  .family-error { border-color: #bc5c4f; }
  .family-error p { margin: 0 0 16px; }
  .family-error button, .family-calendar-link { min-height: 44px; border: 1px solid var(--lf-brand-edge); padding: 10px 16px; background: var(--lf-elevated); color: var(--lf-accent-bright); border-radius: 5px; cursor: pointer; font-weight: 600; }
  .family-error button:disabled, .family-calendar-link:disabled { opacity: .55; cursor: wait; }
  .family-error button:focus-visible, .family-calendar-link:focus-visible { outline: 2px solid var(--lf-accent-bright); outline-offset: 3px; }
  .family-children { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 270px), 1fr)); gap: 14px; }
  .family-child { min-width:0; display:grid; align-content:start; gap:12px; padding:12px; border:1px solid var(--lf-line); border-radius:8px; background:rgb(0 0 0 / 25%); }
  .child-identity { display:flex; align-items:center; gap:12px; min-height:44px; color:var(--lf-text); text-decoration:none; overflow-wrap:anywhere; }
  .child-identity:hover h3 { text-decoration:underline; }
  .child-identity p { margin:2px 0 0; font-size:11px; line-height:1.6; }
  .family-child-avatar { display:grid; place-items:center; flex:none; width:44px; height:44px; border-radius:50%; background:#202020; color:#d4d4d8; }
  .family-child-body { min-width:0; overflow-wrap:anywhere; }
  .family-child-body > p { margin:0 0 8px; font-size:12px; line-height:1.625; color:var(--lf-muted); }
  .family-child-body .active-access,.pending-access { display:flex; align-items:center; gap:6px; }
  .family-child-body .active-access { color:#86efac; }
  .pending-access { width:fit-content; min-height:44px; margin-bottom:8px; color:var(--lf-accent); font-size:13px; }
  .family-outgoing-row[id] { scroll-margin-top:calc(var(--app-bar,64px) + env(safe-area-inset-top,0px) + 12px); }
  .child-schedule { display:inline-flex; align-items:center; gap:6px; margin-inline-start:auto; flex:none; color:var(--lf-accent); font-size:12px; }
  .family-access,.child-identity { scroll-margin-top:calc(var(--app-bar,64px) + env(safe-area-inset-top,0px) + 12px); }
  .return-to-child { display:inline-flex; align-items:center; min-height:44px; color:var(--lf-accent); }
  .family-calendar-link { padding:8px 12px; font-size:13px; text-decoration:none; }
  .family-invitations h2 { font-size: 25px; margin: 0 0 8px; }
  .family-outgoing-list { display: grid; gap: 10px; margin: 14px 0 20px; }
  .family-outgoing-row { border: 1px solid var(--lf-line); background: var(--lf-bg); padding: 14px; border-radius: 8px; }
  .family-outgoing-row strong { color: #f6f6f6; font-size: 14px; }
  .family-outgoing-row p { color: var(--lf-accent-bright); font-size: 12px; margin: 7px 0; }
  .family-outgoing-row span { color: #bcb4a7; font-size: 12px; }
  .family-outgoing-status { color: #b8bdbe; font-size: 13px; line-height: 1.65; }
  .family-outgoing-error { border: 1px solid #934840; border-radius: 6px; padding: 12px; }
  .family-outgoing-error button { min-height: 44px; border: 1px solid var(--lf-brand-edge); background: var(--lf-elevated); color: var(--lf-accent-bright); border-radius: 5px; cursor: pointer; padding: 9px 14px; }
  .family-invitations-pending { margin-top: 15px; border-top: 1px solid #303333; padding-top: 16px; }
  .family-cancel-start { display: block; margin-top: 14px; min-height: 44px; border: 1px solid #82513c; border-radius: 6px; background: #302018; padding: 10px 14px; color: #f7b9a3; cursor: pointer; font-size: 12px; }
  .family-cancel-confirm { margin-top: 14px; padding: 12px; border: 1px solid #925844; border-radius: 6px; }
  .family-cancel-confirm p { margin: 0 0 10px; color: #f0d0c5; font-size: 12px; }
  .family-cancel-actions { display: flex; flex-wrap: wrap; gap: 10px; }
  .family-cancel-actions button { min-height: 44px; padding: 9px 14px; border: 1px solid #775c3f; border-radius: 6px; color: #f7e1ba; background: #201c16; cursor: pointer; }
  .family-cancel-actions button:last-child { border-color: #ae5f49; background: #3c1c17; color: #ffd0c5; }
  .family-cancel-actions button:disabled,.family-cancel-start:disabled { opacity: .6; cursor: wait; }
  .family-cancel-start:focus-visible,.family-cancel-actions button:focus-visible { outline: 2px solid var(--lf-accent-bright); outline-offset: 3px; }

  .family-invitations p { margin: 0 0 8px; font-size: 13px; color: var(--lf-accent-bright); font-weight: 700; }
  .family-invitations span { font-size: 13px; color: #a6abac; line-height: 1.65; }
  @media(max-width:1023px) {
    .family-page { padding-top:6px; }
    .family-heading h1,.panel-title,.child-identity h3 { font:700 16px/1.2 var(--lf-heading); letter-spacing:-.015em; }
    .family-heading p,.family-child-body > p { font-size:12px; line-height:1.45; }
    .family-heading .eyebrow { margin:0 0 8px; font-size:13px; font-weight:400; line-height:1.45; }
    .family-heading h1 + p { margin-top:4px; }
    .family-panel,.family-invitations.app-surface { border:1px solid #ffffff1a; border-radius:12px; background:#111416; }
    .family-access,.family-calendar-link { font-size:12px; line-height:16px; }
    .family-access { color:#000; }
    .family-heading p:not(.eyebrow),.family-child-body > p:not(.active-access) { color:#a1a1aa; }
    .family-account > p,.family-calendar-link { color:#e4e4e7; }
    .child-identity p { font-size:13px; line-height:1.4; }
    .family-destination strong { font-weight:600; }
    .family-destination small { font-size:13px; line-height:1.4; }
    .family-calendar-link { border-color:#ffffff26; border-radius:8px; background:transparent; color:var(--lf-text); }
    .family-invitations.app-surface { padding:16px; }
    .family-invitations h2 { font:700 16px/1.2 var(--lf-heading); }
    .family-invitations p { color:var(--lf-muted); font-weight:400; }
    .family-permission-fields input,.family-permission-fields select { width:100%; min-width:0; border-radius:10px; }
  }
  .family-heading {padding:12px 16px;border-inline-start:3px solid var(--lf-accent);background:var(--lf-surface)}
  .family-heading h1 {font-size:var(--lf-workspace-title)}
  .family-panel:has(.family-children) {padding:0;background:transparent;border:0}
  .family-child {border-top:3px solid var(--lf-accent);border-radius:var(--lf-radius);background:var(--lf-surface);padding:16px}
  .child-identity {display:grid;grid-template-columns:44px minmax(0,1fr);align-content:start}
  .child-identity h3 {font-size:20px}
  .child-identity .family-child-avatar {background:var(--lf-accent-wash);color:var(--lf-accent)}
  .child-schedule {grid-column:1/-1;width:100%;min-height:44px;justify-content:center;background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700;font-size:16px}
  .family-child-body {display:grid;gap:12px}
  .family-child-body>p {font-size:14px;line-height:1.55;margin:0}
  .family-child-body :is(.family-access,.family-calendar-link){border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-elevated);color:var(--lf-text);font-size:15px;line-height:1.35}
  .family-child-body :is(.family-access,.family-calendar-link):hover{border-color:var(--lf-accent)}
  .family-page .family-destination strong{font-size:15px}
</style>
