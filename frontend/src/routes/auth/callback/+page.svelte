<script lang="ts">
  import {onMount} from 'svelte';
  // A native verifier belongs to the requesting app. Never consume a browser
  // transaction if the device has fallen back to this URL.
  onMount(()=>{history.replaceState(history.state,'','/auth/callback');});
</script>

<svelte:head><title>Σύνδεση | PlayerX</title><meta name="referrer" content="no-referrer"/></svelte:head>
<main>
  <h1>PlayerX</h1>
  <p>Η σύνδεση ξεκίνησε στην εφαρμογή PlayerX. Άνοιξε ξανά την εφαρμογή και δοκίμασε από την αρχή.</p>
  <a href="/playerx">Συνέχεια στον ιστό</a>
</main>
<style>
  main{min-height:100dvh;background:var(--club-ink);color:var(--club-paper);display:grid;place-content:center;text-align:center;padding:24px}
  a,h1{color:var(--club-accent)}a{padding:16px}p{line-height:1.55;max-width:48ch}
</style>
