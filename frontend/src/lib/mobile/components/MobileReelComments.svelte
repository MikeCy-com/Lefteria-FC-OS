<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {ReelComment} from '../fan-reels.ts';
  import IconAction from '../../public/IconAction.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  let {id,controller,onClose,onWithdrawn,onDenied,onChanged}:{id:string;controller:MobileAuthController;
    onClose:()=>void;onWithdrawn:()=>void;onDenied:(cause:unknown)=>void;onChanged:()=>void}=$props();
  let sheet:HTMLDialogElement, rows=$state<ReelComment[]>([]), next=$state<number|null>(null);
  let text=$state(''), reply=$state<ReelComment|null>(null), remove=$state<string|null>(null);
  let busy=$state(false), error=$state(''), loaded=$state(false), requestId='';
  let field:HTMLTextAreaElement;
  function setReply(target:ReelComment|null){
    if(busy)return;
    reply=target;
    requestId='';
    field.focus();
  }
  function report(cause:unknown) {
    const status=cause && typeof cause==='object' && 'status' in cause?cause.status:undefined;
    if(status===401 || status===403){onDenied(cause);return;}
    if(status===404){onWithdrawn();return;}
    error=status===429?'Έχεις στείλει πολλά σχόλια. Δοκίμασε ξανά αργότερα.':'Η ενέργεια δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
  }
  async function fetchPage(offset:number) {
    const result=await controller.getReelComments(id,offset);
    const unique=new Map((offset?rows:[]).map(row=>[row.id,row]));
    for(const row of result.items)unique.set(row.id,row);
    rows=[...unique.values()];next=result.next_offset;loaded=true;
  }
  async function reportWrite(cause:unknown) {
    const status=cause && typeof cause==='object' && 'status' in cause?cause.status:undefined;
    if(status!==403 && status!==404){report(cause);return;}
    // A moderator can remove a reply target or restrict posting while the Reel is still visible.
    try {
      await fetchPage(0);
      error=status===403?'Δεν επιτρέπεται η αλλαγή σχολίων από αυτόν τον λογαριασμό.':'Το σχόλιο δεν είναι πλέον διαθέσιμο.';
    } catch(readError){report(readError);}
  }
  async function load(offset=0) {
    if(busy)return;
    busy=true;error='';
    try {await fetchPage(offset);}
    catch(cause){report(cause);}
    finally{busy=false;}
  }
  async function send(event:SubmitEvent) {
    event.preventDefault();if(busy||!text.trim())return;
    busy=true;error='';requestId||=crypto.randomUUID();
    try {
      const row=await controller.saveReelComment(id,requestId,reply?.id??null,text);
      rows=[...rows.filter(other=>other.id!==row.id),row];text='';reply=null;requestId='';onChanged();
    }catch(cause){await reportWrite(cause);}finally{busy=false;}
  }
  async function erase(commentId:string) {
    if(busy)return;
    busy=true;error='';
    try {await controller.deleteReelComment(id,commentId);remove=null;await fetchPage(0);onChanged();}
    catch(cause){await reportWrite(cause);}finally{busy=false;}
  }
  onMount(()=>{sheet.showModal();void load();});
