<script lang="ts">
  import ConsentFrame from '../../../lib/mobile/footvers/ConsentFrame.svelte';
  import { FOOTVERS_CONTEXT, type FootVersClient } from '../../../lib/mobile/footvers/client';
  import { beginHandoff, footVersDestination, returnToConsent } from '../../../lib/mobile/footvers/handoff';
  import { getContext, onMount } from 'svelte';
  import { goto, replaceState } from '$app/navigation';
  import { page } from '$app/state';
  import { mobileAfterLogin, readMobileTab, readFanMemberChannel, type GuestMatchReturn } from '../../../lib/mobile/guest-navigation.ts';
  import { browser } from '$app/env';
  import {fanSocialId} from '../../../lib/mobile/fan-social.ts';
  import {sharedPostHref} from '../../../lib/mobile/fan-social-text.ts';
  import MobileLogin from '../../../lib/mobile/components/MobileLogin.svelte';
  import AppInstallButton from '../../../lib/public/AppInstallButton.svelte';
  import { MOBILE_AUTH_CONTEXT, type MobileAuthController } from '../../../lib/mobile/controller.ts';
  import type { RememberDays } from '../../../lib/mobile/components/component-types.ts';

  let { data }: { data: { matchReturn: GuestMatchReturn | null; matchUnavailable: boolean } } = $props();
  const controller = getContext<MobileAuthController>(MOBILE_AUTH_CONTEXT);
  const footVers = getContext<FootVersClient|null>(FOOTVERS_CONTEXT);
  let starting = $state(false), startFailed = $state(false);
  async function connectPlayer(){
    if (!footVers || starting || $controller.busy || $controller.restoreDeferred || $controller.status!=='anonymous') return;
    starting=true; startFailed=false;
    try { await beginHandoff(footVers,new URLSearchParams(page.url.search)); }
    catch { starting=false; startFailed=true; }
  }
  const existingFan = $derived(footVers && page.url.searchParams.get('via')==='player' &&
    $controller.status==='authenticated' && $controller.user);
  async function replaceFan(){
    if (existingFan && await controller.logout()) await connectPlayer();
  }
  let phone = $state('');
  let rememberDays = $state<RememberDays>(null);
  const confirmedPhone = $derived($controller.phone);
  const resendAt = $derived($controller.step === 'otp' ? $controller.resendAvailableAt : 0);
  let resendSeconds = $state(0);
  const returnTab = $derived(page.url.searchParams.has('return_match') && !data.matchReturn
    ? null : readMobileTab(page.url.searchParams.get('return_tab')));
  const returnChannel = $derived(footVers && returnTab === 'home' ? readFanMemberChannel(page.url.searchParams.get('return_channel')) : null);
  $effect(() => {
    if (browser && $controller.status === 'authenticated' && $controller.user){
      if (existingFan) return;
      const params=new URLSearchParams(page.url.search),reference=params.get('return_share');
      const consent = !footVers && returnToConsent(params);
      if (consent) { void goto(consent,{replace:true}); return; }
      if (footVers && params.has('fv_view')) {
        void goto(footVersDestination(params),{replace:true});
        return;
      }
      const shared=footVers && params.size===2&&returnTab==='home'&&fanSocialId(reference)&&
        $controller.user.role==='fan'&&$controller.user.current_role_available?sharedPostHref(reference):null;
      void goto(shared??mobileAfterLogin(returnTab, $controller.user.role, $controller.user.current_role_available, returnChannel, data.matchReturn), { replace: true, refreshAll: !!data.matchReturn });
    }
  });
  $effect(() => { if (confirmedPhone) phone = confirmedPhone; });
  onMount(() => {
    // Guest fallback kept a saved account. Recheck it without guest fallback
    // before allowing either SMS or a player handoff to replace it.
    if (footVers && $controller.restoreDeferred && $controller.step==='phone') void controller.bootstrap();
  });
  let intentHandled = $state(false);
  $effect(() => {
    // The layout can remount this page during bootstrap. Consume the intent
    // only after the current check settles, including a synchronous empty vault.
    if (intentHandled || $controller.busy || $controller.restoreDeferred ||
        $controller.status==='initializing' || $controller.status==='unavailable') return;
    intentHandled=true;
    if ($controller.status!=='anonymous') return;
    if (footVers && page.url.searchParams.get('via')==='player') {
      void connectPlayer();
      return;
    }
    // Public website registration links now land on the one OS handoff.
    // Keep consent returns and explicit sign-in on their existing paths.
    if (!footVers && page.url.searchParams.size===1 && page.url.searchParams.get('mode')==='register') {
      void goto('/app?mode=register',{replace:true});
      return;
    }
    // This public link may choose the first form only. Verification and role
    // selection always remain with the existing authentication controller.
    if (footVers && $controller.step === 'phone' &&
        page.url.searchParams.get('mode') === 'register') {
      controller.changeStep('fan_register');
      const url = new URL(page.url.href);
      url.searchParams.delete('mode');
      replaceState(url, page.state);
    }
  });
  $effect.pre(() => {
    const deadline = resendAt;
    let timer: ReturnType<typeof setTimeout>;
    function syncCountdown() {
      const remaining = Math.max(0, deadline - Date.now());
      resendSeconds = Math.ceil(remaining / 1000);
      // Recompute from the deadline after any delay, including a backgrounded tab.
      if (remaining > 0) timer = setTimeout(syncCountdown, remaining % 1000 || 1000);
    }
    syncCountdown();
    return () => clearTimeout(timer);
  });
