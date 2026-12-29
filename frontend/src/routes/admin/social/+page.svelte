<script lang="ts">
  import { onMount } from 'svelte';
  import { goto } from '$app/navigation';

  const destination = '/footvers-admin?section=members';
  onMount(() => { void goto(destination, {replace:true}); });
</script>

<svelte:head><title>Διαχείριση FootVers</title></svelte:head>
<main class="admin-signin"><a class="admin-primary" href={destination}>Άνοιγμα διαχείρισης FootVers</a></main>
