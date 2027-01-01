<script lang="ts">
  import {onMount} from 'svelte';
  import {AccessChanged} from './assistant-knowledge.ts';
  import type {AdminAuthController} from './controller.ts';
  import type {KnowledgeCommand} from './zev-brain.ts';
  import {creationDraft,creationLabel,cycleStatus,type Creations} from './zev-creations.ts';
  import {readCreations,confirmConnection} from './zev-connected-api.ts';

  let {auth,onImported}:{auth:AdminAuthController;onImported:()=>void}=$props();
  let board=$state.raw<Creations|null>(null),message=$state(''),busy=$state(false);
  let saved=$state<string[]>([]);
  let generation:number|null=null,active:AbortController|undefined;
  let timer:ReturnType<typeof setTimeout>|undefined;
  const date=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const current=()=>auth.isSessionCurrent(generation)&&!document.hidden;
  function reset(){
    clearTimeout(timer);active?.abort();active=undefined;board=null;busy=false;message='';saved=[];
  }
  async function load(draft?:KnowledgeCommand){
    if(!current()||busy)return;
    clearTimeout(timer);
    const c=new AbortController();active=c;busy=true;message='';
    try{
      if(draft){
        const result=await confirmConnection({kind:'saveDraft',el:true,id:draft.id,draft},c.signal);
        if(c.signal.aborted||!current())return;
        saved=[...saved,draft.id];message=result.text;onImported();
      }else{
        const result=await readCreations(c.signal);
        if(c.signal.aborted||!current())return;
        board=result;
      }
    }catch(error){
      if(c.signal.aborted||!current())return;
      if(error instanceof AccessChanged){reset();void auth.bootstrap();return;}
      if(!draft)board=null;
      message=draft?'Δεν επιβεβαιώθηκε η αποθήκευση. Έλεγξε πρώτα τη βιβλιοθήκη.':'Οι δημιουργίες δεν είναι διαθέσιμες. Δοκίμασε ξανά.';
    }finally{
      if(active===c){
        active=undefined;busy=false;
        if(board?.status==='running'&&current())timer=setTimeout(()=>void load(),30000);
      }
    }
  }
  onMount(()=>{
    generation=auth.captureSessionGeneration();
    const unsubscribe=auth.subscribe(()=>{if(!current())reset();});
    function visibility(){if(document.hidden)reset();else void load();}
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',reset);
    void load();
    return ()=>{unsubscribe();document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',reset);reset();};
  });
</script>

<section class="admin-panel" aria-labelledby="zev-creations-title" aria-busy={busy} data-testid="zev-creations">
  <header>
    <div>
      <h2>{board?cycleStatus(board,true):busy?'Ανάκτηση δημιουργιών…':'Δημιουργίες ZEV'}</h2>
      {#if board?.next_run}<small>Επόμενο βήμα · {date.format(new Date(board.next_run))} (Κύπρος)</small>{/if}
    </div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void load()}>Ανανέωση</button>
  </header>
  {#if message}<p role="status">{message}</p>{/if}
  {#if board}
    {#if board.failed.length}<p>Δεν ολοκληρώθηκαν · {board.failed.map(kind=>creationLabel(kind,true)).join(', ')}</p>{/if}
    {#if board.status!=='off'}
      <p>Ο ZEV ελέγχει πρώτα τον κώδικά του και μετά αναζητά δημόσιες πηγές. Έλεγξε το υλικό πριν το χρησιμοποιήσεις. Τίποτα δεν δημοσιεύεται αυτόματα.</p>
    {/if}
    {#each board.items as item (item.id)}
      <article>
        <small>{creationLabel(item.kind,true)} · {date.format(new Date(item.created_at))}</small>
        <h3>{item.title}</h3>
        <p class="body">{item.body}</p>
        {#if item.kind==='code'&&item.patch}
          <details>
            <summary>Προβολή προτεινόμενης αλλαγής</summary>
            <small>SHA-256 · {item.source_sha256}</small>
            <pre>{item.patch}</pre>
            <a href={'data:text/plain;charset=utf-8,'+encodeURIComponent(item.patch)} download={'zev-'+item.id+'.patch'}>Λήψη για τεχνικό έλεγχο (.patch)</a>
          </details>
        {:else}
          {@const draft=creationDraft(item)}
          <div class="sources">
            {#each item.sources as url}
              <a href={url} target="_blank" rel="noopener noreferrer">{new URL(url).hostname}</a>
            {/each}
          </div>
          {#if saved.includes(item.id)}
            <a href="/admin/zev#zev-brain-title">Έλεγχος στη βιβλιοθήκη</a>
          {:else if draft}
            <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void load(draft)}>Αποθήκευση κοινού προσχεδίου</button>
            <small>Λήξη · {draft.expires_on}</small>
          {:else}
            <small>Το κείμενο ή οι πηγές υπερβαίνουν τα όρια της βιβλιοθήκης.</small>
          {/if}
        {/if}
      </article>
    {/each}
  {/if}
</section>

<style>
  section,article,details{min-width:0;overflow-wrap:anywhere}
  header,.sources{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
  header{justify-content:space-between}
  h2,h3{margin:4px 0;font:650 1.1rem/1.35 var(--admin-type)}
  h3{font-size:1rem}
  article{border-top:1px solid var(--admin-line);padding:18px 0}
  p,small,summary{line-height:1.55;color:var(--admin-muted)}
  small{display:block;margin:6px 0}
  summary{cursor:pointer;padding:9px 0}
  .body,pre{white-space:pre-wrap}
  .sources{margin:10px 0 15px}
  pre{max-height:24rem;overflow:auto;padding:12px;border:1px solid var(--admin-line)}
  a{color:inherit;text-decoration:underline;text-underline-offset:3px}
</style>
