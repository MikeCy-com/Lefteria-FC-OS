<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {isKnownClubPlayer, type AthleticGoal} from '../athletic-goals.ts';
  import {formatCalendarDate} from '../calendar.ts';

  let {controller, identityId, childId}: {
    controller: MobileAuthController; identityId: string; childId?: string;
  } = $props();

  let opened = $state(false);
  let visible = $state(false);
  let refresh = $state(0);
  let goals = $state.raw<AthleticGoal[] | null>(null);
  let error = $state(false);
  let selfUnavailable = $state(false);
  type Session = NonNullable<ReturnType<MobileAuthController['athleticGoalsSession']>>;
  let session = $state.raw<Session | null>(null);

  onMount(() => {
    const visibility = () => { visible = document.visibilityState === 'visible'; };
    visibility();
    document.addEventListener('visibilitychange', visibility);
    const unsubscribe = controller.subscribe(() => {
      if (session && !session.isCurrent()) { goals = null; session = null; refresh++; }
    });
    return () => { unsubscribe(); document.removeEventListener('visibilitychange', visibility); };
  });

  const player = $derived($controller.user);
  const canOpen = $derived($controller.status === 'authenticated' && !$controller.busy &&
    player?.id === identityId && player.current_role_available &&
    (childId === undefined ? player.role === 'player' && !!player.linked_player_id &&
      !($controller.calendarStatus === 'ready' && isKnownClubPlayer($controller.calendar,identityId,player.linked_player_id)) :
      player.role === 'parent' && $controller.familyStatus === 'ready' && $controller.familyRevokingPlayerId === null &&
      !!$controller.family?.children.some(child => child.id === childId && child.organization_id === 'lefteria_fc_academy' && child.team_type === 'Academy')));

  $effect(() => {
    void refresh;
    goals = null; error = false; selfUnavailable = false; session = null;
    if (!opened || !visible || !canOpen) return;
    const current = controller.athleticGoalsSession(identityId, childId);
    if (!current) { error = true; return; }
    session = current;
    const request = new AbortController();
    void current.read(request.signal).then(items => {
      if (request.signal.aborted || !current.isCurrent()) return;
      goals = items;
      selfUnavailable = items === null;
    }).catch(() => {
      if (!request.signal.aborted && current.isCurrent()) error = true;
    });
    return () => request.abort();
  });
</script>

{#if canOpen}
  <div class="goals-section">
  <div class="goals-help">
    <ContextHint label="Πρόοδος αθλητικών στόχων" context={identityId+':'+(childId??'self')}
      text="Εδώ βλέπεις τους στόχους που έχει κοινοποιήσει η Ακαδημία. Το ποσοστό δείχνει την πρόοδο κάθε στόχου. Η ημερομηνία εμφανίζεται όταν έχει οριστεί."/>
  </div>
  <details class="athletic-goals" bind:open={opened} data-testid="mobile-athletic-goals">
    <summary>Αθλητικοί στόχοι</summary>
    {#if opened && visible}
      <div class="goal-list" aria-live="polite">
        {#if error}
          <p role="alert">Οι αθλητικοί στόχοι δεν είναι διαθέσιμοι.</p>
        {:else if selfUnavailable}
          <p data-testid="athletic-goals-self-unavailable">Η προβολή αθλητικών στόχων αφορά συνδεδεμένα προφίλ παικτών της Ακαδημίας.</p>
        {:else if !goals || !session?.isCurrent()}
          <p role="status">Φόρτωση στόχων…</p>
        {:else if !goals.length}
          <p data-testid="athletic-goals-empty">Δεν έχουν κοινοποιηθεί αθλητικοί στόχοι.</p>
        {:else}
          <p class="summary">Ολοκληρωμένοι στόχοι · {goals.filter(goal=>goal.status==='completed').length} από {goals.length}</p>
          <ul>
            {#each goals as goal (goal.id)}
              <li data-testid="athletic-goal-row">
                <strong>{goal.title}</strong>
                <span class="status">{goal.status === 'completed' ? 'Ολοκληρώθηκε' : 'Σε εξέλιξη'} · {goal.progress}%</span>
                <progress value={goal.progress} max="100" aria-label={goal.title}></progress>
                {#if goal.target_date}<span>Ημερομηνία στόχου · <time datetime={goal.target_date}>{formatCalendarDate(goal.target_date,{day:'numeric',month:'long',year:'numeric'})}</time></span>{/if}
              </li>
            {/each}
          </ul>
        {/if}
        {#if error || goals || selfUnavailable}<button type="button" onclick={() => refresh++}>Ανανέωση</button>{/if}
      </div>
    {/if}
  </details>
  </div>
{/if}

<style>
  .athletic-goals{margin-block:12px;border:1px solid var(--lf-line,#353535);border-radius:2px;background:var(--lf-panel,#141414);color:var(--lf-text,#fff);min-width:0}
  .goals-section{position:relative;min-width:0}
  .goals-help{position:absolute;inset-block-start:3px;inset-inline-end:6px}
  summary{padding:14px 56px 14px 16px;cursor:pointer;font-weight:650;overflow-wrap:anywhere}
  .goal-list{display:grid;gap:12px;padding:0 16px 16px}
  p,ul{margin:0}
  summary{min-height:48px;font:700 19px/1.2 var(--lf-heading);color:var(--lf-gold-light)}
  .summary{font-size:14px;color:var(--lf-muted)}
  .goal-list ul{grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr))}
  .goal-list li{align-content:start;padding:14px;gap:7px;border:1px solid var(--lf-line);background:var(--lf-bg)}
  .status{color:var(--lf-gold-light);font-weight:700}
  progress{display:block;width:100%;height:6px;margin-block:4px;appearance:none;background:var(--lf-line);border:0}
  progress::-webkit-progress-bar{background:var(--lf-line)}
  progress::-webkit-progress-value{background:var(--lf-accent)}
  progress::-moz-progress-bar{background:var(--lf-accent)}
  ul{display:grid;gap:10px;list-style:none;padding:0}
  li{display:grid;gap:4px;border-top:1px solid var(--lf-line,#353535);padding-block-start:10px;overflow-wrap:anywhere}
  li span{font-size:.9rem;color:var(--lf-muted,#c6c6c6)}
  button{justify-self:start;min-height:44px;border:1px solid var(--lf-line,#353535);border-radius:2px;background:transparent;color:inherit;padding:4px 12px;cursor:pointer}
  summary:focus-visible,button:focus-visible{outline:2px solid var(--lf-accent,#f7bc32);outline-offset:2px}
</style>
