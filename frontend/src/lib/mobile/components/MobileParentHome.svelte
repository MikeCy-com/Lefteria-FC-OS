<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { CALENDAR_KIND_LABELS, clubToday, formatCalendarDate, isCalendarKind } from '../calendar.ts';
  import type { CalendarLoadStatus,AvailabilityStatus,MobileCalendarItem } from '../calendar.ts';
  import { matchingParentHomeCalendar, parentHomeCalendarMonth, parentHomeSchedule,
    parentHomeRsvp, parentHomeCancelledEvents, parentHomePendingResponses,
    preferredParentHomeChildId } from '../parent-home.ts';
  import type { Family, ParentCalendar } from '../parent-home.ts';
  import './mobile-theme.css';
  import MobileIcon from './MobileIcon.svelte';
  import MobileGuardianLearningSummary from './MobileGuardianLearningSummary.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import { publicImages } from '../../public/images.ts';

  interface Props {
    hasBottomNavigation?: boolean;
    controller?: MobileAuthController;
    identityId: string;
    parentName: string;
    family: Family | null;
    familyStatus: 'idle' | 'loading' | 'ready' | 'error';
    familyError: string | null;
    calendar: ParentCalendar | null;
    calendarStatus: CalendarLoadStatus;
    calendarError: string | null;
    busy?: boolean;
    today?: string;
    onLoadFamily: () => boolean | Promise<boolean>;
    onLoadCalendar: (month: string, childId: string) => boolean | Promise<boolean>;
    onChildren: () => void | Promise<void>;
    onFamilySettings: () => void | Promise<void>;
    onCalendar: (childId: string) => void | Promise<void>;
    onEducation?: () => void | Promise<void>;
    onAnnouncements?: () => void | Promise<void>;
    onMessages?: () => void | Promise<void>;
    onFinancials?: () => void | Promise<void>;
    onRespond?: (event:MobileCalendarItem,status:AvailabilityStatus) => boolean | Promise<boolean>;
  }

  let { controller, hasBottomNavigation = false, identityId, parentName, family, familyStatus, familyError, calendar, calendarStatus, calendarError,
    busy = false, today = clubToday(), onLoadFamily, onLoadCalendar, onChildren, onFamilySettings, onCalendar, onEducation, onAnnouncements, onMessages, onFinancials, onRespond }: Props = $props();

  const id = $props.id();
  let familyRequested = $state(false);
  let calendarRequestedFor = $state<string | null>(null);
  let selectedChildId = $state<string | null>(null);
  let expandedQueueChild = $state<string | null>(null);
  let queueOrigin: string | null = null;
  let pendingTrigger = $state<HTMLElement>();
  let calendarTrigger = $state<HTMLButtonElement>();
  const childCalendarButtons: Record<string, HTMLButtonElement | undefined> = Object.create(null);
  const firstChild = $derived(familyStatus === 'ready' ? family?.children[0] ?? null : null);
  // Only linked children in the latest server-verified family may be selected.
  const activeChild = $derived(familyStatus === 'ready'
    ? family?.children.find(child=>child.id===selectedChildId) ?? firstChild : null);
  function summaryScope(expectedIdentity:string,expectedChild:string){
    return !busy&&identityId===expectedIdentity&&familyStatus==='ready'&&activeChild?.id===expectedChild&&
      activeChild.organization_id==='lefteria_fc_academy'&&activeChild.team_type==='Academy';
  }
  const trustworthyCalendar = $derived(familyStatus === 'ready' &&
    matchingParentHomeCalendar(family, calendar, identityId, today, activeChild?.id) && calendarStatus === 'ready');
  const upcoming = $derived(trustworthyCalendar ? parentHomeSchedule(family, calendar, identityId, today, activeChild?.id) : []);
  const cancellations = $derived(trustworthyCalendar ? parentHomeCancelledEvents(family,calendar,identityId,today,activeChild?.id) : []);
  const pendingResponses = $derived(trustworthyCalendar && onRespond
    ? parentHomePendingResponses(family,calendar,identityId,today,activeChild?.id):[]);

  function responseGroupId(childId: string, event: MobileCalendarItem) {
    return id+'-response-'+encodeURIComponent(JSON.stringify([childId,event.organization_id,event.kind,event.id]));
  }
  const queuedGroups = $derived.by(() => {
    const child = activeChild;
    return new Set(child ? pendingResponses.map(event => responseGroupId(child.id,event)) : []);
  });

  async function openQueuedResponse(childId: string, groupId: string) {
    if (busy || activeChild?.id!==childId || !queuedGroups.has(groupId)) return;
    queueOrigin=groupId;
    expandedQueueChild=childId;
    await tick();
    if (activeChild?.id===childId && queueOrigin===groupId && queuedGroups.has(groupId))
      document.getElementById(groupId)?.focus();
  }
  function toggleQueue(details: HTMLDetailsElement, childId: string | undefined) {
    if (!childId || !details.isConnected || activeChild?.id!==childId) return;
    expandedQueueChild=details.open ? childId : null;
    if (!details.open && queueOrigin) {
      if (details.contains(document.activeElement) || document.activeElement===document.body)
        document.getElementById(queueOrigin+'-trigger')?.focus();
      queueOrigin=null;
    }
  }
  function closeQueueOnEscape(event: KeyboardEvent) {
    if (event.key!=='Escape' || event.defaultPrevented) return;
    const queue = pendingTrigger?.closest('details');
    if (!queue?.open || !(event.target instanceof Node) || !queue.contains(event.target)) return;
    event.preventDefault();
    queue.open=false;
    if (!queueOrigin) pendingTrigger?.focus();
  }

  async function answerPending(event: MobileCalendarItem, status: AvailabilityStatus) {
    if (!activeChild || !onRespond || busy) return;
    const childId = activeChild.id;
    const groupId = responseGroupId(childId,event);
    const focused = document.activeElement;
    await onRespond(event, status);
    await tick();
    if (activeChild?.id === childId && !focused?.isConnected && document.activeElement === document.body) {
      const rowTrigger = queueOrigin===groupId ? document.getElementById(groupId+'-trigger') : null;
      queueOrigin=null;
      (rowTrigger ?? pendingTrigger ?? calendarTrigger ?? childCalendarButtons[childId])?.focus();
    }
  }

  // Preserve the previously active child only when the current authenticated
  // calendar and the newly verified family independently agree on its identity.
  $effect(()=>{
    if(familyStatus==='ready'&&!selectedChildId){
      const preferred=preferredParentHomeChildId(family,calendar,identityId);
      if(preferred)selectedChildId=preferred;
    }
  });

  // Every new dashboard mount rechecks guardian bindings. Cached sibling
  // selections and calendar data are not treated as lasting authorization.
  $effect(() => {
    if (!familyRequested && !busy) {
      familyRequested = true;
      untrack(() => { void onLoadFamily(); });
    }
  });

  $effect(() => {
    if (familyStatus === 'ready' && activeChild && !busy && calendarRequestedFor !== activeChild.id) {
      calendarRequestedFor = activeChild.id;
      untrack(() => { void onLoadCalendar(parentHomeCalendarMonth(today), activeChild.id); });
    }
  });

  function calendarDateLabel(day: string): string {
    return formatCalendarDate(day, { weekday: 'short', day: 'numeric', month: 'short' });
  }
