<script lang="ts">
  import ChoiceSearch from '../../ui/ChoiceSearch.svelte';
  import { onMount, untrack } from 'svelte';
  import { readingInterrupted, watchActiveView } from '../../active-view';
  import type { MobileRole } from '../navigation.ts';
  import { followChildLink } from '../parent-child-progress.ts';
  import type { CalendarDeepLink } from '../navigation.ts';
  import { AVAILABILITY_LABELS, CALENDAR_KIND_LABELS, WEEKDAY_LABELS, calendarItemKey, calendarItemOnDate, calendarLocationView,
    calendarMonthDays, calendarMatchStatus, calendarMatchTeams, groupCalendarMatches, isCompletedMatch, calendarOrganizationLabel, calendarWeekDays, clubToday, formatCalendarDate, shiftCalendarMonth } from '../calendar.ts';
  import type { AvailabilityStatus, CalendarKind, CalendarLoadStatus, MobileCalendar, MobileCalendarItem, MobileCalendarResponses, MatchListGroup } from '../calendar.ts';
  import MobileIcon from './MobileIcon.svelte';
  import MobileCoachTrainingClock from './MobileCoachTrainingClock.svelte';
  import MatchAnalysisStudio from '../../football/MatchAnalysisStudio.svelte';
  import MobileMatchWorkspace from './MobileMatchWorkspace.svelte';
  import MobileMatchday from './MobileMatchday.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import MobileMatchPreparation from './MobileMatchPreparation.svelte';
  import './mobile-theme.css';

  interface Props {
    role: Exclude<MobileRole, 'fan'>;
    matchController?: MobileAuthController;
    initialPlayerId?: string | null;
    initialDate?: string | null;
    initialFilter?: 'all' | CalendarKind;
    initialEvent?: CalendarDeepLink | null;
    detailHref?: string;
    onBackToTeam?: (href:string)=>void|Promise<void>;
    calendar: MobileCalendar | null;
    status: CalendarLoadStatus;
    error: string | null;
    loadingMore?: boolean;
    busy?: boolean;
    responses: MobileCalendarResponses | null;
    responsesKey: string | null;
    responsesStatus: CalendarLoadStatus;
    responsesError: string | null;
    responsesLoadingMore?: boolean;
    onLoad: (month: string, playerId?: string) => boolean | Promise<boolean>;
    onDateChange?: (date: string) => void;
    onPlayerChange?: (playerId: string) => Promise<void>;
    onLoadDetail?: (kind: CalendarKind, id: string, playerId?: string) => boolean | Promise<boolean>;
    onLoadMore: () => boolean | Promise<boolean>;
    onRespond: (item: MobileCalendarItem, status: AvailabilityStatus) => boolean | Promise<boolean>;
    onLoadResponses: (item: MobileCalendarItem, append?: boolean) => boolean | Promise<boolean>;
    onCloseResponses: () => void;
  }

  let { role, matchController, initialPlayerId = null, initialDate = null, initialFilter = 'all', initialEvent = null, detailHref = '/app?tab=calendar', onBackToTeam, calendar, status, error, loadingMore = false, busy = false, responses, responsesKey, responsesStatus, onDateChange, onPlayerChange,
    responsesError, responsesLoadingMore = false, onLoad, onLoadDetail, onLoadMore, onRespond, onLoadResponses, onCloseResponses }: Props = $props();
  const id = $props.id();
  let month = $state(untrack(() => initialDate?.slice(0, 7) ?? calendar?.month ?? clubToday().slice(0, 7)));
  let selectedDate = $state(untrack(() => {
    if (initialDate) return initialDate;
    const today = clubToday(calendar?.time_zone);
    return calendar?.month && calendar.month !== today.slice(0, 7) ? `${calendar.month}-01` : today;
  }));
  let playerId = $state<string | undefined>(untrack(() => (role === 'parent' ? initialPlayerId ?? calendar?.selected_player_id : calendar?.selected_player_id) ?? undefined));
  let loadedRoute = $state('');
  let showMonth = $state(false);
  let filter = $state<'all' | CalendarKind>(untrack(() => initialFilter));
  const staff = $derived(role === 'coach' || role === 'management');
  let matchWorkspaceKey=$state<string|null>(null);
  let trainingAnalysisOpen=$state(false);
  let calendarSection = $state<HTMLElement>();
  const timeZone = $derived(calendar?.time_zone ?? 'Asia/Nicosia');
  const visibleItems = $derived((calendar?.items ?? []).filter((item) => filter === 'all' || item.kind === filter));
  const today = $derived(clubToday(timeZone));
  const upcomingItems = $derived(visibleItems.filter(item => !item.is_cancelled && item.end_date >= today)
    .toSorted((a, b) => a.date.localeCompare(b.date) || (a.start_time ?? '').localeCompare(b.start_time ?? '') || a.title.localeCompare(b.title, 'el-GR'))
    .slice(0, 10));
  const dayItems = $derived(visibleItems.filter((item) => calendarItemOnDate(item, selectedDate))
    .toSorted((a, b) => (a.start_time ?? '').localeCompare(b.start_time ?? '') || a.title.localeCompare(b.title, 'el-GR')));
  const detailItem = $derived(initialEvent ? calendar?.items.find((item) =>
    item.id === initialEvent.id && item.kind === initialEvent.kind) ?? null : null);
  // The detail response is already checked by the existing authenticated calendar controller.
  // Only its current staff training item may open the local-only video workspace.
  const trainingAnalysisScope=$derived(staff&&!!matchController&&status==='ready'&&calendar?.role===role&&
    !!initialEvent&&initialEvent.kind==='training'&&detailItem?.kind==='training'&&!detailItem.is_cancelled&&
    detailItem.id===initialEvent.id?JSON.stringify([calendar.identity_id,role,detailItem.organization_id,detailItem.id,detailItem.date]):null);
  $effect(()=>{void trainingAnalysisScope;trainingAnalysisOpen=false;});
  const clockDetailKey = $derived(role === 'coach' && detailItem?.kind === 'match' && !detailItem.is_cancelled
    && detailItem.organization_id === 'lefteria_fc_academy' ? calendarItemKey(detailItem) : null);
  const matchList=$derived(initialFilter==='match' && !initialEvent);
  let chosenMatchGroup=$state<MatchListGroup|null>(null);
  const matchGroups=$derived(groupCalendarMatches(matchList ? calendar?.items??[] : [], today));
  const matchGroup=$derived(chosenMatchGroup ?? (matchGroups.upcoming.length ? 'upcoming'
    : matchGroups.completed.length ? 'completed' : matchGroups.other.length ? 'other' : 'upcoming'));
  const matchTabs: {value:MatchListGroup;label:string}[]=[
    {value:'upcoming',label:'Επόμενοι'}, {value:'completed',label:'Ολοκληρωμένοι'}, {value:'other',label:'Αλλαγές & εκκρεμότητες'}
  ];
  const agendaItems = $derived(initialEvent ? (detailItem ? [detailItem] : []) : matchList ? matchGroups[matchGroup] : dayItems);
  const weekDays = $derived(calendarWeekDays(selectedDate));
  const monthDays = $derived(calendarMonthDays(month));
  const selectedPlayer = $derived(calendar?.players.find((player) => player.id === calendar.selected_player_id));
  const responseChoices = ['going','not_going'] as const;
  const greekWords = new Intl.Collator('el-GR', {sensitivity:'base'});
  const filters: { value: 'all' | CalendarKind; label: string }[] = [
    { value: 'all', label: 'Όλα' }, { value: 'training', label: CALENDAR_KIND_LABELS.training },
    { value: 'match', label: CALENDAR_KIND_LABELS.match }, { value: 'event', label: CALENDAR_KIND_LABELS.event }
  ];

  $effect(() => {
    const child = role === 'parent' ? initialPlayerId ?? undefined : undefined;
    const key = JSON.stringify([initialEvent?.kind, initialEvent?.id, child]);
    if (busy || (loadedRoute === key && status !== 'idle')) return;
    loadedRoute = key;
    // A detail read replaces the month in the controller with a single event.
    // Reload the authorized month when its list is opened again.
    untrack(() => {
      if (initialEvent && onLoadDetail) void onLoadDetail(initialEvent.kind, initialEvent.id, child);
      else void onLoad(month, child ?? playerId);
    });
  });
  $effect(() => {
    if (detailItem) untrack(() => { month = detailItem.date.slice(0, 7); selectedDate = detailItem.date; });
  });
  $effect(() => {
    const key = clockDetailKey, section = calendarSection;
    if (!key || !section) return;
    let observer: MutationObserver | undefined;
    const revealClock = () => {
      observer?.disconnect();
      if (window.location.hash !== '#rotation-clock-title') return;
      matchWorkspaceKey = key;
      const scrollToClock = () => {
        const heading = section.querySelector<HTMLElement>('#rotation-clock-title');
        if (!heading) return false;
        heading.scrollIntoView({block:'start'});
        observer?.disconnect();
        return true;
      };
      // The clock heading mounts after the authorized workspace read finishes.
      if (!scrollToClock()) {
        observer = new MutationObserver(scrollToClock);
        observer.observe(section, {childList:true, subtree:true});
      }
    };
    revealClock();
    window.addEventListener('hashchange', revealClock);
    return () => {
      observer?.disconnect();
      window.removeEventListener('hashchange', revealClock);
    };
  });
  $effect(() => {
    const date = initialDate;
    if (date) untrack(() => { if (selectedDate !== date) void selectDate(date, false); });
  });
  $effect(() => {
    if (role === 'parent' && initialPlayerId) {
      if (calendar?.selected_player_id === initialPlayerId) playerId = initialPlayerId;
      return;
    }
    if (calendar) playerId = calendar.selected_player_id ?? undefined;
  });
  // Reload only the query that supplied this view. The controller checks
  // the session and grants again, including after the network round trip.
  onMount(() => watchActiveView(async signal => {
    const current = calendar;
    const owner = matchController;
    if (!owner || !current) return;
    const idle = () => calendar === current && matchController === owner && current.role === role &&
      !document.hidden && navigator.onLine && !readingInterrupted() && !busy && !loadingMore &&
      status === 'ready' && !responsesKey && responsesStatus === 'idle' && !responsesLoadingMore &&
      !matchWorkspaceKey && !trainingAnalysisOpen && current.month === month &&
      current.selected_player_id === (playerId ?? null) &&
      (role !== 'parent' || !initialPlayerId || initialPlayerId === current.selected_player_id) &&
      (!initialEvent || !!detailItem) &&
      !agendaItems.some(item => item.kind === 'match' && isCompletedMatch(item) ||
        role === 'coach' && item.kind === 'training' && item.date === today &&
        item.id.startsWith('os-training-') && !item.is_cancelled && item.organization_id === 'lefteria_fc_academy');
    if (idle()) await owner.refreshCalendar(current, signal, idle);
  }));

  function eventHref(item: MobileCalendarItem) {
    const query = new URLSearchParams();
    if (role === 'parent' && playerId) query.set('player_id', playerId);
    if (filter === 'training' && item.kind === 'training') query.set('kind', 'training');
    if (!matchList && !initialEvent) query.set('date', selectedDate);
    return '/app/' + item.kind + '/' + encodeURIComponent(item.id) + (query.size ? '?' + query : '');
  }

  async function changeMonth(offset: number) {
    chosenMatchGroup=null;
    await selectDate(shiftCalendarMonth(month, offset) + '-01');
  }

  async function selectDate(date: string, updateUrl = true) {
    selectedDate = date;
    if (updateUrl && !matchList) onDateChange?.(date);
    if (date.slice(0, 7) !== month) { month = date.slice(0, 7); await onLoad(month, playerId); }
  }

  async function selectPlayer(event: Event) {
    const next=(event.currentTarget as HTMLSelectElement).value;
    if(!calendar?.players.some(player=>player.id===next))return;
    chosenMatchGroup=null;
    if(onPlayerChange){
      await onPlayerChange(next);
      return;
    }
    playerId = next;
    await onLoad(month, playerId);
  }

  async function retryCalendar() {
    if (initialEvent && onLoadDetail) {
      await onLoadDetail(initialEvent.kind, initialEvent.id, initialPlayerId ?? undefined);
      return;
    }
    // Resolve a current allowed child again if the previous selection was revoked.
    playerId = undefined;
    await onLoad(month);
  }

  function hasItems(date: string) { return visibleItems.some((item) => calendarItemOnDate(item, date)); }
  function responseLabel(value: string | null | undefined) {
    return value === 'going' || value === 'not_going' || value === 'maybe' ? AVAILABILITY_LABELS[value] : 'Χωρίς απάντηση';
  }
