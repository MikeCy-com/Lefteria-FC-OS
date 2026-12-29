<script lang="ts">
  import Icon from '../../lib/public/PublicIcon.svelte';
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
        <p>Οι επαληθευμένοι λογαριασμοί ψηφίζουν στην εφαρμογή.</p>
      </div>
      <a class="public-button" href="/app">Ψήφος στην εφαρμογή ↗</a>
    </header>
    <nav class="poll-scopes" aria-label="Δημοσκοπήσεις ανά ομάδα">
      <a href="/polls?organization_id=lefteria_fc" aria-current={!academy ? 'page' : undefined}>Πρώτη ομάδα</a>
      <a href="/polls?organization_id=lefteria_fc_academy" aria-current={academy ? 'page' : undefined}>Ακαδημία</a>
      <a href="/vote"><Icon name="star" size={17}/>Παίκτης του μήνα</a>
    </nav>
    {#if !data.pollsAvailable}
      <p role="alert" data-testid="public-polls-unavailable">Οι δημοσκοπήσεις δεν είναι προσωρινά διαθέσιμες.</p>
      <button class="poll-retry" type="button" onclick={()=>window.location.reload()}>Δοκιμάστε ξανά <Icon name="arrow" size={17}/></button>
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
  .poll-page {display:grid;gap:var(--lf-layout-section-gap,16px);max-width:var(--club-page-width);margin-inline:auto;padding:var(--club-gutter) var(--club-page-padding)}
  .poll-page-heading {display:flex;align-items:end;justify-content:space-between;gap:10px;flex-wrap:wrap;padding-bottom:16px;border-bottom:1px solid var(--lf-color-border)}
  .poll-page-heading p {max-width:64ch}
  .poll-scopes {display:flex;gap:6px;flex-wrap:wrap}
  .poll-scopes a,.poll-retry {
    display:inline-flex;align-items:center;justify-content:center;gap:8px;
    min-height:44px;padding:8px 16px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);
    font-weight:700;text-decoration:none;color:var(--lf-color-text);cursor:pointer
  }
  .poll-scopes a[aria-current] {color:var(--lf-color-on-accent);background:var(--lf-color-accent)}
  .poll-scopes a:last-child {color:var(--lf-color-accent);background:transparent}
  .poll-scopes a:is(:hover,:focus-visible),.poll-retry:is(:hover,:focus-visible) {border-color:var(--lf-color-accent)}
  .poll-list {display:grid;gap:var(--club-card-gap);grid-template-columns:repeat(auto-fit,minmax(min(320px,100%),1fr))}
  .poll-card {display:grid;gap:10px;padding:20px;border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);background:var(--lf-color-surface)}
  .poll-card {min-width:0;align-content:start;border-block-start:3px solid var(--lf-color-accent);overflow-wrap:anywhere}
  .poll-card h2 {margin:0;line-height:1.12;text-wrap:balance;font-size:clamp(1.5rem,2.2vw,2rem)}
  .poll-card :is(strong,small,.poll-total) {font-variant-numeric:tabular-nums}
  .poll-card li small {color:var(--lf-color-muted)}
  .poll-card p {margin:0;line-height:1.55;max-width:62ch}
  @media(max-width:540px) {
    .poll-scopes a {flex:1 1 40%;min-width:0;padding:8px;text-align:center}
    .poll-card {padding:16px}
    .poll-list .poll-card li {grid-template-columns:minmax(0,1fr) auto;gap:4px 12px}
    .poll-card small {grid-column:1/-1}
    .poll-card ul {row-gap:16px}
  }
  .poll-card ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
  .poll-card li {display:grid;grid-template-columns:minmax(0,1fr) auto auto;gap:8px;align-items:baseline}
  .poll-result-track {grid-column:1/-1;min-height:6px;border-radius:4px;background:var(--lf-color-bg)}
  .poll-result-track>span {display:block;height:6px;background:var(--lf-color-accent);border-radius:4px}
  .poll-card strong { color: var(--lf-color-accent, #f6bb38); }
  .poll-total { color: var(--lf-color-muted, #a6aaad); }
</style>
