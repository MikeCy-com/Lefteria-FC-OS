<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import PlayerXReadingWeeks from './PlayerXReadingWeeks.svelte';
  import ReadingPitch from '../playerx/ReadingPitch.svelte';
  import {readBoard,themes,type Theme,type Topic} from '../playerx/reading.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import type {HubOrganization} from './hub-editorial.ts';

  let {organization,canWrite,onExpired,onRevoked}:{
    organization:HubOrganization;canWrite:boolean;onExpired:()=>void;onRevoked:()=>void
  }=$props();
  let items=$state.raw<Topic[]>([]),topic=$state(''),focus=$state(0),confirm=$state(false);
  let busy=$state(false),loading=$state(true),error=$state(''),notice=$state('');
  let category=$state<Theme|'all'>('all');
  let heading=$state<HTMLHeadingElement>(),last=$state<HTMLButtonElement>();
  let calendar=$state(true);
  let editor=$state<{editing:()=>boolean}>();
  export function editing(){return editor?.editing()===true;}
  const current=$derived(items.find(t=>t.topic===topic));
  const enabled=$derived(items.filter(t=>t.enabled).length);
  const controller=new AbortController();
  const names=Object.keys(themes) as Theme[];

  function show(item:Topic,source:HTMLButtonElement){
    if(busy)return;
    last=source;notice='';confirm=false;topic=item.topic;
    focus=item.preview.markers.find(m=>m.kind==='self')!.number;
    void tick().then(()=>heading?.focus());
  }
  function close(){
    if(busy)return;
    topic='';confirm=false;notice='';
    void tick().then(()=>last?.focus());
  }
  async function sync(change?:Topic){
    if(busy||controller.signal.aborted)return;
    if(change&&(!canWrite||!confirm||change!==current))return;
    busy=true;error='';notice='';confirm=false;
    const owner=organization;
    const live=()=>!controller.signal.aborted&&organization===owner;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(15000)])};
      const {response,data}=change
        ?await api.PUT('/api/admin/playerx/reading',{...options,headers:{'X-Lefteria-Admin':'1'},
          body:{organization_id:owner,topic:change.topic,version:change.preview.version,
            enabled:!change.enabled,expected_revision:change.revision}})
        :await api.GET('/api/admin/playerx/reading',{...options,params:{query:{organization_id:owner}}});
      if(!live())return;
      if(response.status===401){items=[];onExpired();return;}
      if(response.status===403){items=[];error='Η πρόσβαση στις φάσεις άλλαξε.';onRevoked();return;}
      if(response.status===409){items=[];error='Η φάση άλλαξε. Ελέγξτε την τελευταία έκδοση πριν συνεχίσετε.';return;}
      const next=response.ok?readBoard(data,owner):null;
      if(!next)throw Error();
      const saved=next.find(item=>item.topic===change?.topic);
      if(change){
        if(!saved||saved.enabled===change.enabled||saved.revision!==change.revision+1||
          saved.preview.version!==change.preview.version)throw Error();
        notice=saved.enabled?'Η θεματική ενεργοποιήθηκε. Δείτε τη διαθεσιμότητα στο εβδομαδιαίο πρόγραμμα.':'Η θεματική τέθηκε σε παύση. Η πρόοδος των μαθητών διατηρείται.';
      }
      items=next;
    }catch{
      if(live()){
        items=[];error=change?'Δεν επιβεβαιώθηκε η αλλαγή. Ελέγξτε πρώτα την τρέχουσα κατάσταση.':
          'Δεν φορτώθηκαν οι φάσεις. Ελέγξτε τη σύνδεσή σας.';
      }
    }finally{
      if(live()){busy=false;loading=false;if(!items.length)topic='';}
    }
  }
  onMount(()=>{void sync();return ()=>controller.abort();});
</script>

