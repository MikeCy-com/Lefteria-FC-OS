<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { clubToday, formatCalendarDate, type MobileCalendar, type MobileCalendarItem } from '../calendar.ts';
  import { approvedCoachReport, recentCoachMatches } from '../coach-reports.ts';
  import type { MobileAuthController } from '../controller.ts';
  import { isTrustedRoleHomeContext } from '../role-home.ts';
  import MobileCoachTrainingAttendance from './MobileCoachTrainingAttendance.svelte';
  import MobileIcon from './MobileIcon.svelte';

  let { controller, identityId }: { controller: MobileAuthController; identityId: string } = $props();
  let today = $state(clubToday());
  const month = $derived(today.slice(0, 7));
  const isCoach = $derived($controller.status === 'authenticated' && !$controller.busy &&
    $controller.user?.id === identityId && $controller.user.role === 'coach' && $controller.user.current_role_available);
  let loaded = $state.raw<MobileCalendar | null>(null);
  let loading = $state(true);
  let calendarFailed = $state(false);
  let selected = $state.raw<MobileCalendarItem | null>(null);
  let matchStatus = $state<'loading' | 'ready' | 'error'>('ready');
  let report = $state.raw<ReturnType<typeof approvedCoachReport>>(null);
  let calendarRequest = 0;
  let matchRequest = 0;
  const current = $derived(isCoach && loaded === $controller.calendar && $controller.calendarStatus === 'ready' &&
    isTrustedRoleHomeContext(loaded, 'coach', identityId, null, today) ? loaded : null);
  const matches = $derived(recentCoachMatches(current, identityId, today));

  let heading = $state<HTMLHeadingElement>();
  let origin: HTMLButtonElement | undefined;
  const ownerLabel = (item: MobileCalendarItem) => item.organization_id === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία';

  function returnToMatches() {
    const button = origin;
    clearMatch();
    void tick().then(() => button?.focus());
  }

  function clearMatch() {
    origin = undefined;
    matchRequest++;
    selected = null;
    report = null;
    matchStatus = 'ready';
  }

  async function readMonth(append = false) {
    if (!isCoach || (append && (!current || current.next_offset == null))) return;
    const request = ++calendarRequest;
    clearMatch();
    if (!append) loaded = null;
    loading = true;
    calendarFailed = false;
    const ok = append ? await controller.loadMoreCalendar() : await controller.loadCalendar(month);
    if (request !== calendarRequest) return;
    const calendar = controller.getState().calendar;
    if (ok && isTrustedRoleHomeContext(calendar, 'coach', identityId, null, today)) loaded = calendar;
    else calendarFailed = true;
    loading = false;
  }

  // The controller uses one calendar slot for both month lists and individual event details.
  // Fetch a full month on entry before using it to rank recent completed matches.
  $effect(() => {
    if (!isCoach) return;
    void identityId;
    void month;
    void controller;
    untrack(() => { void readMonth(); });
    return () => { calendarRequest++; loaded = null; clearMatch(); };
  });

  async function openMatch(item: MobileCalendarItem, trigger?: HTMLButtonElement) {
    if (!current || !matches.includes(item)) return;
    const scope = current;
    const request = ++matchRequest;
    if (trigger) origin = trigger;
    selected = item;
    report = null;
    matchStatus = 'loading';
    void tick().then(() => {
      if (request !== matchRequest || current !== scope || !heading) return;
      heading.focus({preventScroll:true});
      heading.scrollIntoView({block:'nearest'});
    });
    try {
      const data = await controller.getMatchWorkspace(item);
      if (matchRequest !== request || current !== scope) return;
      report = approvedCoachReport(data);
      matchStatus = 'ready';
    } catch {
      if (matchRequest === request && current === scope) matchStatus = 'error';
    }
  }
</script>