</script>

<svelte:window onkeydown={closeQueueOnEscape}/>
<section class="parent-home" aria-labelledby={id + '-home-heading'} data-testid="parent-dashboard-home">
  <header class="parent-greeting" data-testid="parent-home-hero">
    <div><p>Καλώς ήρθες,</p><h1 id={id + '-home-heading'}>{parentName || 'Γονέας'}</h1></div>
    <button class="parent-settings" type="button" onclick={() => void onFamilySettings()} disabled={busy}
      data-testid="parent-home-family-link"><MobileIcon name="settings" size={17} /><span>Οικογενειακές ρυθμίσεις</span></button>
  </header>

  <section class="parent-section app-surface" aria-labelledby={id + '-children-heading'} data-testid="parent-children-overview">
    <div class="parent-section-heading">
      <h2 id={id + '-children-heading'}>
        {#if hasBottomNavigation}Τα Παιδιά Μου
        {:else}
          <button class="children-heading-link" type="button" disabled={busy} onclick={() => void onChildren()}
            data-testid="parent-shortcut-children">Τα Παιδιά Μου <MobileIcon name="chevron" size={14}/></button>
        {/if}
      </h2>
    </div>
    {#if familyStatus === 'idle' || familyStatus === 'loading'}
      <p class="parent-notice" role="status" data-testid="parent-home-family-loading">Έλεγχος επαληθευμένων συνδέσεων…</p>
    {:else if familyStatus === 'error'}
      <div class="parent-notice parent-error" role="alert" data-testid="parent-home-family-error">
        <p>{familyError || 'Τα στοιχεία της οικογένειας δεν είναι διαθέσιμα.'}</p>
        <button type="button" disabled={busy} onclick={() => void onLoadFamily()}>Δοκιμή ξανά</button>
      </div>
    {:else if family}
      {#if family.children.length === 0}
        <p class="parent-notice" data-testid="parent-home-no-children">Δεν υπάρχουν επαληθευμένες συνδέσεις παιδιών για αυτόν τον λογαριασμό.</p>
      {:else}
        <div class="parent-child-list" data-testid="parent-home-child-list">
          {#each family.children as child (child.id)}
            <article class="parent-child-card" data-testid="parent-home-child">
              {#snippet childIdentity()}
                <span class="parent-child-avatar" aria-hidden="true"><MobileIcon name="user" size={18}/></span>
                <span class="parent-child-copy"><strong>{child.name}</strong>
                  <small>{family.children.length === 1 ? 'Το πρόγραμμα' : child.team_type === 'Academy' ? 'Ακαδημία' : 'Πρώτη ομάδα'}</small>
                </span>
              {/snippet}
              {#if family.children.length===1}
                <button class="parent-select-schedule direct-calendar" type="button" disabled={busy} bind:this={childCalendarButtons[child.id]}
                  aria-label={'Πρόγραμμα για '+child.name} onclick={()=>void onCalendar(child.id)} data-testid="parent-home-child-calendar">
                  {@render childIdentity()}<MobileIcon name="chevron" size={18}/>
                </button>
              {:else}
                <button class="parent-select-schedule" type="button" disabled={busy} aria-label={'Εμφάνιση προγράμματος για '+child.name}
                  aria-pressed={activeChild?.id===child.id} onclick={()=>{if(activeChild?.id!==child.id){expandedQueueChild=null;queueOrigin=null;} selectedChildId=child.id;}} data-testid="parent-home-select-child">
                  {@render childIdentity()}
                </button>
                <button type="button" aria-label={'Πρόγραμμα για ' + child.name} disabled={busy} bind:this={childCalendarButtons[child.id]}
                  onclick={() => void onCalendar(child.id)} data-testid="parent-home-child-calendar"><MobileIcon name="chevron" size={18}/></button>
              {/if}
            </article>
          {/each}
        </div>
      {/if}
    {/if}
  </section>

  {#if cancellations.length && activeChild}
    <section class="parent-section app-surface parent-cancellations" role="status"
      aria-labelledby={id+'-cancellations-heading'} data-testid="parent-home-cancellations">
      <div class="parent-section-heading">
        <h2 id={id+'-cancellations-heading'}>Ακυρώσεις προγράμματος</h2>
        {#if !hasBottomNavigation}
          <button type="button" disabled={busy} onclick={()=>void onCalendar(activeChild.id)}>Ημερολόγιο <span aria-hidden="true">›</span></button>
        {/if}
      </div>
      <p class="parent-scope">Για {activeChild.name} · επαληθευμένες αλλαγές τρέχοντος μήνα</p>
      <ul class="cancelled-list">
        {#each cancellations as event (event.kind+':'+event.id)}
          <li>
            <strong>{event.title}</strong>
            <span>{calendarDateLabel(event.date)}{event.start_time?' · '+event.start_time:''}</span>
            <p>{event.cancel_reason?.trim()||'Η δραστηριότητα ακυρώθηκε από τη διοίκηση.'}</p>
          </li>
        {/each}
      </ul>
      <p class="parent-cancel-note">Οι παλιές δηλώσεις συμμετοχής διατηρούνται για το ιστορικό. Δεν επιτρέπονται νέες απαντήσεις σε ακυρωμένη δραστηριότητα.</p>
    </section>
  {/if}

  <section class="parent-section app-surface" aria-labelledby={id + '-schedule-heading'} data-testid="parent-upcoming-schedule">
    <div class="parent-section-heading" class:compact-schedule-heading={hasBottomNavigation && activeChild && family?.children.length === 1}>
      <h2 id={id + '-schedule-heading'}>Σήμερα &amp; Επόμενα</h2>
      {#if activeChild && !hasBottomNavigation}
        <button bind:this={calendarTrigger} type="button" disabled={busy} onclick={() => void onCalendar(activeChild.id)}
          data-testid="parent-home-open-calendar">Ημερολόγιο</button>
      {:else if activeChild && family?.children.length === 1}
        <span class="schedule-month" aria-hidden="true">{formatCalendarDate(today, { month: 'long', year: 'numeric' })}</span>
      {/if}
    </div>
    {#if activeChild}
      <p class="parent-scope" class:visually-hidden={family?.children.length === 1} data-testid="parent-home-schedule-scope">Πρόγραμμα: {activeChild.name} · {formatCalendarDate(today, { month: 'long', year: 'numeric' })}</p>
      {#if calendarStatus === 'error'}
        <div class="parent-notice parent-error" role="alert" data-testid="parent-home-calendar-error">
          <p>{calendarError || 'Το πρόγραμμα δεν είναι διαθέσιμο.'}</p>
          <button type="button" disabled={busy} onclick={() => void onLoadCalendar(parentHomeCalendarMonth(today), activeChild.id)}>Δοκιμή ξανά</button>
        </div>
      {:else if !trustworthyCalendar}
        <p class="parent-notice" role="status" data-testid="parent-home-calendar-loading">Φόρτωση προγράμματος…</p>
      {:else if upcoming.length === 0}
        <p class="parent-notice" data-testid="parent-home-calendar-empty">
          {calendar?.next_offset != null ? 'Υπάρχουν περισσότερες καταχωρίσεις στο ημερολόγιο.' : 'Δεν υπάρχουν άλλες δημοσιευμένες δραστηριότητες αυτόν τον μήνα.'}
        </p>
      {:else}
        <div class="parent-schedule-list" data-testid="parent-home-events">
          {#each upcoming as event (event.kind + ':' + event.id)}
            {@const ownRsvp=parentHomeRsvp(event,activeChild.id)}
            {@const groupId=responseGroupId(activeChild.id,event)}
            {@const rsvpLabel = ownRsvp === 'going' ? 'Θα έρθει' : ownRsvp === 'not_going' ? 'Δεν θα έρθει' : ownRsvp === 'maybe' ? 'Ίσως' : 'Χωρίς απάντηση'}
            <article class="parent-event" data-testid="parent-home-event">
              <div class="parent-event-row">
                <strong class="parent-event-date">{event.start_time || '—'}</strong>
                <span class="event-symbol">
                  {#if event.kind === 'training'}
                    <svg class="parent-icon" width="17" height="17" viewBox="0 0 24 24" aria-hidden="true"><path d="m3 19 8.1-16.4a1 1 0 0 1 1.8 0L21 19M3 19c0 1.66 4.03 3 9 3s9-1.34 9-3-4.03-3-9-3-9 1.34-9 3Z"/></svg>
                  {:else}
                    <MobileIcon name={event.kind==='match'?'trophy':'calendar'} size={17}/>
                  {/if}
                </span>
                <div class="parent-event-copy">
                  <span>{CALENDAR_KIND_LABELS[event.kind as keyof typeof CALENDAR_KIND_LABELS] ?? 'Δραστηριότητα'} · {calendarDateLabel(event.date)}</span>
                  <h3>
                    {#if !busy && isCalendarKind(event.kind) && /^[A-Za-z0-9_-]{1,128}$/.test(event.id) && /^[A-Za-z0-9_-]{1,128}$/.test(activeChild.id)}
                      <a href={'/app/'+event.kind+'/'+encodeURIComponent(event.id)+'?player_id='+encodeURIComponent(activeChild.id)}
                        aria-label={event.title+' · '+activeChild.name}>{event.title}</a>
                    {:else}
                      <button type="button" disabled={busy} onclick={() => void onCalendar(activeChild.id)}
                        aria-label={event.title + ' · Ημερολόγιο για ' + activeChild.name}>{event.title}</button>
                    {/if}
                  </h3>
                  {#if event.location}<p>{event.location}</p>{/if}
                </div>
              </div>
              {#if onRespond && !event.is_cancelled}
                {#if queuedGroups.has(groupId)}
                  <button type="button" class="queued-rsvp" id={groupId+'-trigger'} disabled={busy}
                    aria-label={'Δήλωση συμμετοχής: '+rsvpLabel+' · '+event.title+' · '+activeChild.name}
                    aria-controls={groupId} aria-expanded={expandedQueueChild===activeChild.id}
                    onclick={()=>void openQueuedResponse(activeChild.id,groupId)} data-testid="parent-home-event-rsvp">
                    <MobileIcon name="chevron" size={15}/><span>Συμμετοχή</span>
                  </button>
                {:else}
                  <details class="parent-rsvp">
                    <summary id={groupId+'-trigger'} data-testid="parent-home-event-rsvp" aria-label={'Δήλωση συμμετοχής: ' + rsvpLabel + ' · ' + event.title + ' · ' + activeChild.name}>
                      <MobileIcon name="chevron" size={15}/>
                      <span>{ownRsvp ? rsvpLabel : 'Συμμετοχή'}</span>
                    </summary>
                    <fieldset class="parent-home-rsvp-actions" disabled={busy} data-testid="parent-home-rsvp-actions">
                      <legend>Απάντηση συμμετοχής για {activeChild.name}</legend>
                      {#each [['going','Θα έρθει'],['not_going','Δεν θα έρθει'],['maybe','Ίσως']] as choice}
                        <button type="button" aria-pressed={ownRsvp===choice[0]}
                          onclick={()=>void onRespond?.(event,choice[0] as AvailabilityStatus)}>{choice[1]}</button>
                      {/each}
                    </fieldset>
                  </details>
                {/if}
              {:else}
                <p class="parent-rsvp" data-testid="parent-home-event-rsvp">Δήλωση συμμετοχής: {rsvpLabel}</p>
              {/if}
            </article>
          {/each}
          {#if calendar?.next_offset != null}
            <p class="parent-notice parent-more-note">Δες το πλήρες ημερολόγιο για επιπλέον δραστηριότητες.</p>
          {/if}
        </div>
      {/if}
    {:else if familyStatus === 'ready'}
      <p class="parent-notice" data-testid="parent-home-calendar-no-child">Δεν υπάρχει συνδεδεμένο παιδί με διαθέσιμο πρόγραμμα.</p>
    {:else}
      <p class="parent-notice" role="status">Το πρόγραμμα εμφανίζεται μετά τον έλεγχο των οικογενειακών συνδέσεων.</p>
    {/if}
  </section>

  <section class="parent-section app-surface parent-shortcuts" aria-labelledby={id + '-shortcuts-heading'} data-testid="parent-home-shortcuts">
    <h2 class="visually-hidden" id={id + '-shortcuts-heading'}>Γρήγορη πρόσβαση</h2>
    <div class="parent-shortcut-grid">
      {#if !hasBottomNavigation && onMessages}
        <button type="button" disabled={busy} onclick={()=>void onMessages()} data-testid="parent-shortcut-messages">
          <MobileIcon name="messages" size={22} /><strong>Μηνύματα</strong>
        </button>
      {:else if !hasBottomNavigation}
        <div class="parent-shortcut-pending"><MobileIcon name="messages" size={22} /><strong>Μηνύματα</strong><small>Under Developments</small></div>
      {/if}
      {#if onAnnouncements}
        <button type="button" disabled={busy} onclick={()=>void onAnnouncements()} data-testid="parent-shortcut-announcements">
          <svg class="parent-icon" width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><path d="m3 11 18-5v12L3 14zM7.5 15.3l1.6 4.5a1 1 0 0 1-.94 1.34h-1a1 1 0 0 1-.95-.68L4 14.5"/></svg><strong>Ανακοινώσεις</strong>
        </button>
      {/if}
      {#if onFinancials}
        <button type="button" disabled={busy} onclick={()=>void onFinancials()} data-testid="parent-shortcut-financials">
          <svg class="parent-icon" width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><rect x="2" y="4" width="20" height="16" rx="2"/><path d="M2 10h20"/></svg><strong>Πληρωμές</strong>
        </button>
      {:else}
        <div class="parent-shortcut-pending"><svg class="parent-icon" width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><rect x="2" y="4" width="20" height="16" rx="2"/><path d="M2 10h20"/></svg><strong>Πληρωμές</strong><small>Under Developments</small></div>
      {/if}
      {#if !hasBottomNavigation && onEducation}
        <button type="button" disabled={busy} onclick={() => void onEducation()} data-testid="parent-shortcut-education">
          <MobileIcon name="book" size={22} /><strong>Εκπαίδευση</strong>
        </button>
      {:else if !hasBottomNavigation}
        <div class="parent-shortcut-pending"><MobileIcon name="book" size={22} /><strong>Εκπαίδευση</strong><small>Under Developments</small></div>
      {/if}
    </div>
  </section>
  {#snippet featureContent(title: string, subtitle: string)}
    <img class="promo-crest" src="/club/logo512.png" alt="" width="48" height="52"/>
    <span class="promo-copy"><strong>{title}</strong><small>{subtitle}</small></span>
    <MobileIcon name="chevron" size={22}/>
  {/snippet}
  {#if onEducation && !hasBottomNavigation}
    <button class="parent-promo" type="button" disabled={busy} onclick={()=>void onEducation()} data-testid="parent-home-promo">
      <img class="promo-photo" src={publicImages.supporter} alt="" loading="lazy"/>
      {@render featureContent('Μαζί για το μέλλον τους', 'ΛΕΥΤΕΡΙΑ FC · ΜΙΑ ΟΜΑΔΑ, ΜΙΑ ΟΙΚΟΓΕΝΕΙΑ')}
    </button>
  {/if}
  {#if controller&&activeChild&&summaryScope(identityId,activeChild.id)}
    {#key identityId+':'+activeChild.id}
      {#snippet progressHeading(refresh: boolean)}
        <span class="parent-promo">
          {@render featureContent('Μαζί για το μέλλον τους', (refresh ? 'Ανανέωση προόδου' : 'Εκπαιδευτική πρόοδος') + ' · ' + activeChild.name)}
        </span>
      {/snippet}
      <MobileGuardianLearningSummary {controller} {identityId} playerId={activeChild.id} inScope={summaryScope}
        featuredHeading={hasBottomNavigation ? progressHeading : undefined}/>
    {/key}
  {/if}
  {#if activeChild && pendingResponses.length>0 && onRespond}
    {#key activeChild.id}
      <details class="parent-response-queue" data-testid="parent-home-response-queue" open={expandedQueueChild===activeChild.id}
        ontoggle={event=>toggleQueue(event.currentTarget,activeChild?.id)}>
        <summary bind:this={pendingTrigger}>
          <MobileIcon name="calendar" size={17}/>
          <span>Δηλώσεις για τα επόμενα</span>
          <strong>{pendingResponses.length}</strong>
          <MobileIcon name="chevron" size={16}/>
        </summary>
        <div class="parent-section-heading">
          <p class="parent-response-eyebrow">ΧΡΕΙΑΖΕΤΑΙ ΑΠΑΝΤΗΣΗ</p>
          {#if !hasBottomNavigation}
            <button type="button" disabled={busy} onclick={()=>void onCalendar(activeChild.id)}>
              Πλήρες ημερολόγιο <span aria-hidden="true">›</span>
            </button>
          {/if}
        </div>
        <p class="parent-scope">Για {activeChild.name} · δραστηριότητες χωρίς
          καταχωρισμένη απάντηση στο επιβεβαιωμένο πρόγραμμα.</p>
        <ul class="parent-response-list">
          {#each pendingResponses as event (event.kind+':'+event.id)}
            <li data-testid="parent-home-response-needed">
              <div>
                <strong>{event.title}</strong>
                <span>{calendarDateLabel(event.date)}
                  {event.start_time?' · '+event.start_time:''}</span>
              </div>
              <div class="parent-response-buttons" role="group" tabindex="-1" id={responseGroupId(activeChild.id,event)}
                aria-label={'Συμμετοχή '+activeChild.name+' · '+event.title}>
                <button type="button" disabled={busy}
                  onclick={()=>void answerPending(event,'going')}>Θα έρθει</button>
                <button type="button" disabled={busy}
                  onclick={()=>void answerPending(event,'not_going')}>Δεν θα έρθει</button>
                <button type="button" disabled={busy}
                  onclick={()=>void answerPending(event,'maybe')}>Ίσως</button>
              </div>
            </li>
          {/each}
        </ul>
        <p class="parent-response-note">Εμφανίζονται μόνο οι επόμενες διαθέσιμες
          δραστηριότητες αυτού του παιδιού. Η απάντηση ενημερώνεται όταν επιβεβαιωθεί από το σύστημα.</p>
      </details>
    {/key}
  {/if}

</section>

<style>
  .visually-hidden { position:absolute; width:1px; height:1px; margin:-1px; padding:0; overflow:hidden; clip-path:inset(50%); white-space:nowrap; }
  .parent-icon { fill:none; stroke:currentColor; stroke-width:2; stroke-linecap:round; stroke-linejoin:round; }
  .parent-home { display:grid; min-width:0; gap:14px; }
  .parent-greeting { grid-column:1/-1; display:flex; align-items:center; justify-content:space-between; gap:12px; }
  .parent-greeting h1 { margin:0; font:700 16px/1.04 var(--lf-heading); overflow-wrap:anywhere; }
  .parent-greeting p { margin:0 0 3px; color:#d6d6d6; font:400 16px/1.25 system-ui,sans-serif; }
  .parent-settings { flex:none; display:flex; align-items:center; gap:10px; text-align:left; max-width:142px; min-height:44px; padding:6px 9px; border:1px solid var(--lf-accent); border-radius:4px; background:transparent; color:var(--lf-accent); font:700 12px/1 var(--lf-heading); cursor:pointer; }
  .parent-settings :global(svg) { flex:none; }
  .parent-section.app-surface { padding:0; border:0; background:none; }
  .parent-section-heading { display:flex; align-items:center; justify-content:space-between; gap:4px 12px; }
  .compact-schedule-heading { min-height:44px; }
  .schedule-month { color:var(--lf-muted); font-size:12px; text-align:end; }
  .parent-section h2 { margin:0 0 8px; font:600 16px/1.45 system-ui,sans-serif; }
  .parent-section-heading h2 { margin:0; font:600 16px/1.4 -apple-system,BlinkMacSystemFont,"Segoe UI",Roboto,sans-serif; }
  .parent-section:has(.parent-child-list) .parent-section-heading, .parent-section[data-testid="parent-upcoming-schedule"] .parent-section-heading { margin-bottom:10px; }
  .parent-section:has(.parent-child-list) { margin-bottom:6px; }
  .parent-section-heading button, .parent-error button, .parent-select-schedule, .parent-home-rsvp-actions button, .parent-response-buttons button {
    min-height:44px;
    padding:8px 11px;
    border:1px solid var(--lf-line);
    border-radius:8px;
    background:var(--lf-bg);
    color:var(--lf-text);
    font-size:14px;
    cursor:pointer;
  }
  .parent-section-heading button:hover:not(:disabled), .parent-select-schedule:hover:not(:disabled), .parent-home-rsvp-actions button:hover:not(:disabled), .parent-response-buttons button:hover:not(:disabled) {
    border-color:var(--lf-accent);
    color:var(--lf-accent-bright);
  }
  .parent-notice { margin:8px 0 0; color:var(--lf-muted); font-size:15px; line-height:1.55; }
  .parent-error p { color:#ffc2bf; font-size:15px; }
  .parent-section-heading button { padding:3px 0; border:0; background:none; color:var(--lf-accent); font-size:12px; }
  .parent-child-list { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:7px; }
  .parent-child-card { display:flex; min-width:0; min-height:68px; align-items:center; border:1px solid var(--lf-line); border-left:2px solid var(--lf-accent); border-radius:5px; background:linear-gradient(115deg,color-mix(in srgb,var(--lf-accent) 8%,transparent),#111 55%); }
  .parent-select-schedule { display:flex; flex:1; align-self:stretch; align-items:center; gap:7px; min-width:0; padding:7px 0 7px 7px; border:0; background:transparent; text-align:left; }
  .parent-child-list:has(> :nth-child(2)) .parent-select-schedule[aria-pressed='true'] .parent-child-avatar { border-color:var(--lf-accent); }
  .parent-child-avatar { display:grid; flex:none; place-items:center; width:38px; height:38px; border:2px solid color-mix(in srgb,var(--lf-accent) 65%,transparent); border-radius:50%; background:color-mix(in srgb,var(--lf-accent) 10%,transparent); color:var(--lf-accent); }
  .parent-child-copy { display:grid; gap:4px; min-width:0; }
  .parent-child-copy strong { font:700 14px/1.05 var(--lf-heading); overflow-wrap:anywhere; }
  .parent-child-copy small { color:var(--lf-muted); font-size:10px; line-height:1.25; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }
  .parent-scope { margin:0 0 8px; color:var(--lf-muted); font-size:13px; }
  .parent-home-rsvp-actions button[aria-pressed='true'] { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-weight:700; }
  .parent-child-card>button:not(.parent-select-schedule) { display:grid; place-items:center; flex:none; width:44px; min-height:44px; padding:0; border:0; background:transparent; color:var(--lf-accent); font-size:22px; cursor:pointer; }
  .parent-child-list:has(> :nth-child(2)) .parent-child-card:has([aria-pressed='true']) { border-color:var(--lf-accent); }
  .parent-child-card > button:not(.parent-select-schedule) :global(svg) { transform:rotate(-90deg); }
  .parent-select-schedule.direct-calendar { padding:7px; }
  .direct-calendar > :global(svg), .children-heading-link :global(svg) { flex:none; transform:rotate(-90deg); color:var(--lf-accent); }
  .direct-calendar > :global(svg) { margin-inline-start:2px; }
  .parent-section-heading .children-heading-link { position:relative; display:inline-flex; align-items:center; gap:5px; padding:0; min-height:0; color:inherit; font:inherit; }
  .children-heading-link::after { position:absolute; inset:50% 0 auto; height:44px; transform:translateY(-50%); content:''; }
  .parent-schedule-list { border:1px solid var(--lf-line); border-radius:6px; overflow:hidden; }
  .parent-section.parent-cancellations { padding:12px; border:1px solid #9c654f; border-radius:7px; background:#332820; }
  .parent-cancellations h2 { color:#ffcbab; }
  .cancelled-list, .parent-response-list { display:grid; gap:8px; list-style:none; margin:11px 0 0; padding:0; }
  .cancelled-list li, .parent-response-list li { display:grid; gap:6px; padding:11px; border:1px solid var(--lf-line); border-radius:8px; overflow-wrap:anywhere; }
  .cancelled-list li { border-color:#845a49; }
  .cancelled-list span { color:#ffcbab; font-size:13px; }
  .cancelled-list p { margin:0; font-size:14px; }
  .parent-cancel-note, .parent-response-note { margin:10px 0 0; color:var(--lf-muted); font-size:14px; }
  .parent-response-queue { grid-column:1/-1; }
  .parent-response-queue summary { display:flex; align-items:center; gap:8px; min-height:44px; padding:2px 8px; color:var(--lf-text); font:600 13px/1.4 var(--lf-body); list-style:none; cursor:pointer; }
  .parent-response-queue summary::-webkit-details-marker { display:none; }
  .parent-response-queue summary > :global(svg) { flex:none; color:var(--lf-accent); }
  .parent-response-queue summary > strong { color:var(--lf-accent); }
  .parent-response-queue summary > :global(svg:last-child) { margin-left:auto; }
  .parent-response-queue[open] summary > :global(svg:last-child) { transform:rotate(180deg); }
  .parent-response-queue[open] { padding:0 12px 12px; border:1px solid var(--lf-line); border-radius:7px; background:var(--lf-surface); }
  .parent-response-eyebrow { margin:0 0 6px; color:var(--lf-accent); font-size:12px; font-weight:700; letter-spacing:.06em; }
  .parent-response-list li>div:first-child { display:grid; gap:3px; }
  .parent-response-list span { color:var(--lf-muted); font-size:13px; }
  .parent-response-buttons, .parent-home-rsvp-actions { display:flex; flex-wrap:wrap; gap:6px; }
  .parent-home-rsvp-actions { border:0; padding:0; margin:8px 0 0; }
  .parent-home-rsvp-actions legend { margin-bottom:5px; color:var(--lf-muted); font-size:14px; }

  .parent-event { position:relative; border-bottom:1px solid var(--lf-line); background:#0d0f10; }
  .parent-event:last-child { border:0; }
  .parent-event-row { position:relative; display:grid; grid-template-columns:48px 32px minmax(0,1fr); align-items:center; gap:12px; min-height:70.4px; padding:4.75px 54px 4.75px 9px; }
  .parent-event-date { text-align:center; font-size:12px; line-height:16px; font-variant-numeric:tabular-nums; }
  .event-symbol { display:grid; place-items:center; width:32px; height:32px; border-radius:3px; background:color-mix(in srgb,var(--lf-accent) 10%,transparent); color:var(--lf-accent); }
  .parent-event-copy { min-width:0; }
  .parent-event-copy > span { display:block; color:var(--lf-accent); font-size:13px; line-height:1.4; text-transform:uppercase; letter-spacing:.025em; }
  .parent-event-copy h3 { margin:2px 0; font-family:var(--lf-body); font-size:16px; font-weight:600; line-height:1.2; overflow-wrap:anywhere; }
  .parent-event-copy h3 :is(button,a) { text-decoration:none; color:inherit; font:inherit; text-align:left; padding:0; border:0; background:transparent; cursor:pointer; }
  .parent-event-copy h3 :is(button,a)::after { content:''; position:absolute; inset:0 54px 0 0; }
  .parent-event-copy p { margin:0; color:var(--lf-muted); font-size:14px; line-height:1.4; }
  .parent-rsvp { margin:0; color:var(--lf-muted); font-size:13px; }
  .queued-rsvp { border:0; background:transparent; font:inherit; }
  .parent-rsvp summary,.queued-rsvp { position:absolute; inset:0 0 auto auto; width:54px; min-height:70px; display:grid; align-content:center; justify-items:center; gap:4px; padding:3px; color:var(--lf-muted); font-size:10px; line-height:1.1; cursor:pointer; list-style:none; text-align:center; }
  .parent-rsvp summary span { white-space:nowrap; font-size:10px; }
  .parent-event-copy :is(button,a):focus-visible::after { outline:2px solid var(--lf-accent); outline-offset:-3px; }
  .parent-rsvp summary::-webkit-details-marker { display:none; }
  .parent-rsvp summary :global(svg),.queued-rsvp :global(svg) { transform:rotate(-90deg); }
  .queued-rsvp:focus-visible,.parent-response-buttons:focus-visible { outline:2px solid var(--lf-accent); outline-offset:-2px; }
  .parent-rsvp[open] summary :global(svg) { transform:none; color:var(--lf-accent); }
  .parent-rsvp fieldset, p.parent-rsvp { padding:5px 9px 12px; }
  .parent-more-note { font-size:14px; }

  .parent-shortcuts { margin-top:6px; margin-bottom:2px; }
  .parent-shortcut-grid { display:grid; grid-template-columns:repeat(4,minmax(0,1fr)); gap:7px; }
  .parent-shortcut-grid>button, .parent-shortcut-pending { display:grid; align-content:center; justify-items:center; gap:8px; min-width:0; min-height:77px; padding:8px 4px; border:1px solid var(--lf-line); border-radius:5px; background:linear-gradient(145deg,#151515,#0d0d0d); color:var(--lf-text); font:600 12px/1.1 var(--lf-heading); text-align:center; overflow-wrap:anywhere; }
  .parent-shortcut-grid>button { cursor:pointer; }
  .parent-shortcut-grid>button strong { min-width:0; max-width:100%; font-weight:inherit; }
  .parent-shortcut-grid>button:not(:focus-visible) strong { overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
  .parent-shortcut-grid>button:hover:not(:disabled) { border-color:var(--lf-brand-edge); background:var(--lf-elevated); }
  .parent-shortcut-grid :global(svg) { color:var(--lf-accent); }
  .parent-shortcut-pending small { color:var(--lf-muted); font-size:12px; }

  .parent-promo { position:relative; isolation:isolate; grid-column:1/-1; display:flex; align-items:center; gap:12px; min-height:112px; width:100%; overflow:hidden; padding:18px 16px; border:1px solid color-mix(in srgb,var(--lf-accent) 26%,transparent); border-radius:6px; background:radial-gradient(ellipse at 80% 15%,color-mix(in srgb,var(--lf-accent) 30%,transparent),transparent 38%),repeating-linear-gradient(125deg,color-mix(in srgb,var(--lf-accent) 4%,transparent) 0 2px,transparent 2px 16px),linear-gradient(115deg,#251a08,#12100b 58%,#080808); color:#fff; text-align:left; cursor:pointer; }
  .promo-photo, .parent-promo::after { position:absolute; inset:0; z-index:-1; width:100%; height:100%; }
  .promo-photo { object-fit:cover; opacity:.48; }
  .parent-promo::after { content:''; background:linear-gradient(90deg,#000d,#0006 64%,#0003); }
  .promo-crest { flex:none; object-fit:contain; }
  .promo-copy { flex:1; display:grid; min-width:0; gap:7px; overflow-wrap:anywhere; }
  .parent-promo strong { max-width:210px; font:800 26px/.98 var(--lf-heading); text-transform:uppercase; }
  .parent-promo small { color:var(--lf-accent); font:700 11px/1.15 var(--lf-heading); letter-spacing:.08em; }
  .parent-promo :global(svg) { flex:none; transform:rotate(-90deg); color:var(--lf-accent); }
  @media(min-width:730px) and (max-width:1023px), (min-width:1190px) {
    .parent-home { grid-template-columns:minmax(0,1.3fr) minmax(0,1fr); align-items:start; }
    .parent-section:not(.parent-shortcuts) { grid-column:1/-1; }
    .parent-section[data-testid='parent-upcoming-schedule'] { grid-column:1; }
    .parent-child-list { grid-template-columns:repeat(2,minmax(0,1fr)); }
  }
  @media(max-width:359px) {
    .parent-child-copy strong { font-size:12px; }
    .parent-shortcut-grid > button, .parent-shortcut-pending { min-height:85px; }
  }
  @media(max-width:1023px) {
    .parent-shortcut-grid { grid-template-columns:repeat(2,minmax(0,1fr)); }
  }
</style>
