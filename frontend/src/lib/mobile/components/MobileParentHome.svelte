<script lang="ts">
  import { untrack } from 'svelte';
  import { CALENDAR_KIND_LABELS, clubToday, formatCalendarDate } from '../calendar.ts';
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
    onCalendar: (childId: string) => void | Promise<void>;
    onEducation?: () => void | Promise<void>;
    onAnnouncements?: () => void | Promise<void>;
    onMessages?: () => void | Promise<void>;
    onFinancials?: () => void | Promise<void>;
    onRespond?: (event:MobileCalendarItem,status:AvailabilityStatus) => boolean | Promise<boolean>;
  }

  let { controller, identityId, parentName, family, familyStatus, familyError, calendar, calendarStatus, calendarError,
    busy = false, today = clubToday(), onLoadFamily, onLoadCalendar, onChildren, onCalendar, onEducation, onAnnouncements, onMessages, onFinancials, onRespond }: Props = $props();

  const id = $props.id();
  let familyRequested = $state(false);
  let calendarRequestedFor = $state<string | null>(null);
  let selectedChildId = $state<string | null>(null);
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

  function organizationLabel(id: string): string {
    return id === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC';
  }
  function calendarDateLabel(day: string): string {
    return formatCalendarDate(day, { weekday: 'short', day: 'numeric', month: 'short' });
  }
</script>

