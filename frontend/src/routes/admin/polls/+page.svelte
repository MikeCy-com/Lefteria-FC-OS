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
  let filter=$state<'all'|'active'|'closed'>('all');
  const activeCount=$derived(polls.filter(p=>p.is_active).length);
  const visiblePolls=$derived(polls.filter(p=>filter==='all'||p.is_active===(filter==='active')));
  $effect(()=>{void owner;filter='all';});
  const canRead = $derived(!!$auth.session && hasAdminPermission($auth.session.user.permissions, 'wall:read') && owners.length > 0);
  const canWrite = $derived(!!$auth.session && hasAdminPermission($auth.session.user.permissions, 'wall:write'));
  const dirty=$derived(!!(question||first||second||multi));
  const writeScope=$derived($auth.status==='authenticated'&&canRead&&canWrite&&owners.includes(owner)
    ? $auth.session?.user.id+'|'+owner : null);
  let saving=$state(false);
  let generation=0;
  function resetDraft(){
    question='';first='';second='';multi=false;
  }
  $effect(()=>{
    // Permission and actor changes also invalidate a hidden draft and any late response.
    void writeScope;
    generation++;
    saving=false;
    message=null;
    resetDraft();
  });
  function changeOwner(input:HTMLSelectElement){
    const next=owners.find(id=>id===input.value);
    if(!next||saving||(dirty&&!window.confirm('Η αλλαγή οργανισμού θα διαγράψει τη μη αποθηκευμένη δημοσκόπηση. Συνέχεια;'))){
      input.value=owner;
      return;
    }
    owner=next;
  }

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

  async function writePoll(method:'POST'|'PUT',suffix:string,payload:object){
    if(!writeScope||saving)return;
    const scope=writeScope,version=generation;
    saving=true;
    message=null;
    try{
      const response=await fetch('/api/admin/polls'+suffix+'?organization_id='+encodeURIComponent(owner), {
        method, credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json', 'X-Lefteria-Admin': '1' },
        body: JSON.stringify(payload)
      });
      if(version===generation&&scope===writeScope)return response.ok;
    }catch{
      if(version===generation&&scope===writeScope)
        message='Δεν επιβεβαιώθηκε η ενέργεια. Ελέγξτε τη λίστα πριν δοκιμάσετε ξανά.';
    }finally{
      if(version===generation)saving=false;
    }
  }

  async function createPoll(event: SubmitEvent) {
    event.preventDefault();
    const ok=await writePoll('POST','',{
        question: question.trim(),
        description: null,
        image_url: null,
        audience: owner === 'lefteria_fc_academy' ? 'academy' : 'first_team',
        allowed_roles: [],
        expires_at: null,
        is_active: true,
        multi_choice: multi,
        options: [{ label: first.trim(), image_url: null }, { label: second.trim(), image_url: null }]
    });
    if (ok===undefined)return;
    if (!ok) {
      message = 'Η δημοσκόπηση δεν αποθηκεύτηκε.';
      return;
    }
    resetDraft();
    message = 'Η δημοσκόπηση δημοσιεύτηκε.';
    reload += 1;
  }

  async function setActive(poll: ClubPoll, active: boolean) {
    if(poll.organization_id!==owner)return;
    const ok=await writePoll('PUT','/'+poll.id,{is_active:active});
    if (ok===undefined)return;
    message = ok ? (active ? 'Η δημοσκόπηση άνοιξε.' : 'Η δημοσκόπηση έκλεισε. Οι ψήφοι παραμένουν.') : 'Η ενέργεια δεν ολοκληρώθηκε.';
    if (ok) reload += 1;
  }
</script>

<svelte:head><title>Δημοσκοπήσεις | Διαχείριση Λευτεριά FC</title></svelte:head>

