<script lang="ts">
  import {onMount} from 'svelte';
  let {src,title,active=true}:{src:string;title:string;active?:boolean}=$props();
  let video=$state<HTMLVideoElement>(), onscreen=$state(false), motion=$state(false), visible=$state(false);
  let failedSource=$state('');
  onMount(()=>{
    if(!video)return;
    const element=video, preference=matchMedia('(prefers-reduced-motion: reduce)');
    const update=()=>{motion=!preference.matches;visible=!document.hidden;};
    const observer=new IntersectionObserver(entries=>{
      for(const entry of entries)if(entry.target===element)onscreen=entry.intersectionRatio>=0.6;
    },{threshold:[0,0.6,1]});
    observer.observe(element);update();
    preference.addEventListener('change',update);document.addEventListener('visibilitychange',update);
    return ()=>{observer.disconnect();element.pause();preference.removeEventListener('change',update);document.removeEventListener('visibilitychange',update);};
  });
  $effect(()=>{
    if(!video)return;
    if(!active||!visible||!onscreen||!motion)video.pause();
    else void video.play().catch(()=>{});
  });
</script>
<div class="player">
<!-- svelte-ignore a11y_media_has_caption (Published media may supply embedded text tracks.) -->
<video bind:this={video} {src} onerror={()=>failedSource=src} onloadedmetadata={()=>failedSource=''} muted playsinline loop={motion} controls preload={active&&visible&&onscreen?'metadata':'none'} aria-label={title}>
  Αυτή η συσκευή δεν υποστηρίζει την αναπαραγωγή βίντεο.
</video>
  {#if active&&failedSource===src}
    <p role="status">Το βίντεο δεν φορτώθηκε. <button type="button" onclick={()=>{failedSource='';video?.load();}}>Δοκίμασε ξανά</button></p>
  {/if}
</div>
<style>
  .player { position:relative; min-width:0; min-height:0; background:var(--lf-bg); }
  video { display:block; width:100%; height:100%; object-fit:contain; }
  p { position:absolute; inset:0 0 auto; margin:0; display:flex; align-items:center; justify-content:center; gap:8px; flex-wrap:wrap; padding:8px; background:var(--lf-surface); color:var(--lf-text); }
  button { background:none;border:0;cursor:pointer;font:inherit;font-weight:700;display:inline-flex; align-items:center; min-height:44px; color:var(--lf-accent); }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:-3px; }
</style>