</script>
<dialog bind:this={sheet} onclose={onClose} aria-label="Σχόλια βίντεο">
  <header><h2>Σχόλια</h2><div><button type="button" disabled={busy} onclick={()=>load()}>Ανανέωση</button>
    <button type="button" onclick={()=>sheet.close()}>Κλείσιμο</button></div></header>
  <div class="thread" aria-busy={busy}>
    {#each rows as row (row.id)}
      <article class:reply={!!row.parent_id}>
        <div class="byline">
          <strong>{row.author_name}</strong>
          <time datetime={row.created_at}>{new Date(row.created_at).toLocaleString('el-GR',{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit',timeZone:'Asia/Nicosia'})}</time>
        </div>
        {#if row.state==='pending'}<small class="pending">Υπό έλεγχο</small>{/if}
        {#if row.parent_id}<small>Απάντηση{#if rows.find(item=>item.id===row.parent_id)} στον χρήστη {rows.find(item=>item.id===row.parent_id)?.author_name}{/if}</small>{/if}
        <p>{row.body}</p>
        <RecordActions label={'Σχόλιο: '+row.author_name} context={`${$controller.user?.id}:${$controller.user?.role}:${id}:${row.id}:${row.state}:${row.own}`}>
          {#snippet primary()}{#if row.own&&row.state!=='approved'&&remove!==row.id}<IconAction action="delete" label="Διαγραφή" aria-label={'Διαγραφή σχολίου: '+row.author_name} disabled={busy} onclick={()=>remove=row.id}/>{/if}{/snippet}
          {#snippet more()}
            {#if row.state==='approved'}
              <button type="button" disabled={busy} onclick={()=>setReply(row)}>Απάντηση</button>
              {#if row.own&&remove!==row.id}<button type="button" data-danger disabled={busy} onclick={()=>remove=row.id}>Διαγραφή σχολίου</button>{/if}
            {/if}
          {/snippet}
        </RecordActions>
        {#if row.own}
          {#if remove===row.id}<button disabled={busy} onclick={()=>erase(row.id)}>Επιβεβαίωση διαγραφής</button>
            <button disabled={busy} onclick={()=>remove=null}>Άκυρο</button>
          {/if}
        {/if}
      </article>
    {:else}{#if loaded}<p>Δεν υπάρχουν σχόλια.</p>{/if}{/each}
    {#if next!==null}<button disabled={busy} onclick={()=>load(next??0)}>Περισσότερα σχόλια</button>{/if}
  </div>
  <form onsubmit={send}>
    {#if reply}<p>Απάντηση στον χρήστη {reply.author_name} <button type="button" disabled={busy} onclick={()=>setReply(null)}>Άκυρο</button></p>{/if}
    <div class="byline"><label for="fan-reel-comment">Το σχόλιό σου</label><span id="comment-length">{text.length} / 1000</span></div>
    <textarea id="fan-reel-comment" bind:this={field} aria-describedby="comment-length" bind:value={text} oninput={()=>requestId=''} disabled={busy} maxlength="1000" rows="2"></textarea>
    <button disabled={busy||!text.trim()}>Αποστολή σχολίου</button>
  </form>
  {#if busy}<p role="status">Παρακαλώ περίμενε…</p>{/if}
  {#if error}<p role="alert">{error}</p><button onclick={()=>load()} disabled={busy}>Ανανέωση σχολίων</button>{/if}
</dialog>
<style>
  dialog { box-sizing:border-box; position:fixed; inset:auto 0 0; width:min(100%,40rem); max-width:100%; max-height:90dvh; margin:0 auto; padding:16px 16px calc(16px + env(safe-area-inset-bottom,0px)); border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); background:var(--lf-bg); color:var(--lf-text); overflow:auto; overflow-wrap:anywhere; overscroll-behavior:contain; }
  dialog::backdrop { background:#000c; }
  header,.byline,header div,form p { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:8px; }
  h2,p { margin:4px 0; }
  h2 { font:700 24px/1.1 var(--lf-heading); }
  p { white-space:pre-line; font:400 16px/1.45 var(--lf-body); }
  .thread { margin:14px 0; display:grid; gap:8px; }
  article { padding:14px; border:1px solid var(--lf-line); background:var(--lf-surface); min-width:0; }
  .byline strong,label { font:700 18px/1.2 var(--lf-heading); }
  .reply { margin-inline-start:16px; border-inline-start:2px solid var(--lf-accent); }
  small,.byline :is(time,span) { display:block; font-size:14px; color:var(--lf-muted); }
  .pending { color:var(--lf-accent); margin-block:6px; }
  button,textarea { min-height:44px; padding:8px 10px; color:var(--lf-text); border:1px solid var(--lf-line); font:700 16px/1.2 var(--lf-heading); background:var(--lf-surface); cursor:pointer; }
  textarea { width:100%; box-sizing:border-box; resize:vertical; font:400 16px/1.4 var(--lf-body); cursor:text; }
  article button { margin:6px 6px 0 0; background:var(--lf-bg); }
  button:disabled { opacity:.55; cursor:default; }
  button:not(:disabled):hover { border-color:var(--lf-accent); }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  form { display:grid; grid-template-columns:minmax(0,1fr); gap:10px; margin-top:12px; }
  form p { padding-inline-start:10px; border-left:3px solid var(--lf-accent); }
  form>button { background:var(--lf-accent); color:var(--lf-on-accent); }
  @media(min-width:768px){ dialog { inset:0; margin:auto; padding:24px; } }
</style>
