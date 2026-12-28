<script lang="ts">
  import {onMount} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import {page} from '$app/state';
  import {createApiClient} from '../api/client';
  import type {AdminAuthController} from './controller';
  import AdminFanNetworkReview from './AdminFanNetworkReview.svelte';
  import AdminFanModerationPolicy from './AdminFanModerationPolicy.svelte';
  import AdminFanContentReview from './AdminFanContentReview.svelte';
  import FootVersReports from './FootVersReports.svelte';
  import FootVersCampaigns from './FootVersCampaigns.svelte';
  import type {Settings,Business,Review} from '../mobile/footvers/world';
  import {continuous,deadline,responseClock,serverNow,type WorldClock} from '../mobile/footvers/world-clock';
  import {deliveryFilters,deliveryReport} from './footvers-delivery';

  let {auth,section}:{auth:AdminAuthController;section:string}=$props();
  const api=createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const tabs={overview:'Επισκόπηση',settings:'Ρυθμίσεις',members:'Μέλη & μηνύματα',content:'Αναρτήσεις & σχόλια',
    reports:'Αναφορές',safety:'Κανόνες ελέγχου',business:'Επιχειρήσεις',campaigns:'Προβολή & χάρτης'};
  const current=$derived(Object.hasOwn(tabs,section)?section:'overview');
  // Keep only non-sensitive filters while a refresh replaces the private form.
  const requestedKind=$derived(page.url.searchParams.get('kind'));
  const requestedStatus=$derived(page.url.searchParams.get('status')??'');
  let kind=$derived<string>(current==='campaigns' && (requestedKind==='ad'||requestedKind==='listing')
    ? requestedKind : 'all');
  let filter=$derived(current==='campaigns' && deliveryFilters.includes(requestedStatus)
    ? requestedStatus : 'all');
  const keys=[
    ['registration','Εγγραφές με SMS','Δημιουργία νέου προφίλ χωρίς εγγραφή σε ομάδα.'],
    ['posts','Αναρτήσεις','Νέες δημοσιεύσεις με τους ισχύοντες ελέγχους περιεχομένου.'],
    ['stories','Ιστορίες','Στιγμές διάρκειας 24 ωρών με δυνατότητα απάντησης.'],
    ['messages','Μηνύματα','Χρειάζεται και η ενεργή πολιτική επικοινωνίας των μελών.'],
    ['ads','Διαφημίσεις','Μόνο με επαληθευμένη πληρωμή και σήμανση χορηγού.'],
    ['paid_listings','Προβολή στον χάρτη','Μόνο εγκεκριμένοι χώροι με επαληθευμένη πληρωμή σε ισχύ.'],
    ['meetups','Συναντήσεις','Προσκλήσεις μεταξύ φίλων σε χώρους του χάρτη.'],
    ['presence','Ζωντανή τοποθεσία','Μόνο ανάμεσα σε ενήλικους φίλους μετά από αμοιβαία επιλογή.'],
    ['alerts','Ειδοποιήσεις συσκευής','Για μηνύματα και προσκλήσεις. Απαιτείται έγκριση της συσκευής και ενεργή υπηρεσία αποστολής.']
  ] as const satisfies readonly (readonly [Exclude<keyof Settings,'revision'>,string,string])[];
  let stored=$state<Settings|null>(null),draft=$state<Settings|null>(null);
  let businesses=$state<Business[]|null>(null), busy=$state(false), denied=$state(false);
  let paymentStatus=$state('missing'),paidUntil=$state('');
  let paymentClock=$state.raw<WorldClock|null>(null);
  let observed=$state<number|null>(null);
  const delivery=$derived(businesses && stored ? deliveryReport(businesses,stored,paymentStatus,observed) : null);
  let error=$state(''), notice=$state(''), commerceError=$state('');
  const dirty=$derived(keys.some(([key])=>stored?.[key]!==draft?.[key]));
  const changed=$derived(keys.filter(([key])=>stored?.[key]!==draft?.[key]));
  const campaigns=$derived(businesses?.flatMap(b=>b.campaigns)??[]);
  const params={query:{organization_id:'lefteria_fc'}};
  const headers={'X-Lefteria-Admin':'1'};
  const abort=new AbortController();
  const options={signal:abort.signal,credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,headers};
  function result<T>(r:{data?:T;response:Response}, settlement=false):T {
    const status=r.response.status;
    if(status===401 || status===403){
      denied=true; stored=null; draft=null; businesses=null;
      if(status===401) auth.invalidateSession(); else void auth.bootstrap();
      throw Error('Η πρόσβαση άλλαξε. Συνδέσου ξανά.');
    }
    if(status===409) throw Error(settlement
      ? 'Η πληρωμή δεν αντιστοιχίστηκε με την τρέχουσα προσφορά. Ανανέωσε τα στοιχεία και έλεγξε τον κωδικό με το λογιστήριο.'
      : 'Η εγγραφή άλλαξε. Ανανέωσε τα στοιχεία.');
    if(status===429) throw Error('Έγιναν πολλές προσπάθειες. Δοκίμασε ξανά αργότερα.');
    if(status===400 || status===422) throw Error('Έλεγξε τα στοιχεία και τις εξαρτήσεις των ρυθμίσεων.');
    if(!r.response.ok || !r.data) throw Error('Η υπηρεσία δεν επιβεβαίωσε την ενέργεια.');
    return r.data;
  }
  // The server checks every settlement again. A suspended tab, missing time
  // reference or late response must never extend the UI's verification window.
  function paymentCurrent(){
    const now=performance.now();
    return paymentStatus==='current' && paymentClock!==null && continuous(paymentClock,now) &&
      now<Math.min(paymentClock.sent+300_000,deadline(paymentClock,Date.parse(paidUntil)));
  }
  function expirePayment(){
    const tick=performance.now();
    observed=paymentClock && continuous(paymentClock,tick) && tick<paymentClock.sent+300_000
      ? serverNow(paymentClock,tick) : null;
    if(paymentStatus==='current' && !paymentCurrent())paymentStatus='refresh';
  }
  $effect(()=>{
    if(!paymentClock || observed===null || denied || !delivery)return;
    const end=Math.min(paymentClock.sent+300_000,
      paymentStatus==='current'?deadline(paymentClock,Date.parse(paidUntil)):Infinity,
      Number.isFinite(delivery.nextExpiry)?deadline(paymentClock,delivery.nextExpiry):Infinity);
    const timer=setTimeout(expirePayment,Math.max(1,Math.ceil(end-performance.now())));
    document.addEventListener('visibilitychange',expirePayment);
    window.addEventListener('focus',expirePayment);
    window.addEventListener('pageshow',expirePayment);
    return ()=>{
      clearTimeout(timer);
      document.removeEventListener('visibilitychange',expirePayment);
      window.removeEventListener('focus',expirePayment);
      window.removeEventListener('pageshow',expirePayment);
    };
  });
  async function loadCommerce(){
    commerceError=''; businesses=null; paymentStatus='missing'; paymentClock=null; observed=null; paidUntil='';
    try{
      const sent=performance.now(),wall=Date.now();
      const response=await api.GET('/api/admin/footvers/world',options);
      const data=result(response);
      if(!denied && Array.isArray(data.businesses)){
        paymentClock=responseClock(sent,wall,response.response.headers.get('Date'));
        paidUntil=data.paid_delivery_until??'';
        paymentStatus=data.payment_status??'missing';
        expirePayment();
        businesses=data.businesses;
      }
    } catch (e){ commerceError=e instanceof Error?e.message:'Αδυναμία φόρτωσης επιχειρήσεων.'; }
  }
  async function refreshCommerce(){
    if(busy||denied)return;
    busy=true;error='';notice='';
    try { await loadCommerce(); }
    finally { busy=false; }
  }
  async function load(){
    if (busy || (dirty && !confirm('Να απορριφθούν οι μη αποθηκευμένες ρυθμίσεις;'))) return;
    busy=true; error='';notice='';draft=null;stored=null;businesses=null;
    try {
      const current=result(await api.GET('/api/admin/footvers/settings',{...options,params}));
      if (!Number.isSafeInteger(current.revision)||keys.some(([k])=>typeof current[k]!=='boolean'))
        throw Error('Δεν ήταν δυνατή η επαλήθευση των ρυθμίσεων.');
      stored=current;draft={...current};
      await loadCommerce();
    } catch(e){error=e instanceof Error?e.message:'Αδυναμία φόρτωσης.';}
    finally{busy=false;}
  }
  async function save(){
    if(!draft || !dirty || busy || denied) return;
    if(!confirm('Αποθήκευση αλλαγών στο FootVers;\n'+changed.map(([k,v])=>v+' · '+(draft?.[k]?'Ενεργό':'Ανενεργό')).join('\n')))return;
    busy=true;error='';notice='';
    try{
      const saved=result(await api.PUT('/api/admin/footvers/settings',{...options,params,body:{...draft}}));
      if(!stored || saved.revision<=stored.revision || keys.some(([k])=>draft?.[k]!==saved[k]))
        throw Error('Ανανέωσε τη σελίδα για επιβεβαίωση.');
      stored=saved;draft={...saved};notice='Οι αλλαγές αποθηκεύτηκαν.';
      // Old sponsorship flags precede this switch change. Never promote them
      // back to active on the strength of the saved settings alone.
      await loadCommerce();
    }catch(e){error=e instanceof Error?e.message:'Δεν επιβεβαιώθηκε η αποθήκευση.';}
    finally{busy=false;}
  }
  async function review(body:Review){
    if(busy || denied) return false;
    expirePayment();
    if(body.decision==='settle' && !paymentCurrent())return false;
    busy=true;error='';notice='';
    try {
      const settlement=body.decision==='settle';
      const update=result(await api.POST('/api/admin/footvers/world/review',{...options,body}),settlement);
      if (!update.updated) throw Error('Δεν επιβεβαιώθηκε η ενέργεια.');
      notice=settlement ? 'Η πληρωμή επαληθεύτηκε. Δες την τρέχουσα κατάσταση της προβολής.' : 'Η απόφαση καταχωρίστηκε.';
      await loadCommerce();
      return true;
    }catch(e){
      error=e instanceof Error && !(e instanceof TypeError) ? e.message : 'Η ενέργεια δεν επιβεβαιώθηκε. Ανανέωσε πριν δοκιμάσεις ξανά.';
      if(!denied && body.decision==='settle')await loadCommerce();
      return false;
    }
    finally{busy=false;}
  }
  beforeNavigate(({cancel})=>{
    if(!denied && dirty && !confirm('Υπάρχουν μη αποθηκευμένες αλλαγές. Θέλεις να φύγεις;')) cancel();
  });
  onMount(()=>{void load();return ()=>abort.abort();});
