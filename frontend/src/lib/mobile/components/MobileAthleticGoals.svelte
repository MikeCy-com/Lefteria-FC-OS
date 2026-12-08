<script lang="ts">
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
          <ul>
            {#each goals as goal (goal.id)}
              <li data-testid="athletic-goal-row">
                <strong>{goal.title}</strong>
                <span>{goal.status === 'completed' ? 'Ολοκληρώθηκε' : 'Σε εξέλιξη'} · {goal.progress}%</span>
                {#if goal.target_date}<span>Ημερομηνία στόχου · <time datetime={goal.target_date}>{formatCalendarDate(goal.target_date,{day:'numeric',month:'long',year:'numeric'})}</time></span>{/if}
              </li>
            {/each}
          </ul>
        {/if}
        {#if error || goals || selfUnavailable}<button type="button" onclick={() => refresh++}>Ανανέωση</button>{/if}
      </div>
    {/if}
  </details>
{/if}

<style>
  .athletic-goals{margin-block:12px;border:1px solid var(--lf-line,#353535);border-radius:12px;background:var(--lf-panel,#141414);color:var(--lf-text,#fff);min-width:0}
  summary{padding:14px 16px;cursor:pointer;font-weight:650}
  .goal-list{display:grid;gap:12px;padding:0 16px 16px}
  p,ul{margin:0}
  ul{display:grid;gap:10px;list-style:none;padding:0}
  li{display:grid;gap:4px;border-top:1px solid var(--lf-line,#353535);padding-block-start:10px;overflow-wrap:anywhere}
  li span{font-size:.9rem;color:var(--lf-muted,#c6c6c6)}
  button{justify-self:start;min-height:40px;border:1px solid var(--lf-line,#353535);border-radius:8px;background:transparent;color:inherit;padding:4px 12px;cursor:pointer}
  summary:focus-visible,button:focus-visible{outline:2px solid var(--lf-accent,#f7bc32);outline-offset:2px}
</style>
