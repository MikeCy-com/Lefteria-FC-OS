<script lang="ts">
  import {onMount} from 'svelte';
  let {src,title,active=true}:{src:string;title:string;active?:boolean}=$props();
  let video=$state<HTMLVideoElement>(), onscreen=$state(false), motion=$state(false), visible=$state(false);
  onMount(()=>{
    if(!video)return;
    const element=video, preference=matchMedia('(prefers-reduced-motion: reduce)');
    const update=()=>{motion=!preference.matches;visible=!document.hidden;};
    const observer=new IntersectionObserver(entries=>{
      for(const entry of entries)if(entry.target===element)onscreen=entry.intersectionRatio>=0.5;
    },{threshold:[0,0.5,1]});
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
<!-- svelte-ignore a11y_media_has_caption (Published media may supply embedded text tracks.) -->
<video bind:this={video} {src} muted playsinline controls preload={active?'metadata':'none'} aria-label={title}>
  <a href={src}>Άνοιγμα βίντεο</a>
</video>
<style>video{display:block;width:100%;height:100%;min-height:0;object-fit:contain;background:#111}</style>
