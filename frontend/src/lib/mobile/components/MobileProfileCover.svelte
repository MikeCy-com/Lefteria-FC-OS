<script lang="ts">
  let { image = null, clubName, clubLogoUrl, player = false }: {
    image?: string | null;
    clubName?: string;
    clubLogoUrl?: string | null;
    player?: boolean;
  } = $props();
</script>

<div class="profile-cover" class:player>
  {#if image}<img class="cover-image" src={image} alt="Εξώφυλλο προφίλ"/>{/if}
  {#if clubName}
    <div class="club-lockup"><img src={clubLogoUrl || '/mobile/club-logo.png'} alt=""/><span>{clubName}</span></div>
  {/if}
</div>

<style>
  .profile-cover {
    position:relative; isolation:isolate; height:144px; overflow:hidden;
    background:radial-gradient(ellipse at 76% 15%,color-mix(in srgb,var(--lf-accent) 55%,transparent),transparent 33%),
      repeating-linear-gradient(112deg,color-mix(in srgb,var(--lf-accent) 9%,transparent) 0 2px,transparent 2px 28px),
      linear-gradient(120deg,#352508,#16120c 50%,#090909);
  }
  .profile-cover.player {
    height:176px;
    background:radial-gradient(ellipse at 78% 28%,color-mix(in srgb,var(--lf-accent) 54%,transparent),transparent 35%),
      repeating-linear-gradient(125deg,color-mix(in srgb,var(--lf-accent) 9%,transparent) 0 2px,transparent 2px 23px),
      linear-gradient(130deg,#352609,#110e09 70%);
  }
  .profile-cover::after {
    content:''; position:absolute; inset:0; z-index:1; pointer-events:none;
    background:linear-gradient(0deg,#050505d4,#05050524 76%),
      repeating-linear-gradient(0deg,transparent 0 18px,#00000029 19px 21px);
  }
  .cover-image { position:absolute; inset:0; width:100%; height:100%; object-fit:cover; filter:saturate(.72) contrast(1.08); }
  .club-lockup { position:absolute; z-index:2; left:12px; bottom:8px; display:flex; align-items:center; gap:6px; color:var(--lf-accent); font:700 12px/1.2 var(--lf-heading); letter-spacing:.12em; text-transform:uppercase; }
  .player .club-lockup { inset:8px 12px auto auto; }
  .club-lockup img { width:28px; height:30px; object-fit:contain; }
</style>
