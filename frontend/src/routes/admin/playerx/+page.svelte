<script lang="ts">
  import SchoolWorkspace from '../hub/+page.svelte';
  import type {PageProps} from './$types';
  let props:PageProps=$props();
</script>

<SchoolWorkspace {...props}/>
