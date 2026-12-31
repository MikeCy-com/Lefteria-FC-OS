<script lang="ts">
  import {onMount} from 'svelte';
  import ZevResearchSchedulePanel from './ZevResearchSchedulePanel.svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {researchBoard,researchSearch,researchImport,researchSource,researchStates,researchTopics,
    type ResearchBoard,type ResearchSearch,type ResearchTopic,type ResearchCommand} from './zev-research.ts';

  let {auth,onImported}:{auth:AdminAuthController;onImported:()=>void}=$props();
  let board=$state.raw<ResearchBoard|null>(null),selected=$state.raw<ResearchSearch|null>(null);
  let topic=$state<ResearchTopic>('youth_training'),pending=$state.raw<ResearchCommand|null>(null);
  let saved=$state.raw<Record<string,string>>({});
  let busy=$state(false),notice=$state(''),error=$state('');
  let active:AbortController|undefined;
  const dates=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const label=(value:string)=>researchTopics[value as ResearchTopic]??'Μη επιβεβαιωμένο θέμα';
  const status=(value:string)=>researchStates[value as keyof typeof researchStates]??'Μη επιβεβαιωμένη κατάσταση';
  function deny(code:number){
    board=null;selected=null;pending=null;saved={};notice='';error='Η πρόσβαση στην έρευνα χρειάζεται επαλήθευση.';
    if(code===401)auth.invalidateSession();else void auth.bootstrap();
  }
  async function sync(action:'read'|'search'|'import'='read',target?:{searchId:string;pmid:string}){
    if(busy||action==='search'&&(!board?.enabled||board.total>=2000&&!pending)||action==='import'&&(!board||!target))return;
    if(action==='import'&&(!target||!board?.searches.some(s=>s.id===target.searchId&&s.state==='completed'&&s.articles.some(a=>a.pmid===target.pmid))))return;
    if(action==='search'&&!pending)pending={request_id:crypto.randomUUID(),topic};
    const c=new AbortController();active=c;busy=true;notice='';error='';
    const live=()=>active===c&&!c.signal.aborted;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([c.signal,AbortSignal.timeout(25000)])};
    const mutation={...options,headers:{'X-Lefteria-Admin':'1'}};
    let committed=false;
    try{
      if(action==='search'&&pending){
        const command=pending;
        const r=await api.POST('/api/admin/zev/research/search',{...mutation,body:command});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        if(r.response.status===409||r.response.status===422){
          pending=null;error='Το αίτημα δεν έγινε δεκτό. Έλεγξε τη ρύθμιση ή το ημερήσιο όριο αναζητήσεων.';return;
        }
        const result=r.response.ok?researchSearch(r.data):null;
        if(!result||result.id!==command.request_id||result.topic!==command.topic)throw Error();
        selected=result;pending=null;committed=true;
        notice=result.state==='completed'?'Η βιβλιογραφική αναζήτηση ολοκληρώθηκε.':
          result.state==='failed'?'Η υπηρεσία δεν επέστρεψε επιβεβαιωμένο αποτέλεσμα.':
          'Η αναζήτηση καταγράφηκε, αλλά δεν επιβεβαιώθηκε το αποτέλεσμα. Το ίδιο αίτημα δεν θα αποσταλεί ξανά.';
      }else if(action==='import'&&target){
        const r=await api.POST('/api/admin/zev/research/drafts',{...mutation,body:{search_id:target.searchId,pmid:target.pmid}});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        const receipt=r.response.ok?researchImport(r.data,target.pmid):null;
        if(!receipt)throw Error();
        saved={...saved,[receipt.pmid]:receipt.knowledge_id};committed=true;
        notice=receipt.created?'Η πηγή αποθηκεύτηκε ως προσχέδιο γνώσης. Απαιτεί αξιολόγηση.':
          'Η πηγή υπάρχει ήδη στη βιβλιοθήκη. Δεν τροποποιήθηκε η υπάρχουσα γνώση.';
        onImported();
      }
      const r=await api.GET('/api/admin/zev/research',options);
      if(!live())return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      const next=r.response.ok?researchBoard(r.data):null;
      if(!next)throw Error();
      board=next;
      if(pending){
        const recovered=next.searches.find(s=>s.id===pending?.request_id&&s.topic===pending?.topic);
        if(recovered){selected=recovered;pending=null;notice='Η προηγούμενη αναζήτηση βρέθηκε στο ιστορικό.';}
      }
      if(selected)selected=next.searches.find(s=>s.id===selected?.id)??null;
    }catch{
      if(!live())return;
      board=null;selected=null;
      error=committed?'Η ενέργεια επιβεβαιώθηκε, αλλά το ιστορικό δεν ανανεώθηκε.':
        action==='search'?'Η αναζήτηση δεν επιβεβαιώθηκε. Ανανέωσε το ιστορικό και, αν χρειάζεται, επανάλαβε το ίδιο αίτημα.':
        action==='import'?'Η εισαγωγή δεν επιβεβαιώθηκε. Μπορείς να ελέγξεις τη βιβλιοθήκη ή να εισαγάγεις ξανά την ίδια πηγή.':
        'Δεν επιβεβαιώθηκε το ιστορικό έρευνας.';
    }finally{if(active===c){active=undefined;busy=false;}}
  }
  onMount(()=>{void sync();return()=>{active?.abort();active=undefined;};});
</script>

