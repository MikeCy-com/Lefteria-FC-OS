<script lang="ts">
  import type { Snippet } from 'svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import SignInPitch from '../public/SignInPitch.svelte';
  import type { AdminRememberDays } from './controller.ts';

  let { busy = false, error = null, onLogin, children }: {
    busy?: boolean; error?: string | null; children?: Snippet;
    onLogin: (username: string, password: string, rememberDays: AdminRememberDays) => Promise<boolean>;
  } = $props();
  let username = $state('');
  let password = $state('');
  let rememberDays = $state<AdminRememberDays>(null);
  let showPassword = $state(false);

  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (busy) return;
    try { await onLogin(username, password, rememberDays); }
    finally { password = ''; showPassword = false; }
  }
</script>

<main class="admin-signin admin-signin-editorial" data-testid="admin-login-page">
  <header class="admin-access-header">
    <a href="/" class="admin-access-brand"><img src="/mobile/club-logo.png" alt="" width="37" height="44" /><span>Λευτεριά FC</span></a>
    <a class="admin-home-link" href="/"><PublicIcon name="back" size={17} /> Ιστοσελίδα</a>
  </header>
  <div class="admin-signin-grid">
    <section class="admin-panel" aria-labelledby="admin-login-title">
      <div class="admin-signin-heading">
        <span class="admin-signin-icon"><PublicIcon name="lock" size={17} /> Διαχείριση συλλόγου</span>
        <h1 id="admin-login-title">Σύνδεση προσωπικού</h1>
      </div>
      {#if error}<p class="admin-error" role="alert" data-testid="admin-login-error">{error}</p>{/if}
      <form onsubmit={submit} aria-busy={busy}>
        <label for="admin-username">Όνομα χρήστη</label>
        <input id="admin-username" name="username" bind:value={username} required maxlength="80"
          autocomplete="username" autocapitalize="none" spellcheck="false" disabled={busy} data-testid="admin-login-username" />
        <label for="admin-password">Κωδικός πρόσβασης</label>
        <div class="admin-password-field">
          <input id="admin-password" name="password" type={showPassword ? 'text' : 'password'} bind:value={password}
            required autocomplete="current-password" disabled={busy} data-testid="admin-login-password" />
          <button type="button" class="admin-secondary" disabled={busy} onclick={() => showPassword = !showPassword}
            aria-controls="admin-password" aria-pressed={showPassword} aria-label={showPassword ? 'Απόκρυψη κωδικού' : 'Εμφάνιση κωδικού'}>
            {showPassword ? 'Απόκρυψη' : 'Εμφάνιση'}
          </button>
        </div>
        <label for="admin-remember">Διάρκεια σύνδεσης σε αυτή τη συσκευή</label>
        <select id="admin-remember" bind:value={rememberDays} disabled={busy} aria-describedby="admin-duration-help">
          <option value={null}>24 ώρες</option>
          <option value={30}>30 ημέρες</option>
          <option value={60}>60 ημέρες</option>
          <option value={90}>90 ημέρες</option>
        </select>
        <p id="admin-duration-help" aria-live="polite">
          {rememberDays===null?'Σε κοινόχρηστη συσκευή, αποσυνδεθείτε όταν τελειώσετε.':'Επιλέξτε παρατεταμένη σύνδεση μόνο σε προσωπική συσκευή.'}
        </p>
        <button class="admin-primary" type="submit" disabled={busy} data-testid="admin-login-submit">
          {busy ? 'Σύνδεση…' : 'Σύνδεση'} <PublicIcon name="arrow" size={20} />
        </button>
      </form>
      <details class="signin-help">
        <summary>Χρειάζεστε βοήθεια με τη σύνδεση;</summary>
        <p>Χρησιμοποιήστε το όνομα χρήστη που σας έδωσε ο σύλλογος. Το email επικοινωνίας δεν χρησιμοποιείται για σύνδεση ή ανάκτηση κωδικού.</p>
        <p>Αν δεν έχετε πρόσβαση, επικοινωνήστε με τον σύλλογο χωρίς να στείλετε τον κωδικό σας.</p>
        <a href="/contact">Επικοινωνία με τον σύλλογο <PublicIcon name="arrow" size={16}/></a>
      </details>
      {@render children?.()}
    </section>
    <aside class="admin-signin-story" aria-hidden="true"><SignInPitch /></aside>
  </div>
  <footer class="admin-access-footer"><a href="/privacy">Πολιτική απορρήτου</a><a href="/contact">Επικοινωνήστε με τον σύλλογο <PublicIcon name="external" size={15} /></a></footer>
</main>

<style>
  #admin-duration-help,.signin-help p{font-size:.875rem;line-height:1.45;color:var(--admin-muted);margin:0}
  .signin-help{margin-top:16px;border-top:1px solid var(--admin-line)}
  .signin-help summary,.signin-help a,.admin-signin-editorial .admin-access-footer a{min-height:44px}
  .signin-help summary{display:flex;align-items:center;justify-content:space-between;gap:8px;cursor:pointer;font-size:.9375rem;font-weight:650;list-style:none}
  .signin-help summary::after{content:'+';font-size:1.375rem;color:var(--admin-gold)}
  .signin-help[open] summary::after{content:'−'}
  .signin-help p+p{margin-top:8px}
  .signin-help a{display:inline-flex;align-items:center;gap:6px}
  .admin-signin-editorial .admin-signin-grid>.admin-panel{padding-block-end:16px}
  .admin-signin .admin-signin-grid {
    width:min(100%,65rem); gap:0;
    grid-template-columns:minmax(0,1.05fr) minmax(0,1fr);
  }
  .admin-signin .admin-signin-heading .admin-signin-icon {
    align-items:center; gap:7px; font-size:.875rem; font-weight:600;
  }
  .admin-signin .admin-signin-heading h1 {
    font-size:clamp(1.625rem,3vw,2.125rem); line-height:1.13;
  }
  .admin-signin .admin-signin-grid > .admin-panel { gap:16px; }
  .admin-signin form :is(input,select) { min-width:0; min-height:46px; font-size:1rem; }
  .admin-signin .admin-access-footer a { min-height:44px; }
  @media(min-width:761px) {
    .admin-signin .admin-signin-grid > .admin-panel { border-radius:var(--admin-radius) 0 0 var(--admin-radius); }
    .admin-signin .admin-signin-story { border-radius:0 var(--admin-radius) var(--admin-radius) 0; border-left:0; }
  }
  @media(max-width:760px) {
    .admin-signin .admin-signin-grid { grid-template-columns:minmax(0,1fr); max-width:30rem; }
    .admin-access-header { flex-wrap:wrap; }
    .admin-signin .admin-access-footer { gap:0 12px; }
  }
</style>
