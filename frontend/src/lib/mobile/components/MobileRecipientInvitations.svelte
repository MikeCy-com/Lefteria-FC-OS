<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import { tick, untrack } from 'svelte';
  import type { components } from '../../api/schema';
  import type { AvailabilityStatus, MobileCalendar, CalendarLoadStatus, MobileCalendarItem } from '../calendar.ts';
  import MobileDelegatedCalendar from './MobileDelegatedCalendar.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import './mobile-theme.css';

  type Inbox = components['schemas']['RecipientPendingInvitationsResult'];
  type DelegationAvailability = components['schemas']['FamilyDelegationAvailabilityDto'];
  interface Props {
    inbox: Inbox | null;
    status: 'idle' | 'loading' | 'ready' | 'error';
    error: string | null;
    busy?: boolean;
    onLoad: () => boolean | Promise<boolean>;
    onDecline?: (invitationId: string) => boolean | Promise<boolean>;
    decliningId?: string | null;
    declineError?: string | null;
    onAccept?: (invitationId: string) => boolean | Promise<boolean>;
    acceptingId?: string | null;
    acceptError?: string | null;
    acceptSuccess?: string | null;
    delegationAvailability?: DelegationAvailability | null;
    delegationStatus?: 'idle' | 'loading' | 'ready' | 'error';
    delegationError?: string | null;
    onLoadDelegation?: () => boolean | Promise<boolean>;
    delegatedCalendar?: MobileCalendar | null;
    delegatedCalendarStatus?: CalendarLoadStatus;
    delegatedCalendarError?: string | null;
    delegatedCalendarLoadingMore?: boolean;
    onLoadCalendar?: (month: string, append?: boolean) => boolean | Promise<boolean>;
    onRespondCalendar?: (item: MobileCalendarItem, status: AvailabilityStatus) => boolean | Promise<boolean>;
    calendarRespondingKey?: string | null;
    calendarRespondError?: string | null;
    calendarRespondSuccess?: string | null;
  }

  let { inbox, status, error, busy = false, onLoad,
    onDecline, decliningId = null, declineError = null,
    onAccept, acceptingId = null, acceptError = null, acceptSuccess = null,
    delegationAvailability = null, delegationStatus = 'idle', delegationError = null,
    onLoadDelegation,delegatedCalendar=null,delegatedCalendarStatus='idle',
    delegatedCalendarError=null,delegatedCalendarLoadingMore=false,
    onLoadCalendar,onRespondCalendar,calendarRespondingKey=null,
    calendarRespondError=null,calendarRespondSuccess=null }: Props = $props();
  const id = $props.id();
  let requested = $state(false);
  let delegationRequested = $state(false);
  type Decision = 'accept' | 'decline';
  const invitation = $derived(status==='ready' ? inbox?.items[0] : undefined);
  // Profile tabs share a controller. Only a fresh grant can reveal a cached schedule.
  const priorGrant = untrack(()=>onLoadDelegation && onLoadCalendar ? delegationAvailability : null);
  const rechecking = $derived(!!priorGrant && delegationAvailability===priorGrant);
  const active = $derived(!rechecking && delegationStatus==='ready' && !!delegationAvailability?.has_active_delegation);
  let review = $state.raw<{item: Inbox['items'][number]; action: Decision} | null>(null);
  const action = $derived(review && review.item===invitation ? review.action : null);
  let expired = $state(false), sending = $state(false), declined = $state(false);
  const writing = $derived(sending||!!acceptingId||!!decliningId);
  const locked = $derived(busy||writing||!!calendarRespondingKey||delegatedCalendarLoadingMore);
  let back = $state<HTMLButtonElement>(), accept = $state<HTMLButtonElement>();
  let decline = $state<HTMLButtonElement>(), result = $state<HTMLParagraphElement>();

  // Keep the choice tied to the exact server snapshot, including after a refresh.
  $effect(()=>{
    const item=invitation;
    review=null;
    expired=false;
    if(!item)return;
    const deadline=Date.parse(item.expires_at);
    let timer:ReturnType<typeof setTimeout>;
    function check(){
      clearTimeout(timer);
      const left=deadline-Date.now();
      expired=!(left>0);
      if(left>0)timer=setTimeout(check,Math.min(left,2_147_483_647));
    }
    check();
    document.addEventListener('visibilitychange',check);
    return()=>{clearTimeout(timer);document.removeEventListener('visibilitychange',check);};
  });

  async function choose(next:Decision){
    if(locked||!invitation||expired)return;
    review={item:invitation,action:next};
    await tick();
    back?.focus();
  }
  async function cancel(){
    if(locked)return;
    const previous=action;
    review=null;
    await tick();
    (previous==='accept'?accept:decline)?.focus();
  }
  async function confirm(){
    const item=invitation,choice=action;
    if(locked||!choice||!item)return;
    const send=choice==='accept'?onAccept:onDecline;
    if(!send)return;
    if(!(Date.parse(item.expires_at)>Date.now())){expired=true;return;}
    sending=true;
    try{
      if(await send(item.id)){
        declined=choice==='decline';
        review=null;
      }
    }finally{
      sending=false;
      await tick();
      result?.focus();
    }
  }
  function refresh(){
    if(locked||status==='loading')return;
    declined=false;review=null;void onLoad();
  }

  // The mobile controller separately authorizes this request using the active
  // OTP-verified FAN session. Never issue a request during SSR.
  $effect(() => {
    if (!requested && status === 'idle' && !busy) {
      requested = true;
      untrack(() => { void onLoad(); });
    }
  });

  $effect(() => {
    if (delegationRequested || !onLoadDelegation) return;
    if (delegationStatus === 'loading') {
      delegationRequested = true;
      return;
    }
    if (!locked && (delegationStatus === 'idle' || rechecking)) {
      delegationRequested = true;
      untrack(() => { void onLoadDelegation(); });
    }
  });

  const label = (organization: string) =>
    organization === 'lefteria_fc_academy' ? 'Ακαδημία Λευτεριά FC' : 'Λευτεριά FC';
  const formatExpiry = (date: string) =>
    new Intl.DateTimeFormat('el-CY', {
      dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Nicosia'
    }).format(new Date(date));
