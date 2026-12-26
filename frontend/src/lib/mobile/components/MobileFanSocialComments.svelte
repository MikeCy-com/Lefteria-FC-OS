<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanSocialComment} from '../fan-social.ts';
  import MobileIcon from './MobileIcon.svelte';
  import IconAction from '../../public/IconAction.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  let {controller,postId,onClose,onChanged,onUnavailable}:{controller:MobileAuthController;postId:string;onClose:()=>void;onChanged:()=>void;onUnavailable:()=>void}=$props();
  let dialog=$state<HTMLDialogElement>(),rows=$state<FanSocialComment[]>([]),next=$state<number|null>(null),loading=$state(true),busy=$state(false),draft=$state(''),error=$state(''),reply=$state<FanSocialComment|null>(null);
  let alive=false,writeId='',lastBody='';
  async function load(offset=0){loading=true;error='';try{const result=await controller.getFanSocialComments(postId,offset);if(alive){rows=offset?[...rows,...result.items.filter(row=>!rows.some(old=>old.id===row.id))]:result.items;next=result.next_offset;}}
    catch(cause){if(alive)failed(cause);}finally{if(alive)loading=false;}}
  function failed(cause:unknown){
    const status=cause&&typeof cause==='object'&&'status' in cause?cause.status:null;
    if(status===401||status===403||status===404){rows=[];draft='';onUnavailable();onClose();return;}
    error=status===429?'Δοκίμασε ξανά σε λίγο.':status===409?'Το σχόλιο άλλαξε. Ανανέωσε τη συζήτηση.':'Το σχόλιο δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
  }
  async function send(event:SubmitEvent){
    event.preventDefault();if(busy||!draft.trim())return;
    const identity=JSON.stringify([draft.trim(),reply?.id??null]);
    if(lastBody!==identity){writeId=crypto.randomUUID();lastBody=identity;}
    busy=true;error='';try{const comment=await controller.saveFanSocialComment(postId,writeId,draft.trim(),reply?.id??null);if(alive){rows=[comment,...rows.filter(row=>row.id!==comment.id)];draft='';reply=null;lastBody='';onChanged();}}
    catch(cause){if(alive)failed(cause);}finally{if(alive)busy=false;}
  }
  async function remove(row:FanSocialComment){if(busy||!row.own||!window.confirm(row.parent_id?'Να διαγραφεί η απάντησή σου;':'Να διαγραφεί το σχόλιό σου μαζί με τις απαντήσεις του;'))return;busy=true;try{await controller.removeFanSocialComment(postId,row.id);if(alive){rows=rows.filter(item=>item.id!==row.id&&item.parent_id!==row.id);if(reply?.id===row.id)reply=null;onChanged();await load();}}
    catch(cause){if(alive)failed(cause);}finally{if(alive)busy=false;}}
  onMount(()=>{alive=true;dialog?.showModal();void load();return()=>{alive=false;};});
</script>
<dialog bind:this={dialog} class="social-comments" aria-labelledby="fan-social-comments-title" oncancel={event=>{event.preventDefault();onClose();}} data-testid="fan-social-comments">
  <header><h2 id="fan-social-comments-title">Η κερκίδα μιλά</h2><button aria-label="Κλείσιμο σχολίων" onclick={onClose}><MobileIcon name="close"/></button></header>
  <div class="comment-list">{#each rows as row(row.id)}<article class:reply={!!row.parent_id}><strong>{row.author_name}</strong><p>{row.body}</p><small>{row.state==='pending'?'Σε έλεγχο · ορατό μόνο σε εσένα':new Date(row.created_at).toLocaleDateString('el-CY',{timeZone:'Asia/Nicosia'})}</small>
    <RecordActions label={'Σχόλιο: '+row.author_name} context={`${$controller.user?.id}:${$controller.user?.role}:${postId}:${row.id}:${row.state}:${row.own}`}>
      {#snippet primary()}{#if row.own&&(row.state!=='approved'||row.parent_id)}<IconAction action="delete" label="Διαγραφή" aria-label={'Διαγραφή σχολίου: '+row.author_name} disabled={busy} onclick={()=>void remove(row)}/>{/if}{/snippet}
      {#snippet more()}
        {#if row.state==='approved'&&!row.parent_id}
          <button type="button" disabled={busy} onclick={()=>reply=row}>Απάντηση</button>
          {#if row.own}<button type="button" data-danger disabled={busy} onclick={()=>void remove(row)}>Διαγραφή σχολίου</button>{/if}
        {/if}
      {/snippet}
    </RecordActions></article>{/each}
    {#if loading}<p role="status">Φόρτωση σχολίων…</p>{:else if !rows.length&&!error}<p>Άνοιξε τη συζήτηση με το πρώτο σχόλιο.</p>{/if}
    {#if next!==null}<button disabled={loading} onclick={()=>next!==null&&void load(next)}>Περισσότερα σχόλια</button>{/if}
    {#if error}<p role="alert">{error}</p><button disabled={loading||busy} onclick={()=>void load()}>Ανανέωση</button>{/if}
  </div>
  <form onsubmit={send}>{#if reply}<p>Απάντηση στον/στην {reply.author_name}<button type="button" onclick={()=>reply=null}>Ακύρωση</button></p>{/if}
    <label for="social-comment">Το σχόλιό σου</label><textarea id="social-comment" bind:value={draft} maxlength="1000" rows="2" placeholder="Πάμε Λευτεριά!" disabled={busy}></textarea>
    <button class="primary" disabled={busy||!draft.trim()}>{busy?'Αποστολή…':'Στείλε σχόλιο'}</button><small>Τα νέα σχόλια εμφανίζονται μετά τον έλεγχο της ομάδας.</small>
  </form>
</dialog>
<style>
  .social-comments{box-sizing:border-box;width:min(34rem,calc(100% - 24px));max-height:88dvh;margin:auto;padding:0;border:1px solid var(--lf-line);border-radius:16px;background:var(--lf-bg);color:var(--lf-text)}
  .social-comments::backdrop{background:color-mix(in srgb,var(--lf-bg) 80%,transparent)}header{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:16px 20px;border-bottom:1px solid var(--lf-line)}h2{font:800 28px/1 var(--lf-heading);margin:0}
  .comment-list{padding:0 20px;max-height:48dvh;overflow:auto}article{padding:16px 0;border-bottom:1px solid var(--lf-line)}article.reply{margin-left:20px}article p{white-space:pre-wrap;overflow-wrap:anywhere;margin:8px 0}
  button,textarea{min-height:44px;box-sizing:border-box;padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);font:inherit}button{cursor:pointer}header button{display:grid;place-items:center;border:0}small{display:block;color:var(--lf-muted);font-size:11px;line-height:1.5}form{display:grid;gap:10px;padding:20px}form p{margin:0;font-size:12px}textarea{width:100%;resize:vertical}.primary{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
  @media(max-width:767px){.social-comments{position:fixed;inset:auto 0 0;width:100%;max-height:88dvh;margin:0;border-radius:16px 16px 0 0;padding-bottom:env(safe-area-inset-bottom)}}
</style>
