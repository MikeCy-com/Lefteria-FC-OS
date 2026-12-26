<script lang="ts">
  let { image = null, clubName, clubLogoUrl, player = false, onImageError }: {
    image?: string | null;
    clubName?: string;
    clubLogoUrl?: string | null;
    player?: boolean;
    onImageError?: (source:string)=>void;
  } = $props();
</script>

<div class="profile-cover" class:player class:has-image={!!image}>
  {#if image}
    {#key image}
      <img class="cover-image" src={image} alt="Εξώφυλλο προφίλ"
        onerror={event=>{if(event.currentTarget instanceof HTMLImageElement)onImageError?.(event.currentTarget.src);}}/>
    {/key}
  {/if}
  {#if clubName}
    <div class="club-lockup"><img src={clubLogoUrl || '/mobile/club-logo.png'} alt="" width="34" height="38"/><span>{clubName}</span></div>
  {/if}
</div>

<style>
  .profile-cover { border-bottom:1px solid var(--lf-line); }
  .cover-image { display:block; width:100%; height:144px; object-fit:cover; }
  .player.has-image .cover-image { height:176px; }
  .club-lockup { display:flex; align-items:center; gap:10px; padding:8px 16px; color:var(--lf-text); font:700 18px/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .club-lockup img { flex:none; object-fit:contain; }
</style>