</script>

<svelte:window onpageshow={(event)=>{ if (event.persisted) starting=false; }}/>
<svelte:head><title>{$controller.step === 'fan_register' ? 'Εγγραφή φιλάθλου' : 'Σύνδεση'} | {footVers?'FootVers':'ΛΕΥΤΕΡΙΑ FC'}</title><meta name="robots" content="noindex" /></svelte:head>

{#if existingFan}
  <ConsentFrame>
    <h1>Υπάρχει ενεργή σύνδεση στο FootVers</h1>
    <p>Συνέχισε μόνο αν αυτό είναι το δικό σου προφίλ.</p>
    {#if $controller.error}<p role="alert">{$controller.error}</p>{/if}
    <button class="continue" disabled={$controller.busy} onclick={()=>void goto('/app',{replace:true})}>Συνέχεια ως {existingFan.name}</button>
    <button disabled={$controller.busy} onclick={()=>void replaceFan()}>Αποσύνδεση και σύνδεση παίκτη</button>
  </ConsentFrame>
{:else if $controller.status === 'anonymous' && !$controller.restoreDeferred}
  <MobileLogin footVers={!!footVers} step={$controller.step} bind:phone bind:rememberDays identities={$controller.identities}
    detectedRole={$controller.detectedRole} busy={$controller.busy || starting} error={$controller.error} {resendSeconds} {returnTab} {returnChannel} returnMatch={data.matchReturn} matchUnavailable={data.matchUnavailable}
    onRequestOtp={async (value) => { await controller.requestOtp(value); }}
    onVerifyOtp={async (code, selection) => { await controller.verifyOtp(code, selection); }}
    onChooseRole={async (role, selection) => { await controller.chooseRole(role, selection); }}
    onRegisterFan={async (registration) => { if (footVers) await controller.registerFan(registration); }}
    onStepChange={(step) => controller.changeStep(step)}>
    {#snippet playerSignIn()}
      {#if footVers}
        <button type="button" class="player-login" disabled={starting||$controller.busy} onclick={()=>void connectPlayer()}>
          <img src="/os/crest-192.png?v=0204ff8f" width="32" height="32" alt=""/>
          {starting?'Άνοιγμα σύνδεσης…':'Συνέχεια με '+footVers.club_name}
        </button>
        {#if startFailed}<p role="alert">Δεν ήταν δυνατή η σύνδεση παίκτη. Επίτρεψε την αποθήκευση σε αυτή την καρτέλα ή συνδέσου με SMS.</p>{/if}
      {/if}
    {/snippet}
    {#snippet install()}<div data-testid="mobile-login-os-install"><AppInstallButton footVers={!!footVers} compact /></div>{/snippet}
  </MobileLogin>
{:else}
  <main class="lf-mobile-theme login-status">
    {#if $controller.status === 'unavailable'}
      <section class="recovery app-surface" aria-labelledby="access-unavailable">
        <img src={footVers?'/footvers/logo-512.png':'/mobile/club-logo.png'} alt={footVers?'FootVers':'ΛΕΥΤΕΡΙΑ FC'} width={footVers?128:84} height={footVers?128:84}/>
        <h1 id="access-unavailable">Έλεγχος σύνδεσης</h1>
        <p role="alert">{$controller.error}</p>
        <button type="button" class="retry" disabled={$controller.busy} onclick={() => void controller.bootstrap()}>Δοκιμή ξανά</button>
        <button type="button" disabled={$controller.busy} onclick={() => controller.logout()}>Νέα σύνδεση</button>
      </section>
    {:else}<p role="status">Έλεγχος σύνδεσης…</p>{/if}
  </main>
{/if}

<style>
  .player-login{display:flex;justify-content:center;align-items:center;gap:.75rem;margin-block:1rem;
    color:var(--lf-text);background:var(--lf-bg);border-color:var(--lf-brand-edge);font-weight:600}
  .login-status { display:grid; align-content:center; justify-items:center; gap:12px; min-height:100dvh; padding:24px; }
  .login-status .recovery{display:grid;gap:12px;justify-items:center;width:min(100%,400px);text-align:center;border-top:3px solid var(--lf-accent)}
  .recovery h1{font:700 26px/1.2 var(--lf-heading)}
  .recovery p{margin:0 0 10px}
  .recovery .retry{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
  button { width:100%; min-height:48px; padding:9px 14px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-text); cursor:pointer; }
  button:hover:not(:disabled) { background:var(--lf-elevated); color:var(--lf-accent); border-color:var(--lf-brand-edge); }
</style>
