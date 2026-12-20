<script lang="ts">
  import { getContext } from 'svelte';
  import { browser } from '$app/env';
  import { goto } from '$app/navigation';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import { isPollList, type ClubPoll } from '../../../lib/engagement/polls.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminFieldHint from '../../../lib/admin/AdminFieldHint.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';

  const auth = getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const owners = $derived(($auth.session?.user.organizations ?? [])
    .map(org => org.id)
    .filter((id): id is 'lefteria_fc' | 'lefteria_fc_academy' => id === 'lefteria_fc' || id === 'lefteria_fc_academy'));
  let owner = $state<'lefteria_fc' | 'lefteria_fc_academy'>('lefteria_fc');
  let polls = $state<ClubPoll[]>([]);
  let loading = $state(true);
  let unavailable = $state(false);
  let message = $state<string | null>(null);
  let reload = $state(0);
  let question = $state('');
  let first = $state('');
  let second = $state('');
  let multi = $state(false);
  const canRead = $derived(!!$auth.session && hasAdminPermission($auth.session.user.permissions, 'wall:read') && owners.length > 0);
  const canWrite = $derived(!!$auth.session && hasAdminPermission($auth.session.user.permissions, 'wall:write'));

  $effect(() => {
    if (browser && $auth.status === 'anonymous') void goto('/admin/login', { replace: true });
  });
  $effect(() => {
    if (owners.length && !owners.includes(owner)) owner = owners[0];
  });
  $effect(() => {
    if (!browser || $auth.status !== 'authenticated' || !canRead) return;
    const selected = owner;
    const version = reload;
    if (version < 0) return;
    const controller = new AbortController();
    loading = true;
    unavailable = false;
    polls = [];
    void (async () => {
      try {
        const response = await fetch('/api/admin/polls?organization_id=' + encodeURIComponent(selected), {
          credentials: 'same-origin', cache: 'no-store', signal: controller.signal
        });
        if (!response.ok) throw new Error('unavailable');
        const body: unknown = await response.json();
        if (!isPollList(body, selected)) throw new Error('unverified');
        if (!controller.signal.aborted) polls = body;
      } catch {
        if (!controller.signal.aborted) unavailable = true;
      } finally {
        if (!controller.signal.aborted) loading = false;
      }
    })();
    return () => controller.abort();
  });

  async function createPoll(event: SubmitEvent) {
    event.preventDefault();
    message = null;
    if (!canWrite) return;
    const response = await fetch('/api/admin/polls?organization_id=' + encodeURIComponent(owner), {
      method: 'POST', credentials: 'same-origin',
      headers: { 'Content-Type': 'application/json', 'X-Lefteria-Admin': '1' },
      body: JSON.stringify({
        question: question.trim(),
        description: null,
        image_url: null,
        audience: owner === 'lefteria_fc_academy' ? 'academy' : 'first_team',
        allowed_roles: [],
        expires_at: null,
        is_active: true,
        multi_choice: multi,
        options: [{ label: first.trim(), image_url: null }, { label: second.trim(), image_url: null }]
      })
    });
    if (!response.ok) {
      message = 'Η δημοσκόπηση δεν αποθηκεύτηκε.';
      return;
    }
    question = '';
    first = '';
    second = '';
    message = 'Η δημοσκόπηση δημοσιεύτηκε.';
    reload += 1;
  }

  async function setActive(poll: ClubPoll, active: boolean) {
    message = null;
    const response = await fetch('/api/admin/polls/' + poll.id + '?organization_id=' + encodeURIComponent(owner), {
      method: 'PUT', credentials: 'same-origin',
      headers: { 'Content-Type': 'application/json', 'X-Lefteria-Admin': '1' },
      body: JSON.stringify({ is_active: active })
    });
    message = response.ok ? (active ? 'Η δημοσκόπηση άνοιξε.' : 'Η δημοσκόπηση έκλεισε. Οι ψήφοι παραμένουν.') : 'Η ενέργεια δεν ολοκληρώθηκε.';
    if (response.ok) reload += 1;
  }
</script>

<svelte:head><title>Δημοσκοπήσεις | Διαχείριση Λευτεριά FC</title></svelte:head>

