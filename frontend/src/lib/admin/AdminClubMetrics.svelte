<script lang="ts">
  import { onMount } from 'svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import type { WebAdminSession } from './controller.ts';
  import { footballNavigationFor } from './football-navigation.ts';
  import type { AdminOrganizationId } from './admin-organization.ts';
  import { overviewAccess, verifiedAdminAudiences, verifiedAdminPublishedNews, verifiedAdminNewLeads } from './admin-overview-data.ts';
  import type { AdminOverviewMetric, AdminPublishedNewsMetric } from './admin-overview-data.ts';

  let { user, organization, refreshAll = 0 }: {
    user: WebAdminSession['user']; organization: AdminOrganizationId; refreshAll?: number
  } = $props();
  const access = $derived(overviewAccess(user,organization));
  const football = $derived(footballNavigationFor(user));
  const club = $derived(organization === 'lefteria_fc');
  const canOpenGroups = $derived(club ? football.firstTeamGroups : football.academyGroups);
  const ownerName = $derived(club ? 'Σύλλογος' : 'Ακαδημία');
  let roster = $state<AdminOverviewMetric | null>(null);
  let news = $state<AdminPublishedNewsMetric | null>(null);
  let pendingLeads = $state<number | null>(null);
  let leadIncrease = $state<number | null>(null);
  let previousLeadCount: number | null = null;
  let loading = $state(false);
  let error = $state(false);
  let refresh = $state(0);
  onMount(() => {
    let last = 0;
    const check = () => {
      if (document.visibilityState !== 'visible' || Date.now() - last < 30_000) return;
      last = Date.now(); refresh++;
    };
    window.addEventListener('focus', check);
    document.addEventListener('visibilitychange', check);
    return () => {
      window.removeEventListener('focus', check);
      document.removeEventListener('visibilitychange', check);
    };
  });

  $effect(() => {
    const owner = organization, actor = user.id, rosterAllowed = access.roster, newsAllowed = access.news,
      leadsAllowed = access.leads;
    void actor; void refresh; void refreshAll;
    roster = null; news = null; pendingLeads = null; error = false; loading = false;
    if (!owner || (!rosterAllowed && !newsAllowed && !leadsAllowed) || typeof window === 'undefined') return;
    const signal = new AbortController();
    loading = true;
    void (async () => {
      const requests = await Promise.allSettled([
        rosterAllowed
          ? fetch('/api/admin/football/audiences?organization_id=' + encodeURIComponent(owner),
              { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' }, signal: signal.signal })
          : Promise.resolve(null),
        newsAllowed
          ? fetch('/api/admin/website/news?organization_id=' + encodeURIComponent(owner) + '&offset=0&limit=20',
              { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' }, signal: signal.signal })
          : Promise.resolve(null),
        leadsAllowed
          ? fetch('/api/admin/crm/academy/leads?organization_id=' + encodeURIComponent(owner) + '&offset=0&limit=25&status=new',
              { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' }, signal: signal.signal })
          : Promise.resolve(null)
      ]);
      if (signal.signal.aborted) return;
      const values: (unknown | null)[] = [];
      for (const request of requests) {
        if (request.status !== 'fulfilled') { values.push(null); error = true; continue; }
        const response = request.value;
        if (!response) { values.push(null); continue; }
        if (!response.ok) { values.push(null); error = true; continue; }
        try { values.push(await response.json()); }
        catch { values.push(null); error = true; }
      }
      if (signal.signal.aborted) return;
      if (rosterAllowed) {
        roster = verifiedAdminAudiences(values[0], owner);
        if (!roster) error = true;
      }
      if (newsAllowed) {
        news = verifiedAdminPublishedNews(values[1], 20);
        if (!news) error = true;
      }
      if (leadsAllowed) {
        const current = verifiedAdminNewLeads(values[2], owner, 25);
        pendingLeads = current;
        if (current === null) error = true;
        else {
          if (previousLeadCount !== null && current > previousLeadCount)
            leadIncrease = current - previousLeadCount;
          previousLeadCount = current;
        }
      } else { previousLeadCount = null; leadIncrease = null; }
      loading = false;
    })().catch(() => { if (!signal.signal.aborted) { error = true; loading = false; } });
    return () => signal.abort();
  });
</script>

{#if access.visible}
<section class="admin-panel admin-club-metrics" aria-label={club ? 'Στατιστικά συλλόγου' : 'Στατιστικά Ακαδημίας'} data-testid="admin-club-metrics">
  <header class="admin-club-metrics-heading">
    <h2><PublicIcon name={club ? 'shield' : 'academy'} size={22} />{ownerName}</h2>
    <div class="admin-metric-actions">
      {#if canOpenGroups}
        <a href={'/admin/groups?organization_id=' + organization} data-sveltekit-reload
          data-testid={'admin-overview-groups-'+organization}>
          Ομάδες & τμήματα <PublicIcon name="arrow" size={16}/>
        </a>
      {/if}
      <button type="button" class="admin-secondary" disabled={loading} onclick={() => refresh++}
        aria-label={'Ανανέωση · ' + ownerName} title={'Ανανέωση · ' + ownerName}>↻</button>
    </div>
  </header>
    <div class="admin-club-metrics-grid" aria-busy={loading}>
      {#if access.roster}
        <div><span>Ομάδες / τμήματα</span><strong>{roster?.groupCount ?? '—'}</strong><small>Καταχωρισμένα τμήματα</small></div>
        <div><span>Ενεργές συμμετοχές</span><strong>{roster?.activeAssignments ?? '—'}</strong><small>Σύνολο συμμετοχών ανά τμήμα</small></div>
        <div><span>Παίκτες χωρίς τμήμα</span><strong>{roster?.unassignedPlayers ?? '—'}</strong><small>Εκκρεμής ανάθεση</small></div>
      {/if}
      {#if access.news}
        <div><span>Δημοσιευμένα άρθρα</span><strong>{news?.publishedArticles ?? '—'}</strong><small>Περιεχόμενο τρέχοντος οργανισμού</small></div>
      {/if}
      {#if access.leads}
        <a class="admin-metric-link" href="/admin/leads"><span>Νέα αιτήματα ενδιαφέροντος</span><strong>{pendingLeads ?? '—'}</strong><small>Άνοιγμα CRM <PublicIcon name="arrow" size={14}/></small></a>
      {/if}
    </div>
    {#if leadIncrease !== null && leadIncrease > 0}
      <div class="admin-metric-notice" role="status" data-testid="admin-new-leads-notice">
        <strong>Νέα αιτήματα Ακαδημίας: +{leadIncrease}</strong>
        <a href="/admin/leads">Άνοιγμα CRM</a>
        <button type="button" aria-label="Κλείσιμο ειδοποίησης" onclick={() => leadIncrease = null}>×</button>
      </div>
    {/if}
    {#if loading}<p role="status" class="admin-muted">Φόρτωση στοιχείων…</p>{/if}
    {#if error && !loading}
      <p role="alert" class="admin-metric-notice">Κάποια στοιχεία δεν φορτώθηκαν.
        <button type="button" class="admin-secondary" onclick={() => refresh++}>Νέα προσπάθεια</button>
      </p>
    {/if}
</section>
{/if}
