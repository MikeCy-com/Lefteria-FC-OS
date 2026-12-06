<script lang="ts">
  import { tick, type Snippet } from 'svelte';
  import { ROLE_NAMES, TAB_NAMES } from '../navigation.ts';
  import { roleCanResumeTab } from '../guest-navigation.ts';
  import type { MobileRole, MobileTab } from '../navigation.ts';
  import type { FanRegistrationForm, MobileIdentityOption, MobileLoginStep, RememberDays, UiAction } from './component-types.ts';
  import MobileIcon from './MobileIcon.svelte';
  import './mobile-theme.css';

  interface Props {
    step?: MobileLoginStep;
    phone?: string;
    rememberDays?: RememberDays;
    identities?: readonly MobileIdentityOption[];
    detectedRole?: MobileRole | null;
    busy?: boolean;
    error?: string | null;
    resendSeconds?: number;
    returnTab?: MobileTab | null;
    install?: Snippet;
    onRequestOtp: (phone: string) => UiAction;
    onVerifyOtp: (code: string, rememberDays: RememberDays) => UiAction;
    onChooseRole: (role: MobileRole, rememberDays: RememberDays) => UiAction;
    onRegisterFan: (registration: FanRegistrationForm) => UiAction;
    onStepChange: (step: MobileLoginStep) => void;
  }

  let {
    step = 'phone', phone = $bindable(''), rememberDays = $bindable<RememberDays>(null),
    identities = [], detectedRole = null, busy = false, error = null, resendSeconds = 0, returnTab = null, install,
    onRequestOtp, onVerifyOtp, onChooseRole, onRegisterFan, onStepChange
  }: Props = $props();
  const id = $props.id();
  let code = $state('');
  let firstName = $state('');
  let lastName = $state('');
  let birthday = $state('');
  let submitting = $state(false);
  let requestedPhoneFocus = false;
  let phoneInput = $state<HTMLInputElement>();
  let otpInput = $state<HTMLInputElement>();
  let firstNameInput = $state<HTMLInputElement>();
  let roleHeading = $state<HTMLHeadingElement>();
  const isBusy = $derived(busy || submitting);

  $effect(() => {
    const current = step;
    void tick().then(() => {
      if (current !== step) return;
      if (current === 'phone' && requestedPhoneFocus) phoneInput?.focus();
      if (current === 'otp') otpInput?.focus();
      if (current === 'fan_register') firstNameInput?.focus();
      if (current === 'choose_role') roleHeading?.focus();
    });
  });

  async function run(action: () => UiAction) {
    if (isBusy) return;
    submitting = true;
    try { await action(); } finally { submitting = false; }
  }

  function changeStep(next: MobileLoginStep) {
    if (isBusy) return;
    code = '';
    requestedPhoneFocus = next === 'phone';
    onStepChange(next);
  }

  function selectRemember(value: string) {
    rememberDays = value === '30' ? 30 : value === '60' ? 60 : value === '90' ? 90 : null;
  }
</script>

