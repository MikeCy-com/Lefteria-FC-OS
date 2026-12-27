<script lang="ts">
  import { getContext, onMount } from 'svelte';
  import { goto,replaceState } from '$app/navigation';
  import { page } from '$app/state';
  import ConsentFrame from '../../../../../lib/mobile/footvers/ConsentFrame.svelte';
  import { takeHandoff } from '../../../../../lib/mobile/footvers/handoff';
  import { MOBILE_AUTH_CONTEXT, type MobileAuthController } from '../../../../../lib/mobile/controller';
  import type { PageData } from './$types';

  let { data }:{data:PageData} = $props();
  const controller = getContext<MobileAuthController>(MOBILE_AUTH_CONTEXT);
  let failed = $state(false);
  onMount(()=>{
    let alive = true;
    const url = new URL(location.href);
    replaceState(url.pathname,page.state);
    async function finish(){
      const client=data.footVersClient;
      if (data.callbackClient!=='web' || !client) return;
      const attempt=takeHandoff(client,url);
      if (!attempt || !await controller.exchangeFootVers(attempt.body)) throw new Error('Incomplete login');
      if (alive) await goto(attempt.target,{replace:true});
    }
    void finish().catch(()=>{if(alive) failed=true;});
    return ()=>{alive=false;};
  });
</script>

<ConsentFrame>
  {#if data.callbackClient!=='web'}
    <h1>Άνοιξε το FootVers στη συσκευή σου</h1>
    <p>Επανέλαβε τη σύνδεση από την εγκατεστημένη εφαρμογή. Η σύνδεση κινητού δεν ολοκληρώνεται στο πρόγραμμα περιήγησης.</p>
  {:else if failed}
    <h1>Η σύνδεση δεν ολοκληρώθηκε</h1>
    <p role="alert">Η αίτηση έληξε ή ξεκίνησε σε άλλη καρτέλα. Ξεκίνησε ξανά από το FootVers.</p>
    <a class="continue" href="/app/login">Επιστροφή στη σύνδεση</a>
  {:else}
    <h1 role="status">Ολοκλήρωση σύνδεσης…</h1>
  {/if}
  <a href="/app">Άνοιγμα Feed</a>
</ConsentFrame>
