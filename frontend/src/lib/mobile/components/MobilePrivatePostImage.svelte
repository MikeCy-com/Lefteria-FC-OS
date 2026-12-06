<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  let {controller,postId,slot}:{controller:MobileAuthController;postId:string;slot:number}=$props();
  let host:HTMLDivElement;
  let url=$state(''),failed=$state(false);
  onMount(()=>{
    let alive=true;
    async function read(){
      try{
        const blob=await controller.getFanPostImage(postId,slot);
        if(alive)url=URL.createObjectURL(blob);
      }catch{if(alive)failed=true;}
    }
    const observer=new IntersectionObserver(entries=>{
      if(entries.some(entry=>entry.isIntersecting)){observer.disconnect();void read();}
    },{rootMargin:'160px'});
    observer.observe(host);
    return()=>{alive=false;observer.disconnect();if(url)URL.revokeObjectURL(url);};
  });
</script>
<div bind:this={host} class="frame">
  {#if url}<img src={url} alt={'Φωτογραφία ανάρτησης '+slot}/>
  {:else if failed}<span>Η φωτογραφία δεν είναι διαθέσιμη.</span>{/if}
</div>
<style>
  .frame { display:grid;place-items:center;min-height:110px;background:var(--lf-bg);color:var(--lf-muted); }
  img { display:block;width:100%;max-height:70svh;object-fit:contain; }
</style>
