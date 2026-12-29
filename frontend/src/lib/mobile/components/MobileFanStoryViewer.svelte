<script lang="ts">
  import {onMount} from 'svelte';
  import {fanCreatorHref} from '../fan-social.ts';
  import {referenceAttempt,threadHref,type LiveSource,type StorySelection} from '../fan-stories.ts';
  import type {MobileAuthController} from '../controller.ts';
  import MobileIcon from './MobileIcon.svelte';
  import MobileFanSocialMedia from './MobileFanSocialMedia.svelte';
  let {controller,selection,index=0,total=1,onStep,onClose,onRemove}:{
    controller:MobileAuthController;selection:StorySelection;index?:number;total?:number;
    onStep?:(by:number)=>void;onClose:()=>void;onRemove?:()=>void;
  }=$props();
  let dialog:HTMLDialogElement;
  let source=$state<LiveSource|null>(null),loading=$state(true),busy=$state(false),draft=$state('');
  let error=$state(''),notice=$state(''),sentTo=$state(''),deleting=$state(false),clock=$state(0);
  let request:AbortController|undefined,write:AbortController|undefined,deadline:ReturnType<typeof setTimeout>|undefined;
  const post=$derived(source?.post);
  const minutes=$derived(Math.max(1,Math.ceil(((source?.deadline??clock)-clock)/60000)));
  const remaining=$derived(minutes>=60?Math.floor(minutes/60)+' ώρ. '+minutes%60+' λ.':minutes+' λ.');
  const attempt=referenceAttempt();
  const audience={public:'Κοινότητα',friends:'Φίλοι',followers:'Ακόλουθοι',private:'Ιδιωτική'};
  let swipe:{x:number;y:number}|null=null;
  function startSwipe(event:TouchEvent){
    const touch=event.touches[0];
    swipe=event.touches.length===1&&touch?{x:touch.clientX,y:touch.clientY}:null;
  }
  function finishSwipe(event:TouchEvent){
    const start=swipe,end=event.changedTouches[0];swipe=null;
    if(!start||!end||event.touches.length||!post||post.video||post.images.length)return;
    const dx=end.clientX-start.x,dy=end.clientY-start.y;
    if(Math.abs(dx)>=60&&Math.abs(dx)>Math.abs(dy)*1.8)step(dx<0?1:-1);
  }
  function clear(){
    request?.abort();write?.abort();clearTimeout(deadline);
    source=null;draft='';sentTo='';busy=false;deleting=false;loading=false;notice='';
  }
  function unavailable(){
    clear();error='Η ιστορία έληξε ή δεν είναι πλέον διαθέσιμη.';
  }
  function close(){
    if(!busy&&(!draft.trim()||window.confirm('Να απορρίψεις την απάντηση που δεν έστειλες;')))onClose();
  }
  function step(by:number){
    if(!onStep||busy||deleting||index+by<0||index+by>=total)return;
    if(!draft.trim()||window.confirm('Να απορρίψεις την απάντηση που δεν έστειλες;'))onStep(by);
  }
  async function load(){
    if(busy||document.hidden)return;
    request?.abort();
    const {signal}=request=new AbortController();
    loading=!source;error='';
    try{
      const data=selection.kind==='message'
        ?await controller.getFanMessageSource(selection.member,selection.number,'story',signal)
        :await controller.getFanStory(selection.item,signal);
      if(signal.aborted)return;
      if(data.deadline===null||source&&(data.post.id!==source.post.id||data.post.revision!==source.post.revision)){
        unavailable();return;
      }
      clock=performance.now();
      if(data.deadline<=clock){unavailable();return;}
      if(!data.canReply)draft='';
      source=data;
      clearTimeout(deadline);
      deadline=setTimeout(unavailable,Math.max(1,data.deadline-clock));
    }catch(cause){
      if(signal.aborted)return;
      const status=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;
      if(status===401||status===403||status===404){unavailable();return;}
      source=null;loading=false;deleting=false;error='Η ιστορία δεν φορτώθηκε. Δοκίμασε ξανά.';
    }finally{if(!signal.aborted)loading=false;}
  }
  async function reply(event:SubmitEvent){
    event.preventDefault();
    const target=post,member=target?.author.member_id;
    if(!target||!member||!source?.canReply||busy||!draft.trim()||!source.deadline)return;
    if(source.deadline<=performance.now()){unavailable();return;}
    request?.abort();busy=true;notice='';sentTo='';
    const {signal}=write=new AbortController();
    const id=attempt.identify('story',target,member,draft);
    try{
      const result=await controller.sendFanReference('story',target.id,target.revision,member,id,draft,signal);
      if(signal.aborted)return;
      attempt.clear();sentTo=result.member;draft='';notice='Στάλθηκε ιδιωτικά.';
    }catch(cause){
      if(signal.aborted)return;
      const code=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;
      if(code===401||code===403||code===404){unavailable();return;}
      notice=code===429?'Περίμενε λίγο πριν στείλεις ξανά.':'Η αποστολή δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
    }finally{if(!signal.aborted)busy=false;}
  }
  async function remove(){
    if(!post?.own||!deleting||busy)return;
    const target=post;busy=true;request?.abort();
    const {signal}=write=new AbortController();
    try{
      await controller.removeFanSocialPost(target.id,target.revision);
      if(!signal.aborted){onRemove?.();onClose();}
    }catch{
      if(!signal.aborted){deleting=false;notice='Η διαγραφή δεν επιβεβαιώθηκε. Ανανέωσε την ιστορία.';}
    }finally{if(!signal.aborted)busy=false;}
  }
  onMount(()=>{
    dialog.showModal();void load();
    const refresh=setInterval(()=>{if(source&&!busy)void load();},20000);
    const timer=setInterval(()=>{clock=performance.now();if(source?.deadline&&clock>=source.deadline)unavailable();},1000);
    const visibility=()=>{if(document.hidden){clear();onClose();}};
    document.addEventListener('visibilitychange',visibility);
    return()=>{
      clear();clearInterval(timer);clearInterval(refresh);
      document.removeEventListener('visibilitychange',visibility);dialog?.close();
    };
  });
