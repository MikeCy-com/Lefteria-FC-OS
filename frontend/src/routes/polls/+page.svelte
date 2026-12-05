<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import type { ClubPoll } from '../../lib/engagement/polls';
  import type { PublicPageData } from '../../lib/public/types';
  let { data }: { data: PublicPageData & { polls: ClubPoll[]; pollsAvailable: boolean } } = $props();
  const academy = $derived(data.organization === 'lefteria_fc_academy');
</script>

<svelte:head>
  <title>Δημοσκοπήσεις | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Ενεργές δημοσκοπήσεις της Λευτεριάς FC. Η ψήφος καταχωρίζεται μόνο από επαληθευμένο λογαριασμό στην εφαρμογή." />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  <section class="poll-page" data-testid="public-polls">
    <header class="poll-page-heading">
      <div>
        <p class="public-eyebrow">{academy ? 'Ακαδημία Λευτεριάς FC' : 'Λευτεριά FC'}</p>
        <h1>Δημοσκοπήσεις</h1>
        <p>Δείτε τα αποτελέσματα των δημοσκοπήσεων του συλλόγου. Οι επαληθευμένοι λογαριασμοί ψηφίζουν στην εφαρμογή.</p>
      </div>
      <a class="public-button" href="/app">Ψήφος στην εφαρμογή ↗</a>
    </header>
    {#if !data.pollsAvailable}
      <p role="alert" data-testid="public-polls-unavailable">Οι δημοσκοπήσεις δεν είναι προσωρινά διαθέσιμες.</p>
    {:else if data.polls.length === 0}
      <p role="status" data-testid="public-polls-empty">Δεν υπάρχει ενεργή δημοσκόπηση.</p>
    {:else}
      <div class="poll-list">
        {#each data.polls as poll (poll.id)}
          <article class="poll-card" data-testid="public-poll">
            <h2>{poll.question}</h2>
            {#if poll.description}<p>{poll.description}</p>{/if}
            <p class="poll-total" data-testid="public-poll-total">{poll.total_votes} ψήφοι</p>
            <ul>
              {#each poll.options as option (option.id)}
                <li>
                  <span>{option.label}</span>
                  <strong>{option.percent}%</strong>
                  <small>{option.votes} ψήφοι</small>
                  <span class="poll-result-track" aria-hidden="true"><span style:width={option.percent+'%'}></span></span>
                </li>
              {/each}
            </ul>
          </article>
        {/each}
      </div>
    {/if}
  </section>
</PublicShell>

<style>
  .poll-page {display:grid;gap:var(--lf-layout-section-gap,28px);max-width:var(--club-page-width);margin-inline:auto;padding:var(--club-gutter) var(--club-page-padding)}
  .poll-page-heading {display:flex;align-items:end;justify-content:space-between;gap:16px;flex-wrap:wrap;padding-bottom:24px;border-bottom:1px solid var(--lf-color-border)}
  .poll-page-heading p {max-width:64ch}
  .poll-list {display:grid;gap:var(--club-card-gap);grid-template-columns:repeat(auto-fit,minmax(min(320px,100%),1fr))}
  .poll-card {display:grid;gap:10px;padding:20px;border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);background:var(--lf-color-surface)}
  .poll-card h2 { margin: 0; }
  .poll-card ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
  .poll-card li {display:grid;grid-template-columns:minmax(0,1fr) auto auto;gap:8px;align-items:baseline}
  .poll-result-track {grid-column:1/-1;min-height:6px;border-radius:4px;background:var(--lf-color-bg)}
  .poll-result-track>span {display:block;height:6px;background:var(--lf-color-accent);border-radius:4px}
  .poll-card strong { color: var(--lf-color-accent, #f6bb38); }
  .poll-total { color: var(--lf-color-muted, #a6aaad); }
</style>