{#if $auth.status === 'authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="polls" busy={$auth.busy} onLogout={() => void auth.logout()}>
    {#if canRead}
      <section class="poll-workspace" data-testid="admin-polls">
        <header class="admin-page-heading">
          <div>
            <p class="admin-eyebrow">ΕΦΑΡΜΟΓΗ · ΔΗΜΟΣΚΟΠΗΣΕΙΣ</p>
            <h1>Δημοσκοπήσεις μελών</h1>
          </div>
          <a class="admin-secondary" href={'/polls?organization_id='+owner}>Δημόσια σελίδα <span aria-hidden="true">→</span></a>
        </header>
        {#if owners.length > 1}
          <label class="poll-owner">Οργανισμός
            <select value={owner} disabled={saving} onchange={event=>changeOwner(event.currentTarget)} data-testid="admin-polls-owner">
              {#each owners as id (id)}<option value={id}>{id === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία'}</option>{/each}
            </select>
          </label>
        {:else}
          <p class="admin-organization-context-label">{owner==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</p>
        {/if}
        {#if canWrite}
          <details class="admin-task-disclosure" data-testid="poll-composer">
            <summary>Νέα δημοσκόπηση{dirty?' · Μη αποθηκευμένη':''}</summary>
          <form class="poll-form" onsubmit={createPoll} data-testid="admin-polls-form">
            <p class="poll-wide admin-muted">Άμεση δημοσίευση · {owner==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}. Η αλλαγή επιλογών διαγράφει τις ψήφους. Το κλείσιμο τις διατηρεί.</p>
            <div class="poll-field poll-wide">
              <div class="poll-field-label"><label for="poll-question">Ερώτηση</label><AdminFieldHint label="Ερώτηση" text="Έως 280 χαρακτήρες. Κάθε επαληθευμένος λογαριασμός ψηφίζει μία φορά."/></div>
              <input id="poll-question" bind:value={question} disabled={saving} required minlength="1" maxlength="280" />
            </div>
            <div class="poll-field">
              <div class="poll-field-label"><label for="poll-first">Επιλογή 1</label><AdminFieldHint label="Επιλογή 1" text="Πρώτη απάντηση, έως 120 χαρακτήρες."/></div>
              <input id="poll-first" bind:value={first} disabled={saving} required maxlength="120" />
            </div>
            <div class="poll-field">
              <div class="poll-field-label"><label for="poll-second">Επιλογή 2</label><AdminFieldHint label="Επιλογή 2" text="Δεύτερη απάντηση, έως 120 χαρακτήρες."/></div>
              <input id="poll-second" bind:value={second} disabled={saving} required maxlength="120" />
            </div>
            <div class="poll-field poll-wide"><div class="poll-field-label"><label class="poll-check" for="poll-multi"><input id="poll-multi" type="checkbox" bind:checked={multi} disabled={saving} /> Πολλαπλή επιλογή</label><AdminFieldHint label="Πολλαπλή επιλογή" text="Επιτρέπει την επιλογή περισσότερων από μία απαντήσεων στην ίδια ψήφο."/></div></div>
            <button type="submit" class="admin-primary poll-submit" disabled={saving}>Δημοσίευση</button>
          </form>
          </details>
        {/if}
        {#if message}<p role="status">{message}</p>{/if}
        {#if loading}
          <p role="status">Φόρτωση δημοσκοπήσεων…</p>
        {:else if unavailable}
          <p role="alert">Οι δημοσκοπήσεις δεν είναι διαθέσιμες.</p>
          <button type="button" class="admin-secondary" onclick={()=>reload++}>Δοκιμή ξανά</button>
        {:else if polls.length === 0}
          <p role="status" data-testid="admin-polls-empty">Δεν υπάρχουν δημοσκοπήσεις για αυτόν τον οργανισμό.</p>
        {:else}
          <div class="admin-workspace-tabs poll-status" role="group" aria-label="Κατάσταση δημοσκοπήσεων" data-testid="poll-status-filter">
            <button type="button" aria-pressed={filter==='all'} onclick={()=>filter='all'}>Όλες · {polls.length}</button>
            <button type="button" aria-pressed={filter==='active'} onclick={()=>filter='active'}>Ενεργές · {activeCount}</button>
            <button type="button" aria-pressed={filter==='closed'} onclick={()=>filter='closed'}>Κλειστές · {polls.length-activeCount}</button>
          </div>
          {#if !visiblePolls.length}<p role="status">Καμία δημοσκόπηση με αυτή την κατάσταση στη λίστα.</p>{/if}
          <ul class="poll-admin-list">
            {#each visiblePolls as poll (poll.id)}
              <li data-testid="admin-poll">
                <div class="poll-row">
                  <div>
                    <span class:active={poll.is_active}>{poll.is_active ? 'Ενεργή' : 'Κλειστή'}</span>
                    <span> · {poll.total_votes} {poll.total_votes===1?'ψήφος':'ψήφοι'}</span>
                    <h2>{poll.question}</h2>
                  </div>
                {#if canWrite}
                  <RecordActions disabled={saving} label={'Ενέργειες δημοσκόπησης: '+poll.question} context={[$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions.join(','),owner,poll.id,poll.is_active,canWrite].join(':')}>
                    {#snippet more()}
                      <button type="button" class="admin-secondary" disabled={saving} aria-label={(poll.is_active?'Κλείσιμο':'Άνοιγμα')+' · '+poll.question} onclick={() => void setActive(poll, !poll.is_active)}>
                        {poll.is_active ? 'Κλείσιμο' : 'Άνοιγμα'}
                      </button>
                    {/snippet}
                  </RecordActions>
                {/if}
                </div>
                <details class="poll-results">
                  <summary>Αποτελέσματα ανά επιλογή</summary>
                  {#each poll.options as option}
                    <div class="poll-result">
                      <span>{option.label}</span>
                      <strong>{option.votes} · {option.percent.toLocaleString('el-CY',{maximumFractionDigits:1})}%</strong>
                      <progress aria-label={option.label} max="100" value={option.percent}></progress>
                    </div>
                  {/each}
                </details>
              </li>
            {/each}
          </ul>
        {/if}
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
  .poll-owner{display:grid;grid-template-columns:max-content minmax(0,1fr);align-items:center;gap:12px;width:min(100%,24rem);margin-bottom:14px}
  .poll-form { grid-template-columns:repeat(2,minmax(0,1fr));padding:0 16px; }
  .poll-form p{margin:0;font-size:.875rem}
  .poll-status.admin-workspace-tabs button{flex:auto;padding-inline:6px}
  .poll-wide { grid-column:1/-1; }
  .poll-field { position:relative;display:grid;gap:6px;min-width:0; }
  .poll-field-label { display:flex;align-items:center;gap:6px; }
  .poll-field-label label { margin:0; }
  .poll-check { display:flex;align-items:center;gap:8px;min-height:44px }
  .poll-submit { justify-self:start; }
  .poll-admin-list li{min-width:0;background:var(--admin-surface);border:1px solid var(--admin-line);padding:16px 16px 6px;overflow-wrap:anywhere}
  .poll-row{display:flex;align-items:center;gap:12px;justify-content:space-between;flex-wrap:wrap}
  .poll-row h2{margin:6px 0 0}
  .poll-row span{font-size:.875rem;color:var(--admin-muted)}
  .poll-row .active{color:var(--admin-success-ink);font-weight:700}
  .poll-results{margin-top:12px;border-top:1px solid var(--admin-line)}
  .poll-results summary{cursor:pointer;min-height:44px;color:var(--admin-gold);padding-block:11px;font-size:.925rem}
  .poll-result{display:flex;flex-wrap:wrap;justify-content:space-between;gap:6px;font-size:.925rem;margin-bottom:12px}
  .poll-result progress{width:100%;height:8px;accent-color:var(--admin-gold)}
  .poll-result strong{font-variant-numeric:tabular-nums}
  @media(max-width:600px){.poll-form{grid-template-columns:1fr}}
  .poll-form input:not([type="checkbox"]) { min-height: 44px; }
  .poll-admin-list { list-style: none; padding: 0; }
</style>
