<script lang="ts">
  import VerificationCode from '../../lib/ui/VerificationCode.svelte';
  import { onMount, setContext } from 'svelte';
  import { browser } from '$app/env';
  import { page } from '$app/state';
  import { ADMIN_AUTH_CONTEXT, createAdminAuthController, type AdminRememberDays } from '../../lib/admin/controller';
  import { canOperateFootVers } from '../../lib/admin/permissions';
  import FootVersConsole from '../../lib/admin/FootVersConsole.svelte';
  import '../../lib/mobile/components/mobile-theme.css';
  import '../../lib/admin/admin.css';
  import '../../lib/admin/admin-workspaces.css';

  // This route is outside /admin. Reuse the established staff login, verification,
  // expiry and logout contract without loading the OS data or navigation.
  const auth = createAdminAuthController({baseUrl: browser ? window.location.origin : ''});
  setContext(ADMIN_AUTH_CONTEXT, auth);
  const section = $derived(page.url.searchParams.get('section') ?? 'overview');
  const user = $derived($auth.status === 'authenticated' ? $auth.session?.user : null);
  let username = $state('');
  let password = $state('');
  let remember = $state<AdminRememberDays>(null);
  let smsCode = $state('');
  let showPassword = $state(false);

  onMount(() => {
    const refresh = () => { void auth.bootstrap(); };
    refresh();
    const timer = setInterval(() => auth.expireIfNeeded(), 15_000);
    window.addEventListener('focus', refresh);
    window.addEventListener('pageshow', refresh);
    return () => {
      clearInterval(timer);
      window.removeEventListener('focus', refresh);
      window.removeEventListener('pageshow', refresh);
      auth.dispose();
    };
  });

  async function confirmSms(event: SubmitEvent) {
    event.preventDefault();
    if ($auth.busy) return;
    const code = smsCode;
    smsCode = '';
    if (await auth.verifySms(code)) {
      username = '';
      remember = null;
    }
  }

  async function signIn(event: SubmitEvent) {
    event.preventDefault();
    if ($auth.busy) return;
    try {
      if (await auth.login(username, password, remember)) {
        username = '';
        remember = null;
      }
    } finally { password = ''; showPassword = false; }
  }
</script>

<svelte:head>
  <title>Διαχείριση FootVers</title>
  <meta name="robots" content="noindex, nofollow, noarchive" />
  <link rel="icon" href="/footvers/icon-192.png" />
</svelte:head>

<main class="admin-app lf-mobile-theme footvers">
  {#if user && canOperateFootVers(user)}
    {#key JSON.stringify([user.id,user.role,section,user.organizations.map(o=>o.id).sort(),[...user.permissions].sort()])}
      <FootVersConsole {auth} {section} />
    {/key}
  {:else}
    <div class="access">
      <section aria-labelledby="access-heading" aria-busy={$auth.busy}>
        <img src="/footvers/logo-512.png" alt="FootVers" width="160" height="160" />
        <h1 id="access-heading">Σύνδεση προσωπικού</h1>
        {#if user}
          <p role="alert">Δεν έχεις πρόσβαση στη διαχείριση του FootVers.</p>
          <button type="button" disabled={$auth.busy} onclick={() => void auth.logout()}>Αποσύνδεση</button>
        {:else if $auth.status === 'sms'}
          {#if $auth.error}<p role="alert" class="admin-error">{$auth.error}</p>{/if}
          <form onsubmit={confirmSms} aria-busy={$auth.busy}>
            <label for="fv-sms">Εξαψήφιος κωδικός SMS</label>
            <VerificationCode id="fv-sms" disabled={$auth.busy} bind:value={smsCode} />
            <button type="submit" class="admin-primary" disabled={$auth.busy || smsCode.length !== 6}>
              {$auth.busy ? 'Επιβεβαίωση…' : 'Σύνδεση με SMS'}
            </button>
            <button type="button" class="admin-secondary" disabled={$auth.busy} onclick={() => { smsCode = ''; auth.cancelSms(); }}>
              Επιστροφή στη σύνδεση
            </button>
          </form>
        {:else if $auth.status === 'anonymous'}
          {#if $auth.error}<p role="alert" class="admin-error">{$auth.error}</p>{/if}
          <form onsubmit={signIn}>
            <label for="fv-user">Όνομα χρήστη</label>
            <input id="fv-user" required maxlength="80" name="username" autocomplete="username"
              autocapitalize="none" spellcheck="false" disabled={$auth.busy} bind:value={username} />
            <label for="fv-password">Κωδικός πρόσβασης</label>
            <div class="password">
              <input id="fv-password" required name="password" type={showPassword?'text':'password'}
                autocomplete="current-password" disabled={$auth.busy} bind:value={password} />
              <button type="button" aria-controls="fv-password" aria-pressed={showPassword}
                disabled={$auth.busy} onclick={() => showPassword=!showPassword}>
                {showPassword?'Απόκρυψη':'Εμφάνιση'}
              </button>
            </div>
            <label for="fv-remember">Διάρκεια σύνδεσης</label>
            <select id="fv-remember" disabled={$auth.busy} bind:value={remember}>
              <option value={null}>24 ώρες</option>
              {#each [30,60,90] as days}<option value={days}>{days} ημέρες</option>{/each}
            </select>
            <small>{remember?'Μόνο σε προσωπική συσκευή.':'Σε κοινόχρηστη συσκευή, αποσυνδέσου όταν τελειώσεις.'}</small>
            <button type="submit" class="admin-primary" disabled={$auth.busy}>{$auth.busy?'Σύνδεση…':'Σύνδεση'}</button>
          </form>
        {:else if $auth.status === 'unavailable'}
          <p role="alert" class="admin-error">{$auth.error}</p>
          <button type="button" class="admin-primary" disabled={$auth.busy} onclick={() => void auth.bootstrap()}>Δοκιμή ξανά</button>
          <button type="button" disabled={$auth.busy} onclick={() => void auth.logout()}>Αποσύνδεση</button>
        {:else}
          <p role="status">Έλεγχος σύνδεσης…</p>
        {/if}
      </section>
    </div>
  {/if}
</main>

<style>
  .admin-app.footvers {
    --admin-gold: var(--lf-accent);
    --admin-accent-border: var(--lf-accent);
    --admin-tint: var(--lf-accent-wash);
    --admin-ink: var(--lf-bg);
    font-size: 1rem;
    overflow-wrap: anywhere;
  }
  .admin-app.footvers :global(.admin-primary:not(:disabled):hover) {
    color:var(--lf-on-accent);background:var(--lf-accent-bright);border-color:var(--lf-accent-bright);
  }
  .access {display:grid;place-items:center;min-height:100dvh;padding:var(--admin-gutter)}
  .access section {width:min(100%,25rem);min-width:0}
  .access img {display:block;margin:auto;object-fit:contain}
  .access h1 {font-size:clamp(1.75rem,4vw,2.25rem);text-align:center}
  .access form {gap:.6rem}
  .password {display:flex;gap:.5rem}
  .password input {flex:1}
  .access small {font-size:.875rem;color:var(--admin-muted)}
  .access button[type=submit] {margin-top:.75rem}
</style>
