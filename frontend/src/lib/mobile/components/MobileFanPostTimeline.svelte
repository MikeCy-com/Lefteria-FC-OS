<script lang="ts">
  import {onMount} from 'svelte';
  import {goto} from '$app/navigation';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanPost} from '../fan-community-post.ts';
  import MobileIcon from './MobileIcon.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  import MobileFanPostEditor from './MobileFanPostEditor.svelte';
  import MobilePrivatePostImage from './MobilePrivatePostImage.svelte';

  let {controller,tag,postId,composing,onCloseComposer}:{controller:MobileAuthController;tag:string|null;postId:string|null;composing:boolean;onCloseComposer:()=>void}=$props();
  let posts=$state<FanPost[]>([]),detail=$state<FanPost|null>(null),next=$state<number|null>(null);
  let body=$state(''),error=$state(''),busy=$state(false),loading=$state(true);
  let editing=$state(false),allowImages=$state(false);
  let removalRevision=$state<number|null>(null);
  const confirming=$derived(removalRevision!==null);
  let mediaFailed=$state(false);
  let file=$state<File|null>(null),picker=$state<HTMLInputElement>();
  let alive=false, draftId='';
  const heading=$props.id();
  const format=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const nextSlot=$derived([1,2,3,4].find(slot=>!detail?.images.includes(slot)));
  function target(id?:string,searchTag?:string,write=false){
    const params=new URLSearchParams({tab:'home',channel:'mine'});
    if(id)params.set('post',id);
    if(searchTag)params.set('tag',searchTag);
    if(write)params.set('write','1');
    return '/app?'+params;
  }
  async function load(offset=0){
    if(busy||editing||file||confirming)return;
    loading=true;error='';
    try{
      // The compose URL always starts a new draft, even with a stale post parameter.
      if(composing)return;
      if(postId){
        const post=await controller.getFanPost(postId);
        if(!alive)return;
        if(post.id!==postId)throw new Error('Η ανάρτηση δεν είναι διαθέσιμη.');
        detail=post;body=post.body;
        mediaFailed=false;allowImages=false;
        try{
          const owner=await controller.getFanCommunityProfile();
          if(alive)allowImages=owner.can_use_cover;
        }catch(cause){
          if(!alive)return;
          if(denied(cause)){error=report(cause);return;}
          mediaFailed=true;
        }
      }else{
        const page=await controller.listFanPosts(tag,offset);
        if(!alive)return;
        posts=offset?[...posts,...page.items.filter(item=>!posts.some(previous=>previous.id===item.id))]:page.items;
        next=page.next_offset;
      }
    }catch(cause){
      if(!alive)return;
      if(postId){detail=null;body='';allowImages=false;}
      error=denied(cause)?report(cause):'Δεν ήταν δυνατή η φόρτωση των αναρτήσεων.';
    }
    finally{if(alive)loading=false;}
  }
  function denied(cause:unknown){
    return !!cause&&typeof cause==='object'&&'status' in cause&&(cause.status===401||cause.status===403);
  }
  function report(cause:unknown){
    if(cause&&typeof cause==='object'&&'status' in cause){
      if(denied(cause)){posts=[];next=null;detail=null;body='';file=null;allowImages=false;editing=false;removalRevision=null;return 'Απαιτείται ενεργή σύνδεση.';}
      if(cause.status===409)return 'Η ανάρτηση άλλαξε. Ανανέωσε τη σελίδα.';
      if(cause.status===429)return 'Έφτασες το όριο αναρτήσεων ή φωτογραφιών. Δοκίμασε αργότερα.';
    }
    return 'Η ενέργεια δεν ολοκληρώθηκε. Δοκίμασε ξανά.';
  }
  async function act(action:()=>Promise<void>){
    if(busy)return;
    busy=true;error='';
    try{await action();}catch(cause){if(alive)error=report(cause);}
    finally{if(alive)busy=false;}
  }
  function save(event:SubmitEvent){
    event.preventDefault();
    const targetId=composing?draftId:detail?.id;
    const version=composing?0:detail?.revision;
    if(!targetId||version===undefined||(!composing&&targetId!==postId))return;
    void act(async()=>{
      const saved=await controller.saveFanPost(targetId,body.trim(),version);
      if(!alive)return;
      if(saved.id!==targetId)throw new Error('Δεν επιβεβαιώθηκε η ανάρτηση.');
      if(composing)await goto(target(saved.id),{replace:true});
      else {detail=saved;editing=false;body=saved.body;}
    });
  }
  function changeImage(slot:number,image:File|null){
    if(!detail||detail.id!==postId||loading||busy||confirming||image&&!allowImages)return;
    const current=detail;
    void act(async()=>{
      const saved=await controller.changeFanPostImage(current.id,slot,current.revision,image);
      if(!alive)return;
      if(saved.id!==current.id)throw new Error('Δεν επιβεβαιώθηκε η ανάρτηση.');
      detail=saved;file=null;if(picker)picker.value='';
    });
  }
  function remove(){
    if(busy||loading||!detail||detail.revision!==removalRevision)return;
    const current=detail;
    void act(async()=>{await controller.removeFanPost(current.id,current.revision);if(alive)await goto(target());});
  }
  onMount(()=>{alive=true;draftId=crypto.randomUUID();void load();return()=>{alive=false;};});
