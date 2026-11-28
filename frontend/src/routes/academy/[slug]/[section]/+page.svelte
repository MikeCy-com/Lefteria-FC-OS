<script lang="ts">
  import GroupPage from '../+page.svelte';
  let {data}: {data: import('./$types').PageData}=$props();
</script>
<GroupPage {data}/>
