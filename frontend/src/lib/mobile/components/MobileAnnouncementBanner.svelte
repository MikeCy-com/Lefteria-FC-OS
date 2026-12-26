<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {GroupChatRoom} from '../group-chat.ts';
  import type {AppAnnouncementMedia} from '../app-announcements.ts';

  let {controller,room,announcementId,media}:{
    controller:MobileAuthController;room:GroupChatRoom;
    announcementId:string;media:AppAnnouncementMedia
  }=$props();
  let node:HTMLElement;
  let src=$state<string|null>(null);
  let failed=$state(false);
  let started=false,alive=true;

  function discard(){
    if(src)URL.revokeObjectURL(src);
    src=null;
  }
  async function load(){
    if(!alive||started||document.visibilityState!=='visible')return;
    started=true;failed=false;
    try{
      const blob=await controller.getAppAnnouncementMedia(room,announcementId,media);
      if(alive&&document.visibilityState==='visible')src=URL.createObjectURL(blob);
    }catch{if(alive)failed=true;}
    finally{started=false;}
  }
  onMount(()=>{
    alive=true;
    const observer=new IntersectionObserver(entries=>{
      if(started||!entries.some(e=>e.isIntersecting))return;
      observer.disconnect();
      void load();
    },{rootMargin:'100px',threshold:0.01});
    observer.observe(node);
    return()=>{
      alive=false;
      observer.disconnect();
      discard();
    };
  });
</script>

<figure class="banner" bind:this={node} aria-label="Εικόνα ανακοίνωσης">
  {#if src}
    <img src={src} alt="Εικόνα ανακοίνωσης" decoding="async" loading="lazy" onerror={()=>{discard();failed=true;}}/>
  {:else if failed}
    <figcaption><span role="status">Η εικόνα δεν είναι διαθέσιμη.</span>
      <button type="button" onclick={()=>void load()}>Νέα προσπάθεια</button>
    </figcaption>
  {:else}
    <figcaption>Φόρτωση εικόνας ανακοίνωσης…</figcaption>
  {/if}
</figure>
<style>
  .banner{margin:16px 0;background:var(--lf-bg);border:1px solid var(--lf-line)}
  img{display:block;max-height:420px;object-fit:contain;width:100%}
  figcaption{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:8px;font-size:15px;color:var(--lf-muted);padding:14px}
  button{font:700 16px/1.2 var(--lf-heading);background:var(--lf-elevated);border:1px solid var(--lf-brand-edge);min-height:44px;padding:8px 12px;color:var(--lf-text);cursor:pointer}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
</style>