<section class="parent-home" aria-labelledby={id + '-home-heading'} data-testid="parent-dashboard-home">
  <header class="parent-greeting" data-testid="parent-home-hero">
    <div><p>Καλώς ήρθες,</p><h1 id={id + '-home-heading'}>{parentName || 'Γονέας'}</h1></div>
    <button class="parent-settings" type="button" onclick={() => void onChildren()} disabled={busy}
      data-testid="parent-home-family-link"><MobileIcon name="settings" size={17} /> Οικογενειακές ρυθμίσεις</button>
  </header>

  <section class="parent-section app-surface" aria-labelledby={id + '-children-heading'} data-testid="parent-children-overview">
    <div class="parent-section-heading">
      <h2 id={id + '-children-heading'}>Τα παιδιά μου</h2>
      <button type="button" disabled={busy} onclick={() => void onChildren()}>Όλα τα παιδιά <span aria-hidden="true">›</span></button>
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
              <button class="parent-select-schedule" type="button" disabled={busy} aria-label={'Εμφάνιση προγράμματος για '+child.name}
                aria-pressed={activeChild?.id===child.id} onclick={()=>{selectedChildId=child.id;}} data-testid="parent-home-select-child">
              <span class="parent-child-avatar" aria-hidden="true">{child.name.trim().charAt(0).toLocaleUpperCase('el-GR')}</span>
              <span class="parent-child-copy">
                <strong>{child.name}</strong>
                <small>{organizationLabel(child.organization_id)} · {child.team_type === 'Academy' ? 'Ακαδημία' : 'Πρώτη ομάδα'}</small>
              </span>
              </button>
              <button type="button" aria-label={'Πρόγραμμα για ' + child.name} disabled={busy}
                onclick={() => void onCalendar(child.id)} data-testid="parent-home-child-calendar"><span aria-hidden="true">›</span></button>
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
        <button type="button" disabled={busy}
          onclick={()=>void onCalendar(activeChild.id)}>Ημερολόγιο <span aria-hidden="true">›</span></button>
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
    <div class="parent-section-heading">
      <h2 id={id + '-schedule-heading'}>Σήμερα & επόμενα</h2>
      {#if activeChild}
        <button type="button" disabled={busy} onclick={() => void onCalendar(activeChild.id)}
          data-testid="parent-home-open-calendar">Ημερολόγιο <span aria-hidden="true">›</span></button>
      {/if}
    </div>
    {#if activeChild}
      <p class="parent-scope" data-testid="parent-home-schedule-scope">Πρόγραμμα: {activeChild.name} · {formatCalendarDate(today, { month: 'long', year: 'numeric' })}</p>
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
            <article class="parent-event" data-testid="parent-home-event">
              <strong class="parent-event-date">{event.start_time || '—'}</strong>
              <span class="event-symbol"><MobileIcon name={event.kind==='match'?'trophy':'calendar'} size={16}/></span>
              <div class="parent-event-copy">
                <span>{CALENDAR_KIND_LABELS[event.kind as keyof typeof CALENDAR_KIND_LABELS] ?? 'Δραστηριότητα'} · {calendarDateLabel(event.date)}</span>
                <h3>{event.title}</h3>
                {#if event.location}<p>{event.location}</p>{/if}
              </div>
              <button type="button" aria-label={'Ημερολόγιο για ' + activeChild.name} disabled={busy}
                onclick={() => void onCalendar(activeChild.id)}><span aria-hidden="true">›</span></button>
              {#if onRespond && !event.is_cancelled}
                <details class="parent-rsvp">
                  <summary data-testid="parent-home-event-rsvp">Δήλωση συμμετοχής: {ownRsvp==='going'?'Θα έρθει':ownRsvp==='not_going'?'Δεν θα έρθει':ownRsvp==='maybe'?'Ίσως':'Χωρίς απάντηση'}</summary>
                  <fieldset class="parent-home-rsvp-actions" disabled={busy} data-testid="parent-home-rsvp-actions">
                    <legend>Απάντηση συμμετοχής για {activeChild.name}</legend>
                    {#each [['going','Θα έρθει'],['not_going','Δεν θα έρθει'],['maybe','Ίσως']] as choice}
                      <button type="button" aria-pressed={ownRsvp===choice[0]}
                        onclick={()=>void onRespond?.(event,choice[0] as AvailabilityStatus)}>{choice[1]}</button>
                    {/each}
                  </fieldset>
                </details>
              {:else}
                <p class="parent-rsvp" data-testid="parent-home-event-rsvp">Δήλωση συμμετοχής: {ownRsvp==='going'?'Θα έρθει':ownRsvp==='not_going'?'Δεν θα έρθει':ownRsvp==='maybe'?'Ίσως':'Χωρίς απάντηση'}</p>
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
    <h2 class="sr-only" id={id + '-shortcuts-heading'}>Γρήγορη πρόσβαση</h2>
    <div class="parent-shortcut-grid">
      {#if onMessages}
        <button type="button" disabled={busy} onclick={()=>void onMessages()} data-testid="parent-shortcut-messages">
          <MobileIcon name="messages" size={23} /><strong>Μηνύματα</strong>
        </button>
      {:else}
        <div class="parent-shortcut-pending"><MobileIcon name="messages" size={23} /><strong>Μηνύματα</strong><small>Under Developments</small></div>
      {/if}
      {#if onAnnouncements}
        <button type="button" disabled={busy} onclick={()=>void onAnnouncements()} data-testid="parent-shortcut-announcements">
          <MobileIcon name="bell" size={23}/><strong>Ανακοινώσεις</strong>
        </button>
      {/if}
      {#if onFinancials}
        <button type="button" disabled={busy} onclick={()=>void onFinancials()} data-testid="parent-shortcut-financials">
          <MobileIcon name="wallet" size={23} /><strong>Πληρωμές</strong>
        </button>
      {:else}
        <div class="parent-shortcut-pending"><MobileIcon name="wallet" size={23} /><strong>Πληρωμές</strong><small>Under Developments</small></div>
      {/if}
      {#if onEducation}
        <button type="button" disabled={busy} onclick={() => void onEducation()} data-testid="parent-shortcut-education">
          <MobileIcon name="grid" size={23} /><strong>Εκπαίδευση</strong>
        </button>
      {:else}
        <div class="parent-shortcut-pending"><MobileIcon name="grid" size={23} /><strong>Εκπαίδευση</strong><small>Under Developments</small></div>
      {/if}
    </div>
  </section>
  {#if onEducation}
    <button class="parent-promo" type="button" disabled={busy} onclick={()=>void onEducation()} data-testid="parent-home-promo">
      <img class="promo-photo" src={publicImages.supporter} alt="" loading="lazy"/>
      <img class="promo-crest" src="/club/logo512.png" alt="" width="48" height="52"/>
      <span><strong>Μαζί για το μέλλον τους</strong><small>ΛΕΥΤΕΡΙΑ FC · ΜΙΑ ΟΜΑΔΑ, ΜΙΑ ΟΙΚΟΓΕΝΕΙΑ</small></span>
      <MobileIcon name="arrow" size={22}/>
    </button>
  {/if}
  {#if activeChild && pendingResponses.length>0 && onRespond}
    <section class="parent-section app-surface parent-response-queue"
      aria-labelledby={id+'-responses-heading'} data-testid="parent-home-response-queue">
      <div class="parent-section-heading">
        <div>
          <p class="parent-response-eyebrow">ΧΡΕΙΑΖΕΤΑΙ ΑΠΑΝΤΗΣΗ</p>
          <h2 id={id+'-responses-heading'}>Δηλώσεις συμμετοχής</h2>
        </div>
        <button type="button" disabled={busy} onclick={()=>void onCalendar(activeChild.id)}>
          Πλήρες ημερολόγιο <span aria-hidden="true">›</span>
        </button>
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
            <div class="parent-response-buttons" role="group"
              aria-label={'Συμμετοχή '+activeChild.name+' · '+event.title}>
              <button type="button" disabled={busy}
                onclick={()=>void onRespond?.(event,'going')}>Θα έρθει</button>
              <button type="button" disabled={busy}
                onclick={()=>void onRespond?.(event,'not_going')}>Δεν θα έρθει</button>
              <button type="button" disabled={busy}
                onclick={()=>void onRespond?.(event,'maybe')}>Ίσως</button>
            </div>
          </li>
        {/each}
      </ul>
      <p class="parent-response-note">Εμφανίζονται μόνο οι επόμενες διαθέσιμες
        δραστηριότητες αυτού του παιδιού. Η απάντηση ενημερώνεται όταν επιβεβαιωθεί από το σύστημα.</p>
    </section>
  {/if}

  <nav class="parent-secondary" aria-label="Ενότητες οικογένειας">
      <button type="button" disabled={busy} onclick={() => void onChildren()} data-testid="parent-shortcut-children">
        <MobileIcon name="users" size={23} /><strong>Τα παιδιά μου</strong>
      </button>
      {#if activeChild}
        <button type="button" disabled={busy} onclick={() => void onCalendar(activeChild.id)} data-testid="parent-shortcut-calendar">
          <MobileIcon name="calendar" size={23} /><strong>Πρόγραμμα</strong>
        </button>
      {/if}
  </nav>
  {#if controller&&activeChild&&summaryScope(identityId,activeChild.id)}
    {#key identityId+':'+activeChild.id}
      <MobileGuardianLearningSummary {controller} {identityId} playerId={activeChild.id} inScope={summaryScope}/>
    {/key}
  {/if}

</section>

<style>
  .parent-home { display:grid; min-width:0; gap:14px; }
  .parent-greeting { grid-column:1/-1; display:flex; align-items:center; justify-content:space-between; gap:12px; }
  .parent-greeting h1 { margin:0; font:700 16px/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .parent-greeting p { margin:0 0 3px; color:#d6d6d6; font:400 16px/1.25 system-ui,sans-serif; }
  .parent-settings { flex:none; display:flex; align-items:center; gap:7px; text-align:left; max-width:142px; min-height:44px; padding:6px 9px; border:1px solid var(--lf-accent); border-radius:4px; background:transparent; color:var(--lf-accent); font:700 12px/1 var(--lf-heading); cursor:pointer; }
  .parent-settings :global(svg) { flex:none; }
  .parent-section.app-surface { padding:0; border:0; background:none; }
  .parent-section-heading { display:flex; align-items:center; justify-content:space-between; gap:4px 12px; }
  .parent-section h2 { margin:0 0 8px; font:600 16px/1.45 system-ui,sans-serif; }
  .parent-section-heading h2 { margin:0; }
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
  .parent-select-schedule[aria-pressed='true'] .parent-child-avatar { border-color:var(--lf-accent); }
  .parent-child-avatar { display:grid; flex:none; place-items:center; width:38px; height:38px; border:2px solid color-mix(in srgb,var(--lf-accent) 40%,transparent); border-radius:50%; background:color-mix(in srgb,var(--lf-accent) 10%,transparent); color:var(--lf-accent); }
  .parent-child-copy { display:grid; gap:4px; min-width:0; }
  .parent-child-copy strong { font:700 14px/1.05 var(--lf-heading); overflow-wrap:anywhere; }
  .parent-child-copy small { color:var(--lf-muted); font-size:10px; line-height:1.25; overflow-wrap:anywhere; }
  .parent-scope { margin:0 0 8px; color:var(--lf-muted); font-size:13px; }
  .parent-home-rsvp-actions button[aria-pressed='true'] { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-weight:700; }
  .parent-child-card>button:not(.parent-select-schedule), .parent-event>button { display:grid; place-items:center; flex:none; width:32px; min-height:44px; padding:0; border:0; background:transparent; color:var(--lf-accent); font-size:22px; cursor:pointer; }
  .parent-child-card:has([aria-pressed='true']) { border-color:var(--lf-accent); }
  .parent-schedule-list { border:1px solid var(--lf-line); border-radius:6px; overflow:hidden; }
  .parent-section.parent-cancellations { padding:12px; border:1px solid #9c654f; border-radius:7px; background:#332820; }
  .parent-cancellations h2 { color:#ffcbab; }
  .cancelled-list, .parent-response-list { display:grid; gap:8px; list-style:none; margin:11px 0 0; padding:0; }
  .cancelled-list li, .parent-response-list li { display:grid; gap:6px; padding:11px; border:1px solid var(--lf-line); border-radius:8px; overflow-wrap:anywhere; }
  .cancelled-list li { border-color:#845a49; }
  .cancelled-list span { color:#ffcbab; font-size:13px; }
  .cancelled-list p { margin:0; font-size:14px; }
  .parent-cancel-note, .parent-response-note { margin:10px 0 0; color:var(--lf-muted); font-size:14px; }
  .parent-section.parent-response-queue { padding:12px; border:1px solid var(--lf-line); border-left:3px solid var(--lf-accent); border-radius:7px; background:var(--lf-surface); }
  .parent-response-eyebrow { margin:0 0 6px; color:var(--lf-accent); font-size:12px; font-weight:700; letter-spacing:.06em; }
  .parent-response-list li>div:first-child { display:grid; gap:3px; }
  .parent-response-list span { color:var(--lf-muted); font-size:13px; }
  .parent-response-buttons, .parent-home-rsvp-actions { display:flex; flex-wrap:wrap; gap:6px; }
  .parent-home-rsvp-actions { border:0; padding:0; margin:8px 0 0; }
  .parent-home-rsvp-actions legend { margin-bottom:5px; color:var(--lf-muted); font-size:14px; }

  .parent-event { display:grid; grid-template-columns:40px 32px minmax(0,1fr) 32px; align-items:center; gap:7px; min-height:56px; padding:7px 9px; border-bottom:1px solid var(--lf-line); background:#0d0f10; }
  .parent-event:last-child { border:0; }
  .parent-event-date { text-align:center; font-size:13px; font-variant-numeric:tabular-nums; }
  .event-symbol { display:grid; place-items:center; width:32px; height:32px; border-radius:3px; background:color-mix(in srgb,var(--lf-accent) 8%,transparent); color:var(--lf-accent); }
  .parent-event-copy > span { color:var(--lf-accent); font-size:11px; }
  .parent-rsvp { grid-column:1/-1; margin:0; color:var(--lf-muted); font-size:13px; }
  .parent-rsvp summary { padding:6px 0; cursor:pointer; }
  .parent-event-copy { min-width:0; }
  .parent-event-copy h3 { margin:4px 0; font-size:16px; overflow-wrap:anywhere; }
  .parent-event-copy p { margin:0; color:var(--lf-muted); font-size:14px; }
  .parent-more-note { font-size:14px; }

  .parent-shortcut-grid { display:grid; grid-template-columns:repeat(4,minmax(0,1fr)); gap:6px; }
  .parent-shortcut-grid>button, .parent-shortcut-pending { display:grid; align-content:center; justify-items:center; gap:6px; min-width:0; min-height:76px; padding:8px 4px; border:1px solid var(--lf-line); border-radius:5px; background:#101212; color:var(--lf-text); font:700 12px/1.05 var(--lf-heading); text-align:center; overflow-wrap:anywhere; }
  .parent-shortcut-grid>button { cursor:pointer; }
  .parent-shortcut-grid>button:hover:not(:disabled) { border-color:var(--lf-brand-edge); background:var(--lf-elevated); }
  .parent-shortcut-grid :global(svg) { color:var(--lf-accent); }
  .parent-secondary { display:flex; flex-wrap:wrap; gap:6px; grid-column:1/-1; }
  .parent-secondary button { display:flex; align-items:center; gap:6px; min-height:44px; border:0; padding:4px 8px; background:none; color:var(--lf-accent); cursor:pointer; }
  .parent-shortcut-pending small { color:var(--lf-muted); font-size:12px; }

  .parent-promo { position:relative; isolation:isolate; grid-column:1/-1; display:flex; align-items:center; gap:12px; min-height:112px; width:100%; overflow:hidden; padding:18px 16px; border:1px solid color-mix(in srgb,var(--lf-accent) 26%,transparent); border-radius:6px; background:#251a08; color:#fff; text-align:left; cursor:pointer; }
  .promo-photo, .parent-promo::after { position:absolute; inset:0; z-index:-1; width:100%; height:100%; }
  .promo-photo { object-fit:cover; opacity:.48; }
  .parent-promo::after { content:''; background:linear-gradient(90deg,#000d,#0006 64%,#0003); }
  .promo-crest { flex:none; object-fit:contain; }
  .parent-promo span { flex:1; display:grid; gap:7px; }
  .parent-promo strong { max-width:210px; font:800 26px/.98 var(--lf-heading); text-transform:uppercase; }
  .parent-promo small { color:var(--lf-accent); font:700 11px/1.15 var(--lf-heading); letter-spacing:.08em; }
  .parent-promo :global(svg) { flex:none; color:var(--lf-accent); }
  @media(min-width:730px) and (max-width:1023px), (min-width:1190px) {
    .parent-home { grid-template-columns:minmax(0,1.3fr) minmax(0,1fr); align-items:start; }
    .parent-section:not(.parent-shortcuts) { grid-column:1/-1; }
    .parent-section[data-testid='parent-upcoming-schedule'] { grid-column:1; }
    .parent-child-list { grid-template-columns:repeat(2,minmax(0,1fr)); }
  }
  @media(max-width:359px) {
    .parent-event { column-gap:6px; }
    .parent-child-list { grid-template-columns:minmax(0,1fr); }
  }
</style>