{#snippet rememberChoice()}
  <div class="remember-choice">
    <label for={`${id}-remember`}>Διάρκεια σύνδεσης</label>
    <select id={`${id}-remember`} value={rememberDays === null ? '' : String(rememberDays)}
      onchange={(event) => selectRemember(event.currentTarget.value)} disabled={isBusy} data-testid="remember-days">
      <option value="">24 ώρες</option><option value="30">30 ημέρες</option>
      <option value="60">60 ημέρες</option><option value="90">90 ημέρες</option>
    </select>
    <p>Επιλέξτε μεγαλύτερη διάρκεια μόνο σε προσωπική συσκευή.</p>
  </div>
{/snippet}

<section class="lf-mobile-theme login-page" aria-busy={isBusy} data-testid="mobile-login">
  <header class="login-topbar">
    <a class="brand" href="/" aria-label="Λευτεριά FC · Ιστοσελίδα συλλόγου">
      <img src="/mobile/club-logo.png" alt="" width="34" height="40" />
      <span>ΛΕΥΤΕΡΙΑ FC</span>
    </a>
    <a class="guest-login-link" href="/app" data-testid="continue-as-guest"><MobileIcon name="back" size={18} /> Συνέχεια ως επισκέπτης</a>
  </header>

  <main class="login-content">
    <aside class="login-welcome app-hero has-photo">
      <h2>ΛΕΥΤΕΡΙΑ FC</h2>
      <p>Πρόγραμμα, ενημερώσεις και νέα της Λευτεριάς FC.</p>
    </aside>
    <div class="login-form-panel app-surface">
      <h1>Σύνδεση στην εφαρμογή</h1>
      {#if returnTab && returnTab !== 'home' && step !== 'choose_role'}
        <p class="return-intent" data-testid="login-intended-tab">Συνδέσου για πρόσβαση στη σελίδα <strong>{TAB_NAMES[returnTab]}</strong>.</p>
      {:else if step === 'phone'}
        <p class="intro">Θα λάβεις έναν κωδικό σύνδεσης με SMS.</p>
      {/if}

      {#if error}<p class="error" role="alert" id={`${id}-error`} data-testid="login-error">{error}</p>{/if}

      {#if step === 'phone'}
        <form onsubmit={(event) => { event.preventDefault(); void run(() => onRequestOtp(phone.trim())); }}
          aria-describedby={error ? `${id}-error` : undefined} data-testid="phone-step">
          <fieldset disabled={isBusy}>
            <label for={`${id}-phone`}>Αριθμός τηλεφώνου</label>
            <div class="phone-field">
              <MobileIcon name="phone" size={19} />
              <input bind:this={phoneInput} id={`${id}-phone`} type="tel" autocomplete="tel" bind:value={phone}
                placeholder="+357 99 123456" required maxlength="40" aria-describedby={`${id}-phone-help`} data-testid="phone-input" />
            </div>
            <p class="hint" id={`${id}-phone-help`}>Χρησιμοποίησε τον αριθμό που έχεις δηλώσει στη Λευτεριά FC.</p>
            {@render rememberChoice()}
            <button class="primary" type="submit" data-testid="request-otp-btn">
              {isBusy ? 'Αποστολή…' : 'Αποστολή κωδικού'}<MobileIcon name="arrow" size={20} />
            </button>
          </fieldset>
          <div class="signup-prompt">
            <p>Δεν έχεις λογαριασμό;</p>
            <button type="button" class="text-button accent" disabled={isBusy} onclick={() => changeStep('fan_register')} data-testid="fan-register-link">Εγγραφή φιλάθλου</button>
          </div>
        </form>
      {:else if step === 'fan_register'}
        <form onsubmit={(event) => { event.preventDefault(); void run(() => onRegisterFan({ firstName: firstName.trim(), lastName: lastName.trim(), phone: phone.trim(), birthday })); }} data-testid="fan-register-step">
          <h2>Γίνε φίλος της Λευτεριάς</h2>
          <p class="intro">Νέα, αγώνες, προβλέψεις και περισσότερα.</p>
          <fieldset disabled={isBusy}>
            <label for={`${id}-first-name`}>Όνομα</label>
            <input bind:this={firstNameInput} id={`${id}-first-name`} autocomplete="given-name" bind:value={firstName} required maxlength="100" data-testid="fan-first-name-input" />
            <label for={`${id}-last-name`}>Επώνυμο</label>
            <input id={`${id}-last-name`} autocomplete="family-name" bind:value={lastName} required maxlength="100" data-testid="fan-last-name-input" />
            <label for={`${id}-fan-phone`}>Τηλέφωνο</label>
            <input id={`${id}-fan-phone`} type="tel" autocomplete="tel" bind:value={phone} placeholder="+357 99 123456" required maxlength="40" data-testid="fan-phone-input" />
            <label for={`${id}-birthday`}>Ημερομηνία γέννησης</label>
            <input id={`${id}-birthday`} type="date" autocomplete="bday" bind:value={birthday} required data-testid="fan-birthday-input" />
            <button class="primary" type="submit" data-testid="fan-register-submit">{isBusy ? 'Εγγραφή…' : 'Εγγραφή'}<MobileIcon name="arrow" size={20} /></button>
          </fieldset>
          <button type="button" class="text-button back" disabled={isBusy} onclick={() => changeStep('phone')} data-testid="fan-back-btn"><MobileIcon name="back" size={17} />Πίσω στη σύνδεση</button>
        </form>
      {:else if step === 'otp'}
        <form onsubmit={(event) => { event.preventDefault(); void run(() => onVerifyOtp(code, rememberDays)); }} data-testid="otp-step">
          <div class="step-icon"><MobileIcon name="shield" size={25} /></div>
          <h2>Εισάγετε τον κωδικό</h2>
          <p class="intro">Στάλθηκε στο <strong>{phone}</strong></p>
          {#if detectedRole}<span class="role-pill">{ROLE_NAMES[detectedRole]}</span>{/if}
          <fieldset disabled={isBusy}>
            <label class="code-label" for={`${id}-code`}>Εξαψήφιος κωδικός SMS</label>
            <input bind:this={otpInput} id={`${id}-code`} class="otp-code" type="text" inputmode="numeric" autocomplete="one-time-code"
              value={code} oninput={(event) => { code = event.currentTarget.value.replace(/[^0-9]/g, '').slice(0, 6); event.currentTarget.value = code; }}
              pattern={'[0-9]{6}'} minlength="6" maxlength="6" required data-testid="otp-input" />
            {@render rememberChoice()}
            <button class="primary" type="submit" data-testid="verify-otp-btn">{isBusy ? 'Επαλήθευση…' : 'Σύνδεση'}<MobileIcon name="arrow" size={20} /></button>
          </fieldset>
          <div class="otp-actions">
            <button type="button" class="text-button" disabled={isBusy} onclick={() => changeStep('phone')} data-testid="back-to-phone">Αλλαγή αριθμού</button>
            {#if resendSeconds > 0}<span aria-live="polite">Νέος κωδικός σε {resendSeconds}s</span>
            {:else}<button type="button" class="text-button accent" disabled={isBusy} onclick={() => { code = ''; void run(() => onRequestOtp(phone.trim())); }} data-testid="resend-otp">Αποστολή ξανά</button>{/if}
          </div>
        </form>
      {:else}
        <div data-testid="choose-role-step">
          <div class="step-icon"><MobileIcon name="shield" size={25} /></div>
          <h2 bind:this={roleHeading} tabindex="-1">Πώς θέλεις να συνδεθείς;</h2>
          <p class="intro">Επίλεξε έναν από τους διαθέσιμους ρόλους σου.</p>
          {#if returnTab && returnTab !== 'home'}
            <p class="return-intent" data-testid="role-return-intent">Για να ανοίξεις τη σελίδα <strong>{TAB_NAMES[returnTab]}</strong>, επίλεξε έναν ρόλο με πρόσβαση.</p>
          {/if}
          {@render rememberChoice()}
          <div class="identity-options">
            {#each identities as identity (identity.role)}
              <button class="identity-option" type="button" disabled={isBusy} onclick={() => void run(() => onChooseRole(identity.role, rememberDays))} data-testid={`choose-role-${identity.role}`}>
                <span><strong>{ROLE_NAMES[identity.role]}</strong><small>{identity.name}</small>
                  {#if returnTab && returnTab !== 'home'}<small class="intent-role-hint" data-testid={`role-intent-${identity.role}`}>{roleCanResumeTab(returnTab, identity.role) ? 'Πρόσβαση στη ζητούμενη σελίδα' : 'Μετάβαση στην αρχική του ρόλου'}</small>{/if}
                </span><MobileIcon name="arrow" size={19} />
              </button>
            {/each}
          </div>
          <button type="button" class="text-button back" disabled={isBusy} onclick={() => changeStep('otp')} data-testid="choose-role-back"><MobileIcon name="back" size={17} />Πίσω</button>
        </div>
      {/if}
    </div>
  </main>

  {#if install}
    <footer class="login-install">{@render install()}</footer>
  {/if}
</section>

<style>
  .login-page { display:flex; flex-direction:column; min-height:100dvh; padding-bottom:env(safe-area-inset-bottom,0px); }
  .login-topbar { display:flex; justify-content:space-between; align-items:center; gap:12px; min-height:calc(68px + env(safe-area-inset-top,0px)); padding:env(safe-area-inset-top,0px) clamp(14px,4vw,48px) 0; border-bottom:1px solid var(--lf-line); box-shadow:inset 0 2px var(--lf-accent); }
  .brand, .guest-login-link { display:inline-flex; align-items:center; gap:8px; min-height:44px; color:var(--lf-text); text-decoration:none; }
  .brand { white-space:nowrap; font:800 clamp(18px,4vw,26px)/1 var(--lf-heading); }
  .brand img { object-fit:contain; }
  .guest-login-link { color:var(--lf-accent-bright); font-size:clamp(12px,2.7vw,15px); font-weight:700; }
  .guest-login-link :global(svg) { flex-shrink:0; }
  .guest-login-link:hover { text-decoration:underline; }
  .login-content { display:grid; align-items:start; gap:0; width:min(100%,1120px); margin:auto; padding:clamp(13px,4vw,42px); }
  .login-welcome { min-height:100%; align-content:end; background-image:linear-gradient(0deg,#0b0b0cf9 6%,#0b0b0c36 78%),url('/club/sideline-background.webp'); background-position:58% center; }
  .login-welcome h2 { max-width:9ch; margin:0 0 12px; font-size:clamp(46px,7vw,100px); line-height:.87; }
  .login-welcome p:last-child { margin-bottom:0; }
  .login-form-panel { padding:clamp(20px,4vw,45px); border-top:3px solid var(--lf-accent); background:linear-gradient(150deg,#201b13,var(--lf-surface) 40%); }
  .login-form-panel h1 { font-size:clamp(34px,4.8vw,52px); line-height:.97; overflow-wrap:anywhere; }
  h2 { margin:20px 0 6px; font-size:25px; }
  .intro, .return-intent { margin:0 0 16px; }
  .intro strong, .return-intent strong { color:var(--lf-text); }
  fieldset { display:grid; gap:5px; min-width:0; margin:0; padding:0; border:0; }
  label { display:block; margin-top:9px; color:var(--lf-text); font-size:14px; font-weight:600; }
  input, select { width:100%; min-height:48px; padding:10px 12px; border:1px solid var(--lf-brand-edge); border-radius:8px; background:var(--lf-bg); color:var(--lf-text); font-size:16px; }
  input::placeholder { color:var(--lf-muted); }
  .phone-field { position:relative; }
  .phone-field :global(svg) { position:absolute; top:15px; left:12px; color:var(--lf-muted); pointer-events:none; }
  .phone-field input { padding-left:41px; }
  .hint, .remember-choice p { margin:3px 0 0; font-size:13px; }
  .remember-choice { display:grid; gap:5px; margin:7px 0 3px; }
  .primary, .identity-option { display:flex; align-items:center; justify-content:space-between; gap:10px; min-height:48px; padding:9px 13px; border:1px solid transparent; border-radius:8px; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; cursor:pointer; }
  .primary { width:100%; margin-top:12px; }
  .primary:hover:not(:disabled) { background:var(--lf-accent-bright); }
  .text-button { display:inline-flex; align-items:center; gap:6px; min-height:44px; padding:7px 0; border:0; background:transparent; color:var(--lf-text); text-align:start; cursor:pointer; }
  .text-button.accent { color:var(--lf-accent-bright); font-weight:700; }
  .text-button:hover:not(:disabled) { text-decoration:underline; }
  .signup-prompt { display:flex; flex-wrap:wrap; align-items:center; gap:0 10px; margin-top:18px; padding-top:9px; border-top:1px solid var(--lf-line); }
  .signup-prompt p { margin:0; font-size:14px; }
  .error { margin:0 0 16px; padding:10px 12px; border:1px solid #c26660; border-radius:8px; background:#44252a; color:#ffe4e1; overflow-wrap:anywhere; }
  .step-icon { display:grid; place-items:center; width:45px; height:45px; margin-top:14px; border-radius:10px; background:var(--lf-accent-wash); color:var(--lf-accent); }
  .role-pill { display:block; width:fit-content; padding:4px 11px; border-radius:18px; background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-size:13px; }
  .otp-code { padding-inline-start:.34em; font-size:27px; letter-spacing:.34em; text-align:center; }
  .otp-actions { display:flex; align-items:center; justify-content:space-between; gap:6px 12px; flex-wrap:wrap; margin-top:8px; }
  .otp-actions > span { color:var(--lf-muted); font-size:13px; }
  .back { margin-top:8px; }
  .identity-options { display:grid; gap:8px; margin-top:13px; }
  .identity-option { width:100%; background:var(--lf-bg); color:var(--lf-accent-bright); border-color:var(--lf-line); text-align:start; }
  .identity-option:hover:not(:disabled) { border-color:var(--lf-accent); }
  .identity-option span { display:grid; gap:5px; }
  .identity-option small { color:var(--lf-muted); font-weight:400; }
  .identity-option .intent-role-hint { color:var(--lf-accent-bright); }
  .login-install { display:flex; justify-content:center; padding:6px 14px 18px; }
  .login-install :global(.public-app-open) { display:inline-flex; align-items:center; gap:9px; min-height:44px; padding:9px 12px; border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-surface); color:var(--lf-text); text-align:start; text-decoration:none; }
  .login-install :global(.public-app-open:hover) { border-color:var(--lf-brand-edge); }
  @media(min-width:840px) { .login-content { grid-template-columns:minmax(0,1.05fr) minmax(0,1fr); } }
  @media(max-width:839px) { .login-content { max-width:510px; } .login-welcome { display:none; } }
</style>
