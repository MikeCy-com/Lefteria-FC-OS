<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import type { Snippet } from 'svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import SignInPitch from '../public/SignInPitch.svelte';
  import PlayerXBrand from '../playerx/PlayerXBrand.svelte';
  import type { AdminRememberDays } from './controller.ts';

  let { busy = false, error = null, smsPending = false, onLogin, onVerifySms, onCancelSms, children, school = false }: {
    school?: boolean;
    busy?: boolean; error?: string | null; children?: Snippet; smsPending?: boolean;
    onVerifySms?: (code: string) => Promise<boolean>; onCancelSms?: () => void;
    onLogin: (username: string, password: string, rememberDays: AdminRememberDays) => Promise<boolean>;
  } = $props();
  let username = $state('');
  let password = $state('');
  let rememberDays = $state<AdminRememberDays>(null);
  let showPassword = $state(false);
  let smsCode = $state('');
  async function submitSms(event: SubmitEvent) {
    event.preventDefault();
    if (busy || !onVerifySms || !/^[0-9]{6}$/.test(smsCode)) return;
    try { await onVerifySms(smsCode); } finally { smsCode = ''; }
  }

  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (busy) return;
    try { await onLogin(username, password, rememberDays); }
    finally { password = ''; showPassword = false; }
  }
</script>

<main class="admin-signin admin-signin-editorial" class:playerx-admin={school} class:playerx-surface={school} data-testid="admin-login-page">
  <header class="admin-access-header">
    {#if school}<PlayerXBrand variant="header"/>
    {:else}<a href="/" class="admin-access-brand"><img src="/mobile/club-logo.png" alt="" width="37" height="44" /><span>Λευτεριά FC</span></a>{/if}
    <a class="admin-home-link" href="/"><PublicIcon name="back" size={17} /> Ιστοσελίδα</a>
  </header>
  <div class="admin-signin-grid">
    <section class="admin-panel" aria-labelledby="admin-login-title">
      <div class="admin-signin-heading">
        <span class="admin-signin-icon"><PublicIcon name="lock" size={17} /> {school?'PlayerX · Διαχείριση σχολής':'Διαχείριση συλλόγου'}</span>
        <h1 id="admin-login-title">{smsPending ? 'Επαλήθευση ασφαλείας' : 'Σύνδεση προσωπικού'}</h1>
      </div>
      {#if error}<p class="admin-error" role="alert" data-testid="admin-login-error">{error}</p>{/if}
      {#if smsPending}
        <form onsubmit={submitSms} aria-busy={busy} data-testid="admin-sms-login-form">
          <p>Στείλαμε έναν κωδικό SMS στον εγκεκριμένο αριθμό του λογαριασμού σας.</p>
          <label for="admin-sms-code">Εξαψήφιος κωδικός SMS</label>
          <input id="admin-sms-code" name="otp" type="text" inputmode="numeric" autocomplete="one-time-code"
            required pattern={'[0-9]{6}'} maxlength="6" bind:value={smsCode} disabled={busy}
            aria-describedby="admin-sms-help" data-testid="admin-sms-code" />
          <small id="admin-sms-help" class="admin-muted">Ο κωδικός ισχύει για 5 λεπτά. Για νέο κωδικό, επιστρέψτε στη σύνδεση.</small>
          <button type="submit" class="admin-primary" disabled={busy || !/^[0-9]{6}$/.test(smsCode)}>
            {busy ? 'Επιβεβαίωση…' : 'ΕΠΙΒΕΒΑΙΩΣΗ'} <PublicIcon name="arrow" size={20} />
          </button>
          <button type="button" class="admin-secondary" disabled={busy}
            onclick={() => {smsCode='';onCancelSms?.();}}>Επιστροφή στη σύνδεση</button>
        </form>
      {:else}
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
      <div class="signin-help">
        <span>Χρειάζεστε βοήθεια με τη σύνδεση;</span>
        <ContextHint label="Σύνδεση προσωπικού">
          <p>Χρησιμοποιήστε το όνομα χρήστη που σας έδωσε ο σύλλογος. Το email επικοινωνίας δεν χρησιμοποιείται για σύνδεση ή ανάκτηση κωδικού.</p>
          <p>Αν δεν έχετε πρόσβαση, επικοινωνήστε με τον σύλλογο χωρίς να στείλετε τον κωδικό σας.</p>
          <a href="/contact">Επικοινωνία με τον σύλλογο <PublicIcon name="arrow" size={16}/></a>
        </ContextHint>
      </div>
      {@render children?.()}
      {/if}
    </section>
    <aside class="admin-signin-story" aria-hidden="true">{#if school}<PlayerXBrand alt=""/>{:else}<SignInPitch />{/if}</aside>
  </div>
  <footer class="admin-access-footer"><a href="/privacy">Πολιτική απορρήτου</a><a href="/contact">Επικοινωνήστε με τον σύλλογο <PublicIcon name="external" size={15} /></a></footer>
</main>

<style>
  .playerx-admin .admin-access-header,.playerx-admin .admin-signin-story{background:var(--playerx-black)}
  .playerx-admin .admin-signin-story::before{display:none}
  .playerx-admin .admin-signin-story :global(img){width:78%;margin:auto}
  #admin-duration-help,.signin-help p{font-size:.875rem;line-height:1.45;color:var(--admin-muted);margin:0}
  .signin-help{display:flex;align-items:center;justify-content:space-between;gap:8px;margin-top:12px;border-top:1px solid var(--admin-line);font-size:.9375rem;font-weight:650}
  .signin-help a,.admin-signin-editorial .admin-access-footer a{min-height:44px}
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
  .admin-signin .admin-signin-grid > .admin-panel { gap:12px; }
  .admin-signin form { margin-block-start:4px; }
  .admin-signin form :is(input,select) { min-width:0; min-height:44px; font-size:1rem; }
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