</script>

<section class="timeline" data-testid="fan-owned-posts" aria-labelledby={heading}>
  <a class="back" href={postId||tag||composing?target():'/app?tab=home'}><MobileIcon name="back" size={18}/>{postId||tag||composing?'Οι αναρτήσεις μου':'Ροή συλλόγου'}</a>
  <header>
    <h1 id={heading}>{composing?'Νέα ανάρτηση':tag?'#'+tag:postId?'Η ανάρτησή μου':'Οι αναρτήσεις μου'}</h1>
    {#if !postId&&!composing}<a class="primary" href={target(undefined,undefined,true)}>Νέα ανάρτηση</a>{/if}
  </header>
  {#if error && !composing && !editing}<p role="alert">{error}</p>{/if}
  {#if loading&&!posts.length&&!detail}<p role="status">Φόρτωση…</p>
  {:else if composing||editing}
    <MobileFanPostEditor bind:body author={$controller.user?.name || 'Φίλαθλος'} avatar={$controller.user?.avatar_url}
      {editing} {busy} {error} onSave={save} onDismiss={() => {
        if (composing) onCloseComposer();
        else { editing=false; body=detail?.body??''; error=''; }
      }}>
      {#snippet images()}
        {#if detail && allowImages}
          {#each detail.images as slot (slot)}<MobilePrivatePostImage {controller} postId={detail.id} {slot}/>{/each}
        {/if}
      {/snippet}
    </MobileFanPostEditor>
  {:else if postId&&detail}
    <article>
      <div class="post-heading">
        <p class="meta"><span>Μόνο εγώ</span><time datetime={detail.created_at}>{format.format(new Date(detail.created_at))}</time></p>
        <RecordActions label="Ιδιωτική ανάρτηση" context={$controller.user?.id+':'+$controller.user?.role+':'+detail.id+':'+detail.revision} disabled={busy||loading||!!file||confirming}>
          {#snippet more()}
            <button type="button" disabled={busy||loading||!!file||confirming} onclick={()=>{body=detail?.body??'';editing=true;}}>Επεξεργασία</button>
            <button type="button" data-danger disabled={busy||loading||!!file||confirming} onclick={()=>removalRevision=detail?.revision??null}>Διαγραφή</button>
          {/snippet}
        </RecordActions>
      </div>
      {#if confirming}
        <div class="confirm" role="alert">
          <p>Να διαγραφεί η ανάρτηση μαζί με τις φωτογραφίες της;</p>
          <button type="button" disabled={busy} onclick={()=>removalRevision=null}>Ακύρωση</button>
          <button type="button" disabled={busy||loading||detail.revision!==removalRevision} onclick={remove}>Οριστική διαγραφή</button>
        </div>
      {/if}
      <p class="post-body">{detail.body}</p>
      {#if detail.tags.length}<nav aria-label="Ετικέτες">{#each detail.tags as item (item)}<a href={target(undefined,item)}>#{item}</a>{/each}</nav>{/if}
      {#if mediaFailed}
        <div class="retry">
          <p role="status">Δεν επιβεβαιώθηκε η πρόσβαση στις φωτογραφίες.</p>
          <button type="button" disabled={busy||loading||confirming} onclick={()=>void load()}>Έλεγχος πρόσβασης ξανά</button>
        </div>
      {/if}
      {#if detail.images.length}
        <h2>Φωτογραφίες · {detail.images.length}</h2>
        <div class="gallery">
          {#each detail.images as slot (slot)}
            <div class="photo">
              {#if allowImages}{#key detail.id+':'+slot+':'+detail.revision}<MobilePrivatePostImage {controller} postId={detail.id} {slot}/>{/key}{/if}
              <button type="button" disabled={busy||loading||!!file||confirming} onclick={()=>{if(window.confirm('Να αφαιρεθεί η φωτογραφία '+slot+' από την ανάρτηση;'))changeImage(slot,null);}}>Αφαίρεση φωτογραφίας {slot}</button>
            </div>
          {/each}
        </div>
      {/if}
      {#if allowImages&&nextSlot&&!confirming}
        <label class="picker">Προσθήκη φωτογραφίας<input bind:this={picker} type="file" accept="image/jpeg,image/png,image/webp" disabled={busy}
          onchange={event=>file=event.currentTarget.files?.[0]??null}/></label>
        <small>JPG, PNG ή WebP · έως 5 MiB</small>
        {#if file}
          <p class="filename" role="status">{file.name}</p>
          <div class="actions">
            <button type="button" class="primary" disabled={busy} onclick={()=>nextSlot&&changeImage(nextSlot,file)}>Αποθήκευση φωτογραφίας</button>
            <button type="button" disabled={busy} onclick={()=>{file=null;if(picker)picker.value='';picker?.focus();}}>Ακύρωση επιλογής</button>
          </div>
        {/if}
      {/if}
    </article>
  {:else if postId}
    <button onclick={()=>void load()}>Ανανέωση</button>
  {:else}
    {#each posts as post (post.id)}
      <article><a class="post-link" href={target(post.id)}>
        <span class="meta"><span>Μόνο εγώ</span>{format.format(new Date(post.created_at))}</span>
        <p class="post-body">{post.body}</p>
        <span class="post-info">
          {#if post.images.length}<small>{post.images.length} {post.images.length===1?'φωτογραφία':'φωτογραφίες'}</small>{/if}
          <strong>Προβολή <span aria-hidden="true">→</span></strong>
        </span>
      </a></article>
    {/each}
    {#if !posts.length&&!error}<p>{tag?'Δεν υπάρχουν αναρτήσεις με αυτή την ετικέτα.':'Δεν έχεις ακόμα ιδιωτικές αναρτήσεις.'}</p>{/if}
    {#if error}<button disabled={loading} onclick={()=>void load()}>Ανανέωση</button>{/if}
    {#if next!==null}<button disabled={loading} onclick={()=>next!==null&&void load(next)}>Περισσότερες αναρτήσεις</button>{/if}
  {/if}
</section>
<style>
  .timeline { max-width:790px; margin:auto; color:var(--lf-text); }
  header,.actions,nav { display:flex;align-items:center;flex-wrap:wrap;gap:12px; }
  header { justify-content:space-between;margin:16px 0 20px; }
  h1 { font:800 var(--lf-workspace-title)/1.2 var(--lf-heading);margin:0;overflow-wrap:anywhere; }
  .back,nav a { display:inline-flex;align-items:center;gap:6px;min-height:44px;color:var(--lf-accent); }
  article { container-type:inline-size; border:1px solid #363636;background:#121212;padding:clamp(12px,2vw,20px);margin-bottom:14px;overflow-wrap:anywhere; }
  article:has(.post-link) { border-inline-start:3px solid var(--lf-accent);padding:0; }
  .picker { position:relative;display:grid;place-items:center;min-height:44px;background:#1a1a1a;border:1px dashed #646464;color:var(--lf-accent);font-weight:bold; }
  .picker input { position:absolute;inset:0;opacity:0;width:100%;height:100%;cursor:pointer; }
  .picker + small { display:block;margin-top:8px; }
  .filename { margin-bottom:0; }
  h2 { font-size:18px;margin:12px 0; }
  .gallery,.photo { display:grid;grid-template-columns:minmax(0,1fr);gap:10px; }
  .photo { gap:0;background:#080808;grid-template-rows:1fr auto; }
  .photo button { font-size:14px;border:1px solid #444;color:var(--lf-muted); }
  @container (min-width:540px){.gallery:has(.photo + .photo){grid-template-columns:repeat(2,minmax(0,1fr))}}
  .retry,.confirm { border-inline-start:2px solid var(--lf-accent);padding:12px;background:#090909; }
  .retry p,.confirm p { margin:0 0 10px; }
  .confirm button { margin:4px; }
  .timeline :is(button,a):focus-visible,.picker:focus-within{outline:2px solid var(--lf-accent);outline-offset:3px}
  .timeline a { text-decoration:none; }
  button:disabled{opacity:.55;cursor:default}
  article .actions,.picker,.confirm { margin-top:14px; }
  button,.primary,input { box-sizing:border-box;max-width:100%;min-height:44px;font:inherit; }
  button,input { background:var(--lf-surface);color:var(--lf-text);border:1px solid var(--lf-brand-edge);padding:8px 12px; }
  button,.primary { border-radius:var(--lf-radius);cursor:pointer; }
  .primary { display:inline-flex;align-items:center;padding:8px 16px;background:var(--lf-accent);color:var(--lf-on-accent);font-weight:750; }
  .post-heading { display:flex;align-items:center;justify-content:space-between;gap:8px; }
  .post-heading .meta { min-width:0; }
  .meta,small { color:var(--lf-muted);font-size:14px; }
  .meta,.post-info { display:flex;align-items:center;gap:10px;flex-wrap:wrap;margin:0; }
  .meta span { padding:4px 8px;color:var(--lf-accent);font-weight:700;background:var(--lf-accent-wash); }
  .post-body { white-space:pre-wrap;overflow-wrap:anywhere;font-size:clamp(17px,2vw,20px);line-height:1.45;margin:12px 0; }
  .post-link { display:block;color:inherit;padding:16px; }
  .post-link:hover { background:#191919; }
  .post-info { border-top:1px solid var(--lf-line);padding-top:12px; }
  .post-info strong { margin-inline-start:auto;color:var(--lf-accent); }
</style>
