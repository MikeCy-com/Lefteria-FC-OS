<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanSocialPost} from '../fan-social.ts';
  let {controller,post,active=true,onUnavailable,onLike}:{controller:MobileAuthController;post:FanSocialPost;active?:boolean;onUnavailable?:()=>void;onLike?:()=>void}=$props();
  let host=$state<HTMLElement>(),video=$state<HTMLVideoElement>(),url=$state(''),loading=$state(false),error=$state('');
  let visible=$state(false),onscreen=$state(false),motion=$state(false),photo=$state(0),retry=$state(0),playbackError=$state(false);
  const isVideo=$derived(!!post.video);
  const photoIndex=$derived(Math.min(photo,Math.max(0,post.images.length-1)));
  const postId=$derived(post.id),revision=$derived(post.revision),videoId=$derived(post.video?.id),videoState=$derived(post.video?.state),slot=$derived(post.images[photoIndex]);
  let waitingForLike=$state(false),heart=$state(false);
  $effect(()=>{
    if(!waitingForLike)return;
    if(post.liked&&active&&onscreen&&visible){
      heart=true;
      const timer=setTimeout(()=>{heart=false;waitingForLike=false;},650);
      return()=>{clearTimeout(timer);heart=false;};
    }
    const timer=setTimeout(()=>waitingForLike=false,3000);
    return()=>clearTimeout(timer);
  });
  let tap:{time:number;x:number;y:number;slot:number}|null=null;
  function tapPhoto(event:PointerEvent){
    if(!onLike||!event.isPrimary||event.button!==0||!active||!onscreen)return;
    const now=performance.now();
    const previous=tap;
    tap={time:now,x:event.clientX,y:event.clientY,slot:photoIndex};
    if(previous&&previous.slot===photoIndex&&now-previous.time<310&&
       Math.hypot(previous.x-event.clientX,previous.y-event.clientY)<24){
      tap=null;waitingForLike=true;
      onLike();
    }
  }
  let gesture:{id:number;x:number;y:number}|null=null;
  function startPhoto(event:TouchEvent){
    const touch=event.touches[0];
    gesture=!isVideo&&post.images.length>1&&event.touches.length===1
      ?{id:touch.identifier,x:touch.clientX,y:touch.clientY}:null;
  }
  function finishPhoto(event:TouchEvent){
    const start=gesture;
    gesture=null;
    const touch=event.changedTouches[0];
    if(!start||event.touches.length||start.id!==touch?.identifier)return;
    const dx=touch.clientX-start.x,dy=touch.clientY-start.y;
    if(Math.abs(dx)<42||Math.abs(dx)<Math.abs(dy)*1.6)return;
    tap=null;
    photo=Math.max(0,Math.min(post.images.length-1,photoIndex+(dx<0?1:-1)));
  }
  onMount(()=>{
    const preference=matchMedia('(prefers-reduced-motion: reduce)');
    const update=()=>{visible=!document.hidden;motion=!preference.matches;};
    const observer=new IntersectionObserver(entries=>{onscreen=entries.some(entry=>entry.isIntersecting&&entry.intersectionRatio>=.6);},{threshold:[0,.6,1]});
    if(host)observer.observe(host);update();
    document.addEventListener('visibilitychange',update);preference.addEventListener('change',update);
    return()=>{observer.disconnect();video?.pause();document.removeEventListener('visibilitychange',update);preference.removeEventListener('change',update);};
  });
  $effect(()=>{
    const actor=$controller.user?.id,role=$controller.user?.role,status=$controller.status,allowed=$controller.user?.current_role_available;
    void actor;
    const key=[postId,revision,videoId,slot,retry];void key;
    url='';error='';playbackError=false;
    if(status!=='authenticated'||role!=='fan'||!allowed||!active||!visible||!onscreen||videoId&&videoState!=='ready')return;
    const abort=new AbortController();let objectUrl='';loading=true;
    const request=videoId?controller.getFanSocialVideo(postId,videoId,false,abort.signal)
      :slot?controller.getFanSocialImage(postId,slot,abort.signal):null;
    if(!request){loading=false;return;}
    void request.then(blob=>{if(!abort.signal.aborted){objectUrl=URL.createObjectURL(blob);url=objectUrl;}})
      .catch(cause=>{if(abort.signal.aborted)return;error='Το αρχείο δεν είναι διαθέσιμο.';if(cause?.status===401||cause?.status===403||cause?.status===404)onUnavailable?.();})
      .finally(()=>{if(!abort.signal.aborted)loading=false;});
    return()=>{abort.abort();video?.pause();if(objectUrl)URL.revokeObjectURL(objectUrl);};
  });
  $effect(()=>{if(!video)return;if(active&&visible&&onscreen&&motion&&url)void video.play().catch(()=>{});else video.pause();});
</script>

