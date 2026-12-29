<script lang="ts">
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import PublicPersonProfile from '../../../lib/public/PublicPersonProfile.svelte';
  import type { PlayerPageData } from '../../../lib/public/sections-types';
  let { data }: { data: PlayerPageData } = $props();
</script>
<svelte:head>
  <title>Δημοσιευμένο προφίλ | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="robots" content="noindex,nofollow,noarchive" />
</svelte:head>
<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}><PublicPersonProfile player={data.player} rosterContext={data.rosterContext} sportingProfile={data.sportingProfile} gallery={data.gallery} season={data.season} returnTeamId={data.returnTeamId} returnTeamSlug={data.returnTeamSlug} groups={data.site?.academy_groups ?? []} /></PublicShell>
