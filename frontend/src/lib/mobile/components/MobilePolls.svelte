<script lang="ts">
  import type { MobileAuthController } from '../controller.ts';
  import { isClubPoll, isPollList, type ClubPoll } from '../../engagement/polls.ts';

  let { controller, organization, title = 'Δημοσκοπήσεις', inFeed = false, initialPolls }: {
    controller: MobileAuthController;
    organization: 'lefteria_fc' | 'lefteria_fc_academy';
    title?:string;
    inFeed?:boolean;
    initialPolls?:ClubPoll[];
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
    if(initialPolls&&isPollList(initialPolls,organization)){
      polls=initialPolls;error=null;busy=false;
    }else{
      void organization;
      void load();
    }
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
        <div class="question">
          <span class="mode">{poll.multi_choice?'Πολλαπλές επιλογές':'Μία επιλογή'}</span>
          <h3>{poll.question}</h3>
          {#if poll.description}<p>{poll.description}</p>{/if}
          <p class="guidance">Η ψήφος σου καταχωρίζεται αμέσως με κάθε επιλογή.</p>
        </div>
        <div class="poll-options">
          {#each poll.options as option (option.id)}
            <button type="button" class="secondary" disabled={busy}
              aria-pressed={poll.user_vote?.includes(option.id) ? 'true' : 'false'}
              onclick={() => void vote(poll, option.id)}>
              <span class="option">
                <span>{#if poll.user_vote?.includes(option.id)}<span aria-hidden="true">✓ </span>{/if}{option.label}</span>
                <strong>{option.percent}%</strong>
              </span>
              <progress max="100" value={option.percent} aria-hidden="true"></progress>
            </button>
          {/each}
        </div>
      </article>
    {/each}
  {/if}
</section>
{/if}

<style>
  .feed-polls {padding:16px;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:2px;scroll-snap-align:start}
  h2{font:700 23px/1.2 var(--lf-heading);margin:0 0 12px}
  .feed-polls h2{font-size:16px;color:var(--lf-accent)}
  article{display:grid;gap:14px;border-top:1px solid var(--lf-line);padding:16px 0 4px;overflow-wrap:anywhere}
  article+article{margin-top:18px}
  @media(min-width:800px){section:not(.feed-polls) article{grid-template-columns:1fr 1.15fr;gap:clamp(18px,3vw,48px)}}
  .mode{font-size:14px;color:var(--lf-gold-light);font-weight:700}
  .mode::before{content:'';display:inline-block;width:var(--lf-title-mark);height:.95em;margin-inline-end:8px;vertical-align:middle;background:var(--lf-accent)}
  h3{margin:8px 0 0;font:700 clamp(21px,2vw,26px)/1.2 var(--lf-heading)}
  p{font-size:15px;line-height:1.45;margin:8px 0 0}
  .guidance{color:var(--lf-muted);font-size:14px}
  .poll-options{display:grid;gap:8px;align-content:start}
  .secondary{min-height:44px;padding:12px;border:1px solid var(--lf-line);border-radius:2px;background:var(--lf-bg);color:var(--lf-text);text-align:left;cursor:pointer;font-size:15px}
  .secondary:hover{border-color:var(--lf-accent)}
  .secondary:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  .secondary[aria-pressed='true']{border-color:var(--lf-accent);background:var(--lf-accent-wash);color:var(--lf-accent-bright)}
  .option{display:flex;justify-content:space-between;gap:10px;align-items:center}
  strong{font-variant-numeric:tabular-nums}
  progress{display:block;width:100%;height:5px;margin-top:9px;appearance:none;border:0;background:var(--lf-line);--bar:var(--lf-muted)}
  [aria-pressed='true'] progress{--bar:var(--lf-accent)}
  progress::-webkit-progress-bar{background:var(--lf-line)}
  progress::-webkit-progress-value{background:var(--bar)}
  progress::-moz-progress-bar{background:var(--bar)}
</style>
