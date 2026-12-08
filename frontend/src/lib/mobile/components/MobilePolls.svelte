<script lang="ts">
  import type { MobileAuthController } from '../controller.ts';
  import { isClubPoll, isPollList, type ClubPoll } from '../../engagement/polls.ts';

  let { controller, organization, title = 'Δημοσκοπήσεις', inFeed = false }: {
    controller: MobileAuthController;
    organization: 'lefteria_fc' | 'lefteria_fc_academy';
    title?:string;
    inFeed?:boolean;
  } = $props();
  let polls = $state<ClubPoll[]>([]);
  let busy = $state(true);
  let error = $state<string | null>(null);
  let notice = $state<string | null>(null);

  async function load() {
    busy = true;
    error = null;
    try {
      const body = await controller.getPolls(organization);
      if (!isPollList(body, organization)) throw new Error('unverified');
      polls = body;
    } catch {
      error = 'Οι δημοσκοπήσεις δεν φορτώθηκαν.';
      polls = [];
    } finally { busy = false; }
  }
  $effect(() => {
    void organization;
    void load();
  });

  async function vote(poll: ClubPoll, optionId: string) {
    if (busy) return;
    const current = poll.user_vote ?? [];
    const next = poll.multi_choice
      ? (current.includes(optionId) ? current.filter(id => id !== optionId) : [...current, optionId])
      : [optionId];
    if (next.length === 0) return;
    busy = true;
    error = null;
    notice = null;
    try {
      const body = await controller.votePoll(organization, poll.id, next);
      if (!isClubPoll(body, organization)) throw new Error('unverified');
      polls = polls.map(row => row.id === body.id ? body : row);
      notice = 'Η ψήφος καταχωρίστηκε.';
    } catch {
      error = 'Η ψήφος δεν καταχωρίστηκε.';
    } finally { busy = false; }
  }
</script>

{#if !inFeed || polls.length>0}
<section class="app-surface" class:feed-polls={inFeed} data-testid="mobile-polls" aria-labelledby={'mobile-polls-'+organization}>
  <h2 id={'mobile-polls-'+organization}>{title}</h2>
  {#if busy && polls.length === 0}
    <p role="status">Φόρτωση…</p>
  {:else if error}
    <p role="alert">{error}</p>
    <button class="secondary" type="button" onclick={() => void load()}>Δοκιμή ξανά</button>
  {:else if polls.length === 0}
    <p role="status">Δεν υπάρχει ενεργή δημοσκόπηση.</p>
  {:else}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#each polls as poll (poll.id)}
      <article data-testid="mobile-poll">
        <h3>{poll.question}</h3>
        <div class="poll-options">
          {#each poll.options as option (option.id)}
            <button type="button" class="secondary" disabled={busy}
              aria-pressed={poll.user_vote?.includes(option.id) ? 'true' : 'false'}
              onclick={() => void vote(poll, option.id)}>
              {option.label} · {option.percent}%
            </button>
          {/each}
        </div>
      </article>
    {/each}
  {/if}
</section>
{/if}

<style>
  .feed-polls {padding:16px;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:12px;scroll-snap-align:start}
  .feed-polls h2 {font:700 13px var(--lf-heading);color:var(--lf-accent)}
  .poll-options { display: grid; gap: 8px; margin: 8px 0 16px; }
  h2 { font-size: 25px; }
  article { padding-top: 12px; border-top: 1px solid var(--lf-line); }
  article h3 { margin: 0 0 8px; font-size: 20px; }
  .secondary { min-height: 44px; padding: 8px 12px; border: 1px solid var(--lf-line); border-radius: 8px; background: var(--lf-bg); color: var(--lf-text); text-align: left; cursor: pointer; }
  .secondary[aria-pressed='true'] { border-color: var(--lf-accent); background: var(--lf-accent-wash); color: var(--lf-accent-bright); }
</style>
