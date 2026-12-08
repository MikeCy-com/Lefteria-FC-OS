<script lang="ts">
  import { tick, type Snippet } from 'svelte';
  import { ROLE_NAMES, TAB_NAMES, publicAppHref } from '../navigation.ts';
  import { FAN_MEMBER_CHANNELS, roleCanResumeTab, type FanMemberChannel, type GuestMatchReturn } from '../guest-navigation.ts';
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
    returnChannel?: FanMemberChannel | null;
    returnMatch?: GuestMatchReturn | null;
    matchUnavailable?: boolean;
    install?: Snippet;
    onRequestOtp: (phone: string) => UiAction;
    onVerifyOtp: (code: string, rememberDays: RememberDays) => UiAction;
    onChooseRole: (role: MobileRole, rememberDays: RememberDays) => UiAction;
    onRegisterFan: (registration: FanRegistrationForm) => UiAction;
    onStepChange: (step: MobileLoginStep) => void;
  }

  let {
    step = 'phone', phone = $bindable(''), rememberDays = $bindable<RememberDays>(null),
    identities = [], detectedRole = null, busy = false, error = null, resendSeconds = 0, returnTab = null, returnChannel = null, returnMatch = null, matchUnavailable = false, install,
    onRequestOtp, onVerifyOtp, onChooseRole, onRegisterFan, onStepChange
  }: Props = $props();
  const id = $props.id();
  let code = $state('');
  let firstName = $state('');
  let lastName = $state('');
  let birthday = $state('');
  let submitting = $state(false);
  let focusedStep: MobileLoginStep | null = null;
  let phoneInput = $state<HTMLInputElement>();
  let otpInput = $state<HTMLInputElement>();
  let registrationHeading = $state<HTMLHeadingElement>();
  let roleHeading = $state<HTMLHeadingElement>();
  const isBusy = $derived(busy || submitting);
  const returnLabel = $derived(returnMatch?.label ?? (returnChannel ? FAN_MEMBER_CHANNELS[returnChannel] : returnTab && returnTab !== 'home' ? TAB_NAMES[returnTab] : null));

  $effect(() => {
    const current = step;
    if (isBusy || focusedStep === current) return;
    void tick().then(() => {
      if (current !== step || isBusy || focusedStep === current) return;
      const target = current === 'phone' ? phoneInput : current === 'otp' ? otpInput :
        current === 'fan_register' ? registrationHeading : roleHeading;
      if (target) {
        target.focus({preventScroll:true});
        focusedStep = current;
      }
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
    onStepChange(next);
  }

  function selectRemember(value: string) {
    rememberDays = value === '30' ? 30 : value === '60' ? 60 : value === '90' ? 90 : null;
  }
</script>

{#snippet rememberChoice()}
  <div class="remember-choice">
    <label class="remember-toggle">
      <input type="checkbox" checked={rememberDays !== null} disabled={isBusy}
        onchange={event => { rememberDays = event.currentTarget.checked ? 30 : null; }} />
      Να θυμάσαι αυτή τη συσκευή
    </label>
    <div class="remember-duration">
      <label for={`${id}-remember`}>Διάρκεια</label>
      <select id={`${id}-remember`} value={String(rememberDays ?? 30)}
        onchange={(event) => selectRemember(event.currentTarget.value)} disabled={isBusy || rememberDays === null} data-testid="remember-days">
        <option value="30">30 ημέρες</option><option value="60">60 ημέρες</option><option value="90">90 ημέρες</option>
      </select>
    </div>
    <p>{rememberDays === null ? 'Σύνδεση για 24 ώρες.' : `Σύνδεση για ${rememberDays} ημέρες. Μόνο σε προσωπική συσκευή.`}</p>
  </div>
{/snippet}

<section class="lf-mobile-theme login-page" aria-busy={isBusy} data-testid="mobile-login">
  <header class="login-topbar">
    <a class="brand" href="/app" aria-label="Λευτεριά FC · Αρχική εφαρμογής">
      <img src="/mobile/club-logo.png" alt="" width="34" height="40" />
      <span>ΛΕΥΤΕΡΙΑ FC</span>
    </a>
    <a class="guest-login-link" href={returnMatch ? publicAppHref('matches', { match: returnMatch.slug }) : '/app'} data-testid="continue-as-guest"><MobileIcon name="back" size={18} /> Συνέχεια ως επισκέπτης</a>
  </header>

  <main class="login-content">
    <div class="phone-brand">
      <a href="/app" aria-label="Λευτεριά FC · Αρχική εφαρμογής"><img src="/mobile/club-logo.png" width="128" height="128" alt="" /></a>
      <p>ΛΕΥΤΕΡΙΑ FC</p>
      <span>Μία Ομάδα <b>•</b> Ένα Όνειρο</span>
    </div>
    <aside class="login-welcome app-hero">
      <h2>ΛΕΥΤΕΡΙΑ FC</h2>
      <p>Πρόγραμμα, ενημερώσεις και νέα της Λευτεριάς FC.</p>
    </aside>
    <div class="login-form-panel app-surface">
      <h1>Σύνδεση στην εφαρμογή</h1>
      {#if matchUnavailable}<p class="return-intent" role="status">Η συμμετοχή σε αυτόν τον αγώνα δεν είναι διαθέσιμη. Μετά τη σύνδεση θα ανοίξει η αρχική του ρόλου σου.</p>{/if}
      {#if returnLabel && step !== 'choose_role'}
        <p class="return-intent" data-testid="login-intended-tab">Συνδέσου για πρόσβαση στη σελίδα <strong>{returnLabel}</strong>.</p>
      {:else if step === 'phone'}
        <p class="intro phone-explanation">Θα λάβεις έναν κωδικό σύνδεσης με SMS.</p>
      {/if}

      {#if error}<p class="error" role="alert" id={`${id}-error`} data-testid="login-error">{error}</p>{/if}

      {#if step === 'phone'}
        <form onsubmit={(event) => { event.preventDefault(); void run(() => onRequestOtp(phone.trim())); }}
          class="phone-step" aria-describedby={error ? `${id}-error` : undefined} data-testid="phone-step">
          <fieldset disabled={isBusy}>
            <label for={`${id}-phone`}>Αριθμός τηλεφώνου</label>
            <div class="phone-field">
              <MobileIcon name="phone" size={18} />
              <input bind:this={phoneInput} id={`${id}-phone`} type="tel" autocomplete="tel" bind:value={phone}
                placeholder="+357 99 123456" required maxlength="40" aria-describedby={`${id}-phone-help`} data-testid="phone-input" />
            </div>
            <p class="hint" id={`${id}-phone-help`}>Πληκτρολόγησε τον αριθμό που έχεις δηλώσει στη Λευτεριά FC.</p>
            {@render rememberChoice()}
            <button class="primary" type="submit" data-testid="request-otp-btn">
              {isBusy ? 'Αποστολή…' : 'Αποστολή Κωδικού'}<MobileIcon name="arrow" size={18} />
            </button>
          </fieldset>
          <div class="signup-prompt">
            <p>Δεν είσαι μέλος της Λευτεριά FC;</p>
            <button type="button" class="text-button accent" disabled={isBusy} onclick={() => changeStep('fan_register')} data-testid="fan-register-link" aria-label="Εγγράψου τώρα ως φίλαθλος">Εγγράψου Τώρα →</button>
          </div>
        </form>
      {:else if step === 'fan_register'}
        <form onsubmit={(event) => { event.preventDefault(); void run(() => onRegisterFan({ firstName: firstName.trim(), lastName: lastName.trim(), phone: phone.trim(), birthday })); }} data-testid="fan-register-step">
          <h2 bind:this={registrationHeading} tabindex="-1">Γίνε φίλος της Λευτεριάς</h2>
          <p class="intro">Νέα, αγώνες, προβλέψεις &amp; περισσότερα</p>
          <fieldset disabled={isBusy}>
            <label for={`${id}-first-name`}>Όνομα <span aria-hidden="true">*</span></label>
            <input id={`${id}-first-name`} autocomplete="given-name" placeholder="π.χ. Γιώργος" bind:value={firstName} required maxlength="100" data-testid="fan-first-name-input" />
            <label for={`${id}-last-name`}>Επώνυμο <span aria-hidden="true">*</span></label>
            <input id={`${id}-last-name`} autocomplete="family-name" placeholder="π.χ. Παπαδόπουλος" bind:value={lastName} required maxlength="100" data-testid="fan-last-name-input" />
            <label for={`${id}-fan-phone`}>Τηλέφωνο <span aria-hidden="true">*</span></label>
            <div class="phone-field registration-phone"><MobileIcon name="phone" size={18} />
              <input id={`${id}-fan-phone`} type="tel" autocomplete="tel" bind:value={phone} placeholder="+357 99 123456" required maxlength="40" data-testid="fan-phone-input" />
            </div>
            <label for={`${id}-birthday`}>Ημερομηνία γέννησης <span aria-hidden="true">*</span></label>
            <input id={`${id}-birthday`} type="date" autocomplete="bday" bind:value={birthday} required data-testid="fan-birthday-input" />
            <button class="primary" type="submit" data-testid="fan-register-submit">{isBusy ? 'Εγγραφή…' : 'Εγγραφή'}<MobileIcon name="arrow" size={20} /></button>
          </fieldset>
          <button type="button" class="text-button back" disabled={isBusy} onclick={() => changeStep('phone')} data-testid="fan-back-btn"><MobileIcon name="back" size={17} />Πίσω στη σύνδεση</button>
        </form>
      {:else if step === 'otp'}
        <form onsubmit={(event) => { event.preventDefault(); void run(() => onVerifyOtp(code, rememberDays)); }} data-testid="otp-step">
          <div class="step-icon"><MobileIcon name="crest" size={25} /></div>
          <h2>Εισάγετε τον κωδικό</h2>
          <p class="intro">Στάλθηκε στο <strong>{phone}</strong></p>
          {#if detectedRole}<span class="role-pill">{ROLE_NAMES[detectedRole]}</span>{/if}
          <fieldset disabled={isBusy}>
            {@render rememberChoice()}
            <label class="code-label" for={`${id}-code`}>Εξαψήφιος κωδικός SMS</label>
            <div class="otp-entry">
            <input bind:this={otpInput} id={`${id}-code`} class="otp-code" type="text" inputmode="numeric" autocomplete="one-time-code"
              value={code} oninput={(event) => { code = event.currentTarget.value.replace(/[^0-9]/g, '').slice(0, 6); event.currentTarget.value = code; }}
              pattern={'[0-9]{6}'} minlength="6" maxlength="6" required data-testid="otp-input" />
            <div class="otp-cells" aria-hidden="true">
              {#each Array(6) as _, i}<span class:current={i === Math.min(code.length, 5)}>{code[i] ?? ''}</span>{/each}
            </div>
            </div>
            <button class="primary verify-code" class:ready={code.length === 6} type="submit" disabled={code.length !== 6} data-testid="verify-otp-btn">{isBusy ? 'Επαλήθευση…' : 'Σύνδεση'}<MobileIcon name="arrow" size={20} /></button>
          </fieldset>
          <div class="otp-actions">
            <button type="button" class="text-button" disabled={isBusy} onclick={() => changeStep('phone')} data-testid="back-to-phone">Αλλαγή αριθμού</button>
            {#if resendSeconds > 0}<span aria-live="polite">Νέος κωδικός σε {resendSeconds}s</span>
            {:else}<button type="button" class="text-button accent" disabled={isBusy} onclick={() => { code = ''; void run(() => onRequestOtp(phone.trim())); }} data-testid="resend-otp">Αποστολή ξανά</button>{/if}
          </div>
        </form>
      {:else}
        <div data-testid="choose-role-step">
          <div class="step-icon"><MobileIcon name="crest" size={25} /></div>
          <h2 bind:this={roleHeading} tabindex="-1">Πώς θέλεις να συνδεθείς;</h2>
          <p class="intro">Επίλεξε έναν από τους διαθέσιμους ρόλους σου.</p>
          {#if returnLabel}
            <p class="return-intent" data-testid="role-return-intent">Για να ανοίξεις τη σελίδα <strong>{returnLabel}</strong>, επίλεξε έναν ρόλο με πρόσβαση.</p>
          {/if}
          {@render rememberChoice()}
          <div class="identity-options">
            {#each identities as identity (identity.role)}
              <button class="identity-option" type="button" disabled={isBusy} onclick={() => void run(() => onChooseRole(identity.role, rememberDays))} data-testid={`choose-role-${identity.role}`}>
                <span><strong>{ROLE_NAMES[identity.role]}</strong><small>{identity.name}</small>
                  {#if returnLabel}<small class="intent-role-hint" data-testid={`role-intent-${identity.role}`}>{(returnMatch || returnChannel ? identity.role === 'fan' : roleCanResumeTab(returnTab, identity.role)) ? 'Πρόσβαση στη ζητούμενη σελίδα' : 'Μετάβαση στην αρχική του ρόλου'}</small>{/if}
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
  .phone-brand, .otp-cells { display:none; }
  .remember-toggle, .remember-duration { display:flex; align-items:center; gap:12px; }
  .remember-toggle input { width:18px; min-height:0; height:18px; flex:none; margin:0; accent-color:var(--lf-accent); }
  .remember-duration select { min-height:40px; }
  .login-page { display:flex; flex-direction:column; min-height:100dvh; padding-bottom:env(safe-area-inset-bottom,0px); }
  .login-topbar { display:flex; justify-content:space-between; align-items:center; gap:12px; min-height:calc(68px + env(safe-area-inset-top,0px)); padding:env(safe-area-inset-top,0px) clamp(14px,4vw,48px) 0; border-bottom:1px solid var(--lf-line); box-shadow:inset 0 2px var(--lf-accent); }
  .brand, .guest-login-link { display:inline-flex; align-items:center; gap:8px; min-height:44px; color:var(--lf-text); text-decoration:none; }
  .brand { white-space:nowrap; font:800 clamp(18px,4vw,26px)/1 var(--lf-heading); }
  .brand img { object-fit:contain; }
  .guest-login-link { color:var(--lf-accent-bright); font-size:clamp(12px,2.7vw,15px); font-weight:700; }
  .guest-login-link :global(svg) { flex-shrink:0; }
  .guest-login-link:hover { text-decoration:underline; }
  .login-content { display:grid; align-items:start; gap:0; width:min(100%,1120px); margin:auto; padding:clamp(13px,4vw,42px); }
  .login-welcome { min-height:100%; align-content:end; background:#080808; border-bottom:1px solid var(--lf-line); }
  .login-welcome h2 { max-width:9ch; margin:0 0 12px; font-size:clamp(46px,7vw,100px); line-height:.87; }
  .login-welcome p:last-child { margin-bottom:0; }
  .login-form-panel { padding:clamp(20px,4vw,45px); border-top:3px solid var(--lf-accent); background:linear-gradient(150deg,#201b13,var(--lf-surface) 40%); }
  .login-form-panel h1 { font-size:clamp(34px,4.8vw,52px); line-height:.97; overflow-wrap:anywhere; }
  .login-form-panel h2 { margin:20px 0 6px; font-size:25px; font-weight:700; }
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
  .role-pill { display:block; width:fit-content; padding:4px 11px; border-radius:18px; background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-family:var(--lf-heading); font-size:13px; font-weight:600; }
  .otp-code { padding-inline-start:.34em; font-size:27px; letter-spacing:.34em; text-align:center; }
  .otp-actions { display:flex; align-items:center; justify-content:space-between; gap:6px 12px; flex-wrap:wrap; margin-top:8px; }
  .otp-actions > span { color:var(--lf-muted); font-size:13px; }
  .back { margin-top:8px; }
  .identity-options { display:grid; gap:8px; margin-top:13px; }
  .identity-option { width:100%; background:var(--lf-bg); color:var(--lf-accent-bright); border-color:var(--lf-line); text-align:start; }
  .identity-option:hover:not(:disabled) { border-color:var(--lf-accent); }
  .identity-option span { display:grid; gap:5px; }
  .identity-option strong { font-family:var(--lf-heading); font-weight:600; }
  .identity-option small { color:var(--lf-muted); font-weight:400; }
  .identity-option .intent-role-hint { color:var(--lf-accent-bright); }
  .login-install { display:flex; justify-content:center; padding:6px 14px 18px; }
  .login-install :global(.public-app-open) { display:inline-flex; align-items:center; gap:9px; min-height:44px; padding:9px 12px; border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-surface); color:var(--lf-text); text-align:start; text-decoration:none; }
  .login-install :global(.public-app-open:hover) { border-color:var(--lf-brand-edge); }
  @media(min-width:840px) { .login-content { grid-template-columns:minmax(0,1.05fr) minmax(0,1fr); } }
  @media(max-width:839px) {
    .login-page { display:grid; grid-template-columns:auto auto; grid-template-rows:1fr auto; justify-content:center; font-size:16px; line-height:1.6; min-height:100svh; position:relative; isolation:isolate; overflow:clip; background:#0a0a0a; }
    .login-page::before, .login-page::after { content:""; position:absolute; z-index:-1; pointer-events:none; border-radius:50%; filter:blur(64px); }
    .login-page::before { width:384px; height:384px; top:-128px; left:-128px; background:color-mix(in srgb,var(--lf-accent) 8%,transparent); }
    .login-page::after { width:448px; height:448px; right:-128px; bottom:-160px; background:rgb(16 185 129 / 6%); }
    .login-topbar { grid-column:1; grid-row:2; justify-self:end; justify-content:center; min-height:44px; padding:0 16px; border:0; box-shadow:none; }
    .login-topbar .brand, .login-welcome { display:none; }
    .guest-login-link { font-size:13px; }
    .login-content { grid-column:1/-1; grid-row:1; align-content:center; width:min(100vw,432px); padding:env(safe-area-inset-top,0px) 24px 28px; }
    .login-content:has(.phone-step) { padding-bottom:29px; }
    .phone-brand { display:grid; justify-items:center; gap:0; margin-bottom:40px; text-align:center; }
    .phone-brand img { object-fit:contain; filter:drop-shadow(0 8px 24px color-mix(in srgb,var(--lf-accent) 25%,transparent)); }
    .phone-brand a { display:block; height:128px; }
    .phone-brand p { margin:20px 0 0; font:700 40px/40px var(--lf-heading); letter-spacing:.08em; }
    .login-form-panel :is(label,p,select,button,input) { font-family:inherit; }
    .login-install:has(:global(.public-app-open)) { padding-bottom:0; }
    .login-install:empty { display:none; }
    .login-topbar, .login-install { flex:none; }
    .phone-brand span { margin-top:8px; line-height:16px; color:var(--lf-accent); font-size:12px; font-weight:600; letter-spacing:.4em; text-transform:uppercase; }
    .phone-brand b { color:#52525b; font-weight:inherit; }
    .login-form-panel.app-surface { padding:0; border:0; border-radius:0; background:none; }
    .login-form-panel h1, .phone-explanation { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
    fieldset { gap:8px; }
    label { margin:0; color:#a1a1aa; font-weight:400; }
    input, select { background:#161616; border:1px solid #2a2a2a; border-radius:12px; }
    .phone-step .phone-field input { padding:14px 40px; line-height:28px; }
    .phone-step .primary { gap:8px; }
    .phone-field input { min-height:58px; font-size:18px; }
    .phone-field :global(svg) { top:50%; transform:translateY(-50%); }
    .hint, .remember-choice p { margin:0; color:var(--lf-muted); font-size:12px; }
    .remember-choice { gap:12px; margin:12px 0; }
    .remember-toggle { position:relative; min-height:20px; color:#d4d4d8; cursor:pointer; }
    .remember-toggle::after { content:""; position:absolute; inset:-5px 0; }
    .remember-toggle input { position:relative; z-index:1; appearance:none; box-sizing:border-box; width:16px; height:16px; padding:0; border:1px solid #71717a; border-radius:0; background:transparent; }
    .remember-toggle input:checked { border-color:var(--lf-accent); background:var(--lf-accent); }
    .remember-toggle input:checked::after { content:""; display:block; width:5px; height:9px; margin:0 auto; border:solid #080808; border-width:0 2px 2px 0; transform:rotate(45deg); }
    .remember-duration label { font-size:12px; }
    .remember-duration select { height:40px; padding-block:0; border-radius:0; font-size:14px; }
    select:disabled { opacity:.5; }
    .primary { justify-content:center; min-height:44px; padding:14px; border:0; margin:0; border-radius:12px; font-weight:600; line-height:1.6; color:#000; }
    .signup-prompt { display:grid; justify-items:center; gap:0; margin-top:20px; padding-top:16px; border-color:#1a1a1a; text-align:center; }
    .signup-prompt p { font-size:12px; line-height:16px; }
    .signup-prompt button { font-size:14px; }
    .login-form-panel h2 { margin:0; font:700 32px/28px var(--lf-heading); letter-spacing:.02em; text-align:center; text-transform:uppercase; }
    .login-form-panel .intro { margin:6px 0 20px; color:#a1a1aa; text-align:center; font-size:14px; line-height:20px; }
    .phone-field input:focus-visible, .login-form-panel input:focus-visible { border-color:var(--lf-accent); outline:1px solid var(--lf-accent); outline-offset:0; }
    .phone-step .phone-field input:focus-visible { outline:2px solid transparent; box-shadow:0 0 0 2px color-mix(in srgb,var(--lf-accent) 20%,transparent); }
    .phone-field input::placeholder { color:#71717a; }
    label { line-height:20px; }
    .hint, .remember-choice p { line-height:16px; }
    .phone-step .signup-prompt .text-button { position:relative; padding:0; min-height:20px; margin:4px 0 2px; font-weight:600; line-height:20px; }
    .signup-prompt button::after { content:""; position:absolute; inset:-12px 0; }
    .remember-choice p { line-height:20px; }
    .primary.verify-code:not(.ready) { display:none; }
    .login-form-panel form:has(.registration-phone) fieldset { gap:6px; }
    form:has(.registration-phone) fieldset > label { margin-top:14px; font-size:12px; line-height:16px; }
    form:has(.registration-phone) h2:focus { outline:none; }
    form:has(.registration-phone) fieldset > label:first-child { margin-top:0; }
    form:has(.registration-phone) .intro { margin-top:4px; }
    form:has(.registration-phone) fieldset input { min-height:50px; padding:12px 16px; font-size:16px; line-height:1.6; background:#1a1a1a; border-color:#262626; }
    form:has(.registration-phone) .registration-phone input { padding-left:48px; }
    .registration-phone :global(svg) { left:16px; }
    form:has(.registration-phone) .primary { margin-top:14px; }
    form:has(.registration-phone) .back { display:flex; width:100%; margin-top:8px; justify-content:center; color:#a1a1aa; font-size:14px; line-height:20px; }
    .remember-choice p, .hint, .signup-prompt p { color:#a1a1aa; }
    .phone-step .hint,.signup-prompt p { color:#87878f; }
    .step-icon { background:color-mix(in srgb,var(--lf-accent) 10%,transparent); width:56px; height:56px; margin:0 auto 16px; border-radius:50%; }
    .role-pill { margin:8px auto; }
    .code-label { position:absolute; width:1px; height:1px; clip-path:inset(50%); overflow:hidden; }
    .otp-entry { position:relative; margin:8px 0; }
    form:has(.otp-entry) .intro { margin-top:4px; }
    form:has(.otp-entry) .intro strong { font-weight:500; }
    form:has(.otp-entry) .remember-choice { margin:0 0 8px; }
    form:has(.otp-entry) .otp-entry { margin:4px 0; }
    .otp-actions { margin-top:16px; }
    .otp-actions .text-button { position:relative; line-height:20px; min-height:20px; padding:0; color:#a1a1aa; font-size:14px; }
    .otp-actions .text-button::after { content:""; position:absolute; inset:-10px 0; }
    .otp-actions .text-button.accent { color:var(--lf-accent); }
    .otp-entry input { position:absolute; z-index:1; inset:0; height:100%; opacity:0; cursor:text; }
    .otp-cells { display:grid; grid-template-columns:repeat(6,minmax(0,48px)); justify-content:center; gap:8px; }
    .otp-cells span { display:grid; place-items:center; height:56px; border:1px solid #2a2a2a; border-radius:12px; background:#161616; font-size:20px; font-weight:700; }
    .otp-entry:focus-within .current { border-color:var(--lf-accent); outline:2px solid color-mix(in srgb,var(--lf-accent) 35%,transparent); outline-offset:2px; }
    .login-install { grid-column:2; grid-row:2; justify-self:start; align-items:center; min-height:52px; padding:0 12px; }
    .login-install :global(.public-app-open) { padding:4px 0; border:0; background:transparent; color:var(--lf-muted); font-size:12px; }
    .guest-login-link { font-size:12px; }
    .login-topbar { padding-inline:8px; }
    .login-page:not(:has(.login-install)) .login-topbar { grid-column:1/-1; justify-self:center; }

  }
</style>
