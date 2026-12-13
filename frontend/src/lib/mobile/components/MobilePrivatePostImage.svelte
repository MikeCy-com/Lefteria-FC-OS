<script lang="ts">
  import {flushSync} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  let {controller,postId,slot}:{controller:MobileAuthController;postId:string;slot:number}=$props();
  let host:HTMLDivElement;
  let url=$state(''),phase=$state<'idle'|'reading'|'failed'|'paused'|'ready'>('idle');
  let generation=0;

  function release(){
    generation++;
    if(url)URL.revokeObjectURL(url);
    url='';
  }
  function failed(image:Element){
    if(!(image instanceof HTMLImageElement)||image.src!==url)return;
    release();phase='failed';
  }
  async function read(){
    if(phase==='reading'||url||document.visibilityState!=='visible')return;
    const owner=controller,id=postId,index=slot,attempt=++generation;
    const current=()=>attempt===generation&&owner===controller&&id===postId&&index===slot&&document.visibilityState==='visible';
    phase='reading';
    try{
      const blob=await owner.getFanPostImage(id,index);
      if(!current())return;
      url=URL.createObjectURL(blob);
      phase='ready';
    }catch{if(current())phase='failed';}
  }
  $effect(()=>{
    // Revoke the prior image when a keyed post, slot or role is replaced.
    void controller;void postId;void slot;
    const observer=new IntersectionObserver(entries=>{
      if(entries.some(entry=>entry.isIntersecting)){
        observer.disconnect();
        if(phase==='idle')void read();
      }
    },{rootMargin:'160px'});
    const hide=()=>flushSync(()=>{observer.disconnect();release();phase='paused';});
    const visibility=()=>{if(document.visibilityState!=='visible')hide();};
    phase=document.visibilityState==='visible'?'idle':'paused';
    observer.observe(host);
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',hide);
    return()=>{
      observer.disconnect();release();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);
    };
  });
</script>

<div bind:this={host} class="frame" aria-busy={phase==='reading'}>
  {#if url}
    <img src={url} alt={'Φωτογραφία ανάρτησης '+slot} onerror={event=>failed(event.currentTarget)}/>
  {:else if phase==='failed'||phase==='paused'}
    <div class="retry">
      {#if phase==='failed'}<p role="status">Η φωτογραφία {slot} δεν είναι διαθέσιμη.</p>{/if}
      <button type="button" onclick={()=>void read()}>{phase==='paused'?'Εμφάνιση φωτογραφίας':'Νέα προσπάθεια για τη φωτογραφία'} {slot}</button>
    </div>
  {:else if phase==='reading'}
    <p role="status">Φόρτωση φωτογραφίας {slot}…</p>
  {/if}
</div>
<style>
  .frame{display:grid;place-items:center;min-height:110px;min-width:0;background:#080808;color:var(--lf-muted);overflow-wrap:anywhere}
  img{display:block;width:100%;max-height:70svh;object-fit:contain}
  .retry{padding:10px;text-align:center}
  p{margin:0 0 8px}
  button{font:inherit;font-weight:700;min-height:44px;background:var(--lf-surface);color:var(--lf-accent);border:1px solid #625234;border-radius:4px;padding:8px 12px;cursor:pointer}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
</style>
