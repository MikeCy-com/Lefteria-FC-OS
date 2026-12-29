<script lang="ts">
  import Approve from '../authorize/+page.svelte';
  import type {PageProps} from './$types';
  let props:PageProps=$props();
</script>

<Approve {...props}/>
