<script lang="ts">
  import { page } from '$app/state';
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import type { TeamTab } from '../../lib/public/sections-types';

  const tabs: readonly [TeamTab, string][] = [
    ['overview','Η ΟΜΑΔΑ'],['roster','ΡΟΣΤΕΡ'],['staff','ΕΠΙΤΕΛΕΙΟ'],
    ['schedule','ΠΡΟΓΡΑΜΜΑ'],['results','ΑΠΟΤΕΛΕΣΜΑΤΑ'],['statistics','ΣΤΑΤΙΣΤΙΚΑ'],
    ['gallery','ΓΚΑΛΕΡΙ'],['venues','ΓΗΠΕΔΑ'],['standings','ΒΑΘΜΟΛΟΓΙΑ']
  ];
  const tab = $derived(tabs.some(([id]) => id === (page.url.pathname === '/team/standings' ? 'standings' : page.url.searchParams.get('tab')))
    ? (page.url.pathname === '/team/standings' ? 'standings' : page.url.searchParams.get('tab') as TeamTab)
    : 'roster');
  const title = $derived(tabs.find(([id]) => id === tab)?.[1] ?? 'ΡΟΣΤΕΡ');
  const href = (value: TeamTab) => value === 'overview' ? '/team' : value === 'standings' ? '/team/standings' : `/team?tab=${value}`;
</script>

<svelte:head><title>{title} · Πρώτη ομάδα | ΛΕΥΤΕΡΙΑ FC</title><meta name="robots" content="noindex" /></svelte:head>
<PublicShell site={null} branding={null} organization="lefteria_fc">
  <section class="public-page-heading team-heading team-secondary-page">
    <div class="team-identity">
      <div class="team-breadcrumb"><a href="/team">Πρώτη ομάδα</a></div>
      <h1>{title}</h1>
    </div>
    <nav class="public-subnav team-tabs" aria-label="Ενότητες ομάδας" data-testid="team-view-navigation">
      {#each tabs as [id,label] (id)}<a href={href(id)} aria-current={tab === id ? 'page' : undefined}>{label}</a>{/each}
    </nav>
  </section>
  <section class="public-section team-section"><Unavailable /></section>
</PublicShell>
