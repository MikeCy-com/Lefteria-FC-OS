<script lang="ts">
  import { getContext, onDestroy } from 'svelte';
  import { MOBILE_AUTH_CONTEXT, type MobileAuthController } from '../../../../lib/mobile/controller';
  import ConsentFrame from '../../../../lib/mobile/footvers/ConsentFrame.svelte';
  import type { PageData } from './$types';

  let { data }:{data:PageData} = $props();
  const controller = getContext<MobileAuthController>(MOBILE_AUTH_CONTEXT);
  const target = {ios:'iPhone / iPad',android:'Android',web:'Web'};
  const eligible = $derived($controller.status==='authenticated' && $controller.user?.role==='player' &&
    $controller.user.current_role_available);
  const login = $derived('/app/login?' + new URLSearchParams({...data.request,via:'footvers'}));
  let busy = $state(false), failed = $state(false);
  let link = $state<{href:string;actor:string;state:string}|null>(null);
  let alive = true;
  let timeout: ReturnType<typeof setTimeout>;
  onDestroy(()=>{ alive=false; clearTimeout(timeout); });

  async function approve() {
    const actor = $controller.user?.id, {request,client} = data;
    if (!eligible || !actor || busy || $controller.busy) return;
    busy=true; failed=false; link=null;
    try {
      const result = await controller.authorizeFootVers(request);
      if (!alive || data.request!==request || !eligible || actor!==$controller.user?.id ||
          result.redirect_uri!==client.redirect_uri || !/^[A-Za-z0-9_-]{43}$/.test(result.code))
        throw new Error('Invalid handoff');
      // Keep the short-lived code out of request URLs, logs and referrers.
      const callback = new URL(client.redirect_uri);
      callback.hash = new URLSearchParams({code:result.code,state:request.state}).toString();
      if (client.client_id==='web') location.replace(callback.href);
      else {
        link={href:callback.href,actor,state:request.state};
        clearTimeout(timeout);
        timeout=setTimeout(()=>{link=null;failed=true;},45000);
      }
    } catch { if (alive) failed=true; }
    finally { if (alive) busy=false; }
  }
</script>

<ConsentFrame>
  <h1>Σύνδεση στο FootVers · {target[data.client.client_id]}</h1>
  {#if $controller.status==='anonymous'}
    <p>Συνδέσου στην εφαρμογή του συλλόγου και επίλεξε τον ρόλο παίκτη.</p>
    <a class="continue" href={login}>Σύνδεση με {data.client.club_name}</a>
  {:else if $controller.status==='unavailable'}
    <p role="alert">Δεν ήταν δυνατός ο έλεγχος του λογαριασμού σου.</p>
    <button onclick={()=>void controller.bootstrap()}>Δοκίμασε ξανά</button>
  {:else if !eligible}
    <p role="alert">Χρειάζεται ενεργός λογαριασμός παίκτη. Αποσυνδέσου από την εφαρμογή του συλλόγου, συνδέσου ξανά ως παίκτης και ξεκίνα από το FootVers.</p>
  {:else if link && link.actor===$controller.user?.id && link.state===data.request.state}
    <p>Ολοκλήρωσε τη σύνδεση στη συσκευή όπου ξεκίνησες.</p>
    <a class="continue" href={link.href} rel="noreferrer" data-sveltekit-reload>Άνοιγμα FootVers</a>
  {:else}
    <p><strong>{$controller.user?.name}</strong> · {data.client.club_name}</p>
    <p>Θα ανοίξει το προσωπικό σου προφίλ φιλάθλου. Το πρόγραμμα, η αξιολόγηση και τα μηνύματα της ομάδας παραμένουν ιδιωτικά στην εφαρμογή του συλλόγου.</p>
    {#if failed}<p role="alert">Η σύνδεση δεν ολοκληρώθηκε. Χρειάζεται ενεργό, επιλέξιμο προφίλ φιλάθλου που ανήκει σε εσένα.</p>{/if}
    <button class="continue" disabled={busy || $controller.busy} onclick={()=>void approve()}>
      {busy?'Έλεγχος πρόσβασης…':'Συνέχεια στο FootVers'}
    </button>
  {/if}
  <a href="/app" data-sveltekit-reload>Πίσω στον σύλλογο</a>
</ConsentFrame>