</script>

<svelte:window onkeydown={event=>{
    if(event.target instanceof HTMLTextAreaElement||event.target instanceof HTMLVideoElement)return;
    if(event.key==='ArrowRight')step(1);
    if(event.key==='ArrowLeft')step(-1);
  }}/>
<dialog bind:this={dialog} aria-label="Ιστορία φιλάθλου" oncancel={event=>{event.preventDefault();close();}}>
  <div class="stage">
    <div class="progress" aria-hidden="true">
      {#each Array(total) as _,i}<i class:active={index===i}></i>{/each}
    </div>
    <header>
      {#if post}
        <a class="identity" href={post.own?'/app?tab=profile':fanCreatorHref(post.author.member_id)}>
          <span class="portrait">
            {#if post.author.avatar_url}<img src={post.author.avatar_url} alt="" width="42" height="42"/>
            {:else}{post.author.display_name.charAt(0)}{/if}
          </span>
          <span><strong>{post.own?'Η ιστορία μου':post.author.display_name}</strong>
            <small>{audience[post.audience]} · Λήγει σε {remaining}</small></span>
        </a>
      {:else}<strong>Ιστορία</strong>{/if}
      <button type="button" class="icon" onclick={close} disabled={busy} aria-label="Κλείσιμο ιστορίας"><MobileIcon name="close"/></button>
    </header>
    {#if post}
      <div class="content" class:media={!!post.video||!!post.images.length}
        ontouchstart={startSwipe} ontouchend={finishSwipe} ontouchcancel={()=>swipe=null}>
        {#if post.video||post.images.length}
          <div class="visual"><MobileFanSocialMedia {controller} {post} active={!busy&&!deleting} onUnavailable={unavailable}/></div>
        {:else}<MobileIcon name="crest" size={48}/>{/if}
        {#if post.body}<p>{post.body}</p>{/if}
      </div>
    {:else}
      <div class="content" role="status">
        <MobileIcon name="clock" size={44}/>
        <strong>{loading?'Φόρτωση ιστορίας…':error}</strong>
        {#if error}<button onclick={()=>void load()}>Ανανέωση</button>{/if}
      </div>
    {/if}
    {#if total>1}
      <nav aria-label="Πλοήγηση ιστοριών">
        <button type="button" class="icon" aria-label="Προηγούμενη ιστορία" disabled={!index||busy||deleting} onclick={()=>step(-1)}><MobileIcon name="back"/></button>
        <span aria-live="polite">{index+1} / {total}</span>
        <button type="button" class="icon" aria-label="Επόμενη ιστορία" disabled={index>=total-1||busy||deleting} onclick={()=>step(1)}><MobileIcon name="arrow"/></button>
      </nav>
    {/if}
    <footer>
      {#if post?.own}
        {#if deleting}
          <p>Να διαγραφεί η ιστορία; Τα προσωπικά μηνύματα θα παραμείνουν στη συνομιλία.</p>
          <div class="actions"><button disabled={busy} onclick={()=>deleting=false}>Ακύρωση</button>
            <button disabled={busy} class="gold" onclick={()=>void remove()}>Διαγραφή</button></div>
        {:else}<div class="actions"><a href={'/app?tab=home&channel=community&view=mine&post='+post.id}>Στο αρχείο μου</a>
          <button type="button" onclick={()=>deleting=true}>Διαγραφή</button></div>{/if}
      {:else if post&&source?.canReply}
        <form onsubmit={reply}>
          <div class="actions">
            <textarea rows="1" maxlength="1000" bind:value={draft} placeholder="Ιδιωτική απάντηση…" aria-label="Ιδιωτική απάντηση στην ιστορία" disabled={busy}></textarea>
            <button class="gold" type="submit" disabled={busy||!draft.trim()}>{busy?'Αποστολή…':'Στείλε'} <MobileIcon name="arrow" size={18}/></button>
          </div>
          <small>Η απάντηση μένει στα προσωπικά μηνύματα και μετά τη λήξη.</small>
        </form>
      {:else if post}<small>Οι απαντήσεις επιτρέπονται μόνο μεταξύ φίλων με ενεργά μηνύματα.</small>{/if}
      {#if notice}<div class="actions" role="status">{notice}{#if sentTo}
        {#if selection.kind==='message'}<button onclick={close}>Στη συνομιλία</button>
        {:else}<a href={threadHref(sentTo)}>Συνομιλία <MobileIcon name="arrow" size={16}/></a>{/if}
      {/if}</div>{/if}
    </footer>
  </div>
</dialog>

<style>
  dialog{position:fixed;inset:0;width:min(100%,520px);height:min(100dvh,900px);max-width:100%;max-height:100dvh;box-sizing:border-box;border:1px solid var(--lf-line);border-radius:var(--lf-radius);margin:auto;padding:0;background:var(--lf-bg);color:var(--lf-text);overscroll-behavior:contain}
  dialog::backdrop{background:color-mix(in srgb,var(--lf-bg) 88%,transparent)}
  .stage{box-sizing:border-box;min-height:320px;height:100%;display:flex;flex-direction:column;padding:calc(10px + env(safe-area-inset-top,0px)) 12px calc(12px + env(safe-area-inset-bottom,0px));gap:8px}
  .progress,header,.identity,nav,.actions,button,a{display:flex;align-items:center;gap:8px}
  .progress{gap:4px;flex:none}
  .progress i{height:3px;flex:1;background:var(--lf-line);border-radius:3px}
  .progress i.active{background:var(--lf-accent)}
  header,nav,.actions{justify-content:space-between}
  .identity{min-width:0;color:var(--lf-text);overflow:hidden}
  .identity span{min-width:0}
  strong{font:800 21px/1.1 var(--lf-heading);overflow-wrap:anywhere}
  small{display:block;color:var(--lf-muted);font-size:12px;line-height:1.45;margin-top:4px}
  .portrait{display:grid;place-items:center;overflow:hidden;border-radius:50%;border:2px solid var(--lf-accent);background:var(--lf-surface);width:42px;height:42px;flex:none;font:800 22px/1 var(--lf-heading);color:var(--lf-accent)}
  img{width:100%;height:100%;object-fit:cover}
  .content{display:flex;flex-direction:column;justify-content:safe center;align-items:center;gap:16px;flex:1;min-height:0;overflow-y:auto;text-align:center;padding:24px;border-radius:var(--lf-radius);background:linear-gradient(125deg,transparent 58%,var(--lf-accent-wash) 58% 66%,transparent 66%),linear-gradient(20deg,var(--lf-surface),var(--lf-bg));color:var(--lf-accent)}
  p{margin:0;overflow-wrap:anywhere;white-space:pre-wrap;max-width:100%}
  .content p{font:800 clamp(26px,5dvh,44px)/1.08 var(--lf-heading);text-wrap:balance;color:var(--lf-text)}
  .media{gap:0;padding:0}
  .visual{width:100%;flex:1;min-height:0}
  .visual :global(.social-media){height:100%;min-height:0}
  .media p{overflow-y:auto;max-height:24%;font:inherit;font-size:15px;line-height:1.4;padding:12px;text-align:left;align-self:stretch}
  nav{font-size:13px;font-variant-numeric:tabular-nums}
  button,a,textarea{min-height:44px;font:inherit;font-size:14px;box-sizing:border-box;border-radius:var(--lf-radius);border:1px solid var(--lf-line);background:var(--lf-surface);color:inherit;padding:8px 12px}
  button,a{justify-content:center;text-decoration:none;font-weight:700;cursor:pointer}
  a,.icon{background:none;border:0;color:var(--lf-accent);padding:0}
  .icon{min-width:44px}
  .actions{font-size:14px}
  button:disabled{opacity:.5;cursor:default}
  .gold{color:var(--lf-on-accent);background:var(--lf-accent);border-color:transparent}
  textarea{flex:1;resize:vertical;min-width:0;font-size:16px;max-height:92px}
  footer{flex:none}
  footer p{font-size:14px}
  @media(max-width:600px){dialog{border:none;border-radius:0}}
  @media(max-height:500px){.stage{gap:3px;padding-block:4px}.portrait{width:36px;height:36px}}
</style>
