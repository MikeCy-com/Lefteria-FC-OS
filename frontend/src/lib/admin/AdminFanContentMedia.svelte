<script lang="ts">
  import {onMount} from 'svelte';
  import {readFanSocialMedia,type FanSocialPost} from '../mobile/fan-social.ts';
  import {moderationRoute} from './footvers-routes';
  let {post,onDenied,footVers=false}:{footVers?:boolean;post:FanSocialPost;onDenied:(status:number)=>void}=$props();
  let host=$state<HTMLElement>(),onscreen=$state(false),url=$state(''),full=$state(false),slot=$state(0),error=$state(''),loading=$state(false),playbackError=$state(false);
  const postId=$derived(post.id),revision=$derived(post.revision),videoId=$derived(post.video?.id),imageSlot=$derived(post.images[slot]);
  onMount(()=>{const observer=new IntersectionObserver(entries=>onscreen=entries.some(row=>row.isIntersecting));if(host)observer.observe(host);return()=>observer.disconnect();});
  $effect(()=>{
    void revision;url='';error='';playbackError=false;if(!onscreen||!videoId&&!imageSlot)return;
    const abort=new AbortController();let objectUrl='';loading=true;
    const path='/api/admin/social/fan-content/posts/'+postId+(videoId?'/video/'+videoId+'/'+(full?'content':'thumbnail'):'/images/'+imageSlot);
    void fetch(moderationRoute(path,footVers),{credentials:'same-origin',cache:'no-store',signal:abort.signal}).then(async response=>{
      if(!response.ok){if(response.status===401||response.status===403)onDenied(response.status);throw Error('Το αρχείο δεν είναι πλέον διαθέσιμο.');}
      return readFanSocialMedia(response,videoId&&full?'video':'image');
    }).then(blob=>{if(!abort.signal.aborted){objectUrl=URL.createObjectURL(blob);url=objectUrl;}}).catch(cause=>{if(!abort.signal.aborted)error=cause instanceof Error?cause.message:'Αδυναμία φόρτωσης αρχείου.';}).finally(()=>{if(!abort.signal.aborted)loading=false;});
    return()=>{abort.abort();if(objectUrl)URL.revokeObjectURL(objectUrl);};
  });
</script>
<div class="review-media" bind:this={host}>
  {#if url}{#if videoId&&full}<!-- svelte-ignore a11y_media_has_caption (Review retains original submitted media.) --><video src={url} controls playsinline preload="metadata" aria-label="Βίντεο προς έλεγχο" onerror={()=>playbackError=true}></video>{#if playbackError}<p role="alert">Ο φυλλομετρητής δεν αναπαράγει το βίντεο. Δες ολόκληρο το αρχείο στη συσκευή σου πριν αποφασίσεις.</p><a href={url} download={'fan-review-'+postId+'.mp4'}>Άνοιγμα αρχείου για έλεγχο</a>{/if}{:else}<img src={url} alt="Περιεχόμενο ανάρτησης προς έλεγχο"/>{/if}{/if}
  {#if videoId&&!full}<button onclick={()=>full=true}>Προβολή ολόκληρου βίντεο</button>{/if}
  {#if !videoId&&post.images.length>1}<nav aria-label="Φωτογραφίες προς έλεγχο">{#each post.images as image,index}<button aria-pressed={slot===index} onclick={()=>slot=index}>Φωτογραφία {image}</button>{/each}</nav>{/if}
  {#if loading}<p role="status">Φόρτωση αρχείου…</p>{/if}{#if error}<p role="alert">{error}</p>{/if}
</div>
<style>.review-media{display:grid;gap:12px;min-height:120px;background:var(--lf-bg);padding:12px;border-radius:var(--lf-radius)}img,video{display:block;width:100%;max-height:420px;object-fit:contain}button{min-height:44px;padding:8px 12px;color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);font:inherit}nav{display:flex;gap:8px;flex-wrap:wrap}button[aria-pressed=true]{border-color:var(--lf-accent)}p{font-size:12px;color:var(--lf-muted)}</style>