</script>

<section class="recipient-invites" data-testid="recipient-pending-invitations" aria-labelledby={id+'-heading'}>
  <header>
    <div><p class="eyebrow">ΛΟΓΑΡΙΑΣΜΟΣ ΦΙΛΑΘΛΟΥ</p>
      <h2 id={id+'-heading'}>Οικογενειακή σύνδεση</h2>
    </div>
    <div class="invitation-help" data-testid="recipient-acceptance-unavailable">
      <ContextHint label="Όρια οικογενειακής πρόσβασης" context={status+':'+(invitation?.organization_id??'')}
        text="Η πρόσβαση ισχύει όσο παραμένει ενεργή η σύνδεση. Δεν δίνει πρόσβαση σε άλλους αθλητές ή αλλαγή ρόλου. Δεν έχει αποσταλεί SMS από αυτές τις καταχωρίσεις."/>
    </div>
    <button type="button" class="refresh" disabled={locked||status==='loading'} onclick={refresh}
      aria-label="Ανανέωση προσκλήσεων" data-testid="recipient-invites-refresh"><MobileIcon name="refresh" size={18}/></button>
  </header>

  {#if status==='loading'||(status==='idle'&&!acceptError&&!declineError)}
    <p role="status" data-testid="recipient-invites-loading">Έλεγχος προσκλήσεων…</p>
  {:else if status==='error'}
    <div class="notice" role="alert" data-testid="recipient-invites-error">
      <p>{error||'Οι προσκλήσεις δεν είναι προσωρινά διαθέσιμες.'}</p>
      <button type="button" disabled={locked} onclick={refresh}>Δοκιμή ξανά</button>
    </div>
  {:else if invitation}
    <div data-testid="recipient-invites-list">
      <article data-testid="recipient-invite">
        <p class="eyebrow">{expired&&!writing?'ΕΛΗΞΕ':'ΣΕ ΑΝΑΜΟΝΗ'}</p>
        <h3>{label(invitation.organization_id)}</h3>
        <p>{expired&&!writing?'Έληξε στις':'Ισχύει έως'} <time datetime={invitation.expires_at}>{formatExpiry(invitation.expires_at)}</time> (Κύπρος)</p>
        {#if expired&&!writing}
          <button type="button" disabled={locked} onclick={refresh}>Έλεγχος νέων προσκλήσεων</button>
        {:else if action}
          <div class="decision" role="group" aria-labelledby={id+'-question'}>
            {#if action==='accept'}
              <h4 id={id+'-question'} data-testid="recipient-accept-confirm">Να αποδεχτείς την πρόσκληση;</h4>
              <p>Μετά τον έλεγχο θα μπορείς να δεις το πρόγραμμα και να δηλώσεις συμμετοχή για τον συγκεκριμένο αθλητή. Ο γονέας μπορεί να ανακαλέσει την πρόσβαση.</p>
            {:else}
              <h4 id={id+'-question'} data-testid="recipient-decline-confirm">Να απορρίψεις την πρόσκληση;</h4>
              <p>Η πρόσκληση θα αφαιρεθεί. Δεν θα αποκτήσεις πρόσβαση στο πρόγραμμα.</p>
            {/if}
            <div class="actions">
              <button type="button" disabled={locked} bind:this={back} onclick={cancel}
                data-testid={action==='accept'?'recipient-accept-back':'recipient-decline-back'}>Επιστροφή</button>
              {#if action==='accept'}
                <button type="button" disabled={locked} class="primary" data-testid="recipient-accept-submit"
                  onclick={confirm}>{writing?'Αποδοχή…':'Αποδοχή πρόσκλησης'}</button>
              {:else}
                <button type="button" disabled={locked} class="primary" data-testid="recipient-decline-submit"
                  onclick={confirm}>{writing?'Απόρριψη…':'Απόρριψη πρόσκλησης'}</button>
              {/if}
            </div>
          </div>
        {:else}
          <p>Πρόσκληση για τον επιβεβαιωμένο αριθμό σου. Η σύνδεση αφορά μόνο το πρόγραμμα και τις δηλώσεις συμμετοχής του αθλητή. Δεν δημιουργείται λογαριασμός αθλητή.</p>
          <div class="actions">
            {#if onAccept}
              <button type="button" class="primary" disabled={locked} bind:this={accept} onclick={()=>choose('accept')}
                data-testid="recipient-accept-start">Αποδοχή οικογενειακής σύνδεσης</button>
            {/if}
            {#if onDecline}
              <button type="button" disabled={locked} bind:this={decline} onclick={()=>choose('decline')}
                aria-label={'Απόρριψη καταχώρισης από '+label(invitation.organization_id)}
                data-testid="recipient-decline-start">Απόρριψη καταχώρισης</button>
            {/if}
          </div>
        {/if}
      </article>
    </div>
  {:else if inbox && !acceptSuccess && !declined}
    <p class="empty" data-testid="recipient-invites-empty">Δεν υπάρχουν εκκρεμείς προσκλήσεις για τον αριθμό σου.</p>
  {/if}

  {#if acceptError||declineError}
    <p class="notice" role="alert" tabindex="-1" bind:this={result}
      data-testid={acceptError?'recipient-accept-error':'recipient-decline-error'}>{acceptError||declineError}</p>
  {:else if acceptSuccess||declined}
    <p class="notice" role="status" tabindex="-1" bind:this={result}
      data-testid={declined?'recipient-decline-success':'recipient-accept-success'}>
      {#if declined}Η πρόσκληση απορρίφθηκε.
      {:else if delegationStatus==='ready'||delegationStatus==='error'}Η πρόσκληση έγινε αποδεκτή.
      {:else}{acceptSuccess}{/if}
    </p>
  {/if}

  {#if onLoadDelegation}
    <section class="connection" aria-label="Κατάσταση οικογενειακής σύνδεσης" data-testid="recipient-delegation-status">
      <div>
        {#if rechecking||delegationStatus==='idle'||delegationStatus==='loading'}
          <p role="status">{delegationStatus==='idle'&&(acceptError||declineError)?'Χρειάζεται νέος έλεγχος σύνδεσης.':'Έλεγχος σύνδεσης…'}</p>
        {:else if delegationStatus==='error'}
          <p role="alert">{delegationError||'Δεν είναι δυνατός ο έλεγχος σύνδεσης.'}</p>
        {:else if active}
          <strong role="status" data-testid="recipient-delegation-active"><MobileIcon name="check" size={18}/> Ενεργή σύνδεση</strong>
          <p>Μπορείς να δεις το πρόγραμμα και να δηλώσεις συμμετοχή μόνο για τον αθλητή που έχει εγκρίνει ο γονέας.</p>
        {:else}
          <p data-testid="recipient-delegation-inactive">Δεν υπάρχει ενεργή οικογενειακή σύνδεση.</p>
        {/if}
      </div>
      <button type="button" disabled={locked||rechecking||delegationStatus==='loading'||delegatedCalendarStatus==='loading'}
        onclick={()=>void onLoadDelegation()} data-testid="recipient-delegation-refresh">Έλεγχος ξανά</button>
    </section>
  {/if}

  {#if onLoadCalendar&&active}
    <MobileDelegatedCalendar calendar={delegatedCalendar} status={delegatedCalendarStatus}
      error={delegatedCalendarError} busy={busy||writing}
      loadingMore={delegatedCalendarLoadingMore} onLoad={onLoadCalendar}
      onRespond={onRespondCalendar} respondingKey={calendarRespondingKey}
      respondError={calendarRespondError} respondSuccess={calendarRespondSuccess} />
  {/if}
</section>

<style>
  .recipient-invites{display:grid;grid-template-columns:minmax(0,1fr);gap:14px;max-width:850px;margin:18px auto 0;padding:clamp(12px,2.4vw,24px);color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);overflow-wrap:anywhere}
  header,.connection,.actions{display:flex;align-items:center;justify-content:space-between;gap:10px;flex-wrap:wrap}
  header>div{flex:1}
  h2,h3,h4{margin:0;font:700 var(--lf-workspace-section)/1.2 var(--lf-heading)}
  h2{font-size:var(--lf-workspace-title)}
  h3{font-size:24px}
  p{margin:0;color:var(--lf-muted);font-size:15px;line-height:1.45}
  .eyebrow{font:700 13px/1.3 var(--lf-heading);letter-spacing:.04em;color:var(--lf-accent)}
  button{display:inline-flex;align-items:center;justify-content:center;min-height:44px;padding:8px 12px;color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);font:700 16px/1.2 var(--lf-heading);cursor:pointer}
  .refresh{width:44px;background:var(--lf-bg)}
  article,.decision{display:grid;gap:10px}
  article,.connection{background:var(--lf-bg);padding:clamp(12px,1.8vw,18px)}
  article{border-inline-start:3px solid var(--lf-accent)}
  .decision{padding-top:10px;border-top:1px solid var(--lf-line)}
  .actions{align-items:stretch}
  .actions button{flex:1 1 124px}
  .primary{color:var(--lf-on-accent);background:var(--lf-accent);border-color:var(--lf-accent)}
  .notice{border-inline-start:3px solid var(--lf-accent);background:var(--lf-accent-wash);padding:12px;color:var(--lf-text);scroll-margin-block:96px}
  time{font-weight:600;color:var(--lf-text)}
  .connection>div{flex:1 1 190px}
  .connection strong{display:flex;align-items:center;gap:6px;color:var(--lf-accent);font:700 18px/1.3 var(--lf-heading);margin-bottom:4px}
  header>.invitation-help{flex:none}
  :is(button,.notice):focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  button:disabled{opacity:.6;cursor:default}
  @media(max-width:480px){.actions button{flex-basis:100%}.recipient-invites{gap:10px}}
</style>