</script>

{#snippet dayDetail(item: MobileCalendarItem, href: string)}
  <a class="agenda-detail" {href} aria-label={`Λεπτομέρειες · ${item.title}`}>
    <span>{item.kind==='training'?'Προβολή προπόνησης':'Λεπτομέρειες'}</span><MobileIcon name="chevron" size={12}/>
  </a>
{/snippet}

{#snippet responseButton(item: MobileCalendarItem, value: (typeof responseChoices)[number], current: string | undefined)}
  <button type="button" class="response-choice binary-rsvp" data-choice={value} aria-label={AVAILABILITY_LABELS[value]} title={AVAILABILITY_LABELS[value]} aria-pressed={current===value}
    onclick={() => void onRespond(item, value)} data-testid={`calendar-rsvp-${value}-${calendarItemKey(item)}`}>
    <span class="choice-icon"><MobileIcon name={value==='going'?'check':'close'} size={21}/></span>
  </button>
{/snippet}

{#snippet fixtureDetails(item: MobileCalendarItem, href: string)}
  <a href={href} aria-label={`Λεπτομέρειες αγώνα · ${item.title}`}>Λεπτομέρειες αγώνα</a>
  <small>{#if role === 'coach' || role === 'management'}{calendarOrganizationLabel(item.organization_id)} {/if}{#if !item.is_cancelled}{calendarMatchStatus(item)}{/if}</small>
{/snippet}

{#snippet monthNavigation()}
  <div class="month-heading">
    <button class="month-arrow" type="button" disabled={busy || month === '0001-01'} aria-label="Προηγούμενος μήνας" onclick={() => void changeMonth(-1)}><MobileIcon name="chevron" size={17}/></button>
    <h2><span class="month-long">{formatCalendarDate(`${month}-01`, { month: 'long', year: 'numeric' })}</span>
      {#if matchList}<span class="month-short">{formatCalendarDate(`${month}-01`, {month:'short'})}<small>{month.slice(0,4)}</small></span>{/if}</h2>
    <button class="month-arrow" type="button" disabled={busy || month === '9999-12'} aria-label="Επόμενος μήνας" onclick={() => void changeMonth(1)}><MobileIcon name="chevron" size={17}/></button>
    {#if !matchList}
    <button class="month-toggle" type="button" aria-expanded={showMonth} aria-controls={`${id}-month`} onclick={() => { showMonth = !showMonth; }}>
      <svg aria-hidden="true" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
        <path d="M8 2v4"/><path d="M16 2v4"/><rect x="3" y="4" width="18" height="18" rx="2"/><path d="M3 10h18"/>
      </svg>
      {showMonth ? 'Κλείσιμο' : 'Μήνας'}
    </button>
    {/if}
  </div>
{/snippet}

<section bind:this={calendarSection} class="calendar-page" class:detail-only={!!initialEvent} class:match-list={matchList} aria-labelledby={`${id}-title`} data-testid="mobile-calendar" data-calendar-role={role}>
  <header class="app-workspace-heading" class:shell-title={matchList && !initialEvent}><div>{#if initialEvent}<a class="calendar-back" href={detailHref} onclick={event=>followChildLink(event,onBackToTeam)}>‹ {onBackToTeam ? 'Επιστροφή στην ομάδα' : 'Επιστροφή στο πρόγραμμα'}</a>{/if}<h1 id={`${id}-title`}>{#if matchList}<span class="match-title-wide">Οι αγώνες μας</span><span class="match-title-compact">Αγώνες</span>{:else}{initialEvent ? (initialEvent.kind === 'match' ? 'Αγώνας' : initialEvent.kind === 'training' ? 'Προπόνηση' : 'Εκδήλωση') : 'Ημερολόγιο'}{/if}</h1></div></header>

  {#if !initialEvent}
  <div class="calendar-controls">
  {#if role === 'parent' && calendar && calendar.players.length > 1}
    <div class="player-picker"><label for={`${id}-player`}><span class="picker-label-full">Πρόγραμμα παιδιού</span><span class="picker-label-compact">Παιδί</span></label>
      <ChoiceSearch title="Παίκτης">
        <select id={`${id}-player`} value={calendar.selected_player_id ?? ''} disabled={busy} onchange={(event) => void selectPlayer(event)} data-testid="calendar-player-select">
          {#each calendar.players as player (player.id)}<option value={player.id}>{player.name}</option>{/each}
        </select>
      </ChoiceSearch>
    </div>
  {:else if role === 'parent' && selectedPlayer}
    <p class="only-child"><span>Παιδί</span> {selectedPlayer.name}</p>
  {:else if role === 'player' && selectedPlayer}<p class="player-name" title={selectedPlayer.name}>{selectedPlayer.name}</p>{/if}

  {#if matchList}
    <nav class="match-tabs" aria-label="Κατάσταση αγώνα">
      {#each matchTabs as tab}
        {#if tab.value!=='other' || matchGroups.other.length || chosenMatchGroup==='other'}
          <button type="button" aria-pressed={matchGroup===tab.value} onclick={()=>{chosenMatchGroup=tab.value;}}
            data-testid={'matches-filter-'+tab.value}>{tab.label}{#if status==='ready'}{' ('}{matchGroups[tab.value].length}{calendar?.next_offset!=null?'+':''}){/if}</button>
        {/if}
      {/each}
    </nav>
  {:else}
  <nav class="category-tabs" aria-label="Κατηγορίες προγράμματος">
    {#each filters as category (category.value)}<button type="button" aria-pressed={filter === category.value} onclick={() => { filter = category.value; }} data-testid={`calendar-filter-${category.value}`}>{category.label}</button>{/each}
  </nav>
  {/if}
  {#if matchList}<div class="match-month-top">{@render monthNavigation()}</div>{:else}{@render monthNavigation()}{/if}
  {#if !matchList}
  <nav class="week-strip" aria-label="Ημέρες εβδομάδας" data-testid="calendar-week-strip">
    {#each weekDays as date (date)}
      <button type="button" aria-pressed={selectedDate === date} aria-label={formatCalendarDate(date)} disabled={busy} onclick={() => void selectDate(date)}>
        <small>{formatCalendarDate(date, { weekday: 'short' })}</small><strong>{Number(date.slice(8))}</strong><small>{formatCalendarDate(date, { month: 'short' })}</small>
        <i class:has-items={hasItems(date)} aria-label={hasItems(date) ? 'Υπάρχει πρόγραμμα' : undefined}></i>
      </button>
    {/each}
  </nav>
  <div class="calendar-tools">
    {#if calendar}<span class="calendar-zone">Ώρες συλλόγου · {timeZone}</span>{/if}
    <button type="button" class="today" data-testid="calendar-today"
      disabled={busy || selectedDate===today} onclick={()=>void selectDate(clubToday(timeZone))}>Σήμερα</button>
  </div>
  {#if showMonth}
    <div class="month-grid" id={`${id}-month`} aria-label="Ημερολόγιο μήνα" data-testid="calendar-month-grid">
      {#each WEEKDAY_LABELS as day}<span class="weekday">{day}</span>{/each}
      {#each monthDays as date, index (date ?? `blank-${index}`)}
        {#if date}<button type="button" aria-pressed={selectedDate === date} aria-label={formatCalendarDate(date)} disabled={busy} onclick={() => void selectDate(date)}>
          {Number(date.slice(8))}<i class:has-items={hasItems(date)}></i>
        </button>{:else}<span></span>{/if}
      {/each}
    </div>
  {/if}
  {/if}
  </div>
  {/if}

  <div class="calendar-agenda">
  {#if status === 'loading' || status === 'idle'}
    <p class="notice" role="status" data-testid="calendar-loading">Φόρτωση προγράμματος…</p>
  {:else if status === 'error'}
    <div class="notice failure" role="alert" data-testid="calendar-unavailable"><p>{error ?? 'Το πρόγραμμα δεν είναι διαθέσιμο.'}</p>
      <button type="button" disabled={busy} onclick={() => void retryCalendar()}>Δοκιμή ξανά</button></div>
  {:else if calendar}
    {#if !initialEvent && !matchList}<h2 class="date-heading" aria-live="polite" aria-atomic="true"><time datetime={selectedDate}>{formatCalendarDate(selectedDate)}</time></h2>{/if}
    {#if agendaItems.length === 0}
      {#if matchList}
        <div class="match-empty" data-testid="calendar-empty">
          <MobileIcon name="trophy" size={40}/>
          <p>{calendar.next_offset!=null?'Δεν εμφανίζονται αγώνες σε αυτή την κατηγορία στις φορτωμένες καταχωρίσεις.'
            :matchGroup==='upcoming'?'Δεν υπάρχουν επόμενοι αγώνες αυτόν τον μήνα.'
            :matchGroup==='completed'?'Δεν υπάρχουν ολοκληρωμένοι αγώνες αυτόν τον μήνα.':'Δεν υπάρχουν άλλοι αγώνες αυτόν τον μήνα.'}</p>
        </div>
      {:else}
      <div class="notice" role="status" data-testid="calendar-empty">
        {initialEvent ? 'Δεν βρέθηκε αυτό το γεγονός ή δεν είναι διαθέσιμο στον λογαριασμό σου.' : calendar.next_offset !== null ? 'Δεν εμφανίζεται πρόγραμμα για αυτή την ημέρα. Φόρτωσε και την υπόλοιπη λίστα.' : filter!=='all' ? 'Δεν υπάρχουν γεγονότα με αυτό το φίλτρο για αυτή την ημέρα.' : 'Δεν υπάρχουν γεγονότα για αυτή την ημέρα.'}
        {#if !initialEvent && filter!=='all'}
          <button type="button" class="reset-filter" onclick={()=>filter='all'}>Όλες οι κατηγορίες</button>
        {/if}
      </div>
      {/if}
    {:else}
      <div class="event-list">
        {#each agendaItems as item (calendarItemKey(item))}
          {@const key = calendarItemKey(item)}
          {@const locationView = calendarLocationView(item.location,item.location_url)}
          {@const ownResponse = item.responses.find((response) => response.player_id === calendar.selected_player_id)}
          {@const teams = matchList ? calendarMatchTeams(item.title) : null}
          {@const matchHref = eventHref(item)}
          {@const typeLabel = CALENDAR_KIND_LABELS[item.kind as CalendarKind]}
          {@const titleType = item.title.trimStart().match(/^[\p{L}\p{M}\p{N}\p{Pc}]+/u)?.[0]}
          {@const showType = matchList || !!initialEvent || !titleType || greekWords.compare(titleType,typeLabel) !== 0}
          <article class="event-card" class:day-event={!matchList && !initialEvent} class:staff-day={staff && !matchList && !initialEvent} class:paired-fixture={!!teams} class:cancelled={item.is_cancelled} data-testid={`calendar-item-${key}`}>
            <div class="event-information">
            {#if teams}
              <h3 class="fixture-pair">
                {#each teams as team, index}
                  {#if index === 1}<span class="versus">VS</span>{/if}
                  <span class="fixture-side" class:club-side={/λευτερι[αά]|lefteria/i.test(team)}>
                    <span class="fixture-crest" aria-hidden="true">{Array.from(team).slice(0, 3).join('').toLocaleUpperCase('el-GR')}</span>
                    <span>{team}</span>
                  </span>
                {/each}
              </h3>
            {/if}
            <div class="event-heading">
            {#if showType || role === 'coach'}
              <div class="event-type">
                {#if showType}<span>{typeLabel}</span>{/if}
                {#if role === 'coach' || role === 'management'}<span>{calendarOrganizationLabel(item.organization_id)}</span>{/if}
              </div>
            {/if}
            <h3>{#if matchList}<a href={matchHref}>{item.title}</a>{:else}{item.title}{/if}</h3>
            {#if matchList && !item.is_cancelled && calendarMatchStatus(item)}<p class="fixture-status">{calendarMatchStatus(item)}</p>{/if}
            <div class="event-meta">
              <time class:agenda-date={item.date === item.end_date && item.date === selectedDate} datetime={item.date}>{#if teams}<span class="fixture-meta-icon"><MobileIcon name="calendar" size={10}/></span><span class="fixture-weekday">{formatCalendarDate(item.date, { weekday: 'short' })} </span>{/if}{formatCalendarDate(item.date, { day: 'numeric', month: 'short' })}{#if item.end_date !== item.date} – {formatCalendarDate(item.end_date, { day: 'numeric', month: 'short' })}{/if}</time>
              {#if item.start_time}<span><span class="fixture-meta-icon"><MobileIcon name="clock" size={10}/></span>{item.start_time}</span>{/if}
              {#if item.arrival_time}<span>Άφιξη: {item.arrival_time}</span>{/if}
              {#if item.duration_minutes != null}<span>{item.duration_minutes} λεπτά</span>{/if}
              {#if locationView.venue}<span><span class="fixture-meta-icon"><svg aria-hidden="true" width="10" height="10" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 10c0 4.993-5.539 10.193-7.399 11.799a1 1 0 0 1-1.202 0C9.539 20.193 4 14.993 4 10a8 8 0 0 1 16 0"/><circle cx="12" cy="10" r="3"/></svg></span>{locationView.venue}</span>{/if}
              {#if !item.is_cancelled&&locationView.message&&(locationView.state!=='missing'||item.kind!=='event')}<span class="map-unavailable" data-testid="calendar-map-in-app-unavailable" data-location-state={locationView.state}>{locationView.message}</span>{/if}
            </div>
            </div>
            {#if teams && (staff || !calendar.selected_player_id)}
              <div class="fixture-actions">{@render fixtureDetails(item, matchHref)}</div>
            {/if}
            {#if !matchList && !initialEvent && (staff || !calendar.selected_player_id)}
              {@render dayDetail(item, matchHref)}
            {/if}
            {#if item.is_cancelled}<p class="cancel-label">Ακυρώθηκε{item.cancel_reason ? ` · ${item.cancel_reason}` : ''}</p>{/if}
            {#if item.member_summary}<p class="event-text">{item.member_summary}</p>{/if}
            {#if item.description && item.description !== item.member_summary}<p class="event-text">{item.description}</p>{/if}
            {#if item.session_journey}<div class="member-detail"><h4>Η προπόνηση</h4><p>{item.session_journey}</p></div>{/if}
            {#if item.preparation}<div class="member-detail"><h4>Προετοιμασία</h4><p>{item.preparation}</p></div>{/if}
            {#if matchController && item.kind==='match' && isCompletedMatch(item)}
              {#key item.organization_id+':'+key+':'+role}
                <MobileMatchday controller={matchController} {item} {role}/>
              {/key}
            {/if}
            </div>
            {#if !staff && calendar.selected_player_id}
              <div class:day-responses={!initialEvent && !matchList}>
              {#if !initialEvent && !matchList}{@render dayDetail(item, matchHref)}{/if}
              <fieldset class="availability" disabled={busy || item.is_cancelled} data-testid={`calendar-availability-${key}`}>
                <legend>Η απάντησή {role === 'parent' ? `του παιδιού · ${selectedPlayer?.name ?? ''}` : 'μου'}</legend>
                {#if teams}
                  <div class="fixture-response-tools">
                    <div class="fixture-actions">{@render fixtureDetails(item, matchHref)}</div>
                  </div>
                  <div class="fixture-decisions">
                    {@render responseButton(item, 'going', ownResponse?.status)}
                    {@render responseButton(item, 'not_going', ownResponse?.status)}
                  </div>
                {:else}
                  {#each responseChoices as value}{@render responseButton(item, value, ownResponse?.status)}{/each}
                {/if}
              </fieldset>
              <p class="reply-state" class:unanswered={!ownResponse} data-status={ownResponse?.status}>{ownResponse ? `Αποθηκεύτηκε · ${responseLabel(ownResponse.status)}` : 'Δεν έχει δοθεί απάντηση.'}</p>
              </div>
            {:else if staff}
              {#if initialEvent?.kind==='training' && item.kind==='training' && initialEvent.id===item.id && onLoadDetail}
                <button type="button" class="replies-toggle" data-testid="mobile-training-analysis-refresh" disabled={busy}
                  onclick={()=>void retryCalendar()}>Ανανέωση προπόνησης</button>
              {/if}
              {#if trainingAnalysisScope && initialEvent?.id===item.id && item.kind==='training'}
                <button type="button" class="replies-toggle" data-testid="mobile-training-analysis-open" aria-expanded={trainingAnalysisOpen} disabled={busy}
                  onclick={()=>trainingAnalysisOpen=!trainingAnalysisOpen}>Ανάλυση βίντεο προπόνησης {trainingAnalysisOpen?'−':'+'}</button>
                {#if trainingAnalysisOpen}
                  {#key trainingAnalysisScope}<MatchAnalysisStudio trainingContext={{title:item.title,date:item.date}} onClose={()=>trainingAnalysisOpen=false}/>{/key}
                {/if}
              {/if}
              {#if role==='coach' && matchController && item.kind==='training' && item.id.startsWith('os-training-') && item.date===today && !item.is_cancelled && item.organization_id==='lefteria_fc_academy'}
                {#key item.id}<MobileCoachTrainingClock controller={matchController} {item}/>{/key}
              {/if}
              {#if matchController && item.kind==='match' && !item.is_cancelled && (role==='coach'||role==='management')}
                <button type="button" class="replies-toggle" aria-expanded={matchWorkspaceKey===key} disabled={busy}
                  onclick={()=>matchWorkspaceKey=matchWorkspaceKey===key?null:key}>Αποστολή, εναλλαγές & στατιστικά {matchWorkspaceKey===key?'−':'+'}</button>
                {#if matchWorkspaceKey===key}
                  {#key item.organization_id+':'+key}
                    <MobileMatchWorkspace controller={matchController} {item} {role}/>
                  {/key}
                {/if}
              {/if}
              <button type="button" class="replies-toggle" aria-expanded={responsesKey === key} disabled={busy}
                onclick={() => { if (responsesKey === key) onCloseResponses(); else void onLoadResponses(item); }}>{item.kind==='match'?'Προετοιμασία αγώνα · Απαντήσεις συμμετοχής':'Απαντήσεις συμμετοχής'} {responsesKey === key ? '−' : '+'}</button>
              {#if responsesKey === key}
                <div class="replies" data-testid="calendar-replies"><p class="reply-context">Δηλώσεις συμμετοχής παικτών</p>
                  {#if responsesStatus === 'loading'}<p role="status">Φόρτωση απαντήσεων…</p>
                  {:else if responsesStatus === 'error'}<p class="failure" role="alert">{responsesError}</p><button type="button" disabled={busy} onclick={() => void onLoadResponses(item)}>Δοκιμή ξανά</button>
                  {:else if responsesStatus === 'ready' && responses && responses.event_id===item.id && responses.event_type===item.kind && responses.organization_id===item.organization_id}
                    {#if item.kind==='match'}
                      {#if responsesError}
                        <p class="failure" role="alert">Η τελευταία επαλήθευση απέτυχε. Ανανέωσε τον κατάλογο πριν συνεχίσεις.</p>
                        <button type="button" disabled={busy} onclick={()=>void onLoadResponses(item)}>Δοκιμή ξανά</button>
                      {:else}
                        {#key key}
                          <MobileMatchPreparation {responses} {busy} loadingMore={responsesLoadingMore}
                            onRefresh={()=>onLoadResponses(item)} onLoadMore={()=>onLoadResponses(item,true)}/>
                        {/key}
                      {/if}
                    {:else}
                    {#if responses.players.length === 0}<p>Δεν υπάρχουν διαθέσιμες απαντήσεις.</p>{:else}
                      <ul>{#each responses.players as player (player.id)}<li><span>{player.name}</span><strong class="staff-rsvp-status" data-status={player.status} title={responseLabel(player.status)}>{#if player.status==='going' || player.status==='not_going'}<span class="rsvp-sr-only">{responseLabel(player.status)}</span><MobileIcon name={player.status==='going'?'check':'close'} size={20}/>{:else}{responseLabel(player.status)}{/if}</strong></li>{/each}</ul>
                    {/if}
                    {#if responsesError}<p class="failure" role="alert">{responsesError}</p>{/if}
                    {#if responses.next_offset !== null}<button type="button" disabled={busy || responsesLoadingMore} onclick={() => void onLoadResponses(item, true)}>{responsesLoadingMore ? 'Φόρτωση…' : 'Περισσότερες απαντήσεις'}</button>{/if}
                    {/if}
                  {/if}
                </div>
              {/if}
            {/if}
          </article>
        {/each}
      </div>
    {/if}
    {#if !initialEvent && !matchList}
      <section class="upcoming" aria-labelledby={`${id}-upcoming`}>
        <h2 id={`${id}-upcoming`}>Επερχόμενα</h2>
        {#each upcomingItems as item (calendarItemKey(item))}
          {@const response = !staff && selectedPlayer && item.responses.find(reply => reply.player_id === selectedPlayer.id)}
          <a href={eventHref(item)}>
            <span><strong>{item.title}</strong><small><time datetime={item.date} title={formatCalendarDate(item.date)}>{formatCalendarDate(item.date,{weekday:'short',day:'numeric',month:'short'})}</time>{item.start_time ? ' - ' + item.start_time : ''}</small></span>
            {#if response}<span class="upcoming-response" data-status={response.status}>{responseLabel(response.status)}</span>{/if}
            <b class="upcoming-detail">Λεπτομέρειες</b><span class="upcoming-arrow"><MobileIcon name="arrow" size={16}/></span>
          </a>
        {:else}<p>Δεν εμφανίζονται επερχόμενες καταχωρίσεις για αυτό το φίλτρο.</p>{/each}
      </section>
    {/if}
    {#if error}<p class="notice failure" role="alert">{error}</p>{/if}
    {#if !initialEvent && calendar.next_offset !== null}<div class="more-events"><p>Εμφανίζεται μέρος του προγράμματος του μήνα.</p><button type="button" disabled={busy || loadingMore} onclick={() => void onLoadMore()} data-testid="calendar-load-more">{loadingMore ? 'Φόρτωση…' : 'Φόρτωση περισσότερων'}</button></div>{/if}
  {/if}
  </div>
  {#if matchList}<div class="match-month-bottom">{@render monthNavigation()}</div>{/if}
</section>

<style>
  .calendar-page { display:grid; gap:clamp(14px,2.4vw,25px); margin-inline:auto; }
  .calendar-page.match-list { grid-template-columns:minmax(0,1fr); }
  .match-tabs { display:flex; flex-wrap:wrap; gap:8px; margin:8px 0 12px; }
  .match-tabs button { min-height:40px; padding:6px 12px; border-radius:7px; font-size:13px; font-weight:600; }
  .match-tabs button[aria-pressed='true'] { background:var(--lf-accent); color:#080808; }
  .match-list .month-heading { max-width:360px; }
  .match-empty { display:grid; justify-items:center; gap:12px; padding:50px 16px; text-align:center; color:var(--lf-muted); }
  .match-empty :global(svg) { color:#666; }
  .match-empty p { margin:0; font-size:14px; }
  .month-short,.upcoming-detail { display:none; }
  .choice-icon { display:inline-flex; align-items:center; justify-content:center; }
  .agenda-detail { display:inline-flex; align-items:center; gap:4px; min-height:44px; margin-top:8px; color:var(--lf-accent); text-decoration:none; font-size:12px; }
  .agenda-detail :global(svg) { transform:rotate(-90deg); }
  .fixture-pair,.fixture-actions,.fixture-meta-icon,.fixture-weekday,.match-title-compact,.match-month-bottom { display:none; }
  .fixture-status { margin:2px 0; color:var(--lf-accent); font-size:12px; }
  .event-heading h3 a { color:inherit; text-decoration:none; }
  .event-heading h3 a:hover { text-decoration:underline; }
  .calendar-page.detail-only { max-width:860px; }
  .calendar-back { display:inline-block; margin-bottom:8px; color:var(--lf-gold-light); font-size:12px; text-decoration:none; }
  .calendar-back:hover { color:#fff; }
  .calendar-controls { min-width:0; }
  .player-name { color:var(--lf-muted); font-size:13px; }
  .calendar-agenda { min-width:0; }
  .player-picker { display:grid; gap:7px; margin-bottom:16px; }
  .only-child { margin:0 0 16px; color:var(--lf-text); font-size:13px; overflow-wrap:anywhere; }
  .only-child span { color:var(--lf-muted); font-size:12px; }
  .picker-label-compact { display:none; }
  .player-picker label { color:var(--lf-muted); font-size:12px; }
  select { width:100%; min-height:44px; padding:10px; border:1px solid var(--lf-line); border-radius:6px; background:var(--lf-surface); color:var(--lf-gold-light); }
  button { min-height:44px; border:1px solid var(--lf-line); border-radius:6px; background:var(--lf-surface); color:#d6d8da; cursor:pointer; }
  button[aria-pressed='true'] { border-color:var(--lf-gold); background:var(--lf-accent-wash); color:var(--lf-gold-light); }
  .category-tabs { display:grid; grid-template-columns:.7fr 1.25fr 1fr 1.15fr; gap:4px; margin:0 0 12px; }
  .category-tabs button { min-width:0; min-height:44px; padding:4px 2px; border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-text); font:600 clamp(14px,3.8vw,16px)/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .category-tabs button[aria-pressed='true'] { background:var(--lf-gold); color:#080808; }
  .month-heading { display:flex; align-items:center; gap:5px; margin:0 0 8px; }
  .month-heading h2 { flex:1; min-width:0; margin:0; color:#fff; font:700 16px/1.2 var(--lf-heading); text-align:center; text-transform:capitalize; }
  .month-arrow { width:44px; min-width:44px; border:0; background:transparent; color:#aaa; font-size:24px; }
  .month-arrow { display:inline-grid; place-items:center; }
  .month-arrow :global(svg) { transform:rotate(-90deg); }
  .month-arrow :global(svg),.agenda-detail :global(svg),.choice-icon :global(svg) { stroke-width:2; }
  .month-arrow:first-child :global(svg) { transform:rotate(90deg); }
  .month-toggle { display:inline-flex; align-items:center; justify-content:center; gap:4px; padding:0 8px; border-radius:4px; background:transparent; color:#ddd; font-size:12px; }
  .week-strip { display:grid; grid-template-columns:repeat(7,minmax(0,1fr)); gap:5px; }
  .week-strip button { position:relative; display:grid; align-content:center; justify-items:center; gap:2px; min-height:67px; padding:5px 1px; border-radius:5px; background:#111; color:#ccc; }
  .week-strip small { font-size:11px; line-height:1.1; text-transform:uppercase; }
  .week-strip strong { font:700 18px/1.25 var(--lf-heading); }
  .week-strip i { position:absolute; bottom:3px; }
  .week-strip button[aria-pressed='true'],.month-grid button[aria-pressed='true'] { background:var(--lf-gold); color:#080808; }
  i { display:block; width:4px; height:4px; margin:3px auto 0; border-radius:50%; background:transparent; }
  i.has-items { background:var(--lf-gold-light); }
  button[aria-pressed='true'] i.has-items { background:currentColor; }
  .month-grid { display:grid; grid-template-columns:repeat(7,minmax(0,1fr)); gap:4px; margin-top:12px; padding:12px 5px; border:1px solid var(--lf-line); border-radius:8px; }
  .month-grid .weekday { padding:5px 0; color:var(--lf-muted); font-size:10px; text-align:center; }
  .month-grid button { padding:5px 1px; font-size:12px; }
  .calendar-tools {display:flex;align-items:center;justify-content:space-between;gap:6px;flex-wrap:wrap;margin-top:6px}
  .calendar-zone {color:var(--lf-muted);font-size:13px;overflow-wrap:anywhere}
  .today,.reset-filter {color:var(--lf-accent);padding:6px 12px;border-radius:var(--lf-radius);font-weight:600}
  .today:disabled {color:var(--lf-muted);cursor:default}
  .reset-filter {display:block;margin:12px auto 0}
  .date-heading { margin:0 0 12px; font-size:var(--lf-workspace-section); text-transform:capitalize; }
  .notice { margin:0 0 15px; padding:24px 16px; border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-surface); color:var(--lf-muted); font-size:12px; text-align:center; }
  .notice p { margin:0 0 12px; }
  .notice button,.more-events button,.replies button { padding:9px 14px; color:var(--lf-gold-light); }
  .failure { color:#fca5a5; overflow-wrap:anywhere; }
  .event-list,.upcoming { display:grid; gap:8px; }
  .upcoming { margin-top:24px; }
  .upcoming p { margin:4px 0; color:var(--lf-muted); font-size:12px; }
  .upcoming h2 { margin:0; font-size:16px; }
  .upcoming a { display:flex; align-items:center; justify-content:space-between; gap:12px; padding:12px 16px; border:1px solid #1e1e1e; border-radius:12px; background:#121212; color:#fff; text-decoration:none; }
  .upcoming a > span:first-child { display:grid; gap:3px; padding-inline-start:12px; border-inline-start:4px solid var(--lf-gold); }
  .upcoming-response { flex:none; padding:2px 8px; border-radius:999px; background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-size:13px; font-weight:500; line-height:1.4; }
  .upcoming-response[data-status="going"] { background:#113328; color:#34d399; }
  .upcoming-response[data-status="not_going"] { background:#3e1d1d; color:#f87171; }
  .upcoming strong { font-size:14px; font-weight:500; }
  .upcoming small { color:var(--lf-muted); font-size:12px; }
  .event-card { padding:12px; border:1px solid #ffffff10; border-radius:6px; background:#111; overflow-wrap:anywhere; }
  .event-heading { padding-inline-start:12px; border-inline-start:4px solid var(--lf-gold); }
  .event-card.cancelled .event-heading { border-inline-start-color:#b65b5b; }
  .event-type { display:flex; justify-content:space-between; gap:8px; margin-bottom:7px; color:var(--lf-gold-light); font-size:10px; }
  .event-card h3 { margin:0 0 4px; font:500 14px/1.4 var(--lf-body); }
  .event-meta { display:flex; flex-wrap:wrap; gap:7px 12px; color:#d5d7d8; font-size:13px; line-height:1.5; }
  .event-meta .map-unavailable { color:var(--lf-muted); font-size:12px; }
  .event-text,.member-detail p { margin:12px 0 0; color:#d5d7d8; font-size:14px; line-height:1.6; white-space:pre-wrap; }
  .member-detail h4 { margin:14px 0 0; color:var(--lf-gold-light); font-size:11px; font-weight:500; }
  .member-detail p { margin-top:5px; }
  .cancel-label { color:#fca5a5; font-size:12px; }
  .availability { display:flex; gap:6px; margin:16px 0 0; padding:0; border:0; }
  .availability legend { margin-bottom:8px; color:#d5d7d8; font-size:13px; line-height:1.5; }
  .availability button { flex:1; padding:8px 4px; font-size:13px; line-height:1.35; }
  .fixture-response-tools,.fixture-decisions { display:flex; gap:6px; }
  .fixture-decisions { flex:2; }
  .fixture-response-tools { flex:1; }
  .reply-state { margin:7px 0 0; color:#d5d7d8; font-size:12px; line-height:1.5; }
  .replies-toggle { width:100%; margin-top:14px; color:var(--lf-gold-light); text-align:left; font-size:12px; }
  .replies { margin-top:10px; padding-top:8px; border-top:1px solid var(--lf-line); font-size:12px; }
  .reply-context { color:var(--lf-muted); font-size:10px; }
  .replies ul { margin:0; padding:0; list-style:none; }
  .replies li { display:flex; justify-content:space-between; gap:12px; padding:9px 0; border-bottom:1px solid #ffffff08; }
  .replies strong { flex-shrink:0; color:var(--lf-gold-light); font-size:11px; font-weight:500; }
  .more-events { margin:16px 0; color:var(--lf-muted); font-size:11px; text-align:center; }
  @media(max-width:729px) {
    .day-event .event-heading { display:grid; grid-template-columns:minmax(0,1fr) auto; align-content:center; gap:2px 8px; min-height:48px; }
    .day-event .event-heading h3 { grid-area:1 / 1; align-self:center; margin:0; line-height:1.45; }
    .day-event .event-type { grid-area:1 / 2; flex-wrap:wrap; justify-content:flex-end; align-self:center; margin:0; max-width:112px; color:var(--lf-muted); }
    .day-event .event-meta { grid-column:1/-1; gap:4px 8px; align-items:center; color:var(--lf-muted); font-size:12px; line-height:16px; }
    .day-event .agenda-date { display:none; }
    :is(.day-event,.paired-fixture) .event-meta > span:has(.fixture-meta-icon) { display:inline-flex; align-items:center; gap:4px; }
    :is(.day-event,.paired-fixture) .event-meta > span > .fixture-meta-icon { display:inline-flex; margin-inline-end:0; }
    :is(.day-event,.paired-fixture) .event-meta > span .fixture-meta-icon :global(svg) { stroke-width:2; }
    .choice-icon { display:inline-flex; margin-inline-end:4px; vertical-align:middle; }
    .day-event .choice-icon { margin-inline-end:0; }
    .day-event { border-radius:0; }
    .day-responses { display:grid; grid-template-columns:max-content minmax(0,1fr); align-items:center; justify-items:start; gap:12px 8px; margin-top:8px; }
    .day-responses .reply-state:not(.unanswered) { grid-column:2; grid-row:1; justify-self:end; margin:0; text-align:end; overflow-wrap:anywhere; }
    .day-responses .reply-state[data-status="going"] { color:#6ee7b7; }
    .day-responses .reply-state[data-status="not_going"] { color:#fca5a5; }
    .day-responses .reply-state[data-status="maybe"] { color:var(--lf-accent-bright); }
    .day-responses .agenda-detail { margin:0; }
    .day-event .availability { grid-column:1/-1; grid-row:2; flex-wrap:wrap; gap:8px; margin:0 0 0 16px; min-width:0; }
    .day-event .availability legend { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
    .day-event .availability button { display:inline-flex; flex:none; align-items:center; justify-content:center; gap:6px; min-width:44px; padding-inline:16px; border:1px solid #333; border-radius:0; background:#1a1a1a; color:#a1a1aa; font-size:12px; font-weight:500; line-height:16px; }
      .day-event .availability button[aria-pressed="true"] { border-color:var(--lf-accent); color:var(--lf-accent); }
    .day-event .availability [data-choice="going"][aria-pressed="true"] { border:0; background:#10b981; color:#080808; }
    .day-event .availability [data-choice="not_going"][aria-pressed="true"] { border:0; background:#ef4444; color:#080808; }
    .staff-day { padding:0; border:0; background:none; }
    .staff-day > .event-information { padding:12px; border:1px solid #ffffff10; background:#111; }
    .staff-day .replies-toggle { margin-top:11px; padding-inline:12px; border-radius:4px; background:#101112; font-family:var(--lf-heading); text-align:center; }
    .day-event .reply-state.unanswered,.paired-fixture .reply-state.unanswered { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
    .upcoming a { min-height:70px; padding:12px 16px; border-radius:8px; }
    .upcoming a > span:first-child { flex:1; min-width:0; overflow-wrap:anywhere; }
    .day-event .event-heading,.upcoming a > span:first-child { position:relative; border-inline-start:0; padding-inline-start:16px; }
    .day-event .event-heading::before,.upcoming a > span:first-child::before { content:''; position:absolute; inset-block:0; inset-inline-start:0; width:4px; border-radius:999px; background:var(--lf-gold); }
    .day-event.cancelled .event-heading::before { background:#b65b5b; }
    .upcoming .upcoming-arrow { display:none; }
    .upcoming { gap:8px; }
    .upcoming h2 { font:700 16px/1.2 var(--lf-heading); }
    .upcoming a > span:first-child { gap:0; min-height:40px; align-content:center; }
    .upcoming strong { font-weight:400; line-height:1.45; }
    .upcoming small { position:relative; top:1px; line-height:19.5px; }
    .date-heading { font:700 var(--lf-workspace-section)/1.2 var(--lf-heading); }
    .upcoming-detail { display:inline; color:var(--lf-accent); font-size:12px; font-weight:400; }
    .calendar-page.match-list { position:relative; gap:20px; padding-top:16px; }
    .match-title-wide,.match-month-top { display:none; }
    .match-title-compact,.match-month-bottom { display:block; }
    .match-list .player-name { position:absolute; top:16px; right:0; max-width:30%; margin:0; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
    .match-list[data-calendar-role="player"] > header { padding-inline-end:118px; }
    .match-list .player-name { right:auto; left:60px; max-width:calc(100% - 177px); font-size:11px; color:var(--lf-muted); }
    .match-list[data-calendar-role="player"] .match-month-top { position:absolute; top:12px; right:0; display:block; width:118px; }
    .match-list[data-calendar-role="player"] .match-month-bottom,.match-month-top .month-long { display:none; }
    .match-month-top .month-heading { gap:0; margin:0; }
    .match-month-top .month-short { display:block; font:600 12px/1.25 var(--lf-heading); }
    .match-month-top .month-short small { display:block; font:400 10px/1.2 var(--lf-body); color:var(--lf-muted); }
    .match-tabs { margin:0; }
    .match-tabs button { min-height:44px; padding:8px 16px; border-radius:8px; background:#141414; color:#a1a1aa; font-size:12px; }
    .match-list .paired-fixture { padding:0 16px 12px; border-radius:12px; }
    .paired-fixture .fixture-pair { display:grid; grid-template-columns:minmax(0,96px) minmax(24px,1fr) minmax(0,96px); align-items:center; gap:6px; margin:0; padding:12px 0; text-align:center; }
    .fixture-side { display:grid; justify-items:center; gap:6px; font:500 13px/1.4 var(--lf-body); }
    .fixture-side.club-side { color:var(--lf-accent); }
    .fixture-crest { display:grid; place-items:center; width:32px; height:32px; border-radius:50%; background:white; color:#27272a; font:700 13px/1.4 var(--lf-heading); }
    .versus { color:var(--lf-muted); font:600 12px/16px var(--lf-body); letter-spacing:.1em; }
    .paired-fixture .event-heading { padding:0; border:0; }
    .paired-fixture .event-heading h3,.paired-fixture .fixture-status,.paired-fixture .event-type { display:none; }
    .paired-fixture .event-meta { padding-bottom:12px; color:var(--lf-muted); font-size:13px; line-height:1.4; align-items:center; }
    .paired-fixture .event-meta > :is(time,span) { display:inline-flex; align-items:center; }
    .fixture-meta-icon { display:inline-flex; margin-inline-end:4px; vertical-align:baseline; }
    .fixture-weekday { display:inline; margin-inline-end:.25em; }
    .fixture-actions { display:flex; align-items:center; justify-content:space-between; gap:8px; }
    .fixture-actions a { display:inline-flex; align-items:center; min-height:44px; color:var(--lf-accent); text-decoration:none; font-size:14px; }
    .fixture-actions a:focus-visible { outline:2px solid var(--lf-accent); }
    .fixture-actions small { color:var(--lf-muted); font-size:11px; }
    .paired-fixture .availability { display:block; margin:0; }
    .fixture-response-tools { display:flex; align-items:center; justify-content:space-between; gap:8px; }
    .fixture-response-tools .fixture-actions { display:grid; grid-template-columns:auto minmax(0,1fr); flex:1; min-width:0; gap:6px; }
    .fixture-response-tools .fixture-actions small { text-align:end; hyphens:auto; }
    .fixture-response-tools .response-choice { flex:none; }
    .fixture-decisions { gap:8px; }
    .fixture-decisions .response-choice { flex:1; }
    .fixture-actions small { overflow-wrap:anywhere; }
    .paired-fixture .availability legend { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
    .paired-fixture .availability button { padding:8px 3px; border-radius:8px; font-size:12px; }
    .fixture-response-tools .response-choice { min-width:44px; }
    .paired-fixture .response-choice[data-choice='going'] { color:#34d399; background:#10b9811a; border-color:#10b98133; }
    .paired-fixture .response-choice[data-choice='not_going'] { color:#f87171; background:#ef44441a; border-color:#ef444433; }
    .paired-fixture .availability button[aria-pressed="true"] { outline:2px solid currentColor; outline-offset:-2px; font-weight:700; }
  }
  @media(min-width:320px) and (max-width:819px) {
    .calendar-page:not(.match-list):has(.player-picker,.only-child) { position:relative; --picker-width:clamp(78px,25vw,150px); }
    .calendar-page:not(.match-list):has(.player-picker,.only-child) > header { padding-inline-end:calc(var(--picker-width) + 8px); }
    .calendar-page:not(.match-list) .player-picker { position:absolute; inset:0 0 auto auto; width:var(--picker-width); margin:0; }
    .calendar-page:not(.match-list) .only-child { position:absolute; top:4px; right:0; max-width:var(--picker-width); margin:0; font-size:12px; line-height:1.4; text-align:end; }
    .calendar-page:not(.match-list) .only-child span { display:block; font-size:10px; }
    .calendar-page:not(.match-list) .picker-label-full { display:none; }
    .calendar-page:not(.match-list) .picker-label-compact { display:inline; }
    .calendar-page:not(.match-list) .player-picker label { position:absolute; top:4px; left:8px; font-size:10px; line-height:13px; pointer-events:none; }
    .calendar-page:not(.match-list) .player-picker select { height:44px; padding:16px 4px 2px; font-size:12px; }
  }
  @media(max-width:819px) {
    .calendar-page > header h1,.month-heading h2,.date-heading,.upcoming h2 { letter-spacing:-.015em; }
    .calendar-page:not(.match-list) { gap:13px; }
    .calendar-page:not(.match-list) .calendar-controls { margin-top:1px; }
    .week-strip small { font-size:11px; line-height:1.14; }
    .month-toggle { position:relative; padding-inline-end:7px; border-color:transparent; }
    .month-toggle::after { content:''; position:absolute; inset:5px -1px; border:1px solid var(--lf-line); border-radius:4px; pointer-events:none; }
  }
  @media(min-width:820px) and (max-width:1023px), (min-width:1200px) {
    .calendar-page { grid-template-columns:minmax(320px,.82fr) minmax(0,1.18fr); align-items:start; }
  }
  .calendar-page:not(.match-list) .month-heading h2{font-size:var(--lf-workspace-section)}
  .calendar-page:not(.match-list) .month-heading button{padding-inline:4px}
  .calendar-page:not(.match-list) .month-arrow{color:var(--lf-accent)}
  .calendar-page:not(.match-list) .month-toggle{font-size:14px}
  @media(min-width:1200px){
    .calendar-page:not(.match-list) .calendar-controls {padding:16px;border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);background:var(--lf-surface)}
  }
  .calendar-page.detail-only { grid-template-columns:minmax(0,1fr); }

  button.binary-rsvp { display:inline-flex; align-items:center; justify-content:center; min-width:44px; min-height:44px; }
  button.binary-rsvp[data-choice="going"] { color:#34d399; }
  button.binary-rsvp[data-choice="not_going"] { color:#f87171; }
  button.binary-rsvp[data-choice="going"][aria-pressed="true"] { color:#fff; background:#047857; border-color:#047857; }
  button.binary-rsvp[data-choice="not_going"][aria-pressed="true"] { color:#fff; background:#b91c1c; border-color:#b91c1c; }

  .staff-rsvp-status { display:inline-flex; align-items:center; justify-content:center; min-width:24px; }
  .staff-rsvp-status[data-status="going"] { color:#34d399; }
  .staff-rsvp-status[data-status="not_going"] { color:#f87171; }
  .rsvp-sr-only { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); white-space:nowrap; }
</style>
