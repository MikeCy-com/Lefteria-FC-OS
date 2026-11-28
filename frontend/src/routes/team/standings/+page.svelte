<script lang="ts">
  import TeamPage from '../+page.svelte';
  let {data}: {data: import('./$types').PageData}=$props();
</script>
<TeamPage {data}/>