{#if $auth.status === 'authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="polls" busy={$auth.busy} onLogout={() => void auth.logout()}>
    {#if canRead}
      <section class="admin-panel" data-testid="admin-polls">
        <p class="admin-eyebrow">ΕΦΑΡΜΟΓΗ · ΔΗΜΟΣΚΟΠΗΣΕΙΣ</p>
        <h1>Δημοσκοπήσεις μελών</h1>
        <p class="admin-muted">Η αλλαγή επιλογών διαγράφει τις ψήφους. Το κλείσιμο τις διατηρεί.</p>
        {#if owners.length > 1}
          <label>Οργανισμός
            <select bind:value={owner} data-testid="admin-polls-owner">
              {#each owners as id (id)}<option value={id}>{id === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία'}</option>{/each}
            </select>
          </label>
        {/if}
        {#if canWrite}
          <form class="poll-form" onsubmit={createPoll} data-testid="admin-polls-form">
            <div class="poll-field poll-wide">
              <div class="poll-field-label"><label for="poll-question">Ερώτηση</label><AdminFieldHint label="Ερώτηση" text="Έως 280 χαρακτήρες. Κάθε επαληθευμένος λογαριασμός ψηφίζει μία φορά."/></div>
              <input id="poll-question" bind:value={question} required minlength="1" maxlength="280" />
            </div>
            <div class="poll-field">
              <div class="poll-field-label"><label for="poll-first">Επιλογή 1</label><AdminFieldHint label="Επιλογή 1" text="Πρώτη απάντηση, έως 120 χαρακτήρες."/></div>
              <input id="poll-first" bind:value={first} required maxlength="120" />
            </div>
            <div class="poll-field">
              <div class="poll-field-label"><label for="poll-second">Επιλογή 2</label><AdminFieldHint label="Επιλογή 2" text="Δεύτερη απάντηση, έως 120 χαρακτήρες."/></div>
              <input id="poll-second" bind:value={second} required maxlength="120" />
            </div>
            <div class="poll-field poll-wide"><div class="poll-field-label"><label class="poll-check" for="poll-multi"><input id="poll-multi" type="checkbox" bind:checked={multi} /> Πολλαπλή επιλογή</label><AdminFieldHint label="Πολλαπλή επιλογή" text="Επιτρέπει την επιλογή περισσότερων από μία απαντήσεων στην ίδια ψήφο."/></div></div>
            <button type="submit" class="admin-primary poll-submit">Δημοσίευση</button>
          </form>
        {/if}
        {#if message}<p role="status">{message}</p>{/if}
        {#if loading}
          <p role="status">Φόρτωση δημοσκοπήσεων…</p>
        {:else if unavailable}
          <p role="alert">Οι δημοσκοπήσεις δεν είναι διαθέσιμες.</p>
        {:else if polls.length === 0}
          <p role="status" data-testid="admin-polls-empty">Δεν υπάρχουν δημοσκοπήσεις για αυτόν τον οργανισμό.</p>
        {:else}
          <ul class="poll-admin-list">
            {#each polls as poll (poll.id)}
              <li data-testid="admin-poll">
                <strong>{poll.question}</strong>
                <span>{poll.is_active ? 'Ενεργή' : 'Κλειστή'} · {poll.total_votes} ψήφοι</span>
                {#if canWrite}
                  <RecordActions label={'Ενέργειες δημοσκόπησης: '+poll.question} context={[$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions.join(','),owner,poll.id,poll.is_active,canWrite].join(':')}>
                    {#snippet more()}
                      <button type="button" class="admin-secondary" onclick={() => void setActive(poll, !poll.is_active)}>
                        {poll.is_active ? 'Κλείσιμο' : 'Άνοιγμα'}
                      </button>
                    {/snippet}
                  </RecordActions>
                {/if}
              </li>
            {/each}
          </ul>
        {/if}
        <a class="admin-module-link" href="/polls">Προβολή δημόσιας σελίδας <span aria-hidden="true">↗</span></a>
      </section>
    {:else}
      <section class="admin-panel" data-testid="admin-polls-denied">
        <h1>Δεν έχετε πρόσβαση στις δημοσκοπήσεις.</h1>
        <a href="/admin">Επιστροφή στη διαχείριση</a>
      </section>
    {/if}
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status === 'unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={() => void auth.bootstrap()} onLogout={() => void auth.logout()} />
{/if}

<style>
  .poll-form, .poll-admin-list { display: grid; gap: 12px; margin: 16px 0; }
  .poll-form { grid-template-columns:repeat(2,minmax(0,1fr)); }
  .poll-wide { grid-column:1/-1; }
  .poll-field { position:relative;display:grid;gap:6px;min-width:0; }
  .poll-field-label { display:flex;align-items:center;gap:6px; }
  .poll-field-label label { margin:0; }
  .poll-check { display:flex;align-items:center;gap:8px; }
  .poll-submit { justify-self:start; }
  .poll-admin-list li { display:grid;gap:6px; }
  @media(max-width:600px){.poll-form{grid-template-columns:1fr}}
  .poll-form input[type="text"], .poll-form input:not([type="checkbox"]) { min-height: 44px; }
  .poll-admin-list { list-style: none; padding: 0; }
</style>
