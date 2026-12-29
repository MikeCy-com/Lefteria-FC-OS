<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import { tick, type Snippet } from 'svelte';
  import { ROLE_NAMES, TAB_NAMES, publicAppHref } from '../navigation.ts';
  import { FAN_MEMBER_CHANNELS, roleCanResumeTab, type FanMemberChannel, type GuestMatchReturn } from '../guest-navigation.ts';
  import type { MobileRole, MobileTab } from '../navigation.ts';
  import type { FanRegistrationForm, MobileIdentityOption, MobileLoginStep, RememberDays, UiAction } from './component-types.ts';
  import MobileIcon from './MobileIcon.svelte';
  import SignInPitch from '../../public/SignInPitch.svelte';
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
    playerSignIn?: Snippet;
    footVers?: boolean;
    onRequestOtp: (phone: string) => UiAction;
    onVerifyOtp: (code: string, rememberDays: RememberDays) => UiAction;
    onChooseRole: (role: MobileRole, rememberDays: RememberDays) => UiAction;
    onRegisterFan: (registration: FanRegistrationForm) => UiAction;
    onStepChange: (step: MobileLoginStep) => void;
  }

  let {
    footVers=false, playerSignIn, step = 'phone', phone = $bindable(''), rememberDays = $bindable<RememberDays>(null),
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
  const titles = {phone:'Σύνδεση με κινητό', otp:'Επιβεβαίωση κινητού', choose_role:'Επίλεξε ρόλο', fan_register:'Εγγραφή φιλάθλου'};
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
      {#if rememberDays !== null}
        <label for={`${id}-remember`}>Διάρκεια</label>
        <select id={`${id}-remember`} value={String(rememberDays)}
          onchange={(event) => selectRemember(event.currentTarget.value)} disabled={isBusy} data-testid="remember-days">
          <option value="30">30 ημέρες</option><option value="60">60 ημέρες</option><option value="90">90 ημέρες</option>
        </select>
      {/if}
    </div>
    <p>{rememberDays === null ? 'Σύνδεση για 24 ώρες.' : `Σύνδεση για ${rememberDays} ημέρες. Μόνο σε προσωπική συσκευή.`}</p>
  </div>
{/snippet}

<section class="lf-mobile-theme login-page" class:footvers={footVers} aria-busy={isBusy} data-testid="mobile-login">
  <header class="login-topbar">
    <a class="brand" href="/app" aria-label={footVers?'FootVers · Feed':'Λευτεριά FC · Αρχική εφαρμογής'}>
      {#if footVers}
        <picture>
          <source media="(max-width:839px)" srcset="/footvers/logo-512.png"/>
          <img src="/footvers/icon-192.png" alt="" width="44" height="44"/>
        </picture>
        <strong>FootVers</strong>
      {:else}
      <img src="/mobile/club-logo.png" alt="" width="34" height="40" />
      <span>ΛΕΥΤΕΡΙΑ FC</span>
      {/if}
    </a>
    <a class="guest-login-link" href={returnMatch ? publicAppHref('matches', { match: returnMatch.slug }) : '/app'} data-testid="continue-as-guest"><MobileIcon name="back" size={18} /> Συνέχεια ως επισκέπτης</a>
  </header>

  <main class="login-content">
    <aside class="login-welcome" class:footvers-welcome={footVers} aria-hidden="true">
      {#if footVers}
        <img src="/footvers/logo-512.png" width="512" height="512" alt=""/>
      {:else}
        <SignInPitch />
      {/if}
    </aside>
    <div class="login-form-panel">
      <h1 bind:this={heading} tabindex="-1">{footVers && step==='phone'?'Σύνδεση στο FootVers':titles[step]}</h1>
      {#if footVers && step==='phone'}
        {@render playerSignIn?.()}
      {/if}
      {#if matchUnavailable}<p class="return-intent" role="status">Η συμμετοχή σε αυτόν τον αγώνα δεν είναι διαθέσιμη. Μετά τη σύνδεση θα ανοίξει η αρχική του ρόλου σου.</p>{/if}
      {#if returnLabel && step !== 'choose_role'}
        <p class="return-intent" data-testid="login-intended-tab">Συνδέσου για πρόσβαση στη σελίδα <strong>{returnLabel}</strong>.</p>
      {/if}
      {#if step === 'phone'}
        <p class="intro">{footVers?'Ή συνδέσου ως φίλαθλος με SMS.':'Θα λάβεις έναν εξαψήφιο κωδικό με SMS.'}</p>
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
            <p class="hint" id={`${id}-phone-help`}>{footVers?'Γράψε τον αριθμό του προσωπικού σου κινητού.':'Χρησιμοποίησε το κινητό που δήλωσες στον σύλλογο.'}</p>
            {@render rememberChoice()}
            <button class="primary" type="submit" data-testid="request-otp-btn">
              {isBusy ? 'Αποστολή…' : 'Αποστολή κωδικού'}<MobileIcon name="arrow" size={18} />
            </button>
          </fieldset>
          {#if footVers}
            <div class="signup-prompt">
              <p>Πρώτη φορά στην εφαρμογή;</p>
              <button type="button" class="text-button accent" disabled={isBusy} onclick={() => changeStep('fan_register')} data-testid="fan-register-link" aria-label="Εγγράψου τώρα ως φίλαθλος">Εγγραφή φιλάθλου <MobileIcon name="arrow" size={17} /></button>
            </div>
          {/if}
        </form>
      {:else if footVers && step === 'fan_register'}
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
          {@const help = step==='phone'?'Χρειάζεσαι βοήθεια;':'Δεν έλαβες κωδικό;'}
          <div class="access-help"><strong>{help}</strong>
            <ContextHint label={help} context={step}>
              <span>{footVers && step==='phone'?'Δεν χρειάζεται να είσαι μέλος του συλλόγου. Αν έχεις λογαριασμό παίκτη, χρησιμοποίησε τη σύνδεση του συλλόγου.':step==='phone'?'Χρησιμοποίησε το κινητό που δήλωσες στον σύλλογο. Αν άλλαξες αριθμό, επικοινώνησε μαζί μας.':'Έλεγξε τον αριθμό σου και το σήμα του κινητού. Όταν λήξει η αντίστροφη μέτρηση, μπορείς να ζητήσεις νέο SMS.'}</span>
              <a href={publicAppHref('contact')}>Επικοινωνία με τον σύλλογο <MobileIcon name="arrow" size={16}/></a>
            </ContextHint>
          </div>
        {/key}
      {/if}
    </div>
  </main>

  {#if install}
    <footer class="login-install">{@render install()}</footer>
  {/if}
</section>

<style>
  .login-page {
    display:flex; flex-direction:column; min-height:100vh; min-height:100dvh;
    padding-bottom:env(safe-area-inset-bottom,0px);
  }
  .login-topbar {
    display:flex; justify-content:space-between; align-items:center; gap:8px;
    min-height:calc(68px + env(safe-area-inset-top,0px));
    padding:env(safe-area-inset-top,0px) max(16px,4vw,env(safe-area-inset-right,0px)) 0 max(16px,4vw,env(safe-area-inset-left,0px));
    border-bottom:1px solid var(--lf-line);
  }
  .brand, .guest-login-link {
    display:inline-flex; align-items:center; gap:8px; min-height:44px;
    color:var(--lf-text); text-decoration:none;
  }
  .brand { white-space:nowrap; font:800 clamp(18px,3vw,24px)/1 var(--lf-heading); }
  .brand img { object-fit:contain; width:44px; height:44px; }
  .brand picture { display:flex; }
  .guest-login-link { color:var(--lf-accent-bright); font-size:.875rem; font-weight:600; }
  .guest-login-link:hover, .text-button:hover:not(:disabled) { text-decoration:underline; }
  .login-content {
    display:grid; grid-template-columns:minmax(0,1fr) minmax(0,1.05fr);
    width:min(100%,65rem); margin:auto; padding:clamp(20px,4vw,48px) 24px;
  }
  .login-welcome {
    display:block; position:relative; min-height:440px; overflow:hidden;
    border:1px solid var(--lf-line); border-right:0; border-radius:12px 0 0 12px;
  }
  .footvers-welcome { background:black; }
  .footvers-welcome img { position:absolute; inset:0; margin:auto; width:86%; height:86%; object-fit:contain; }
  .login-form-panel {
    display:grid; align-content:center; min-width:0; padding:clamp(24px,3.5vw,44px);
    border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent);
    background:var(--lf-surface); border-radius:0 12px 12px 0; overflow-wrap:anywhere;
  }
  .login-form-panel h1 { margin:0 0 .4rem; font:750 var(--lf-workspace-title)/1.13 var(--lf-heading); }
  .login-form-panel h1:focus-visible { outline:0; border-inline-start:3px solid var(--lf-accent); padding-inline-start:.5rem; }
  .intro, .return-intent { margin:0 0 15px; color:var(--lf-muted); }
  .intro strong, .return-intent strong { color:var(--lf-text); }
  fieldset { display:grid; gap:6px; min-width:0; margin:0; padding:0; border:0; }
  label { display:block; margin-top:8px; font-size:.9rem; font-weight:600; }
  input, select {
    width:100%; min-width:0; min-height:46px; padding:10px 12px;
    border:1px solid #625f58; border-radius:8px; background:var(--lf-bg);
    color:var(--lf-text); font-size:1rem;
  }
  input::placeholder { color:var(--lf-muted); }
  .phone-field { position:relative; }
  .phone-field :global(svg) { position:absolute; top:50%; transform:translateY(-50%); left:13px; color:var(--lf-muted); pointer-events:none; }
  .phone-field input { padding-left:42px; }
  .hint, .remember-choice p, .otp-actions > span { margin:0; color:var(--lf-muted); font-size:.8125rem; }
  .remember-choice { display:grid; gap:2px; margin:3px 0; }
  .remember-toggle, .remember-duration { display:flex; align-items:center; gap:10px; min-height:44px; }
  .remember-choice label { margin:0; font-weight:500; cursor:pointer; }
  .remember-toggle input { flex:none; width:18px; min-height:0; height:18px; padding:0; margin:0; accent-color:var(--lf-accent); }
  .remember-duration[hidden] {display:none}
  .remember-duration select { min-height:44px; padding-block:6px; }
  .remember-duration { margin-bottom:6px; }
  .primary, .identity-option {
    display:flex; align-items:center; justify-content:space-between; gap:10px;
    min-height:48px; width:100%; padding:10px 16px; border:1px solid transparent;
    border-radius:8px; background:var(--lf-accent); color:var(--lf-on-accent);
    font-weight:700; cursor:pointer; text-align:start;
  }
  .primary { margin-top:12px; }
  .primary:hover:not(:disabled) { background:var(--lf-accent-bright); }
  .text-button {
    display:inline-flex; align-items:center; justify-content:center; gap:6px; min-height:44px;
    padding:7px 0; border:0; background:transparent; color:var(--lf-text); cursor:pointer;
  }
  .text-button.accent { color:var(--lf-accent-bright); font-weight:600; }
  .signup-prompt { margin-top:20px; padding-top:16px; border-top:1px solid var(--lf-line); text-align:center; }
  .signup-prompt p { margin:0; color:var(--lf-muted); font-size:.875rem; }
  .error { margin:0 0 16px; padding:10px 12px; border:1px solid #c26660; border-radius:8px; background:#44252a; color:#ffe4e1; }
  .role-pill { display:block; width:fit-content; padding:4px 11px; border-radius:18px; background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-size:.875rem; }
  .otp-entry { position:relative; margin:4px 0; }
  .otp-entry input { position:absolute; z-index:1; inset:0; height:100%; opacity:0; cursor:text; }
  .otp-cells { display:grid; grid-template-columns:repeat(6,minmax(0,1fr)); gap:clamp(5px,1vw,10px); }
  .otp-cells span { display:grid; place-items:center; min-height:52px; border:1px solid #625f58; border-radius:8px; background:var(--lf-bg); font-size:1.25rem; font-weight:700; }
  .otp-entry:focus-within .current { border-color:var(--lf-accent); outline:2px solid var(--lf-accent); outline-offset:2px; }
  .otp-actions { display:flex; align-items:center; justify-content:space-between; gap:0 10px; flex-wrap:wrap; margin-top:10px; font-size:.875rem; }
  .back { margin-top:8px; width:100%; }
  .identity-options { display:grid; gap:8px; margin-top:14px; }
  .identity-option { background:var(--lf-bg); color:var(--lf-accent-bright); border-color:var(--lf-line); }
  .access-help {display:flex;align-items:center;gap:6px;margin-top:8px;border-top:1px solid var(--lf-line);font-size:14px}
  .access-help a{display:inline-flex;min-height:44px;gap:8px;align-items:center;color:var(--lf-accent-bright);text-underline-offset:3px}
  .identity-option:hover:not(:disabled) { border-color:var(--lf-accent); }
  .identity-option span { display:grid; min-width:0; gap:3px; }
  .identity-option strong { font-weight:600; }
  .identity-option small { color:var(--lf-muted); font-weight:400; }
  .identity-option .intent-role-hint { color:var(--lf-accent-bright); }
  .login-install { display:flex; justify-content:center; padding:8px 14px 16px; }
  .login-install :global(.public-app-open) {
    display:inline-flex; align-items:center; gap:9px; min-height:44px; padding:8px 12px;
    border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-surface);
    color:var(--lf-text); text-align:start; text-decoration:none;
  }
  .login-install :global(.public-app-open:hover) { border-color:var(--lf-brand-edge); }
  @media(forced-colors:active){
    .otp-cells{display:none}
    .otp-entry input{position:static;opacity:1;font-size:20px}
  }
  @media(max-width:839px) {
    .brand picture img { width:64px; height:64px; }
    .brand strong { display:none; }
    .login-content { grid-template-columns:minmax(0,1fr); width:min(100%,30rem); padding:22px max(16px,env(safe-area-inset-right,0px)) 18px max(16px,env(safe-area-inset-left,0px)); }
    .login-welcome { display:none; }
    .login-form-panel { border-radius:12px; padding:clamp(16px,5vw,26px); }
  }
  @media(max-width:390px) {
    .brand span { display:none; }
    .login-content { padding:18px max(20px,env(safe-area-inset-right,0px)) 10px max(20px,env(safe-area-inset-left,0px)); }
    .login-form-panel { padding:0; border:0; background:none; }
    .login-form-panel input:not([type='checkbox']), .login-form-panel select, .otp-cells span { background:var(--lf-surface); }
  }
</style>
