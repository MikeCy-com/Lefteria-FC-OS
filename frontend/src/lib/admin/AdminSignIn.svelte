<script lang="ts">
  import PublicIcon from '../public/PublicIcon.svelte';
  import { publicImages } from '../public/images.ts';
  import type { AdminRememberDays } from './controller.ts';

  let { busy = false, error = null, onLogin }: {
    busy?: boolean; error?: string | null;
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
    finally { password = ''; }
  }
</script>

<main class="admin-signin admin-signin-editorial" data-testid="admin-login-page">
  <header class="admin-access-header">
    <a href="/" class="admin-access-brand"><img src="/mobile/club-logo.png" alt="" width="37" height="44" /><span>ΛΕΥΤΕΡΙΑ FC <small>OS</small></span></a>
    <a class="admin-home-link" href="/"><PublicIcon name="back" size={17} /> Ιστοσελίδα συλλόγου</a>
  </header>
  <div class="admin-signin-grid">
    <section class="admin-signin-story" style:background-image={`linear-gradient(180deg,#0808084d,#080808f5),url("${publicImages.hero}"),url("/club/sideline-background.webp")`} aria-labelledby="admin-welcome-title">
      <img src="/mobile/club-logo.png" alt="" width="76" height="88" />
      <h2 id="admin-welcome-title">Διαχείριση<br />συλλόγου</h2>
      <p>Ο χώρος εργασίας για τη διοίκηση, το προπονητικό επιτελείο και το προσωπικό της Λευτεριάς FC.</p>
    </section>
    <section class="admin-panel" aria-labelledby="admin-login-title">
      <div class="admin-signin-heading">
        <span class="admin-signin-icon"><PublicIcon name="lock" size={22} /></span>
        <h1 id="admin-login-title">Σύνδεση διαχειριστή</h1>
      </div>
      {#if error}<p class="admin-error" role="alert" data-testid="admin-login-error">{error}</p>{/if}
      <form onsubmit={submit} aria-busy={busy}>
        <label for="admin-username">Όνομα χρήστη</label>
        <input id="admin-username" name="username" bind:value={username} required maxlength="80"
          autocomplete="username" autocapitalize="none" spellcheck="false" disabled={busy} data-testid="admin-login-username" />
        <label for="admin-password">Κωδικός</label>
        <div class="admin-password-field">
          <input id="admin-password" name="password" type={showPassword ? 'text' : 'password'} bind:value={password}
            required autocomplete="current-password" disabled={busy} data-testid="admin-login-password" />
          <button type="button" class="admin-secondary" disabled={busy} onclick={() => showPassword = !showPassword}
            aria-controls="admin-password" aria-pressed={showPassword} aria-label={showPassword ? 'Απόκρυψη κωδικού' : 'Εμφάνιση κωδικού'}>
            {showPassword ? 'Απόκρυψη' : 'Εμφάνιση'}
          </button>
        </div>
        <label for="admin-remember">Διάρκεια σύνδεσης σε αυτή τη συσκευή</label>
        <select id="admin-remember" bind:value={rememberDays} disabled={busy}>
          <option value={null}>24 ώρες</option>
          <option value={30}>30 ημέρες</option>
          <option value={60}>60 ημέρες</option>
          <option value={90}>90 ημέρες</option>
        </select>
        <button class="admin-primary" type="submit" disabled={busy} data-testid="admin-login-submit">
          {busy ? 'Σύνδεση…' : 'Σύνδεση'} <PublicIcon name="arrow" size={20} />
        </button>
      </form>
    </section>
  </div>
  <footer class="admin-access-footer"><a href="/privacy">Πολιτική απορρήτου</a><a href="/contact">Επικοινωνήστε με τον σύλλογο <PublicIcon name="external" size={15} /></a></footer>
</main>
