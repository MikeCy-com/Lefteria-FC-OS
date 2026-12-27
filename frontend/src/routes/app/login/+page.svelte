<script lang="ts">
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
  let phone = $state('');
  let rememberDays = $state<RememberDays>(null);
  const confirmedPhone = $derived($controller.phone);
  const resendAt = $derived($controller.step === 'otp' ? $controller.resendAvailableAt : 0);
  let resendSeconds = $state(0);
  const returnTab = $derived(page.url.searchParams.has('return_match') && !data.matchReturn
    ? null : readMobileTab(page.url.searchParams.get('return_tab')));
  const returnChannel = $derived(returnTab === 'home' ? readFanMemberChannel(page.url.searchParams.get('return_channel')) : null);
  $effect(() => {
    if (browser && $controller.status === 'authenticated' && $controller.user){
      const params=page.url.searchParams,reference=params.get('return_share');
      const shared=params.size===2&&returnTab==='home'&&fanSocialId(reference)&&
        $controller.user.role==='fan'&&$controller.user.current_role_available?sharedPostHref(reference):null;
      void goto(shared??mobileAfterLogin(returnTab, $controller.user.role, $controller.user.current_role_available, returnChannel, data.matchReturn), { replace: true, refreshAll: !!data.matchReturn });
    }
  });
  $effect(() => { if (confirmedPhone) phone = confirmedPhone; });
  onMount(() => {
    // This public link may choose the first form only. Verification and role
    // selection always remain with the existing authentication controller.
    if ($controller.status === 'anonymous' && $controller.step === 'phone' &&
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

<svelte:head><title>{$controller.step === 'fan_register' ? 'Εγγραφή φιλάθλου' : 'Σύνδεση'} | Λευτεριά FC</title><meta name="robots" content="noindex" /></svelte:head>

{#if $controller.status === 'anonymous'}
  <MobileLogin step={$controller.step} bind:phone bind:rememberDays identities={$controller.identities}
    detectedRole={$controller.detectedRole} busy={$controller.busy} error={$controller.error} {resendSeconds} {returnTab} {returnChannel} returnMatch={data.matchReturn} matchUnavailable={data.matchUnavailable}
    onRequestOtp={async (value) => { await controller.requestOtp(value); }}
    onVerifyOtp={async (code, selection) => { await controller.verifyOtp(code, selection); }}
    onChooseRole={async (role, selection) => { await controller.chooseRole(role, selection); }}
    onRegisterFan={async (registration) => { await controller.registerFan(registration); }}
    onStepChange={(step) => controller.changeStep(step)}>
    {#snippet install()}<div data-testid="mobile-login-os-install"><AppInstallButton compact /></div>{/snippet}
  </MobileLogin>
{:else}
  <main class="lf-mobile-theme login-status">
    {#if $controller.status === 'unavailable'}
      <section class="recovery app-surface" aria-labelledby="access-unavailable">
        <img src="/mobile/club-logo.png" alt="Λευτεριά FC" width="84" height="84"/>
        <h1 id="access-unavailable">Έλεγχος σύνδεσης</h1>
        <p role="alert">{$controller.error}</p>
        <button type="button" class="retry" disabled={$controller.busy} onclick={() => void controller.bootstrap()}>Δοκιμή ξανά</button>
        <button type="button" disabled={$controller.busy} onclick={() => controller.logout()}>Νέα σύνδεση</button>
      </section>
    {:else}<p role="status">Έλεγχος σύνδεσης…</p>{/if}
  </main>
{/if}

<style>
  .login-status { display:grid; align-content:center; justify-items:center; gap:12px; min-height:100dvh; padding:24px; }
  .login-status .recovery{display:grid;gap:12px;justify-items:center;width:min(100%,400px);text-align:center;border-top:3px solid var(--lf-accent)}
  .recovery h1{font:700 26px/1.2 var(--lf-heading)}
  .recovery p{margin:0 0 10px}
  .recovery .retry{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
  button { width:100%; min-height:48px; padding:9px 14px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-text); cursor:pointer; }
  button:hover:not(:disabled) { background:var(--lf-elevated); color:var(--lf-accent); border-color:var(--lf-brand-edge); }
</style>
