<script lang="ts">
  import MobileFanCaption from './MobileFanCaption.svelte';
  import MobileSocialText from './MobileSocialText.svelte';
  import {captionLimits} from '../fan-social-text.ts';
  import {onMount,untrack} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanSocialComment} from '../fan-social.ts';
  import MobileIcon from './MobileIcon.svelte';
  import IconAction from '../../public/IconAction.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  let {controller,postId,onClose,onChanged,onUnavailable,context=null,mentionsFirst=false}:{controller:MobileAuthController;context?:{revision:number;commentId:string}|null;postId:string;mentionsFirst?:boolean;onClose:()=>void;onChanged:()=>void;onUnavailable:()=>void}=$props();
  let dialog=$state<HTMLDialogElement>(),rows=$state<FanSocialComment[]>([]),next=$state<number|null>(null),loading=$state(true),busy=$state(false),draft=$state(''),error=$state(''),reply=$state<FanSocialComment|null>(null);
  let alive=false,writeId='',lastBody='';
  let focused=$state(untrack(()=>!!context));
  let onlyMentions=$state(untrack(()=>mentionsFirst));
  function selectComments(value:boolean){
    if(loading||busy||!focused&&onlyMentions===value)return;
    focused=false;reply=null;
    rows=[];next=null;onlyMentions=value;
    void load();
  }
  async function load(offset=0){
    loading=true;error='';
    try{
      const result=focused&&context
        ?await controller.getFanActivityThread(postId,context.revision,context.commentId)
        :await controller.getFanSocialComments(postId,offset,onlyMentions);
      if(alive){
        rows=offset?[...rows,...result.items.filter(row=>!rows.some(old=>old.id===row.id))]:result.items;
        next=result.next_offset;
        if(focused)reply=rows.find(row=>!row.parent_id)??null;
      }
    }
    catch(cause){if(alive)failed(cause);}finally{if(alive)loading=false;}}
  function failed(cause:unknown){
    const status=cause&&typeof cause==='object'&&'status' in cause?cause.status:null;
    if(status===401||status===403||status===404){rows=[];draft='';onUnavailable();onClose();return;}
    error=status===429?'Δοκίμασε ξανά σε λίγο.':status===409?'Το σχόλιο άλλαξε. Ανανέωσε τη συζήτηση.':'Το σχόλιο δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
  }
  async function send(event:SubmitEvent){
    event.preventDefault();if(busy||loading||!draft.trim()||!!captionLimits(draft)||focused&&(!context||!reply))return;
    const identity=JSON.stringify([draft.trim(),reply?.id??null]);
    if(lastBody!==identity){writeId=crypto.randomUUID();lastBody=identity;}
    busy=true;error='';
    try{
      const comment=focused&&context&&reply
        ?await controller.replyToFanActivity(postId,context.revision,context.commentId,writeId,reply.id,draft.trim())
        :await controller.saveFanSocialComment(postId,writeId,draft.trim(),reply?.id??null);
      if(!alive)return;
      const previous=rows.filter(row=>row.id!==comment.id);
      rows=focused?[...previous,comment]:[comment,...previous];
      draft='';lastBody='';if(!focused)reply=null;
      onChanged();
      if(onlyMentions){onlyMentions=false;next=null;await load();}
    }
    catch(cause){if(alive)failed(cause);}finally{if(alive)busy=false;}
  }
  async function remove(row:FanSocialComment){if(busy||!row.own||!window.confirm(row.parent_id?'Να διαγραφεί η απάντησή σου;':'Να διαγραφεί το σχόλιό σου μαζί με τις απαντήσεις του;'))return;busy=true;try{await controller.removeFanSocialComment(postId,row.id);if(alive){rows=rows.filter(item=>item.id!==row.id&&item.parent_id!==row.id);if(reply?.id===row.id)reply=null;onChanged();if(focused)onClose();else await load();}}
    catch(cause){if(alive)failed(cause);}finally{if(alive)busy=false;}}
  onMount(()=>{alive=true;dialog?.showModal();void load();return()=>{alive=false;};});
