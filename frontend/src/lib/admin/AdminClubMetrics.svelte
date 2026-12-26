<script lang="ts">
  import PublicIcon from '../public/PublicIcon.svelte';
  import { onMount } from 'svelte';
  import { hasAdminPermission } from './permissions.ts';
  import { adminOrganizationsFor, type AdminOrganizationId, type AdminOrganizationUser } from './admin-organization.ts';
  import { verifiedAdminAudiences, verifiedAdminPublishedNews, verifiedAdminNewLeads } from './admin-overview-data.ts';
  import type { AdminOverviewMetric, AdminPublishedNewsMetric } from './admin-overview-data.ts';

  let { user, organization, revision=0, groupsHref }: { groupsHref?: string; revision?: number; user: AdminOrganizationUser & { permissions: string[] }; organization: AdminOrganizationId } = $props();
  const granted = $derived(adminOrganizationsFor(user).includes(organization));
  const canSeeRoster = $derived(granted && ['super_admin','manager'].includes(user.role) && (organization === 'lefteria_fc'
    ? hasAdminPermission(user.permissions, 'teams:read')
    : hasAdminPermission(user.permissions, 'academy:read')));
  const canSeeNews = $derived(granted && hasAdminPermission(user.permissions, 'news:read'));
  const canSeeNewLeads = $derived(granted && organization === 'lefteria_fc_academy' &&
    ['super_admin','manager'].includes(user.role) && hasAdminPermission(user.permissions,'marketing:read'));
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
          ? fetch('/api/admin/crm/academy/leads/?organization_id=' + encodeURIComponent(owner) + '&offset=0&limit=1&status=new',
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
        const current = verifiedAdminNewLeads(values[2], owner, 1);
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

{#if granted && (canSeeRoster || canSeeNews || canSeeNewLeads)}
<section class="admin-panel admin-club-metrics" aria-label={organization === 'lefteria_fc' ? 'Στατιστικά συλλόγου' : 'Στατιστικά Ακαδημίας'} data-testid="admin-club-metrics">
  <header class="admin-club-metrics-heading">
    <h2><PublicIcon name={organization==='lefteria_fc'?'shield':'academy'} size={21}/>
      {organization === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία'}
    </h2>
    {#if canSeeRoster}
      <details>
        <summary>Πώς υπολογίζονται;</summary>
        <p>Κάθε παίκτης μετρά μία φορά ανά ενεργό τμήμα. Οι παίκτες χωρίς τμήμα δεν περιλαμβάνονται στις συμμετοχές.</p>
      </details>
    {/if}
  </header>
    <div class="admin-club-metrics-grid" aria-busy={loading}>
      {#if canSeeRoster}
        {#if groupsHref}
          <a class="admin-metric-link" href={groupsHref} data-sveltekit-reload>
            <span>{organization==='lefteria_fc'?'Ομάδες':'Τμήματα'} <PublicIcon name="arrow" size={14}/></span>
            <strong>{roster?.groupCount ?? '—'}</strong>
          </a>
        {:else}
          <div><span>Ομάδες / τμήματα</span><strong>{roster?.groupCount ?? '—'}</strong></div>
        {/if}
        <div><span>Ενεργές συμμετοχές</span><strong>{roster?.activeAssignments ?? '—'}</strong></div>
        <div><span>Παίκτες χωρίς τμήμα</span><strong>{roster?.unassignedPlayers ?? '—'}</strong></div>
      {/if}
      {#if canSeeNews}
        <div><span>Δημοσιευμένα άρθρα</span><strong>{news?.publishedArticles ?? '—'}</strong></div>
      {/if}
      {#if canSeeNewLeads}
        <a class="admin-metric-link" href="/admin/leads"><span>Νέα αιτήματα <PublicIcon name="arrow" size={14}/></span><strong>{pendingLeads ?? '—'}</strong></a>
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
    {#if error}<p role="alert" class="admin-muted">Κάποια στατιστικά δεν είναι διαθέσιμα.</p>{/if}
</section>
{/if}
