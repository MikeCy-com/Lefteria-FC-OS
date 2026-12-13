<script lang="ts">
  let { image = null, clubName, clubLogoUrl, player = false, onImageError }: {
    image?: string | null;
    clubName?: string;
    clubLogoUrl?: string | null;
    player?: boolean;
    onImageError?: (source:string)=>void;
  } = $props();
</script>

<div class="profile-cover" class:player>
  {#if image}
    {#key image}
      <img class="cover-image" src={image} alt="Εξώφυλλο προφίλ"
        onerror={event=>{if(event.currentTarget instanceof HTMLImageElement)onImageError?.(event.currentTarget.src);}}/>
    {/key}
  {/if}
  {#if clubName}
    <div class="club-lockup"><img src={clubLogoUrl || '/mobile/club-logo.png'} alt=""/><span>{clubName}</span></div>
  {/if}
</div>

<style>
  .profile-cover {
    position:relative; isolation:isolate; height:clamp(128px,18vw,208px); overflow:hidden;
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
    background:linear-gradient(0deg,#050505ad,transparent 62%);
  }
  .cover-image { position:absolute; inset:0; width:100%; height:100%; object-fit:cover; }
  .profile-cover::before { content:''; position:absolute;top:-50%;right:19%;height:220%;width:7%;transform:skew(-22deg);background:#dba32a2e;box-shadow:22px 0 0 #e1a62a11; }
  .club-lockup { position:absolute; z-index:2; left:12px; bottom:8px; display:flex; align-items:center; gap:6px; color:var(--lf-accent); font:700 12px/1.2 var(--lf-heading); letter-spacing:.12em; text-transform:uppercase; }
  .player .club-lockup { inset:8px 12px auto auto; }
  .club-lockup img { width:28px; height:30px; object-fit:contain; }
</style>
