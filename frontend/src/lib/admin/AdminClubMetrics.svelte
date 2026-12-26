<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import AdminStatTile from './AdminStatTile.svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import { onMount } from 'svelte';
  import { type AdminOrganizationId, type AdminOrganizationUser } from './admin-organization.ts';
  import { overviewAccess, verifiedAdminAudiences, verifiedAdminPublishedNews, verifiedAdminNewLeads } from './admin-overview-data.ts';
  import type { AdminOverviewMetric, AdminPublishedNewsMetric } from './admin-overview-data.ts';

  let { user, organization, revision=0, groupsHref }: { groupsHref?: string; revision?: number; user: AdminOrganizationUser & { permissions: string[] }; organization: AdminOrganizationId } = $props();
  const access = $derived(overviewAccess(user,organization));
  const canSeeRoster = $derived(access.roster);
  const canSeeNews = $derived(access.news);
  const canSeeNewLeads = $derived(access.leads);
  let roster = $state<AdminOverviewMetric | null>(null);
  let news = $state<AdminPublishedNewsMetric | null>(null);
  let pendingLeads = $state<number | null>(null);
  let leadIncrease = $state<number | null>(null);
  let previousActor: string | null = null;
  let previousLeadCount: number | null = null;
  let loading = $state(false);
  let error = $state(false);
  let refresh = $state(0);
  onMount(() => {
    let last = Date.now();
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
    const owner = organization, actor = user.id, rosterAllowed = canSeeRoster, newsAllowed = canSeeNews,
      leadsAllowed = canSeeNewLeads;
    void revision; void refresh;
    if (previousActor !== actor || !leadsAllowed) {
      previousActor = actor;
      previousLeadCount = null;
      leadIncrease = null;
    }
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
          ? fetch('/api/admin/website/news?organization_id=' + encodeURIComponent(owner) + '&offset=0&limit=1',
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
        catch { if (signal.signal.aborted) return; values.push(null); error = true; }
        if (signal.signal.aborted) return;
      }
      if (signal.signal.aborted) return;
      if (rosterAllowed) {
        roster = verifiedAdminAudiences(values[0], owner);
        if (!roster) error = true;
      }
      if (newsAllowed) {
        news = verifiedAdminPublishedNews(values[1], 1);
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
      }
      loading = false;
    })().catch(() => { if (!signal.signal.aborted) { error = true; loading = false; } });
    return () => signal.abort();
  });
</script>

{#if access.visible}
<section class="admin-panel admin-club-metrics" aria-label={organization === 'lefteria_fc' ? 'Στατιστικά συλλόγου' : 'Στατιστικά Ακαδημίας'} data-testid="admin-club-metrics">
  <header class="admin-club-metrics-heading">
    <h2><PublicIcon name={organization==='lefteria_fc'?'shield':'academy'} size={21}/>
      {organization === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία'}
    </h2>
    {#if canSeeRoster}
      <ContextHint label="Πώς υπολογίζονται οι συμμετοχές;" text="Κάθε παίκτης μετρά μία φορά ανά ενεργό τμήμα. Οι παίκτες χωρίς τμήμα δεν περιλαμβάνονται στις συμμετοχές."/>
    {/if}
    <button type="button" class="admin-secondary metric-refresh" disabled={loading} onclick={() => refresh++}
      aria-label={'Ανανέωση · ' + (organization==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία')}><span aria-hidden="true">↻</span></button>
  </header>
    <div class="admin-club-metrics-grid admin-stat-grid" aria-busy={loading}>
      {#if canSeeRoster}
        <AdminStatTile icon="academy" label={groupsHref ? (organization==='lefteria_fc'?'Ομάδες':'Τμήματα') : 'Ομάδες / τμήματα'}
          value={roster?.groupCount ?? '—'} href={groupsHref || undefined} testId={'admin-overview-groups-'+organization}/>
        <AdminStatTile icon="users" label="Ενεργές συμμετοχές" value={roster?.activeAssignments ?? '—'}/>
        {#if user.role==='super_admin'}
          <AdminStatTile icon="user" label="Παίκτες χωρίς τμήμα" value={roster?.unassignedPlayers ?? '—'}/>
        {/if}
      {/if}
      {#if canSeeNews}
        <AdminStatTile icon="news" label="Δημοσιευμένα άρθρα" value={news?.publishedArticles ?? '—'}/>
      {/if}
      {#if canSeeNewLeads}
        <AdminStatTile icon="mail" label="Νέα αιτήματα" value={pendingLeads ?? '—'} href="/admin/leads"/>
      {/if}
    </div>
    {#if leadIncrease !== null && leadIncrease > 0}
      <div class="admin-metric-notice" role="status" data-testid="admin-new-leads-notice">
        <strong>Νέα αιτήματα Ακαδημίας: +{leadIncrease}</strong>
        <a href="/admin/leads">Άνοιγμα Marketing · Προσέλκυση</a>
        <button type="button" aria-label="Κλείσιμο ειδοποίησης" onclick={() => leadIncrease = null}>×</button>
      </div>
    {/if}
    {#if loading}<p role="status" class="admin-metric-loading">Φόρτωση στοιχείων…</p>{/if}
    {#if error && !loading}
      <p role="alert" class="admin-metric-notice">Κάποια στοιχεία δεν φορτώθηκαν.
        <button type="button" class="admin-secondary" onclick={() => refresh++}>Νέα προσπάθεια</button>
      </p>
    {/if}
</section>
{/if}