</script>
<dialog bind:this={dialog} class="social-comments" aria-labelledby="fan-social-comments-title" oncancel={event=>{event.preventDefault();onClose();}} data-testid="fan-social-comments">
  <header><h2 id="fan-social-comments-title">{focused?'Η συζήτησή σου':'Η κερκίδα μιλά'}</h2><button aria-label="Κλείσιμο σχολίων" onclick={onClose}><MobileIcon name="close"/></button></header>
  <nav aria-label="Φίλτρο σχολίων">
    <button type="button" disabled={busy||loading} aria-pressed={!focused&&!onlyMentions} onclick={()=>selectComments(false)}>Όλα</button>
    <button type="button" disabled={busy||loading} aria-pressed={onlyMentions} onclick={()=>selectComments(true)}>Αναφορές σε εμένα</button>
  </nav>
  <div class="comment-list">{#each rows as row(row.id)}<article class:reply={!!row.parent_id} class:highlight={focused&&context?.commentId===row.id}><strong>{row.author_name}</strong><p><MobileSocialText body={row.body} mentions={row.mentions}/></p><small>{row.state==='pending'?'Σε έλεγχο · ορατό μόνο σε εσένα':new Date(row.created_at).toLocaleDateString('el-CY',{timeZone:'Asia/Nicosia'})}</small>
    <RecordActions label={'Σχόλιο: '+row.author_name} context={`${$controller.user?.id}:${$controller.user?.role}:${postId}:${row.id}:${row.state}:${row.own}`}>
      {#snippet primary()}{#if row.own&&(row.state!=='approved'||row.parent_id)}<IconAction action="delete" label="Διαγραφή" aria-label={'Διαγραφή σχολίου: '+row.author_name} disabled={busy} onclick={()=>void remove(row)}/>{/if}{/snippet}
      {#snippet more()}
        {#if row.state==='approved'&&!row.parent_id}
          <button type="button" disabled={busy} onclick={()=>reply=row}>Απάντηση</button>
          {#if row.own}<button type="button" data-danger disabled={busy} onclick={()=>void remove(row)}>Διαγραφή σχολίου</button>{/if}
        {/if}
      {/snippet}
    </RecordActions></article>{/each}
    {#if loading}<p role="status">Φόρτωση σχολίων…</p>{:else if !rows.length&&!error}<p>{onlyMentions?'Δεν υπάρχει σχόλιο που να σε αναφέρει.':'Άνοιξε τη συζήτηση με το πρώτο σχόλιο.'}</p>{/if}
    {#if next!==null}<button disabled={loading} onclick={()=>next!==null&&void load(next)}>Περισσότερα σχόλια</button>{/if}
    {#if error}<p role="alert">{error}</p><button disabled={loading||busy} onclick={()=>void load()}>Ανανέωση</button>{/if}
  </div>
  <form onsubmit={send}>{#if reply}<p>{focused?'Απάντηση στη συζήτηση':'Απάντηση σε '+reply.author_name}<button type="button" disabled={busy||loading} onclick={()=>{if(focused)selectComments(false);else reply=null;}}>Ακύρωση</button></p>{/if}
    <MobileFanCaption {controller} comment bind:body={draft} disabled={busy}/>
    <button class="primary" disabled={busy||loading||!draft.trim()||!!captionLimits(draft)||focused&&!reply}>{busy?'Αποστολή…':reply?'Στείλε απάντηση':'Στείλε σχόλιο'}</button><small>Τα νέα σχόλια εμφανίζονται μετά τον έλεγχο της ομάδας.</small>
  </form>
</dialog>
<style>
  article.highlight{background:var(--lf-accent-wash);border-inline-start:3px solid var(--lf-accent);padding-inline:12px}
  .social-comments{box-sizing:border-box;width:min(34rem,calc(100% - 24px));max-height:88dvh;margin:auto;padding:0;border:1px solid var(--lf-line);border-radius:16px;background:var(--lf-bg);color:var(--lf-text)}
  .social-comments::backdrop{background:color-mix(in srgb,var(--lf-bg) 80%,transparent)}header{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:16px 20px;border-bottom:1px solid var(--lf-line)}h2{font:800 28px/1 var(--lf-heading);margin:0}
  .comment-list{padding:0 20px;max-height:48dvh;overflow:auto}article{padding:16px 0;border-bottom:1px solid var(--lf-line)}article.reply{margin-left:20px}article p{white-space:pre-wrap;overflow-wrap:anywhere;margin:8px 0}
  button{min-height:44px;box-sizing:border-box;padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);font:inherit}button{cursor:pointer}header button{display:grid;place-items:center;border:0}small{display:block;color:var(--lf-muted);font-size:11px;line-height:1.5}form{display:grid;gap:10px;padding:20px}form p{margin:0;font-size:12px}.primary{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
  @media(max-width:767px){.social-comments{position:fixed;inset:auto 0 0;width:100%;max-height:88dvh;margin:0;border-radius:16px 16px 0 0;padding-bottom:env(safe-area-inset-bottom)}}
  nav{padding:0 16px 8px;display:flex;gap:8px;flex-wrap:wrap}
  nav button{font-size:14px;font-weight:650}
  nav button[aria-pressed=true]{color:var(--lf-accent);background:var(--lf-accent-wash);border-color:var(--lf-brand-edge)}
  .social-comments{overflow-y:auto;overscroll-behavior:contain}
  .comment-list{max-height:min(38dvh,350px)}
</style>
