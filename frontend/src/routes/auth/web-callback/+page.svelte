<script lang="ts">
  import {onMount} from 'svelte';
  import PlayerXBrand from '../../../lib/playerx/PlayerXBrand.svelte';
  import {createApiClient} from '../../../lib/api/client.ts';
  import {consumeHandoff,SESSION,validSession,WEB_CALLBACK} from '../../../lib/playerx/access.ts';
  let failed=$state(false);
  onMount(()=>{
    const request=new AbortController();
    async function exchange(){
      const params=new URLSearchParams(location.search);
      history.replaceState(history.state,'',WEB_CALLBACK);
      const body=consumeHandoff(sessionStorage,params);
      if(!body)throw Error();
      const api=createApiClient({baseUrl:location.origin});
      const {response,data}=await api.POST('/api/playerx/auth/exchange',{body,credentials:'omit',
        redirect:'error',signal:AbortSignal.any([request.signal,AbortSignal.timeout(15000)])});
      if(request.signal.aborted)return;
      if(!response.ok||data?.role!=='player'||!validSession(data.token)||!(Date.parse(data.expires_at)>Date.now()))throw Error();
      sessionStorage.setItem(SESSION,data.token);
      location.replace('/playerx');
    }
    void exchange().catch(()=>{if(!request.signal.aborted)failed=true;});
    return()=>request.abort();
  });
</script>
<svelte:head><title>Σύνδεση | PlayerX</title><meta name="referrer" content="no-referrer"/></svelte:head>
<main class="playerx-surface">
  <h1><PlayerXBrand/></h1>
  {#if failed}
    <p role="alert">Η σύνδεση δεν επιβεβαιώθηκε ή έληξε.</p>
    <a href="/playerx">Νέα σύνδεση</a>
  {:else}<p role="status">Ολοκλήρωση σύνδεσης…</p>{/if}
</main>
<style>
  main{min-height:100dvh;background:var(--playerx-black);color:var(--club-paper);display:grid;place-content:center;text-align:center;padding:24px}
  h1{margin:0}a{color:var(--playerx-green);padding:16px}
</style>
