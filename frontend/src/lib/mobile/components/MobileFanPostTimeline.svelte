<script lang="ts">
  import {onMount} from 'svelte';
  import {goto} from '$app/navigation';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanPost} from '../fan-community-post.ts';
  import MobileIcon from './MobileIcon.svelte';
  import IconAction from '../../public/IconAction.svelte';
  import MobileFanPostEditor from './MobileFanPostEditor.svelte';
  import MobilePrivatePostImage from './MobilePrivatePostImage.svelte';

  let {controller,tag,postId,composing,onCloseComposer}:{controller:MobileAuthController;tag:string|null;postId:string|null;composing:boolean;onCloseComposer:()=>void}=$props();
  let posts=$state<FanPost[]>([]),detail=$state<FanPost|null>(null),next=$state<number|null>(null);
  let body=$state(''),error=$state(''),busy=$state(false),loading=$state(true);
  let editing=$state(false),confirming=$state(false),allowImages=$state(false);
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
    loading=true;error='';
    try{
      if(postId){
        const post=await controller.getFanPost(postId);
        if(!alive)return;
        detail=post;body=post.body;
        const owner=await controller.getFanCommunityProfile();
        if(alive)allowImages=owner.can_use_cover;
      }else if(!composing){
        const page=await controller.listFanPosts(tag,offset);
        if(!alive)return;
        posts=offset?[...posts,...page.items.filter(item=>!posts.some(previous=>previous.id===item.id))]:page.items;
        next=page.next_offset;
      }
    }catch{if(alive)error='Δεν ήταν δυνατή η φόρτωση των αναρτήσεων.';}
    finally{if(alive)loading=false;}
  }
  function report(cause:unknown){
    if(cause&&typeof cause==='object'&&'status' in cause){
      if(cause.status===401||cause.status===403){posts=[];detail=null;body='';file=null;allowImages=false;return 'Απαιτείται ενεργή σύνδεση.';}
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
    void act(async()=>{
      const saved=await controller.saveFanPost(detail?.id??draftId,body.trim(),detail?.revision??0);
      if(!alive)return;
      if(composing)await goto(target(saved.id),{replace:true});
      else {detail=saved;editing=false;body=saved.body;}
    });
  }
  function changeImage(slot:number,image:File|null){
    if(!detail)return;
    const current=detail;
    void act(async()=>{
      const saved=await controller.changeFanPostImage(current.id,slot,current.revision,image);
      if(alive){detail=saved;file=null;if(picker)picker.value='';}
    });
  }
  function remove(){
    if(!detail)return;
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
      <p class="meta"><time datetime={detail.created_at}>{format.format(new Date(detail.created_at))}</time> · Μόνο εγώ</p>
      <p class="post-body">{detail.body}</p>
      {#if detail.tags.length}<nav aria-label="Ετικέτες">{#each detail.tags as item (item)}<a href={target(undefined,item)}>#{item}</a>{/each}</nav>{/if}
      {#each detail.images as slot (slot)}
        {#if allowImages}{#key detail.id+':'+slot+':'+detail.revision}<MobilePrivatePostImage {controller} postId={detail.id} {slot}/>{/key}{/if}
        <button type="button" disabled={busy} onclick={()=>changeImage(slot,null)}>Αφαίρεση φωτογραφίας {slot}</button>
      {/each}
      {#if allowImages&&nextSlot}
        <label class="picker">Προσθήκη φωτογραφίας<input bind:this={picker} type="file" accept="image/jpeg,image/png,image/webp" disabled={busy}
          onchange={event=>file=event.currentTarget.files?.[0]??null}/></label>
        {#if file}<button disabled={busy} onclick={()=>nextSlot&&changeImage(nextSlot,file)}>Αποθήκευση φωτογραφίας</button>{/if}
      {/if}
      <div class="actions"><IconAction action="edit" label="Επεξεργασία" disabled={busy} onclick={()=>{body=detail?.body??'';editing=true;}}/>
      <IconAction action="delete" label="Διαγραφή" disabled={busy} onclick={()=>confirming=true}/></div>
      {#if confirming}<div class="confirm"><p>Να διαγραφεί η ανάρτηση μαζί με τις φωτογραφίες της;</p>
        <button disabled={busy} onclick={remove}>Οριστική διαγραφή</button><button disabled={busy} onclick={()=>confirming=false}>Ακύρωση</button></div>{/if}
    </article>
  {:else if postId}
    <button onclick={()=>void load()}>Ανανέωση</button>
  {:else}
    {#each posts as post (post.id)}
      <article><a class="post-link" href={target(post.id)}>
        <span class="meta">{format.format(new Date(post.created_at))} · Μόνο εγώ</span>
        <p class="post-body">{post.body}</p>
        {#if post.images.length}<small>{post.images.length} {post.images.length===1?'φωτογραφία':'φωτογραφίες'}</small>{/if}
      </a></article>
    {/each}
    {#if !posts.length&&!error}<p>{tag?'Δεν υπάρχουν αναρτήσεις με αυτή την ετικέτα.':'Δεν έχεις δημοσιεύσει ακόμα.'}</p>{/if}
    {#if error}<button disabled={loading} onclick={()=>void load()}>Ανανέωση</button>{/if}
    {#if next!==null}<button disabled={loading} onclick={()=>next!==null&&void load(next)}>Περισσότερες αναρτήσεις</button>{/if}
  {/if}
</section>
<style>
  .timeline { max-width:790px; margin:auto; color:var(--lf-text); }
  header,.actions,nav { display:flex;align-items:center;flex-wrap:wrap;gap:12px; }
  header { justify-content:space-between;margin:16px 0 20px; }
  h1 { font:800 clamp(30px,5vw,54px)/1 var(--lf-heading);margin:0;overflow-wrap:anywhere; }
  .back,nav a { display:inline-flex;align-items:center;gap:6px;min-height:44px;color:var(--lf-accent); }
  article { border-top:1px solid var(--lf-line);padding:16px 0; }
  .picker { display:grid;gap:8px; }
  article .actions,.picker,.confirm { margin-top:14px; }
  button,.primary,input { box-sizing:border-box;max-width:100%;min-height:44px;font:inherit; }
  button,input { background:var(--lf-surface);color:var(--lf-text);border:1px solid var(--lf-brand-edge);padding:8px 12px; }
  button,.primary { border-radius:var(--lf-radius);cursor:pointer; }
  .primary { display:inline-flex;align-items:center;padding:8px 16px;background:var(--lf-accent);color:var(--lf-on-accent);font-weight:750; }
  .meta,small { color:var(--lf-muted);font-size:13px; }
  .post-body { white-space:pre-wrap;overflow-wrap:anywhere;font-size:clamp(17px,2.2vw,24px);line-height:1.45; }
  .post-link { display:block;color:inherit;text-decoration:none; }
</style>
