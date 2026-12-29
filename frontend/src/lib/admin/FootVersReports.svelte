<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {createApiClient} from '../api/client';
  import type {components} from '../api/schema';
  import {fanSocialId,readFanSocialPost,type FanSocialPost} from '../mobile/fan-social';
  import type {AdminAuthController} from './controller';
  import RecordActions from '../public/RecordActions.svelte';
  import AdminFanContentMedia from './AdminFanContentMedia.svelte';

  type SafetyCase=components['schemas']['FootVersSafetyCase'];
  type Item=components['schemas']['FootVersReportItem'];
  type Row=Omit<Item,'post'> & {post:FanSocialPost};
  let {auth,onDenied}:{auth:AdminAuthController;onDenied:()=>void}=$props();
  const api=createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope=new AbortController();
  const options=()=>({
    redirect:'error' as const,cache:'no-store' as const,credentials:'same-origin' as const,
    headers:{'X-Lefteria-Admin':'1'},signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15000)])
  });
  const query={organization_id:'lefteria_fc'};
  const labels=new Map([
    ['child_safety','Ασφάλεια παιδιού'],['violence','Βία ή απειλές'],['harassment','Παρενόχληση'],
    ['hate','Ρητορική μίσους'],['sexual','Σεξουαλικό περιεχόμενο'],['spam','Ανεπιθύμητο περιεχόμενο']
  ]);
  const time=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  let rows=$state<Row[]>([]),offset=$state(0),next=$state<number|null>(null);
  let busy=$state(false),error=$state(''),notice=$state(''),preview=$state('');

  // Count each post once per reason. The server orders the queue, including urgent posts.
  const reasonGroups=$derived(Array.from(labels,([reason,label])=>{
    let total=BigInt(0);
    const batches:string[]=[];
    for(const row of rows){
      const match=row.reasons.find(item=>item.reason===reason);
      if(!match)continue;
      total+=BigInt(match.count);
      batches.push(row.batch);
    }
    return {reason,label,batches,reports:total.toLocaleString('el-CY')};
  }).filter(group=>group.batches.length));
  let position=$state<{reason:string;index:number}|null>(null);
  const selected=$derived(reasonGroups.find(group=>group.reason===position?.reason));
  function jump(reason:string){
    if(busy||caseBusy||scope.signal.aborted)return;
    const group=reasonGroups.find(item=>item.reason===reason);
    if(!group)return;
    const index=position?.reason===reason?(position.index+1)%group.batches.length:0;
    const heading=document.getElementById('report-'+group.batches[index]);
    if(!heading)return;
    position={reason,index};
    heading.focus();
  }

  const filters=[
    ['urgent','Επείγουσες'],['unassigned','Χωρίς ανάθεση'],['mine','Δικές μου'],['all','Όλες']
  ] as const;
  type View=typeof filters[number][0];
  const isView=(value:string):value is View=>filters.some(([id])=>id===value);
  let caseView=$state<View>('all'),counts=$state<Record<View,number>|null>(null);
  let cases=$state<SafetyCase[]>([]),caseNext=$state<string|null>(null);
  // Keep only anchor IDs, never old case contents or a cursor in browser history.
  let anchors=$state<string[]>([]);
  let inboxTitle:HTMLHeadingElement;
  let caseBusy=$state(false),caseError=$state(''),caseNotice=$state('');

  function denied(status:number){
    if(scope.signal.aborted)return;
    scope.abort();counts=null;anchors=[];cases=[];caseNext=null;rows=[];preview='';next=null;position=null;
    onDenied();
    if(status===401)auth.invalidateSession();else void auth.bootstrap();
  }

  function result<T>(r:{data?:T;response:Response}):T{
    if(scope.signal.aborted)throw Error();
    if(r.response.status===401 || r.response.status===403)denied(r.response.status);
    if(!r.response.ok || !r.data)throw new Error(String(r.response.status));
    return r.data;
  }

  const positive=(n:unknown)=>typeof n==='number' && Number.isSafeInteger(n) && n>0;
  const validTime=(t:unknown)=>typeof t==='string' && Number.isFinite(Date.parse(t));
  function validCase(item:SafetyCase){
    return fanSocialId(item.id) && positive(item.version) && positive(item.signals) &&
      positive(item.post_revision) && (item.post_id===null || fanSocialId(item.post_id)) &&
      validTime(item.first_at) && validTime(item.last_at) &&
      typeof item.mine==='boolean' && typeof item.assigned==='boolean' &&
      (!item.mine || item.assigned) && (item.assigned?validTime(item.claimed_at):item.claimed_at===null) &&
      (item.escalated_at===null || validTime(item.escalated_at));
  }

  function matches(item:SafetyCase,view:View){
    if(view==='urgent')return item.escalated_at!==null;
    if(view==='mine')return item.mine;
    if(view==='unassigned')return !item.assigned;
    return true;
  }

  function count(value:unknown){
    if(typeof value!=='number' || !Number.isSafeInteger(value) || value<0)throw Error();
    return value;
  }

  async function loadCases(view:View|'overview'='overview',trail:string[]=[],confirmation='',focus=false){
    if(caseBusy || scope.signal.aborted)return;
    caseBusy=true;caseError='';caseNotice=confirmation;cases=[];caseNext=null;counts=null;
    const after=trail.at(-1)??null;
    try{
      const data=result(await api.POST('/api/admin/footvers/moderation/safety-cases/inbox',{
        ...options(),params:{query},body:{view,after}
      }));
      const totals={urgent:count(data.urgent),unassigned:count(data.unassigned),mine:count(data.mine),all:count(data.total)};
      const expected=view==='overview'?(totals.urgent?'urgent':'all'):view;
      const nextId=data.next_after;
      if(!isView(data.view) || data.view!==expected || totals.urgent>totals.all ||
        totals.mine+totals.unassigned>totals.all || !Array.isArray(data.items) ||
        data.items.length>20 || data.items.length>totals[expected] ||
        (!after && data.items.length!==Math.min(totals[expected],20)) ||
        !data.items.every(item=>validCase(item) && matches(item,expected) && !trail.includes(item.id)) ||
        new Set(data.items.map(item=>item.id)).size!==data.items.length ||
        (nextId!==null && (!fanSocialId(nextId) || data.items.length!==20 || nextId!==data.items.at(-1)?.id)))throw Error();
      caseView=expected;counts=totals;anchors=trail;cases=data.items;caseNext=nextId;
    }catch(cause){
      anchors=[];
      caseError=cause instanceof Error && cause.message==='409'
        ?'Η σελίδα δεν είναι πλέον διαθέσιμη. Ανανέωσε για να δεις τις υποθέσεις από την αρχή.'
        :'Η λίστα υποθέσεων δεν είναι διαθέσιμη. Ανανέωσε για να ελέγξεις τις εκκρεμότητες.';
    }finally{caseBusy=false;}
    if(focus){
      await tick();
      if(!scope.signal.aborted)inboxTitle?.focus();
    }
  }

  async function act(item:SafetyCase,action:'claim'|'escalate'){
    if(caseBusy || busy || scope.signal.aborted || !cases.includes(item))return;
    if(!confirm(action==='claim'?'Να αναλάβεις την υπόθεση; Δεν μπορείς να τη μεταβιβάσεις από εδώ.':
      'Να σημειωθεί για επείγοντα εσωτερικό έλεγχο; Δεν θα σταλεί ειδοποίηση.'))return;
    caseBusy=true;caseError='';caseNotice='';
    try{
      const receipt=result(await api.POST('/api/admin/footvers/moderation/safety-cases/{caseId}/actions',{
        ...options(),params:{query,path:{caseId:item.id}},body:{action,expected_version:item.version}
      }));
      if(receipt.accepted!==true)throw Error();
    }catch(cause){
      cases=[];caseNext=null;counts=null;anchors=[];
      caseError=cause instanceof Error && cause.message==='409'
        ?'Η υπόθεση άλλαξε. Ανανέωσε τη λίστα πριν συνεχίσεις.'
        :'Η ενέργεια δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα και έλεγξε την κατάσταση.';
      return;
    }finally{caseBusy=false;}
    await loadCases(action==='claim'?'mine':'urgent',[],action==='claim'?'Ανέλαβες την υπόθεση.':
      'Καταγράφηκε η επισήμανση για επείγοντα εσωτερικό έλεγχο.',true);
  }

  function readRow(item:Item):Row{
    const post=readFanSocialPost(item.post,true);
    if(post.is_story || post.state!=='published' || post.audience==='private' ||
       !fanSocialId(item.batch) || !Number.isFinite(Date.parse(item.first_at)) ||
       !Array.isArray(item.reasons) || !item.reasons.length || item.reasons.length>labels.size ||
       new Set(item.reasons.map(r=>r.reason)).size!==item.reasons.length ||
       item.reasons.some(r=>!labels.has(r.reason)||typeof r.count!=='number'||!Number.isSafeInteger(r.count)||r.count<1))throw Error();
    return {...item,post};
  }

  async function load(start=0,confirmation=''){
    if(busy || scope.signal.aborted)return;
    busy=true;error='';notice=confirmation;rows=[];preview='';next=null;position=null;
    try{
      const data=result(await api.GET('/api/admin/footvers/moderation/reports',{
        ...options(),params:{query:{...query,offset:start}}
      }));
      if(!Array.isArray(data.items)||data.items.length>20||
         (data.next_offset!==null && data.next_offset!==start+20))throw Error();
      const page=data.items.map(readRow);
      if(new Set(page.map(row=>row.post.id.toLowerCase())).size!==page.length ||
         new Set(page.map(row=>row.batch.toLowerCase())).size!==page.length)throw Error();
      rows=page;next=data.next_offset;offset=start;
    }catch{
      error='Δεν ήταν δυνατή η φόρτωση των αναφορών. Δοκίμασε ξανά.';
    }finally{busy=false;}
  }

  async function decide(row:Row,remove:boolean){
    if(busy || caseBusy || scope.signal.aborted || !rows.includes(row))return;
    if(!confirm(remove?'Να αφαιρεθεί η ανάρτηση από τη ροή;':
      'Να κλείσουν οι συγκεκριμένες αναφορές χωρίς να αφαιρεθεί η ανάρτηση;'))return;
    const params={query,path:{postId:row.post.id}};
    const expected_version=row.post.revision;
    busy=true;error='';notice='';
    try{
      if(remove){
        // Keep the OS moderation decision and all its publication checks.
        const post=readFanSocialPost(result(await api.POST('/api/admin/footvers/moderation/posts/{postId}/review',{
          ...options(),params,body:{expected_version,approve:false}
        })),true);
        if(post.id!==row.post.id || post.state!=='rejected' || post.revision<=expected_version)throw Error();
      }else{
        const receipt=result(await api.POST('/api/admin/footvers/moderation/reports/{postId}/dismiss',{
          ...options(),params,body:{expected_version,batch:row.batch}
        }));
        if(receipt.accepted!==true)throw Error();
      }
    }catch(cause){
      // Never reuse a possibly superseded batch after an ambiguous response.
      rows=[];next=null;preview='';
      void loadCases(caseView,anchors);
      error=cause instanceof Error && ['404','409'].includes(cause.message)
        ?'Η ανάρτηση ή οι αναφορές άλλαξαν. Ανανέωσε τη λίστα πριν αποφασίσεις.'
        :'Η απόφαση δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα πριν συνεχίσεις.';
      return;
    }finally{busy=false;}
    void loadCases(caseView,anchors);
    const safety=row.reasons.some(reason=>reason.reason==='child_safety');
    const message=remove?'Η ανάρτηση αφαιρέθηκε.':'Οι αναφορές έκλεισαν. Η ανάρτηση παραμένει στη ροή.';
    await load(0,safety?message+' Η υπόθεση ασφάλειας παραμένει ανοιχτή.':message);
  }

  onMount(()=>{void loadCases();void load();return ()=>scope.abort();});
