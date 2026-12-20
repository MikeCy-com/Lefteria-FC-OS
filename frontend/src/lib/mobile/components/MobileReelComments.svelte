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
        <strong>{row.author_name}</strong>
        {#if row.state==='pending'}<small>Υπό έλεγχο</small>{/if}
        {#if row.parent_id}<small>Απάντηση{#if rows.find(item=>item.id===row.parent_id)} στον χρήστη {rows.find(item=>item.id===row.parent_id)?.author_name}{/if}</small>{/if}
        <p>{row.body}</p>
        <RecordActions label={'Σχόλιο: '+row.author_name} context={`${$controller.user?.id}:${$controller.user?.role}:${id}:${row.id}:${row.state}:${row.own}`}>
          {#snippet primary()}{#if row.own&&remove!==row.id}<IconAction action="delete" label="Διαγραφή" aria-label={'Διαγραφή σχολίου: '+row.author_name} disabled={busy} onclick={()=>remove=row.id}/>{/if}{/snippet}
          {#snippet more()}{#if row.state==='approved'}<button type="button" disabled={busy} onclick={()=>{reply=row;requestId='';}}>Απάντηση</button>{/if}{/snippet}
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
    {#if reply}<p>Απάντηση στον χρήστη {reply.author_name} <button type="button" onclick={()=>{reply=null;requestId='';}}>Άκυρο</button></p>{/if}
    <label for="fan-reel-comment">Το σχόλιό σου</label>
    <textarea id="fan-reel-comment" bind:value={text} oninput={()=>requestId=''} disabled={busy} maxlength="1000" rows="2"></textarea>
    <button disabled={busy||!text.trim()}>Αποστολή σχολίου</button>
  </form>
  {#if busy}<p role="status">Παρακαλώ περίμενε…</p>{/if}
  {#if error}<p role="alert">{error}</p><button onclick={()=>load()} disabled={busy}>Ανανέωση σχολίων</button>{/if}
</dialog>
<style>
  dialog{position:fixed;inset:auto 0 0;width:min(100%,40rem);max-height:82dvh;margin:0 auto;padding:18px;border:1px solid var(--lf-line);border-radius:12px 12px 0 0;background:var(--lf-bg);color:var(--lf-text);overflow:auto}
  dialog::backdrop{background:#000a}
  header{display:flex;align-items:center;justify-content:space-between}
  h2,p{margin:4px 0}
  article{padding:8px 0;border-bottom:1px solid var(--lf-line);overflow-wrap:anywhere}
  .reply{padding-inline-start:16px}
  small{display:block;color:var(--lf-muted)}
  button,textarea{min-height:44px;padding:8px;color:var(--lf-text);border:1px solid var(--lf-line);border-radius:4px;background:var(--lf-surface)}
  form{display:grid;gap:6px;margin-top:12px} form>button{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
</style>