<div class="social-media" class:album={!isVideo&&post.images.length>1} bind:this={host}
  ontouchstart={startPhoto} ontouchend={finishPhoto} ontouchcancel={()=>gesture=null} data-testid="fan-social-media">
  {#if url}
    {#if isVideo}
      <!-- svelte-ignore a11y_media_has_caption (User video keeps its original audio; controls are always available.) -->
      <video bind:this={video} src={url} muted playsinline loop={motion} controls preload="metadata" aria-label="Βίντεο ανάρτησης" onerror={()=>playbackError=true}></video>
      {#if playbackError}<div class="playback-error" role="status" data-testid="fan-video-playback-error"><strong>Το βίντεο δεν αναπαράγεται σε αυτόν τον φυλλομετρητή.</strong><p>Μπορείς να δοκιμάσεις ξανά ή να το ανοίξεις στη συσκευή σου.</p><div><button onclick={()=>retry++}>Δοκίμασε ξανά</button><a href={url} download={'lefteria-'+post.id+'.mp4'}>Άνοιγμα στη συσκευή</a></div></div>{/if}
    {:else}<img src={url} draggable="false" onpointerup={tapPhoto} onpointercancel={()=>tap=null} alt={post.body||'Φωτογραφία ανάρτησης'} />{/if}
  {:else if post.video&&post.video.state!=='ready'}
    <div class="media-status"><span aria-hidden="true">◷</span><strong>{post.video.state==='rejected'?'Το βίντεο δεν έγινε δεκτό':'Ετοιμάζουμε το βίντεό σου'}</strong>
      <p>{post.video.state==='rejected'?'Δοκίμασε άλλο αρχείο MP4, WebM ή MOV έως 60 δευτερόλεπτα.':'Η ανάρτηση παραμένει ιδιωτική μέχρι να είναι έτοιμο και να εγκριθεί.'}</p></div>
  {:else if loading}<div class="media-status" role="status">Φόρτωση {isVideo?'βίντεο':'φωτογραφίας'}…</div>
  {:else if error}<div class="media-status"><p role="alert">{error}</p><button onclick={()=>retry++}>Δοκίμασε ξανά</button></div>
  {/if}
  {#if heart&&url&&!isVideo}<span class="like-heart" aria-hidden="true">♥</span>{/if}
  {#if !isVideo&&post.images.length>1}<nav class="photos" aria-label="Φωτογραφίες ανάρτησης">
    <button disabled={photoIndex===0} aria-label="Προηγούμενη φωτογραφία" onclick={()=>photo=photoIndex-1}>‹</button><span aria-live="polite">{photoIndex+1} / {post.images.length}</span>
    <button disabled={photoIndex>=post.images.length-1} aria-label="Επόμενη φωτογραφία" onclick={()=>photo=photoIndex+1}>›</button>
  </nav>{/if}
</div>
<style>
  .social-media{position:relative;display:grid;place-items:center;min-height:14rem;width:100%;height:100%;background:var(--lf-bg);overflow:hidden}
  img,video{display:block;width:100%;height:100%;max-height:100%;object-fit:contain}
  .media-status{display:grid;gap:12px;place-items:center;padding:24px;text-align:center;color:var(--lf-muted)}
  .media-status strong{color:var(--lf-text);font:700 24px/1.1 var(--lf-heading)}
  .media-status p{max-width:28rem;margin:0;font-size:13px}.media-status span{font-size:36px;color:var(--lf-accent)}
  button{min-height:44px;min-width:44px;padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);color:var(--lf-text);background:var(--lf-surface);cursor:pointer}
  .photos{position:absolute;inset:auto 12px 12px;display:flex;align-items:center;justify-content:center;gap:12px;pointer-events:none}
  .photos button,.photos span{pointer-events:auto;background:var(--lf-bg);border-radius:var(--lf-radius)}.photos span{padding:8px;font-size:12px}
  .playback-error{position:absolute;inset:0;display:grid;align-content:center;justify-items:center;gap:12px;padding:24px;text-align:center;background:var(--lf-bg);color:var(--lf-text);font-size:13px}.playback-error p{margin:0;color:var(--lf-muted);line-height:1.5}.playback-error>div{display:flex;gap:8px;flex-wrap:wrap;justify-content:center}.playback-error a{display:inline-flex;align-items:center;min-height:44px;padding:8px 12px;color:var(--lf-accent);border:1px solid var(--lf-line);border-radius:var(--lf-radius);text-decoration:none}
  .social-media img{touch-action:manipulation}
  .album img{touch-action:pan-y pinch-zoom}
  .social-media{grid-template-rows:minmax(0,1fr);grid-template-columns:minmax(0,1fr)}
  .photos span{border-bottom:2px solid var(--lf-accent);font-variant-numeric:tabular-nums}
  .like-heart{position:absolute;inset:0;display:grid;place-items:center;pointer-events:none;color:var(--lf-accent);font-size:clamp(72px,16vw,120px);line-height:1;text-shadow:0 2px 12px var(--lf-bg)}
  @media(prefers-reduced-motion:no-preference){
    .like-heart{animation:like-heart .65s ease-out both}
    @keyframes like-heart{0%{opacity:0;transform:scale(.6) rotate(-8deg)}34%{opacity:1;transform:scale(1.08)}70%{opacity:1;transform:scale(1)}100%{opacity:0;transform:scale(.9)}}
  }
</style>