</script>

<section aria-busy={caseBusy} aria-label="Ανοιχτές υποθέσεις ασφάλειας παιδιών">
  <header>
    <h2 tabindex="-1" bind:this={inboxTitle}>Ασφάλεια παιδιών</h2>
    <button class="admin-secondary" disabled={caseBusy || busy} onclick={()=>void loadCases()}>Ανανέωση υποθέσεων</button>
  </header>
  {#if counts}
    <nav class="filters" aria-label="Φίλτρα υποθέσεων">
      {#each filters as [id,name]}
        <button type="button" class="admin-secondary" aria-pressed={caseView===id}
          disabled={caseBusy || busy} onclick={()=>void loadCases(id,[], '',true)}>
          {name} <strong class:urgent={id==='urgent' && counts.urgent>0}>{counts[id]}</strong>
        </button>
      {/each}
    </nav>
    <p role="status">{caseView==='urgent'?'Πρώτα οι πιο πρόσφατες επισημάνσεις.':'Πρώτα οι παλαιότερες υποθέσεις.'}
      Ανανέωσε για να δεις νέες επείγουσες υποθέσεις.</p>
  {/if}
  <p>Η υπόθεση παραμένει ανοιχτή ακόμη κι αν αλλάξει ή αφαιρεθεί η ανάρτηση ή κλείσουν οι αναφορές της.</p>
  {#if caseNotice}<p role="status" class="admin-success">{caseNotice}</p>{/if}
  {#if caseError}<p role="alert" class="admin-error">{caseError}</p>
  {:else if caseBusy}<p role="status">Ενημέρωση υποθέσεων…</p>
  {:else if !cases.length}<p>{anchors.length?'Δεν υπάρχουν άλλες υποθέσεις σε αυτή τη σελίδα.':'Δεν υπάρχουν υποθέσεις σε αυτή την προβολή.'}</p>{/if}
  {#each cases as item (item.id)}
    {@const label='Υπόθεση '+item.id.slice(0,8)}
    {@const related=rows.find(row=>row.post.id===item.post_id && row.post.revision===item.post_revision &&
      row.reasons.some(reason=>reason.reason==='child_safety'))}
    <article>
      <header>
        <h3>{label}</h3>
        {#if !item.assigned || !item.escalated_at}
          <RecordActions {label} context={item.id+':'+item.version} disabled={caseBusy || busy}>
            {#snippet more()}
              {#if !item.assigned}<button type="button" disabled={caseBusy || busy} onclick={()=>void act(item,'claim')}>Ανάληψη υπόθεσης</button>{/if}
              {#if !item.escalated_at}<button type="button" disabled={caseBusy || busy} onclick={()=>void act(item,'escalate')}>Επισήμανση για επείγοντα έλεγχο</button>{/if}
            {/snippet}
          </RecordActions>
        {/if}
      </header>
      <p>{item.signals} {item.signals===1?'αναφορά':'αναφορές'} · Πρώτη στις {time.format(new Date(item.first_at))} · Τελευταία στις {time.format(new Date(item.last_at))}</p>
      <p>{item.mine?'Την έχεις αναλάβει':item.assigned?'Ανατέθηκε σε άλλο μέλος της ομάδας':'Χωρίς ανάθεση'}
        {#if item.claimed_at} · {time.format(new Date(item.claimed_at))}{/if}</p>
      {#if item.escalated_at}<strong class="urgent">Επείγων εσωτερικός έλεγχος · {time.format(new Date(item.escalated_at))}</strong>{/if}
      {#if related}
        <button class="admin-secondary" onclick={()=>document.getElementById('report-'+related.batch)?.focus()}>Μετάβαση στην αναφορά</button>
      {:else if item.post_id}
        <small>Αναζήτησε στις αναφορές την ανάρτηση {item.post_id.slice(0,12)} · έκδοση {item.post_revision}.</small>
      {:else}
        <small>Η συγκεκριμένη έκδοση δεν βρίσκεται στις ανοιχτές αναφορές.</small>
      {/if}
    </article>
  {/each}
  <nav aria-label="Σελίδες υποθέσεων">
    {#if anchors.length>0}<button class="admin-secondary" disabled={caseBusy || busy} onclick={()=>void loadCases(caseView,anchors.slice(0,-1),'',true)}>Προηγούμενες υποθέσεις</button>{/if}
    {#if caseNext!==null}<button class="admin-secondary" disabled={caseBusy || busy} onclick={()=>{if(caseNext)void loadCases(caseView,[...anchors,caseNext],'',true);}}>Επόμενες υποθέσεις</button>{/if}
  </nav>
</section>

<section aria-busy={busy} aria-label="Αναφορές φιλάθλων">
  <header>
    <h2>Αναφορές φιλάθλων</h2>
    <button class="admin-secondary" disabled={busy} onclick={()=>void load()}>Ανανέωση αναφορών</button>
  </header>
  <p>Πρώτα εμφανίζονται θέματα ασφάλειας παιδιών. Κάθε απόφαση αφορά τη συγκεκριμένη έκδοση της ανάρτησης.</p>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
  {#if busy}<p role="status">Ενημέρωση αναφορών…</p>
  {:else if !error && !rows.length}
    <p>{offset?'Δεν υπάρχουν άλλες αναφορές σε αυτή τη σελίδα.':'Δεν υπάρχουν ανοιχτές αναφορές αναρτήσεων.'}</p>
  {/if}
  {#if !busy && rows.length}
    <div class="summary">
      <strong>Αναρτήσεις σε αυτή τη σελίδα · {rows.length}</strong>
      <p>Μια ανάρτηση μπορεί να έχει πολλούς λόγους αναφοράς. Επίλεξε λόγο για μετάβαση στην επόμενη σχετική ανάρτηση.</p>
      <nav aria-label="Αναφορές ανά λόγο">
        {#each reasonGroups as group (group.reason)}
          <button type="button" class="admin-secondary" disabled={caseBusy} class:urgent={group.reason==='child_safety'}
            id={'reason-'+group.reason} onclick={()=>jump(group.reason)}>
            <strong>{group.label}</strong>
            <span>Αναφορές · {group.reports}</span>
            <span>Αναρτήσεις · {group.batches.length}</span>
          </button>
        {/each}
      </nav>
      <span role="status">{#if position && selected}{selected.label} · {position.index+1} από {selected.batches.length}{/if}</span>
    </div>
  {/if}
  {#each rows as row (row.batch)}
    {@const post=row.post}
    <article>
      <header>
        <h3 id={'report-'+row.batch} tabindex="-1">{post.author.display_name}</h3>
        {#if row.reasons.some(reason=>reason.reason==='child_safety')}
          <small>Ανάρτηση {post.id.slice(0,12)} · έκδοση {post.revision}</small>
        {/if}
        <small>Πρώτη αναφορά · {time.format(new Date(row.first_at))}</small>
      </header>
      {#if position && selected && selected.batches[position.index]===row.batch}
        <nav aria-label="Πλοήγηση στις σχετικές αναρτήσεις">
          <strong>{selected.label} · {position.index+1} από {selected.batches.length}</strong>
          {#if selected.batches.length>1}
            <button type="button" class="admin-secondary" disabled={busy || caseBusy}
              onclick={()=>selected && jump(selected.reason)}>Επόμενη σχετική ανάρτηση</button>
          {/if}
          <button type="button" class="admin-secondary" disabled={busy || caseBusy}
            onclick={()=>document.getElementById('reason-'+selected?.reason)?.focus()}>Πίσω στη σύνοψη</button>
        </nav>
      {/if}
      <ul aria-label="Λόγοι αναφοράς">
        {#each row.reasons as reason}
          <li class:urgent={reason.reason==='child_safety'}>{labels.get(reason.reason)} · {reason.count}</li>
        {/each}
      </ul>
      {#if post.body}<p class="body" dir="auto">{post.body}</p>{/if}
      {#if post.images.length || post.video}
        <button class="admin-secondary" disabled={busy} aria-expanded={preview===row.batch}
          onclick={()=>preview=preview===row.batch?'':row.batch}>
          {preview===row.batch?'Κλείσιμο προεπισκόπησης':'Έλεγχος πολυμέσων'}
        </button>
        {#if preview===row.batch}<AdminFanContentMedia {post} footVers onDenied={denied}/>{/if}
      {/if}
      <footer>
        <button class="admin-secondary" disabled={busy || caseBusy} onclick={()=>void decide(row,false)}>Κλείσιμο χωρίς αφαίρεση</button>
        <button class="admin-secondary remove" disabled={busy || caseBusy} onclick={()=>void decide(row,true)}>Αφαίρεση ανάρτησης</button>
      </footer>
    </article>
  {/each}
  <nav aria-label="Σελίδες αναφορών">
    {#if offset>0}<button class="admin-secondary" disabled={busy} onclick={()=>void load(offset-20)}>Προηγούμενες</button>{/if}
    {#if next!==null}<button class="admin-secondary" disabled={busy} onclick={()=>void load(next??0)}>Επόμενες</button>{/if}
  </nav>
</section>

<style>
  section{display:grid;gap:1rem;min-width:0;overflow-wrap:anywhere}
  header,footer,nav,ul{display:flex;align-items:center;gap:.75rem;flex-wrap:wrap}
  header{justify-content:space-between}
  h2,h3,p,ul{margin:0}
  article{display:grid;gap:1rem;min-width:0;justify-items:start;padding:1rem;border:1px solid var(--admin-line);border-radius:var(--lf-radius)}
  article header,footer{width:100%}
  footer{border-top:1px solid var(--admin-line);padding-top:1rem}
  ul{padding:0;list-style:none}
  li{padding:.35rem .65rem;border:1px solid var(--admin-line);border-radius:var(--lf-radius);font-weight:600}
  .summary{display:grid;min-width:0;gap:.75rem}
  .summary nav{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,13rem),1fr))}
  .summary button{display:grid;justify-items:start;gap:.3rem;min-width:0;padding:1rem;text-align:start}
  .summary button span{font-weight:500;font-variant-numeric:tabular-nums}
  h3,.summary button{scroll-margin-block:6rem}
  h3:focus{outline:2px solid var(--admin-gold);outline-offset:4px}
  .body{white-space:pre-wrap;max-width:100%;line-height:1.55}
  button{white-space:normal;min-height:44px}
  .filters button{display:flex;align-items:center;justify-content:space-between;gap:.75rem;flex:1 1 auto}
  .filters button[aria-pressed="true"]{border-color:var(--admin-gold);box-shadow:inset 0 -3px var(--admin-gold)}
  .urgent,.remove{color:var(--admin-error-ink);border-color:currentColor}
</style>
