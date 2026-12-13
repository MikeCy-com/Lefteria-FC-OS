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
  let heading = $state<HTMLHeadingElement>();
  const titles = {phone:'Σύνδεση στην εφαρμογή', otp:'Κωδικός SMS', choose_role:'Επίλεξε ρόλο', fan_register:'Εγγραφή φιλάθλου'};
  const isBusy = $derived(busy || submitting);
  const returnLabel = $derived(returnMatch?.label ?? (returnChannel ? FAN_MEMBER_CHANNELS[returnChannel] : returnTab && returnTab !== 'home' ? TAB_NAMES[returnTab] : null));

  $effect(() => {
    const current = step;
    if (isBusy || focusedStep === current) return;
    void tick().then(() => {
      if (current !== step || isBusy || focusedStep === current) return;
      const target = current === 'phone' ? phoneInput : current === 'otp' ? otpInput :
        heading;
      if (target) {
        target.focus({preventScroll:true});
        const bounds=target.getBoundingClientRect();
        if(bounds.top<0 || bounds.bottom>(window.visualViewport?.height??window.innerHeight))
          target.scrollIntoView({block:'center'});
        focusedStep = current;
      }
    });
  });

  $effect(() => {
    if (step === 'otp' && error && !isBusy) {
      otpInput?.focus();
      otpInput?.select();
    }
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
    <div class="remember-duration" hidden={rememberDays===null}>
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
    <aside class="login-welcome app-hero has-photo">
      <img src="/mobile/club-logo.png" alt="" width="120" height="120" />
      <h2>ΛΕΥΤΕΡΙΑ FC</h2>
      <p>Μία ομάδα. Ένα όνειρο.</p>
    </aside>
    <div class="login-form-panel app-surface">
      <h1 bind:this={heading} tabindex="-1">{titles[step]}</h1>
      {#if matchUnavailable}<p class="return-intent" role="status">Η συμμετοχή σε αυτόν τον αγώνα δεν είναι διαθέσιμη. Μετά τη σύνδεση θα ανοίξει η αρχική του ρόλου σου.</p>{/if}
      {#if returnLabel && step !== 'choose_role'}
        <p class="return-intent" data-testid="login-intended-tab">Συνδέσου για πρόσβαση στη σελίδα <strong>{returnLabel}</strong>.</p>
      {/if}
      {#if step === 'phone'}
        <p class="intro phone-explanation">Θα λάβεις έναν εξαψήφιο κωδικό με SMS.</p>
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
            <p>Θέλεις λογαριασμό φιλάθλου;</p>
            <button type="button" class="text-button accent" disabled={isBusy} onclick={() => changeStep('fan_register')} data-testid="fan-register-link" aria-label="Εγγράψου τώρα ως φίλαθλος">Εγγράψου τώρα →</button>
          </div>
        </form>
      {:else if step === 'fan_register'}
        <form onsubmit={(event) => { event.preventDefault(); void run(() => onRegisterFan({ firstName: firstName.trim(), lastName: lastName.trim(), phone: phone.trim(), birthday })); }} data-testid="fan-register-step">
          <p class="intro">Για νέα, αγώνες και προβλέψεις. Θα επιβεβαιώσεις το τηλέφωνό σου με SMS.</p>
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
          <p class="intro">Στείλαμε τον κωδικό στο <strong>{phone}</strong>.</p>
          {#if detectedRole}<span class="role-pill">{ROLE_NAMES[detectedRole]}</span>{/if}
          <fieldset disabled={isBusy}>
            <label class="code-label" for={`${id}-code`}>Εξαψήφιος κωδικός SMS</label>
            <div class="otp-entry">
            <input bind:this={otpInput} id={`${id}-code`} class="otp-code" type="text" inputmode="numeric" autocomplete="one-time-code"
              value={code} oninput={(event) => { code = event.currentTarget.value.replace(/[^0-9]/g, '').slice(0, 6); event.currentTarget.value = code; }}
              pattern={'[0-9]{6}'} minlength="6" maxlength="6" required data-testid="otp-input" />
            <div class="otp-cells" aria-hidden="true">
              {#each Array(6) as _, i}<span class:current={i === Math.min(code.length, 5)}>{code[i] ?? ''}</span>{/each}
            </div>
            </div>
            {@render rememberChoice()}
            <button class="primary verify-code" class:ready={code.length === 6} type="submit" disabled={code.length !== 6} data-testid="verify-otp-btn">{isBusy ? 'Επαλήθευση…' : 'Σύνδεση'}<MobileIcon name="arrow" size={20} /></button>
          </fieldset>
          <div class="otp-actions">
            <button type="button" class="text-button" disabled={isBusy} onclick={() => changeStep('phone')} data-testid="back-to-phone">Αλλαγή αριθμού</button>
            {#if resendSeconds > 0}<span role="timer">Επανάληψη σε {resendSeconds} δευτ.</span>
            {:else}<button type="button" class="text-button accent" disabled={isBusy} onclick={() => { code = ''; void run(() => onRequestOtp(phone.trim())); }} data-testid="resend-otp">Αποστολή ξανά</button>{/if}
          </div>
        </form>
      {:else}
        <div data-testid="choose-role-step">
          {#if !returnLabel}<p class="intro">Με ποιον ρόλο θέλεις να συνεχίσεις;</p>{/if}
          {#if returnLabel}
            <p class="return-intent" data-testid="role-return-intent">Για να ανοίξεις τη σελίδα <strong>{returnLabel}</strong>, επίλεξε έναν ρόλο με πρόσβαση.</p>
          {/if}
          <div class="identity-options">
            {#each identities as identity (identity.role)}
              {@const resumes = returnMatch || returnChannel ? identity.role === 'fan' : roleCanResumeTab(returnTab, identity.role)}
              <button class="identity-option" class:preferred={!!returnLabel && resumes} type="button" disabled={isBusy} onclick={() => void run(() => onChooseRole(identity.role, rememberDays))} data-testid={`choose-role-${identity.role}`}>
                <span><strong>{ROLE_NAMES[identity.role]}</strong><small>{identity.name}</small>
                  {#if returnLabel}<small class="intent-role-hint" data-testid={`role-intent-${identity.role}`}>{resumes ? 'Πρόσβαση στη ζητούμενη σελίδα' : 'Μετάβαση στην αρχική του ρόλου'}</small>{/if}
                </span><MobileIcon name="arrow" size={19} />
              </button>
            {/each}
          </div>
          {@render rememberChoice()}
          <button type="button" class="text-button back" disabled={isBusy} onclick={() => changeStep('otp')} data-testid="choose-role-back"><MobileIcon name="back" size={17} />Πίσω</button>
        </div>
      {/if}
      {#if step==='phone' || step==='otp'}
        {#key step}
          <details class="access-help">
            <summary>{step==='phone'?'Χρειάζεσαι βοήθεια;':'Δεν έλαβες κωδικό;'}</summary>
            <p>{step==='phone'?'Χρησιμοποίησε το κινητό που δήλωσες στον σύλλογο. Αν άλλαξες αριθμό, επικοινώνησε μαζί μας.':'Έλεγξε τον αριθμό σου και το σήμα του κινητού. Όταν λήξει η αντίστροφη μέτρηση, μπορείς να ζητήσεις νέο SMS.'}</p>
            <a href={publicAppHref('contact')}>Επικοινωνία με τον σύλλογο <MobileIcon name="arrow" size={16}/></a>
          </details>
        {/key}
      {/if}
    </div>
  </main>

  {#if install}
    <footer class="login-install">{@render install()}</footer>
  {/if}
</section>

<style>
  .phone-brand { display:none; }
  .remember-toggle, .remember-duration { display:flex; align-items:center; gap:12px; }
  .remember-toggle input {padding:0;width:18px; min-height:0; height:18px; flex:none; margin:0; accent-color:var(--lf-accent); }
  .remember-duration[hidden] {display:none}
  .remember-duration select { min-height:44px; }
  .remember-toggle {min-height:44px;cursor:pointer;margin:0}
  .remember-choice {border-block:1px solid var(--lf-line);padding-block:3px 9px}
  .remember-choice .remember-duration label {margin:0}
  .access-help {margin-top:8px;border-top:1px solid var(--lf-line);font-size:14px}
  .access-help summary,.access-help a{min-height:44px;align-content:center;cursor:pointer}
  .access-help summary{font-weight:600}
  .access-help p{margin:0}
  .access-help a{display:inline-flex;gap:8px;align-items:center;color:var(--lf-accent-bright);text-underline-offset:3px}
  .return-intent {padding:8px 12px;border-left:3px solid var(--lf-accent);background:var(--lf-accent-wash);font-size:14px}
  .login-form-panel .return-intent{color:var(--lf-accent-bright)}
  .login-form-panel h1:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  .login-form-panel h1::before {content:'';display:inline-block;width:.18em;height:.8em;margin-inline-end:.4em;transform:skewX(-18deg);background:var(--lf-accent)}
  .identity-option.preferred{background:var(--lf-accent-wash);border-color:var(--lf-accent)}
  .identity-option strong{font-size:20px}
  .identity-option small{font-size:14px}
  .identity-option :global(svg){flex:none}
  .login-form-panel .primary:disabled{background:var(--lf-elevated);color:var(--lf-muted);opacity:1;border:1px solid var(--lf-line);cursor:default}
  .login-page { display:flex; flex-direction:column; min-height:100dvh; padding-bottom:env(safe-area-inset-bottom,0px); }
  .login-topbar { display:flex; justify-content:space-between; align-items:center; gap:12px; min-height:calc(68px + env(safe-area-inset-top,0px)); padding:env(safe-area-inset-top,0px) clamp(14px,4vw,48px) 0; border-bottom:1px solid var(--lf-line); box-shadow:inset 0 2px var(--lf-accent); }
  .brand, .guest-login-link { display:inline-flex; align-items:center; gap:8px; min-height:44px; color:var(--lf-text); text-decoration:none; }
  .brand { white-space:nowrap; font:800 clamp(18px,4vw,26px)/1 var(--lf-heading); }
  .brand img { object-fit:contain; }
  .guest-login-link { color:var(--lf-accent-bright); font-size:clamp(12px,2.7vw,15px); font-weight:700; }
  .guest-login-link :global(svg) { flex-shrink:0; }
  .guest-login-link:hover { text-decoration:underline; }
  .login-content { display:grid; align-items:start; gap:0; width:min(100%,1120px); margin:auto; padding:clamp(13px,4vw,42px); }
  .login-content .login-welcome.app-hero {min-height:100%;align-content:center;justify-items:center;text-align:center;border:1px solid var(--lf-line);border-bottom:4px solid var(--lf-accent);background:linear-gradient(112deg,transparent 71%,#ffb92722 71% 75%,transparent 75% 78%,#ffb92710 78% 86%,transparent 86%),linear-gradient(#080808ef,#080808d6 45%,#0808087a),url('/club/harbour.svg') center/cover}
  .login-welcome img{width:148px;height:148px}
  .login-welcome p{font:700 19px var(--lf-heading);letter-spacing:.08em;text-transform:uppercase;color:var(--lf-gold-light)}
  .login-welcome h2 { margin:18px 0 12px; font-size:clamp(2rem,4vw,3rem); line-height:1.05; }
  .login-welcome p:last-child { margin-bottom:0; }
  .login-form-panel { padding:clamp(20px,4vw,45px); border-top:3px solid var(--lf-accent); background:var(--lf-surface); }
  .login-form-panel h1 { font-size:clamp(1.75rem,2.4vw,2.25rem); line-height:1.12; overflow-wrap:anywhere; }
  .intro, .return-intent { margin:0 0 16px; }
  .intro strong, .return-intent strong { color:var(--lf-text); }
  fieldset { display:grid; gap:5px; min-width:0; margin:0; padding:0; border:0; }
  label { display:block; margin-top:9px; color:var(--lf-text); font-size:14px; font-weight:600; }
  input, select { width:100%; min-height:48px; padding:10px 12px; border:1px solid var(--lf-brand-edge); border-radius:var(--lf-radius); background:var(--lf-bg); color:var(--lf-text); font-size:16px; }
  input::placeholder { color:var(--lf-muted); }
  .phone-field { position:relative; }
  .phone-field :global(svg) { position:absolute; top:15px; left:12px; color:var(--lf-muted); pointer-events:none; }
  .phone-field input { padding-left:41px; }
  .hint, .remember-choice p { margin:3px 0 0; font-size:13px; }
  .remember-choice { display:grid; gap:5px; margin:7px 0 3px; }
  .primary, .identity-option { display:flex; align-items:center; justify-content:space-between; gap:10px; min-height:48px; padding:9px 13px; border:1px solid transparent; border-radius:var(--lf-radius); background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; cursor:pointer; }
  .primary { width:100%; margin-top:12px; }
  .primary:hover:not(:disabled) { background:var(--lf-accent-bright); }
  .text-button { display:inline-flex; align-items:center; gap:6px; min-height:44px; padding:7px 0; border:0; background:transparent; color:var(--lf-text); text-align:start; cursor:pointer; }
  .text-button.accent { color:var(--lf-accent-bright); font-weight:700; }
  .text-button:hover:not(:disabled) { text-decoration:underline; }
  .signup-prompt { display:flex; flex-wrap:wrap; align-items:center; gap:0 10px; margin-top:18px; padding-top:9px; border-top:1px solid var(--lf-line); }
  .signup-prompt p { margin:0; font-size:14px; }
  .error { margin:0 0 16px; padding:10px 12px; border:1px solid #c26660; border-radius:var(--lf-radius); background:#44252a; color:#ffe4e1; overflow-wrap:anywhere; }
  .role-pill { display:block; width:fit-content; padding:4px 11px; border-radius:18px; background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-family:var(--lf-heading); font-size:13px; font-weight:600; }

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
  .login-install :global(.public-app-open) { display:inline-flex; align-items:center; gap:9px; min-height:44px; padding:9px 12px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-text); text-align:start; text-decoration:none; }
  .login-install :global(.public-app-open:hover) { border-color:var(--lf-brand-edge); }
  @media(min-width:840px) { .login-content { grid-template-columns:minmax(0,1.05fr) minmax(0,1fr); } }
  .otp-entry { position:relative; margin:4px 0; }
  .otp-entry input {position:absolute;z-index:1;inset:0;height:100%;opacity:0;cursor:text}
  .otp-cells {display:grid;grid-template-columns:repeat(6,minmax(0,1fr));gap:clamp(4px,1vw,8px)}
  .otp-cells span {display:grid;place-items:center;height:54px;border:1px solid var(--lf-line);background:var(--lf-bg);font-size:22px;font-weight:700}
  .otp-entry:focus-within .current {border-color:var(--lf-accent);outline:2px solid color-mix(in srgb,var(--lf-accent) 35%,transparent);outline-offset:2px}
  @media(forced-colors:active){
    .otp-cells{display:none}
    .otp-entry input{position:static;opacity:1;font-size:20px}
  }
  @media(max-width:839px) {
    .login-page {min-height:100svh;display:grid;grid-template-columns:auto auto;grid-template-rows:1fr auto;justify-content:center;min-width:0;background:#080808;border-top:3px solid var(--lf-accent)}
    .login-topbar {grid-row:2;grid-column:1;justify-self:end;min-height:48px;box-shadow:none;padding:0 6px;border:0}
    .login-topbar .brand,.login-content .login-welcome.app-hero{display:none}
    .login-content{grid-column:1/-1;width:min(100vw,480px);padding:calc(16px + env(safe-area-inset-top,0px)) clamp(15px,4vw,25px) 16px}
    .phone-brand{display:flex;align-items:center;justify-content:center;gap:10px;margin-bottom:16px}
    .phone-brand a,.phone-brand img{display:block;width:60px;height:60px;object-fit:contain}
    .phone-brand p{margin:0;font:700 25px/1.1 var(--lf-heading);letter-spacing:.04em}
    .phone-brand span{display:none}
    .login-content:has(.phone-step) .phone-brand{display:grid;justify-items:center;gap:2px}
    .login-content:has(.phone-step) .phone-brand :is(a,img){width:86px;height:86px}
    .login-content:has(.phone-step) .phone-brand span{display:block;font:600 13px var(--lf-heading);letter-spacing:.12em;text-transform:uppercase;color:var(--lf-accent)}
    .login-form-panel.app-surface{padding:clamp(14px,4vw,22px);border-top:2px solid var(--lf-accent)}
    .login-form-panel h1{font-size:24px;margin:0 0 8px}
    .intro,.return-intent{font-size:14px;line-height:1.45;margin-bottom:10px}
    label{margin-top:5px}
    .primary{margin-top:7px;min-height:48px}
    .signup-prompt{margin-top:12px;padding-top:10px;justify-content:space-between}
    .remember-choice{gap:4px}
    .remember-choice p,.hint{line-height:1.35}
    .remember-toggle input{width:20px;height:20px;padding:0}
    .identity-options{margin:10px 0 14px}
    .otp-actions{margin-top:4px}
    .login-install{grid-column:2;grid-row:2;justify-self:start;align-items:center;padding:0 6px}
    .login-install :global(.public-app-open){padding:4px 0;background:none;color:var(--lf-text);border:0;font-size:13px}
    .guest-login-link{font-size:13px}
    .login-page:not(:has(.login-install)) .login-topbar{grid-column:1/-1;justify-self:center}
  }
</style>