<svelte:window onfocus={() => today = clubToday()}/>
<section class="coach-reports" class:reviewing={selected && matches.includes(selected)} data-testid="coach-reports-page" aria-labelledby="coach-report-title">
  <header>
    <h1 id="coach-report-title">Αναφορές</h1>
    <p><MobileIcon name="calendar" size={18}/>{formatCalendarDate(today, { month: 'long', year: 'numeric' })}</p>
  </header>
  {#if isCoach}
    <div class="training">
      <MobileCoachTrainingAttendance {controller} {identityId} {month}/>
    </div>
  {/if}
  <div class="directory">
    {#if !isCoach}
      <p role="status">Οι αναφορές είναι διαθέσιμες στον συνδεδεμένο προπονητή.</p>
    {:else if loading}
      <p role="status">Φόρτωση αγώνων…</p>
    {:else if calendarFailed || !current}
      <p role="alert">Δεν ήταν δυνατή η φόρτωση όλων των αγώνων.</p>
      <button class="action" type="button" onclick={() => void readMonth(!!current && current.next_offset != null)} data-testid="coach-report-retry">Δοκιμή ξανά</button>
    {:else if current.next_offset != null}
      <p>Υπάρχουν κι άλλες καταχωρίσεις στο πρόγραμμα αυτού του μήνα.</p>
      <button class="action" type="button" onclick={() => void readMonth(true)} data-testid="coach-report-load-more">Φόρτωση περισσότερων</button>
    {:else if !matches.length}
      <p>Δεν υπάρχουν ολοκληρωμένοι αγώνες αυτόν τον μήνα.</p>
    {:else}
      <section data-testid="coach-report-matches" aria-labelledby="coach-recent-title">
        <h2 id="coach-recent-title">Πρόσφατοι αγώνες</h2>
        <p class="hint">Επίλεξε έναν από τους τελευταίους ολοκληρωμένους αγώνες του μήνα για να δεις την αναφορά.</p>
        <ul class="matches">
          {#each matches as item (item.organization_id + ':' + item.id)}
            <li><button class="match" type="button" aria-pressed={item === selected} data-testid="coach-report-match"
              onclick={event => void openMatch(item, event.currentTarget)}>
              <time datetime={item.date}>{formatCalendarDate(item.date, { day: 'numeric' })}<small>{formatCalendarDate(item.date, { month: 'short' })}</small></time>
              <span><small>{ownerLabel(item)}{item.start_time ? ' · ' + item.start_time.slice(0,5) : ''}</small><strong>{item.title}</strong></span>
              <MobileIcon name="chevron" size={16}/>
            </button></li>
          {/each}
        </ul>
      </section>
    {/if}
  </div>
  {#if selected && matches.includes(selected)}
    <section class="detail" aria-label={'Αναφορά για ' + selected.title} aria-live="polite">
      <div class="detail-title">
        <button class="back" type="button" onclick={returnToMatches}><MobileIcon name="back" size={18}/>Αγώνες</button>
        <div>
          <p>{ownerLabel(selected)} · {formatCalendarDate(selected.date, { day:'numeric', month:'long' })}</p>
          <h2 tabindex="-1" bind:this={heading}>{selected.title}</h2>
        </div>
      </div>
      {#if matchStatus === 'loading'}
        <p role="status">Φόρτωση αγωνιστικών στοιχείων…</p>
      {:else if matchStatus === 'error'}
        <p role="alert">Δεν ήταν δυνατή η επαλήθευση της αναφοράς.</p>
        <button class="action" type="button" data-testid="coach-report-retry" onclick={() => selected && void openMatch(selected)}>Δοκιμή ξανά</button>
      {:else if !report}
        <p data-testid="coach-report-unapproved">Δεν υπάρχουν διαθέσιμα εγκεκριμένα στατιστικά για την αποστολή αυτού του αγώνα.</p>
      {:else}
        <h3><MobileIcon name="check" size={18}/>Εγκεκριμένα στατιστικά αποστολής</h3>
        <dl class="totals" data-testid="coach-report-summary">
          {#each [[report.totals.minutes,'Λεπτά'],[report.totals.goals,'Γκολ'],[report.totals.assists,'Ασίστ']] as [value,label]}
            <div><dt>{label}</dt><dd>{value}</dd></div>
          {/each}
        </dl>
        {#if report.present !== null}<p data-testid="coach-report-attendance">Επιβεβαιωμένες παρουσίες στον αγώνα: <strong>{report.present}</strong></p>{/if}
        <table data-testid="coach-report-players">
          <caption>Ανά παίκτη <span>({report.players.length})</span></caption>
          <thead><tr><th scope="col">Παίκτης</th><th scope="col">Λεπτά</th><th scope="col">Γκολ</th><th scope="col">Ασίστ</th></tr></thead>
          <tbody>{#each report.players as player (player.player_id)}
            <tr><th scope="row">{player.name}</th><td>{player.minutes_played}</td><td>{player.goals}</td><td>{player.assists}</td></tr>
          {/each}</tbody>
        </table>
      {/if}
    </section>
  {/if}
</section>

<style>
  .coach-reports { display:grid; grid-template-columns:minmax(0,1fr); align-items:start; gap:16px; color:var(--lf-text); overflow-wrap:anywhere; }
  .coach-reports :is(h1,h2,h3,p) { margin:0; }
  header,.detail-title,header p,.match,h3,.back { display:flex; align-items:center; gap:10px; }
  header { grid-column:1/-1; justify-content:space-between; flex-wrap:wrap; padding:16px; border-left:4px solid var(--lf-accent); background:linear-gradient(112deg,transparent 58%,var(--lf-accent-wash) 58% 60%,transparent 60% 62%,var(--lf-accent-wash) 62% 64%,transparent 64%),var(--lf-surface); }
  h1 { font:800 clamp(24px,4vw,32px)/1.1 var(--lf-heading); }
  header p,h3,.detail-title p { color:var(--lf-accent); font:700 17px/1.2 var(--lf-heading); }
  h2 { font:700 21px/1.2 var(--lf-heading); }
  .training,.directory,.detail { min-width:0; padding:clamp(12px,2vw,22px); border:1px solid var(--lf-line); background:var(--lf-surface); }
  .training :global(.training-attendance dl div) { border-radius:0; background:var(--lf-bg); }
  .training :global(.training-attendance h2) { font:700 21px/1.2 var(--lf-heading); }
  .training :global(.training-attendance dd) { color:var(--lf-accent); }
  .directory .hint { margin-top:6px; color:var(--lf-muted); font:400 15px/1.4 var(--lf-body); }
  .matches { display:grid; gap:8px; padding:0; margin:14px 0 0; list-style:none; }
  button { min-height:44px; border:1px solid var(--lf-line); background:var(--lf-bg); color:var(--lf-text); font:700 16px/1.2 var(--lf-heading); cursor:pointer; }
  .match { width:100%; padding:10px; text-align:start; scroll-margin-block:100px; }
  .match span { flex:1; display:grid; min-width:0; gap:4px; }
  .match small { font:500 14px/1.2 var(--lf-body); color:var(--lf-muted); }
  .match time { display:grid; gap:2px; min-width:44px; padding-right:10px; border-right:1px solid var(--lf-line); text-align:center; font:700 24px/1 var(--lf-heading); color:var(--lf-accent); }
  .match :global(svg) { flex:none; transform:rotate(-90deg); }
  .match[aria-pressed='true'] { background:var(--lf-accent-wash); border-color:var(--lf-accent); box-shadow:inset 3px 0 var(--lf-accent); }
  .match[aria-pressed='true'] :global(svg) { color:var(--lf-accent); transform:none; }
  .action { margin-top:12px; padding:8px 14px; color:var(--lf-accent); }
  .detail { display:grid; gap:14px; border-top:3px solid var(--lf-accent); }
  .detail-title { padding-bottom:14px; border-bottom:1px solid var(--lf-line); }
  .detail-title h2 { margin-top:4px; scroll-margin-block:clamp(140px,22dvh,210px); }
  .back { padding:8px; flex:none; gap:4px; }
  button:hover { border-color:var(--lf-accent); }
  button:focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  .detail-title h2:focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  .totals { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:8px; margin:0; }
  .totals div { display:flex; flex-direction:column-reverse; gap:4px; padding:12px; border:1px solid var(--lf-line); background:var(--lf-bg); }
  dt { color:var(--lf-muted); font-size:14px; }
  dd { margin:0; color:var(--lf-accent); font:700 26px/1 var(--lf-heading); font-variant-numeric:tabular-nums; }
  table { width:100%; border-collapse:collapse; font:400 15px/1.35 var(--lf-body); font-variant-numeric:tabular-nums; }
  caption,th:first-child { text-align:start; }
  caption { padding:4px 0 10px; font:700 18px var(--lf-heading); }
  caption span { color:var(--lf-muted); }
  th,td { padding:10px 6px; border-bottom:1px solid var(--lf-line); text-align:end; }
  thead th { background:var(--lf-bg); color:var(--lf-muted); font:600 16px var(--lf-heading); white-space:nowrap; }
  tbody th { font-weight:500; }
  @media(min-width:900px){
    .coach-reports { grid-template-columns:minmax(0,1fr) minmax(0,1.3fr); gap:20px; }
    .coach-reports.reviewing { grid-template-rows:auto auto 1fr; }
    .reviewing .detail { grid-column:2; grid-row:2/4; }
    .reviewing .directory { grid-column:1; }
  }
  @media(max-width:359px){
    .training,.directory,.detail { padding:10px; }
    .totals div { padding:8px; }
    th,td { padding-inline:4px; }
  }
</style>
