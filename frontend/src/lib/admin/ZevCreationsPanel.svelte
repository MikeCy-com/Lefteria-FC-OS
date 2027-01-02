<script lang="ts">
  import {onMount} from 'svelte';
  import {AccessChanged} from './assistant-knowledge.ts';
  import type {AdminAuthController} from './controller.ts';
  import type {KnowledgeCommand} from './zev-brain.ts';
  import {creationDraft,creationLabel,cycleHeadline,labStatus,nextStep,readingMethod,recentCreations,writingStatus,type Creations} from './zev-creations.ts';
  import {readCreations,confirmConnection} from './zev-connected-api.ts';
  import {newsArticle} from './zev-news.ts';
  import ZevArticleDraft from './ZevArticleDraft.svelte';

  let {auth,onImported}:{auth:AdminAuthController;onImported:()=>void}=$props();
  let board=$state.raw<Creations|null>(null),message=$state(''),busy=$state(false),readFailed=$state(false);
  const scheduled=$derived(board&&!readFailed?nextStep(board):null);
  let saved=$state<string[]>([]);
  let generation:number|null=null,active:AbortController|undefined;
  let timer:ReturnType<typeof setTimeout>|undefined;
  const date=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const current=()=>auth.isSessionCurrent(generation)&&!document.hidden;
  function hide(){
    clearTimeout(timer);active?.abort();active=undefined;board=null;busy=false;message='';readFailed=false;
  }
  function reset(){
    hide();saved=[];
  }
  async function load(draft?:KnowledgeCommand){
    if(!current()){reset();return;}
    if(busy)return;
    clearTimeout(timer);
    const c=new AbortController();active=c;busy=true;
    try{
      if(draft){
        message='';
        const result=await confirmConnection({kind:'saveDraft',el:true,id:draft.id,draft},c.signal);
        if(c.signal.aborted||!current())return;
        saved=[...saved,draft.id];message=result.text;onImported();
      }else{
        const result=await readCreations(c.signal);
        if(c.signal.aborted||!current())return;
        board=result;readFailed=false;
      }
    }catch(error){
      if(c.signal.aborted||!current())return;
      if(error instanceof AccessChanged){reset();void auth.bootstrap();return;}
      if(draft)message='Δεν επιβεβαιώθηκε η αποθήκευση. Έλεγξε πρώτα τη βιβλιοθήκη.';
      else readFailed=true;
    }finally{
      if(active===c){
        active=undefined;busy=false;
        if(!current())reset();
        else if(readFailed||board?.activity||board?.status!=='off')timer=setTimeout(()=>void load(),30000);
      }
    }
  }
  onMount(()=>{
    generation=auth.captureSessionGeneration();
    const unsubscribe=auth.subscribe(()=>{if(!auth.isSessionCurrent(generation))reset();});
    function visibility(){if(document.hidden)hide();else void load();}
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);
    window.addEventListener('pageshow',visibility);
    visibility();
    return ()=>{
      generation=null;unsubscribe();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);window.removeEventListener('pageshow',visibility);reset();
    };
  });
</script>