<section class="admin-panel research" aria-labelledby="zev-research-title" aria-busy={busy} data-testid="zev-research-panel">
  <header class="heading"><div><p class="eyebrow">ZEV RESEARCH ENGINE</p><h2 id="zev-research-title">Επιστημονικές πηγές & έρευνα</h2>
    <p>Αναζήτηση βιβλιογραφίας στο Europe PMC και εισαγωγή υποψήφιων πηγών στη βιβλιοθήκη του ZEV.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void sync()}>Ανανέωση</button>
  </header>
  <ZevResearchSchedulePanel {auth} onRefresh={()=>{if(!busy)void sync();}}/>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if board}
    <div class="summary"><strong>{board.enabled?'Αναζήτηση ενεργοποιημένη στον host':'Αναζήτηση απενεργοποιημένη στον host'}</strong>
      <small>{board.total} καταγεγραμμένες αναζητήσεις του λογαριασμού σου</small></div>
    <form class="editor" onsubmit={event=>{event.preventDefault();void sync('search');}}>
      <label>Θέμα<select bind:value={topic} disabled={busy||!!pending||!board.enabled}>
        {#each Object.entries(researchTopics) as [value,name]}<option {value}>{name}</option>{/each}
      </select></label>
      <p>Στέλνεται μόνο προκαθορισμένο δημόσιο ερώτημα, χωρίς στοιχεία του συλλόγου. Έως 4 αναζητήσεις ανά διαχειριστή και 12 συνολικά ανά ημέρα UTC.</p>
      <div class="actions">
        <button class="admin-primary" type="submit" disabled={busy||!board.enabled||board.total>=2000&&!pending}>
          {pending?'Επανάληψη ίδιου αιτήματος':'Αναζήτηση πηγών'}
        </button>
        {#if pending}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>{pending=null;}}>Νέο αίτημα</button>{/if}
      </div>
    </form>
    {#snippet resultCard(result:ResearchSearch)}
      <article class="result">
        <header class="heading"><div><h3>{label(result.topic)}</h3><small>{dates.format(new Date(result.requested_at))} · {status(result.state)}</small></div></header>
        {#if result.state==='completed'}
          <p>Η υπηρεσία ανέφερε {result.hit_count} αποτελέσματα. Εμφανίζονται έως 5 έγκυρες βιβλιογραφικές εγγραφές, όχι αξιολογημένα επιστημονικά συμπεράσματα.</p>
          {#each result.articles as article (article.pmid)}
            <div class="citation">
              <strong>{article.title}</strong>
              <small>{article.journal??'Περιοδικό μη διαθέσιμο'} · {article.year??'Έτος μη διαθέσιμο'} · PMID {article.pmid}</small>
              <div class="actions">
                {#if researchSource(article.pmid)}<a href={researchSource(article.pmid)??undefined} target="_blank" rel="noopener noreferrer">Άνοιγμα πηγής</a>{/if}
                <button class="admin-secondary" type="button" disabled={busy||!!saved[article.pmid]} onclick={()=>void sync('import',{searchId:result.id,pmid:article.pmid})}>
                  {saved[article.pmid]?'Στη βιβλιοθήκη':'Εισαγωγή προσχεδίου'}
                </button>
              </div>
            </div>
          {/each}
          {#if !result.articles.length}<p>Δεν βρέθηκαν εγγραφές που να πληρούν τους κανόνες της υποδομής έρευνας.</p>{/if}
        {:else}<p>Δεν υπάρχουν επιβεβαιωμένες πηγές από αυτή την αναζήτηση.</p>{/if}
      </article>
    {/snippet}
    {#if selected}{@render resultCard(selected)}{/if}
    <h3>Ιστορικό έρευνας</h3>
    {#if !board.searches.length}<p>Δεν υπάρχει ακόμη ιστορικό.</p>{/if}
    {#each board.searches.filter(s=>s.id!==selected?.id) as result (result.id)}
      <details><summary>{label(result.topic)} · {status(result.state)}</summary>{@render resultCard(result)}</details>
    {/each}
    <a href="#zev-brain-title">Βιβλιοθήκη γνώσεων</a>
    <p>Η εισαγωγή αποθηκεύει βιβλιογραφική αναφορά σε προσχέδιο, όχι περιεχόμενο πλήρους άρθρου. Έλεγξε τη μελέτη, τα ευρήματα, τους περιορισμούς και την τρέχουσα κατάστασή της πριν εγκρίνεις γνώση.</p>
  {:else}
    <p role="status">{busy?'Έλεγχος ιστορικού έρευνας…':'Δεν υπάρχει επιβεβαιωμένο ιστορικό.'}</p>
  {/if}
</section>
<style>
  .research,.editor,.result,.citation,.summary{display:grid;gap:10px;min-width:0}
  .heading,.actions{display:flex;align-items:flex-start;justify-content:space-between;gap:10px;flex-wrap:wrap}
  .eyebrow{font-size:.7rem;letter-spacing:.13em;color:var(--admin-gold);font-weight:650}
  h2,h3,p{margin:0}h2{font:650 1.15rem/1.35 var(--admin-type)}h3{font:650 1rem/1.35 var(--admin-type)}
  p,small{font-size:.875rem;line-height:1.55;color:var(--admin-muted)}
  .editor,.result,.summary{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:12px}
  .citation{border-top:1px solid var(--admin-line);padding:10px 0;overflow-wrap:anywhere}
  label{display:grid;gap:5px;font-size:.85rem;font-weight:600}select{width:100%;min-height:44px}
  .actions{justify-content:flex-start;align-items:center}.notice{color:var(--admin-success-ink)}
  details{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px}summary{cursor:pointer;min-height:32px}
</style>
