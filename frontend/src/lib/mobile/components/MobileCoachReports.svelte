<script lang="ts">
  import { untrack } from 'svelte';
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

  function clearMatch() {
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

  async function openMatch(item: MobileCalendarItem) {
    if (!current || !matches.includes(item)) return;
    const scope = current;
    const request = ++matchRequest;
    selected = item;
    report = null;
    matchStatus = 'loading';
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
<section class="coach-reports" data-testid="coach-reports-page" aria-labelledby="coach-report-title">
  <header>
    <h1 id="coach-report-title">Αναφορές</h1>
    <p>{formatCalendarDate(today, { month: 'long', year: 'numeric' })}</p>
  </header>
  {#if isCoach}
    <MobileCoachTrainingAttendance {controller} {identityId} {month}/>
  {/if}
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
      <ul class="matches">
        {#each matches as item (item.organization_id + ':' + item.id)}
          <li><button class="match" type="button" aria-pressed={item === selected} data-testid="coach-report-match"
            onclick={() => void openMatch(item)}>
            <MobileIcon name="trophy" size={18}/>
            <span><strong>{item.title}</strong><small>{formatCalendarDate(item.date, { day: 'numeric', month: 'short' })}</small></span>
            <MobileIcon name="chevron" size={16}/>
          </button></li>
        {/each}
      </ul>
    </section>
    {#if selected && matches.includes(selected)}
      <section class="detail" aria-label={'Αναφορά για ' + selected.title} aria-live="polite">
        <h2>{selected.title}</h2>
        {#if matchStatus === 'loading'}
          <p role="status">Φόρτωση αγωνιστικών στοιχείων…</p>
        {:else if matchStatus === 'error'}
          <p role="alert">Δεν ήταν δυνατή η επαλήθευση της αναφοράς.</p>
          <button class="action" type="button" data-testid="coach-report-retry" onclick={() => selected && void openMatch(selected)}>Δοκιμή ξανά</button>
        {:else if !report}
          <p data-testid="coach-report-unapproved">Δεν υπάρχουν διαθέσιμα εγκεκριμένα στατιστικά για την αποστολή αυτού του αγώνα.</p>
        {:else}
          <h3>Εγκεκριμένα στατιστικά αποστολής</h3>
          <dl class="totals" data-testid="coach-report-summary">
            {#each [[report.totals.minutes,'Λεπτά'],[report.totals.goals,'Γκολ'],[report.totals.assists,'Ασίστ']] as [value,label]}
              <div><dt>{label}</dt><dd>{value}</dd></div>
            {/each}
          </dl>
          {#if report.present !== null}<p data-testid="coach-report-attendance">Επιβεβαιωμένες παρουσίες στον αγώνα: <strong>{report.present}</strong></p>{/if}
          <table data-testid="coach-report-players">
            <caption>Ανά παίκτη</caption>
            <thead><tr><th scope="col">Παίκτης</th><th scope="col">Λεπτά</th><th scope="col">Γκολ</th><th scope="col">Ασίστ</th></tr></thead>
            <tbody>{#each report.players as player (player.player_id)}
              <tr><th scope="row">{player.name}</th><td>{player.minutes_played}</td><td>{player.goals}</td><td>{player.assists}</td></tr>
            {/each}</tbody>
          </table>
        {/if}
      </section>
    {/if}
  {/if}
</section>

<style>
  .coach-reports { display:grid; min-width:0; gap:16px; color:var(--lf-text); }
  .coach-reports h1,.coach-reports h2,.coach-reports h3,.coach-reports p { margin:0; }
  h1 { font:800 24px/1.1 var(--lf-heading); }
  h2 { font:700 18px/1.2 var(--lf-heading); }
  h3,caption { font:600 15px/1.4 var(--lf-body); }
  header p,.detail p,small { color:var(--lf-muted); }
  .matches { display:grid; gap:8px; padding:0; margin:10px 0 0; list-style:none; }
  .match,.action { min-height:44px; border:1px solid var(--lf-line); border-radius:8px; background:#111; color:var(--lf-text); cursor:pointer; }
  .match { width:100%; display:flex; align-items:center; gap:10px; padding:10px 12px; text-align:start; }
  .match span { flex:1; display:grid; min-width:0; gap:3px; overflow-wrap:anywhere; }
  .match small { font-size:12px; }
  .match :global(svg) { flex:none; color:var(--lf-accent); }
  .match :global(svg:last-child) { transform:rotate(-90deg); }
  .match[aria-pressed='true'] { border-color:var(--lf-accent); }
  .action { justify-self:start; padding:5px 12px; }
  .detail { display:grid; gap:12px; min-width:0; overflow-wrap:anywhere; }
  .totals { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:8px; margin:0; }
  .totals div { display:flex; flex-direction:column-reverse; padding:10px; border:1px solid var(--lf-line); border-radius:8px; background:#111; }
  dt { color:var(--lf-muted); font-size:13px; }
  dd { margin:0; font:700 22px var(--lf-heading); font-variant-numeric:tabular-nums; }
  table { width:100%; border-collapse:collapse; font:400 14px/1.4 var(--lf-body); font-variant-numeric:tabular-nums; }
  caption,th:first-child { text-align:start; }
  caption { padding-bottom:6px; }
  th,td { padding:6px 4px; border-bottom:1px solid var(--lf-line); text-align:end; }
  tbody th { font-weight:500; }
</style>