<section class="reading-admin" aria-busy={busy} aria-label="Διαχείριση φάσεων">
  {#if loading}<p role="status">Φόρτωση φάσεων…</p>
  {:else if error}
    <p role="alert">{error}</p><button disabled={busy} onclick={()=>sync()}>Ανανέωση</button>
  {:else if calendar&&items.length}
    <PlayerXReadingWeeks bind:this={editor} templates={items} {organization} {canWrite} {onExpired} {onRevoked}
      onLibrary={()=>{calendar=false;notice='';}}/>
  {:else if current}
    {@const item=current}
    {@const s=item.preview}
    <div class="bar">
      <button disabled={busy} onclick={close}><PublicIcon name="back" size={18}/> Όλες οι φάσεις</button>
      <span class:active={item.enabled}>{item.enabled?'Ενεργή θεματική':'Σε παύση'} · Πρότυπο {s.version}</span>
    </div>
    <div class="preview">
      <div>
        <p class="label">{themes[s.category]} · {s.position}</p>
        <h2 tabindex="-1" bind:this={heading}>{s.title}</h2>
        <p>{s.objective}</p>
        <p>{s.scene}</p>
        <ReadingPitch scene={s} {focus} onLook={n=>focus=n} target={item.outcomes.find(o=>o.correct)?.target}/>
        <p><b>{s.term}</b> · {s.definition}</p>
      </div>
      <div>
        <h3>{s.question}</h3>
        {#each item.outcomes as o,i}
          <div class="outcome" class:best={o.correct}>
            <strong>{'ΑΒΓ'[i]} · {o.label}</strong>
            <p>{o.explanation}</p>
            {#if o.correct}<span class="active">Προτεινόμενη απόφαση · Σημείο {o.target}</span>{/if}
          </div>
        {/each}
        <h3>Τι κρατά ο παίκτης</h3><p>{item.outcomes[0].reminder}</p>
        <h3>Ερώτηση για τον επόμενο αγώνα</h3><p>{item.outcomes[0].reflection}</p>
        {#if notice}<p class="active" role="status">{notice}</p>{/if}
        {#if canWrite}
          {#if confirm}
            <div class="check">
              <strong>{item.enabled?'Να τεθεί σε παύση η θεματική;':'Να ενεργοποιηθεί η θεματική για τη σχολή;'}</strong>
              <p>{item.enabled?'Οι νέες προσπάθειες θα σταματήσουν. Το ιστορικό θα παραμείνει διαθέσιμο μετά την επανενεργοποίηση.':
                'Ελέγξτε πρώτα το πρότυπο. Η ενεργοποίηση επιτρέπει την προβολή της θεματικής. Η δημοσίευση εβδομαδιαίας φάσης γίνεται ξεχωριστά.'}</p>
              <div class="bar"><button onclick={()=>confirm=false}>Ακύρωση</button>
                <button class="primary" onclick={()=>sync(item)}>{item.enabled?'Επιβεβαίωση παύσης':'Επιβεβαίωση ενεργοποίησης'}</button>
              </div>
            </div>
          {:else}
            <button class:primary={!item.enabled} disabled={busy} onclick={()=>confirm=true}>
              {busy?'Αποθήκευση…':item.enabled?'Παύση θεματικής':'Ενεργοποίηση θεματικής'}
            </button>
          {/if}
        {/if}
      </div>
    </div>
  {:else}
    <button class="primary" onclick={()=>calendar=true}>← Εβδομαδιαίο πρόγραμμα</button>
    <p>Η ενεργοποίηση επιτρέπει τη θεματική στη σχολή. Από την πρώτη εβδομάδα δημοσίευσης παίζεται μόνο η προγραμματισμένη έκδοση. Οι μετρήσεις εδώ αφορούν το αρχικό πρότυπο.</p>
    <div class="bar"><h2>Φάσεις αγώνα</h2><button disabled={busy} onclick={()=>sync()}>Ανανέωση</button></div>
    {#if !items.length}<p>Δεν υπάρχουν διαθέσιμες φάσεις.</p>
    {:else}
      <p>Ελέγξτε κάθε φάση πριν την ενεργοποίηση. Η εξάσκηση είναι προαιρετική και δεν επηρεάζει τις εξετάσεις.</p>
      <p><span class="active">{enabled} από {items.length} ενεργές</span> · Οι μετρήσεις εμφανίζονται από πέντε διαφορετικούς μαθητές ανά φάση.</p>
      <div class="filters" role="group" aria-label="Θεματική ενότητα">
        <button aria-pressed={category==='all'} onclick={()=>category='all'}>Όλες</button>
        {#each names as id}
          <button aria-pressed={category===id} onclick={()=>category=id}>{themes[id]}</button>
        {/each}
      </div>
      <div class="topics">
        {#each items.filter(t=>category==='all'||category===t.preview.category) as t (t.topic)}
          <button class="entry" disabled={busy} onclick={event=>show(t,event.currentTarget)}>
            <span class="entry-title">{themes[t.preview.category]} · {t.preview.position}</span>
            <strong>{t.title}</strong>
            <span>{t.objective}</span>
            <small>{t.learners===null?'Στατιστικά σε αναμονή':t.learners+' μαθητές · '+t.attempts+' προσπάθειες'}</small>
            <span class="foot"><span class:active={t.enabled}>{t.enabled?'Ενεργή θεματική':'Σε παύση'}</span><PublicIcon name="arrow" size={18}/></span>
          </button>
        {:else}<p>Δεν υπάρχουν φάσεις για αυτή την ενότητα.</p>{/each}
      </div>
    {/if}
  {/if}
</section>

<style>
  .reading-admin{font:400 1rem/1.5 var(--club-font-body,system-ui);color:var(--admin-text);overflow-wrap:anywhere;min-width:0}
  h2,h3{line-height:1.28;margin:0 0 12px;color:var(--admin-text);font-family:var(--club-font-display,system-ui)}
  h2{font-size:clamp(1.45rem,2.4vw,2rem)}h2:focus{outline:none}h3{margin-top:20px;font-size:1.15rem}
  h3:first-child{margin-top:0}
  p{margin:8px 0 16px;color:var(--admin-muted)}
  .bar,.filters,.foot{display:flex;align-items:center;gap:10px;justify-content:space-between;flex-wrap:wrap}
  .filters{justify-content:flex-start;margin:22px 0;gap:6px}
  .topics,.preview{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,285px),1fr));gap:12px}
  button{display:inline-flex;align-items:center;justify-content:center;gap:9px;min-height:44px;background:var(--admin-soft);
    color:var(--admin-text);border:1px solid var(--admin-line);font:600 .94rem/1.4 var(--club-font-body,system-ui);cursor:pointer;padding:11px 15px}
  button:focus-visible{outline:2px solid white;outline-offset:3px}
  button:hover,button[aria-pressed=true]{border-color:var(--playerx-green);color:var(--playerx-green)}
  button:disabled{opacity:.62;cursor:progress}
  .entry{display:flex;flex-direction:column;align-items:flex-start;text-align:left;justify-content:flex-start;padding:20px;color:var(--admin-muted);font-weight:400}
  .entry strong{font-size:1.17rem;color:var(--admin-text);line-height:1.25}
  .entry small{font-size:.875rem;margin:14px 0 2px}
  .foot{margin-top:auto;width:100%;border-top:1px solid var(--admin-line);padding-top:12px;font-weight:650}
  .active,.label{color:var(--playerx-green);font-weight:700}
  .entry-title{font-size:.825rem}
  .preview{grid-template-columns:minmax(0,1.14fr) minmax(0,1fr);margin-top:22px;gap:clamp(16px,2.6vw,36px)}
  .outcome,.check{padding:16px;background:var(--admin-soft);border-left:3px solid var(--admin-line);margin:10px 0}
  .outcome p{margin-bottom:5px}.best,.check{border-left-color:var(--playerx-green)}
  button.primary{background:var(--playerx-green);color:var(--playerx-black);border-color:transparent}
  @media(max-width:1050px){.preview{grid-template-columns:1fr}}
</style>
