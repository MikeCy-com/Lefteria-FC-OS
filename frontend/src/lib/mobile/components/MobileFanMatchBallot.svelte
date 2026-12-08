<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MatchBallot} from '../fan-match-ballot.ts';
  let {controller,fixtureId}:{controller:MobileAuthController;fixtureId:string}=$props();
  let ballot=$state<MatchBallot|null>(null),loading=$state(true),saving=$state(false);
  let error=$state(''),notice=$state(''),alive=false;
  const title=$props.id();
  const format=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  let revision = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  function clearTimer() {
    clearTimeout(timer);
    timer = undefined;
  }

  function checkDeadline() {
    clearTimer();
    if (!alive || !ballot?.voting_open || !ballot.closes_at) return;
    const remaining = Date.parse(ballot.closes_at) - Date.now();
    if (remaining <= 0) {
      void load(true);
    } else {
      timer = setTimeout(checkDeadline, Math.min(remaining, 2_147_483_647));
    }
  }

  function deadlineReached(result: MatchBallot) {
    return !result.closes_at || Date.parse(result.closes_at) <= Date.now();
  }

  function applyBallot(result: MatchBallot) {
    if (result.voting_open && deadlineReached(result)) {
      // The server may still be open if the Fan's clock is ahead. Leave the
      // result unconfirmed and allow a retry without repeatedly fetching it.
      ballot = null;
      error = 'Η ώρα λήξης της ψηφοφορίας δεν έχει επιβεβαιωθεί. Δοκίμασε ξανά.';
      return;
    }
    ballot = result;
    checkDeadline();
  }

  async function load(checkingResult = false) {
    const current = ++revision;
    clearTimer();
    ballot = null;
    loading = true;
    error = '';
    notice = '';
    try {
      const result = await controller.getFanMatchBallot(fixtureId);
      if (current === revision) {
        applyBallot(result);
        return ballot !== null;
      }
    } catch {
      if (current === revision) error = checkingResult
        ? 'Δεν ήταν δυνατή η φόρτωση του αποτελέσματος της ψηφοφορίας.'
        : 'Δεν ήταν δυνατή η φόρτωση της ψηφοφορίας.';
    } finally {
      if (current === revision) loading = false;
    }
  }

  async function cast(playerId: string) {
    if (!ballot?.voting_open || saving || !ballot.players.some(player => player.id === playerId)) return;
    // A resumed tab can handle a tap before its delayed timer callback.
    if (deadlineReached(ballot)) {
      void load(true);
      return;
    }
    const current = revision;
    saving = true;
    error = '';
    notice = '';
    try {
      const result = await controller.castFanMatchVote(fixtureId, playerId);
      if (!alive) return;
      if (current !== revision) {
        // The deadline read may have counted votes before this write committed,
        // even if it later saw this Fan's selection. Read the tally after the write.
        await load(true);
        return;
      }
      if (result.voting_open && deadlineReached(result)) {
        if (await load(true)) notice = 'Η ψήφος σου καταχωρίστηκε.';
      } else {
        applyBallot(result);
        notice = 'Η ψήφος σου καταχωρίστηκε.';
      }
    } catch (cause) {
      if (!alive) return;
      const status = cause && typeof cause === 'object' && 'status' in cause ? cause.status : undefined;
      if (current !== revision) {
        if (typeof status !== 'number' || status === 408 || status >= 500) {
          // A lost response cannot tell us whether the vote was recorded.
          await load(true);
        }
        return;
      }
      if (status === 409) {
        if (await load(true)) notice = 'Η ψηφοφορία έχει ενημερωθεί.';
      } else {
        error = 'Η ψήφος σου δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
      }
    } finally {
      if (alive) saving = false;
    }
  }

  onMount(() => {
    alive = true;
    const onVisibility = () => { if (!document.hidden) checkDeadline(); };
    document.addEventListener('visibilitychange', onVisibility);
    window.addEventListener('pageshow', checkDeadline);
    void load();
    return () => {
      alive = false;
      revision++;
      clearTimer();
      document.removeEventListener('visibilitychange', onVisibility);
      window.removeEventListener('pageshow', checkDeadline);
    };
  });
</script>

<section class="ballot" aria-labelledby={title} data-testid="fan-match-mvp">
  <header><small>ΨΗΦΟΣ ΦΙΛΑΘΛΩΝ</small><h2 id={title}>Παίκτης του αγώνα</h2></header>
  {#if loading}<p role="status">Φόρτωση ψηφοφορίας…</p>
  {:else if ballot}
    {#if ballot.voting_open}
      {#if ballot.closes_at}<p>Η ψηφοφορία κλείνει στις <time datetime={ballot.closes_at}>{format.format(new Date(ballot.closes_at))}</time>.</p>{/if}
      <div class="choices">
        {#each ballot.players as player (player.id)}
          <button type="button" disabled={saving} aria-pressed={ballot.my_vote_player_id===player.id} onclick={()=>void cast(player.id)}>
            {player.name}{#if ballot.my_vote_player_id===player.id}<span aria-hidden="true">✓</span>{/if}
          </button>
        {:else}<p>Δεν υπάρχουν διαθέσιμοι υποψήφιοι για αυτόν τον αγώνα.</p>{/each}
      </div>
    {:else if ballot.winner}
      <p>Επιλογή των φιλάθλων · <strong>{ballot.winner.name}</strong>
        <span class="winner-votes">({ballot.winner.votes} {ballot.winner.votes === 1 ? 'ψήφος' : 'ψήφοι'})</span>
      </p>
    {:else if ballot.total_votes>0}<p>Η ψηφοφορία ολοκληρώθηκε με ισοψηφία.</p>
    {:else}<p>Δεν υπάρχει ανοιχτή ψηφοφορία για αυτόν τον αγώνα.</p>{/if}
    <small>Σύνολο ψήφων · {ballot.total_votes}</small>
  {/if}
  {#if error}<p role="alert">{error}</p>{#if !ballot}<button onclick={()=>void load()}>Δοκίμασε ξανά</button>{/if}{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
</section>
<style>
  .ballot {display:grid;gap:10px;align-content:start;min-width:0;padding:16px;border:1px solid var(--lf-line);border-top:2px solid var(--lf-accent);border-radius:12px;background:var(--lf-surface)}
  h2,p {margin:0}
  .choices {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,11rem),1fr));gap:8px}
  button {display:flex;justify-content:space-between;gap:8px;align-items:center;min-height:44px;border:1px solid var(--lf-line);border-radius:6px;background:var(--lf-bg);color:var(--lf-text);text-align:start;padding:8px 12px}
  button[aria-pressed=true] {border-color:var(--lf-accent);color:var(--lf-accent)}
  .winner-votes {white-space:nowrap}
  small {color:var(--lf-muted)}
</style>
