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
    <p class="public-eyebrow">{academy ? 'ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑ FC' : 'ΛΕΥΤΕΡΙΑ FC'}</p>
    <h1>ΔΗΜΟΣΚΟΠΗΣΕΙΣ</h1>
    <p>Τα αποτελέσματα είναι δημόσια. Η ψήφος γίνεται μόνο στην εφαρμογή, μία φορά ανά επαληθευμένο λογαριασμό.</p>
    <a class="public-button" href="/app">ΨΗΦΟΣ ΣΤΗΝ ΕΦΑΡΜΟΓΗ ↗</a>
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
                  <small>{option.votes}</small>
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
  .poll-page { display: grid; gap: 16px; max-width: 820px; }
  .poll-list { display: grid; gap: 16px; }
  .poll-card { display: grid; gap: 8px; padding: 20px; border: 1px solid var(--lf-color-line, #383c3e); border-radius: 8px; }
  .poll-card h2 { margin: 0; }
  .poll-card ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
  .poll-card li { display: flex; gap: 12px; align-items: baseline; }
  .poll-card strong { color: var(--lf-color-accent, #f6bb38); }
  .poll-total { color: var(--lf-color-muted, #a6aaad); }
</style>