<section class="admin-panel" aria-labelledby="zev-creations-title" aria-busy={busy} data-testid="zev-creations">
  <header>
    <div>
      <h2 aria-live="polite">{readFailed?'Η ανανέωση απέτυχε':board?cycleHeadline(board,true):busy?'Ανάκτηση δημιουργιών…':'Δημιουργίες ZEV'}</h2>
      {#if scheduled}
        <small>Επόμενος έλεγχος διαθεσιμότητας · <time datetime={scheduled}>{date.format(new Date(scheduled))}</time> (Κύπρος)</small>
      {/if}
    </div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void load()}>Ανανέωση</button>
  </header>
  {#if readFailed}<p role="alert">{board?'Βλέπεις την τελευταία διαθέσιμη ενημέρωση.':'Οι δημιουργίες δεν είναι διαθέσιμες.'} Θα δοκιμάσω ξανά αυτόματα.</p>{/if}
  {#if message}<p role="status">{message}</p>{/if}
  {#if board}
    {#if board.status!=='off'}
      <p>Η αυτόματη έρευνα και βελτίωση εκτελούνται όταν δεν υπάρχει δραστηριότητα χρηστών και υπάρχουν διαθέσιμοι πόροι. Παύουν όταν το σύστημα είναι απασχολημένο και συνεχίζουν αργότερα.</p>
    {/if}
    {#if board.activity&&board.status!=='off'}
      {@const a=board.activity}
      <p>Ανάγνωση πηγών · <strong>{readingMethod(a.profile,true)}</strong></p>
      <dl aria-label="Δραστηριότητα έρευνας">
        <div><dt>Κύκλοι έρευνας</dt><dd>{a.rounds}</dd></div>
        <div><dt>Αρχειοθετημένα αποτελέσματα</dt><dd>{a.archived}</dd></div>
        <div><dt>Χρήσεις προηγούμενης έρευνας</dt><dd>{a.reused}</dd></div>
        <div><dt>Ενεργοποιήσεις δοκιμασμένων ρυθμίσεων</dt><dd>{a.deployments}</dd></div>
        <div><dt>Επαναφορές ρυθμίσεων</dt><dd>{a.rollbacks}</dd></div>
      </dl>
      {#if a.lab}
        {@const l=a.lab}
        <details class="lab" data-testid="zev-lab">
          <summary>Έλεγχος συστήματος · {l.modules} ενότητες · {l.findings} σημεία για έλεγχο</summary>
          <p>Τρέχουσα ενότητα · <strong>{l.focus}</strong></p>
          <p>Ο χάρτης κώδικα περιλαμβάνει {l.pages} σελίδες, {l.operations} λειτουργίες API, {l.tables} πίνακες και {l.relationships} σχέσεις. Τα σημεία για έλεγχο περιλαμβάνουν προγραμματισμένες λειτουργίες και συνδέσεις που χρειάζονται επιβεβαίωση.</p>
          <p><strong>Πρόσφατη έρευνα</strong> · {labStatus(l,true)}</p>
          <p><strong>Επιλογή αποσπασμάτων</strong> · Παραδείγματα εκπαίδευσης {l.examples} · Αξιολογήσεις {l.evaluations}</p>
          {#if l.trials}
            <p>Εντοπισμός στοιχείων στην τελευταία δοκιμή · αρχική μέθοδος {l.baseline}/{l.trials} · υποψήφια μέθοδος {l.candidate}/{l.trials}</p>
          {/if}
          <p>Τοπικό μοντέλο επιλογής · {l.active?'ενεργό':'ανενεργό'} · Ενεργοποιήσεις {l.activations} · Αποσύρσεις {l.withdrawals}</p>
        </details>
      {/if}
    {/if}
    {#if board.failed.length}<p>Δεν ολοκληρώθηκαν · {board.failed.map(kind=>creationLabel(kind,true)).join(', ')}</p>{/if}
    {#if board.status!=='off'}
      {#if board.activity}
        <p>Ο ZEV ελέγχει τις πηγές και μαθαίνει από διορθώσεις στα προσχέδια. Οι προτάσεις κώδικα χρειάζονται τεχνικό έλεγχο.</p>
        {#if board.activity.writing}<p>{writingStatus(board.activity.writing,true)}</p>{/if}
      {/if}
      {#if !board.items.length}
        <p>Δεν υπάρχουν ακόμη δημιουργίες για έλεγχο.</p>
      {:else}
        <p>{recentCreations(board.items,true)} Έλεγξε το υλικό πριν το χρησιμοποιήσεις. Τίποτα δεν δημοσιεύεται αυτόματα.</p>
      {/if}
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
          {#if newsArticle(item)}
            <ZevArticleDraft {auth} {item} disabled={busy||readFailed}/>
          {/if}
          {#if saved.includes(item.id)}
            <a href="/admin/zev#zev-brain-title">Έλεγχος στη βιβλιοθήκη</a>
          {:else if draft}
            <button type="button" class="admin-secondary" disabled={busy||readFailed} onclick={()=>void load(draft)}>Αποθήκευση κοινού προσχεδίου</button>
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
  dl{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,8rem),1fr));gap:12px}
  dl div{display:flex;flex-direction:column;justify-content:space-between;gap:6px;border-top:1px solid var(--admin-line);padding-top:12px}
  dt{font-size:.875rem;line-height:1.35;color:var(--admin-muted)}
  dd{margin:0;font:650 1.1rem/1.35 var(--admin-type);font-variant-numeric:tabular-nums}
  p,small,summary{line-height:1.55;color:var(--admin-muted)}
  small{display:block;margin:6px 0}
  summary{cursor:pointer;padding:9px 0}
  .lab{border-block:1px solid var(--admin-line);font-variant-numeric:tabular-nums}
  .lab summary,.lab strong{color:inherit;font-weight:650}
  .body,pre{white-space:pre-wrap}
  .sources{margin:10px 0 15px}
  pre{max-height:24rem;overflow:auto;padding:12px;border:1px solid var(--admin-line)}
  a{color:inherit;text-decoration:underline;text-underline-offset:3px}
</style>
