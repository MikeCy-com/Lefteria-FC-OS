<script lang="ts">
  import MobileFanFriendShare from './MobileFanFriendShare.svelte';
  import {onMount} from 'svelte';
  import {sharedPostHref} from '../fan-social-text.ts';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanSocialPost} from '../fan-social.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller,post,onClose,onUnavailable}:{
    controller:MobileAuthController;post:FanSocialPost;onClose:()=>void;onUnavailable:()=>void
  }=$props();
  let dialog:HTMLDialogElement,input:HTMLInputElement;
  let url=$state(''),message=$state(''),busy=$state(false),loading=$state(true),canShare=$state(false);
  let friends=$state(true),sending=$state(false);
  function switchTab(direct:boolean){
    if(busy||sending)return;
    friends=direct;
    if(direct)request?.abort();
    else if(!url)void prepare();
  }
  let request:AbortController|undefined;
  async function prepare(){
    request?.abort();
    const {signal}=request=new AbortController();
    message='';loading=true;url='';
    try{
      const ref=await controller.getFanShareReference(post.id,post.revision,signal);
      if(signal.aborted)return;
      url=new URL(sharedPostHref(ref),location.origin).href;
      canShare=typeof navigator.share==='function'&&(!navigator.canShare||navigator.canShare({url}));
    }catch(cause){
      if(signal.aborted)return;
      const code=cause&&typeof cause==='object'&&'status' in cause?cause.status:null;
      if(code===401||code===403||code===404||code===409){
        onUnavailable();onClose();return;
      }
      message='Δεν μπορέσαμε να ετοιμάσουμε τον σύνδεσμο.';
    }finally{if(!signal.aborted)loading=false;}
  }
  async function share(native:boolean){
    if(!url||busy)return;
    busy=true;message='';
    try{
      if(native)await navigator.share({url});
      else{await navigator.clipboard.writeText(url);message='Ο σύνδεσμος αντιγράφηκε.';}
    }catch(cause){
      if(cause instanceof DOMException&&cause.name==='AbortError')return;
      input?.focus();input?.select();
      message='Αντίγραψε τον επιλεγμένο σύνδεσμο και επικόλλησέ τον στην εφαρμογή που θέλεις.';
    }finally{busy=false;}
  }
  onMount(()=>{
    dialog.showModal();
    return()=>{request?.abort();dialog?.close();};
  });
</script>
<dialog bind:this={dialog} aria-labelledby="share-title" oncancel={event=>{event.preventDefault();if(!sending)onClose();}}>
  <header><h2 id="share-title">Κοινοποίηση</h2><button aria-label="Κλείσιμο" disabled={sending} onclick={onClose}><MobileIcon name="close"/></button></header>
  <div class="modes" role="group" aria-label="Τρόπος κοινοποίησης">
    <button type="button" disabled={busy||sending} aria-pressed={friends} onclick={()=>switchTab(true)}><MobileIcon name="messages" size={18}/>Φίλοι</button>
    <button type="button" disabled={busy||sending} aria-pressed={!friends} onclick={()=>switchTab(false)}>Άλλες εφαρμογές</button>
  </div>
  <div hidden={!friends}><MobileFanFriendShare {controller} {post} bind:sending/></div>
  {#if !friends}
  <p>Μοιράσου τον σύνδεσμο της ανάρτησης. Θα την ανοίξουν μόνο συνδεδεμένοι φίλαθλοι που έχουν πρόσβαση.</p>
  {#if loading}<p role="status">Ετοιμάζουμε τον σύνδεσμο…</p>
  {:else if url}
    {#if canShare}<button class="primary" disabled={busy} onclick={()=>void share(true)}>Κοινοποίηση σε εφαρμογή <MobileIcon name="arrow" size={20}/></button>{/if}
    <div class="copy">
      <input bind:this={input} readonly aria-label="Σύνδεσμος ανάρτησης" value={url} onfocus={event=>event.currentTarget.select()}/>
      <button disabled={busy} onclick={()=>void share(false)}>Αντιγραφή</button>
    </div>
    <p>Διάλεξε ένα κοινωνικό δίκτυο ή επικόλλησε τον σύνδεσμο σε μήνυμα ή δημοσίευση.</p>
  {:else}<button onclick={()=>void prepare()}>Δοκίμασε ξανά</button>{/if}
  {#if message}<p role="status">{message}</p>{/if}
  {/if}
</dialog>
<style>
  dialog{width:min(440px,100%);box-sizing:border-box;padding:22px;max-height:90dvh;overflow-y:auto;border:1px solid var(--lf-line);border-top:4px solid var(--lf-accent);background:var(--lf-surface);color:var(--lf-text);border-radius:var(--lf-radius)}
  dialog::backdrop{background:color-mix(in srgb,var(--lf-bg) 75%,transparent)}
  header,.copy,button{display:flex;align-items:center;gap:12px;justify-content:space-between}
  h2{margin:0;font:800 32px/1 var(--lf-heading)}
  button,input{min-height:44px;background:var(--lf-bg);color:var(--lf-text);font:inherit;border:1px solid var(--lf-line);padding:0 12px;border-radius:var(--lf-radius)}
  button{font-weight:700;cursor:pointer}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent);width:100%;margin-bottom:14px}
  input{min-width:0;flex:1}
  p{font-size:14px;line-height:1.55;color:var(--lf-muted)}
  p[role=status]{color:var(--lf-accent)}
  @media(max-width:600px){dialog{position:fixed;inset:auto 0 0;margin:0;padding:20px 16px calc(16px + env(safe-area-inset-bottom));border-radius:18px 18px 0 0}}
  .modes{display:flex;gap:8px;margin-block:16px;flex-wrap:wrap}
  .modes button{justify-content:center;flex:auto;font-size:14px;gap:8px}
  .modes button[aria-pressed=true]{color:var(--lf-accent);background:var(--lf-accent-wash);border-color:currentColor}
</style>