</script>

<section class="fv-console" data-testid="footvers-admin">
  <header class="mast">
    <img src="/footvers/icon-192.png" alt="" width="58" height="58"/>
    <div><h1>Foot<span>Vers</span></h1><p>powered by ΛΕΥΤΕΡΙΑ FC</p></div>
    {#if !denied}
      <button class="admin-secondary" disabled={busy} onclick={()=>void load()}>Ανανέωση</button>
    {/if}
  </header>
  {#if denied}
    <p class="admin-error" role="alert">Δεν έχεις πλέον πρόσβαση.</p>
  {:else}
    <nav aria-label="Διαχείριση FootVers">
      {#each Object.entries(tabs) as [id,name]}
        <a aria-current={current===id?'page':undefined} href={'/admin/footvers?section='+id}>{name}</a>
      {/each}
    </nav>
    {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
    {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
    {#if busy}<p role="status">Ενημέρωση στοιχείων…</p>{/if}
    {#if stored && draft}
      {#if current==='overview'}
        <section class="cards">
          <a href="?section=settings"><small>Ενεργές λειτουργίες</small><strong>{keys.filter(([key])=>stored?.[key]).length} / {keys.length}</strong><span>Ρυθμίσεις →</span></a>
          <a href="?section=business"><small>Σελίδες προς έλεγχο</small><strong>{businesses?.filter(b=>b.state==='pending').length??'—'}</strong><span>Επιχειρήσεις →</span></a>
          <a href="?section=campaigns&status=pending"><small>Νέα αιτήματα προβολής</small><strong>{businesses?campaigns.filter(c=>c.state==='pending').length:'—'}</strong><span>Τιμολόγηση →</span></a>
          <a href="?section=campaigns&status=quoted"><small>Προς επαλήθευση</small><strong>{businesses?campaigns.filter(c=>c.state==='quoted').length:'—'}</strong><span>Έλεγχος πληρωμών →</span></a>
        </section>
        {#if commerceError}<p class="admin-error" role="alert">{commerceError}</p>{/if}
        {#if delivery}
          <h2>Πληρωμένες προβολές</h2>
          <div class="cards">
            {#each delivery.groups as group}
              <a href="?section=campaigns&kind={group.kind}">
                <b>{group.title}</b>
                <small>{group.enabled?'Η λειτουργία είναι ανοικτή':'Η λειτουργία είναι κλειστή'}</small>
                <strong>Ενεργές · {group.refresh ? '—' : group.active}</strong>
                <small>Σε παύση · {group.paused} / Έληξαν · {group.expired}</small>
                {#if group.refresh}<small>Για ανανέωση · {group.refresh}</small>{/if}
                <span>Έλεγχος προβολών →</span>
              </a>
            {/each}
          </div>
          <p>Μόνο οι εγγραφές που φορτώθηκαν, έως 200 σελίδες και 30 προβολές ανά σελίδα.</p>
        {/if}
        <h2>Κοινότητα και ασφάλεια</h2>
        <div class="tasks">
          <a href="?section=members">Προφίλ και δυνατότητα επικοινωνίας <span>→</span></a>
          <a href="?section=content">Έλεγχος αναρτήσεων και σχολίων <span>→</span></a>
          <a href="?section=reports">Αναφορές φιλάθλων <span>→</span></a>
          <a href="?section=safety">Λέξεις, φράσεις και φίλτρα <span>→</span></a>
          {#if $auth.session?.user.role==='super_admin'}
            <a href="/admin/users">Ανάθεση ρόλου διαχειριστή FootVers <span>→</span></a>
          {/if}
        </div>
      {:else if current==='settings'}
        <h2>Λειτουργίες εφαρμογής</h2>
        <p>Οι αλλαγές ισχύουν για το FootVers του συλλόγου. Οι ατομικές επιλογές απορρήτου των μελών παραμένουν σε ισχύ.</p>
        <div class="switches">
          {#each keys as [key,title,detail]}
            <label>
              <span><b>{title}</b><small>{detail}</small></span>
              <input aria-label={title} type="checkbox" role="switch" disabled={busy}
                checked={draft[key]} onchange={e=>{if(draft)draft[key]=e.currentTarget.checked;notice='';}}/>
            </label>
          {/each}
        </div>
        {#if draft.meetups&&!draft.paid_listings}<p role="alert">Οι συναντήσεις χρειάζονται ενεργή προβολή στον χάρτη.</p>{/if}
        <footer>
          <small>{dirty?changed.length+' αλλαγές':'Έκδοση '+stored.revision}</small>
          <button class="admin-secondary" disabled={busy||!dirty} onclick={()=>{if(stored)draft={...stored};error='';}}>Αναίρεση</button>
          <button class="admin-primary" disabled={busy||!dirty||(draft.meetups&&!draft.paid_listings)} onclick={()=>void save()}>Αποθήκευση</button>
        </footer>
      {:else if current==='members'}<AdminFanNetworkReview footVers/>
      {:else if current==='safety'}<AdminFanModerationPolicy {auth} footVers/>
      {:else if current==='reports'}<FootVersReports {auth} onDenied={()=>{denied=true;stored=null;draft=null;businesses=null;}}/>
      {:else if current==='content'}<AdminFanContentReview {auth} footVers/>
      {:else if businesses && delivery}
        {#key current}<FootVersCampaigns {businesses} {delivery} {busy} {review} {paymentStatus} {paidUntil} bind:kind bind:filter
          clubId={params.query.organization_id} refresh={refreshCommerce} campaignsOnly={current==='campaigns'}/>{/key}
      {:else if commerceError}<p class="admin-error" role="alert">{commerceError}</p>{/if}
    {/if}
  {/if}
</section>

<style>
  .fv-console{min-width:0;color:var(--admin-text);padding-bottom:2rem}
  .mast,footer,.tasks a,label{display:flex;align-items:center;gap:1rem}
  .mast{padding-block:.75rem 1.25rem}.mast h1{font:800 clamp(1.9rem,4vw,2.7rem)/1 var(--admin-display);margin:0}
  .mast p{margin:.25rem 0 0;font-size:.8rem} .mast button,footer small+button{margin-left:auto}
  .mast h1 span,.cards a span,.tasks a span{color:var(--admin-gold)}
  nav{display:flex;gap:1.35rem;overflow:auto;white-space:nowrap;scrollbar-width:thin;border-bottom:1px solid var(--admin-line);margin-bottom:1.3rem}
  a{color:inherit;text-decoration:none}
  nav a{padding:.9rem 0;font-weight:650;font-size:.94rem;border-bottom:3px solid transparent;color:var(--admin-muted)}
  nav a[aria-current],nav a:hover{color:var(--admin-gold);border-color:currentColor}
  .cards,.switches{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,14rem),1fr));gap:.8rem}
  .cards a,label{padding:1.1rem;background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius)}
  .cards a{display:grid;gap:.65rem}.cards a:hover,.tasks a:hover{border-color:var(--admin-gold)}
  .cards strong{font:750 2.2rem/1.1 var(--admin-display)}
  small,.mast p{color:var(--admin-muted)}
  .tasks a{padding:1rem 0;justify-content:space-between;border-block-end:1px solid var(--admin-line)}
  .switches{grid-template-columns:repeat(auto-fit,minmax(min(100%,25rem),1fr))}
  label{justify-content:space-between;cursor:pointer} label small{display:block;margin-top:.35rem;line-height:1.45}
  label input{flex:0 0 2.8rem;appearance:none;min-height:0;width:2.8rem;height:1.6rem;border-radius:2rem;cursor:pointer;padding:3px;background:var(--admin-border)}
  label input:before{content:'';display:block;width:1.2rem;height:1.2rem;background:var(--admin-rail);border-radius:100%}
  label input:checked{background:var(--admin-gold)} label input:checked:before{transform:translateX(1.2rem)}
  footer{position:sticky;bottom:0;padding:1rem 0;background:var(--admin-canvas);flex-wrap:wrap}
  @media(max-width:500px){.mast,footer{gap:.5rem}.mast img{width:42px;height:42px}footer small{width:100%}}
</style>
