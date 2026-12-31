<script lang="ts">
  import ActionReview from './ActionReview.svelte';
  import {onMount} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import {page} from '$app/state';
  import {createApiClient} from '../api/client';
  import type {AdminAuthController} from './controller';
  import AdminFanNetworkReview from './AdminFanNetworkReview.svelte';
  import AdminFanModerationPolicy from './AdminFanModerationPolicy.svelte';
  import AdminFanContentReview from './AdminFanContentReview.svelte';
  import FootVersOfficialPages from './FootVersOfficialPages.svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import type {PublicIconName} from '../public/icon-types';
  import FootVersReports from './FootVersReports.svelte';
  import FootVersCampaigns from './FootVersCampaigns.svelte';
  import FootVersAdvertising from './FootVersAdvertising.svelte';
  import type {Settings,Business,Review} from '../mobile/footvers/world';
  import {continuous,deadline,responseClock,serverNow,type WorldClock} from '../mobile/footvers/world-clock';
  import {deliveryFilters,deliveryReport} from './footvers-delivery';
  import AdminDashboardSummary from './AdminDashboardSummary.svelte';
  import AdminStatTile from './AdminStatTile.svelte';

  let {auth,section}:{auth:AdminAuthController;section:string}=$props();
  const api=createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const tabs:Record<string,string>={overview:'Επισκόπηση',pages:'Επίσημες σελίδες',members:'Μέλη & μηνύματα',content:'Αναρτήσεις & σχόλια',
    reports:'Αναφορές',safety:'Κανόνες ελέγχου',business:'Επιχειρήσεις',campaigns:'Προβολή & χάρτης',advertising:'Τιμή & πιστώσεις',settings:'Ρυθμίσεις'};
  const icons:Record<string,PublicIconName>={overview:'home',pages:'shield',members:'users',content:'news',reports:'bell',safety:'lock',
    business:'bag',campaigns:'pin',advertising:'scale',settings:'more'};
  const current=$derived(Object.hasOwn(tabs,section)?section:'overview');
  const needsCommerce=$derived(['overview','business','campaigns'].includes(current));
  const needsSettings=$derived(needsCommerce || current==='settings');
  // Keep only non-sensitive filters while a refresh replaces the private form.
  const requestedKind=$derived(page.url.searchParams.get('kind'));
  const requestedStatus=$derived(page.url.searchParams.get('status')??'');
  let kind=$derived<string>(current==='campaigns' && (requestedKind==='ad'||requestedKind==='listing')
    ? requestedKind : 'all');
  let filter=$derived((current==='campaigns' && deliveryFilters.includes(requestedStatus)) ||
    (current==='business' && requestedStatus==='pending')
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
  const pendingPages=$derived(businesses?.filter(b=>b.state==='pending').length??null);
  const pendingCampaigns=$derived(businesses?campaigns.filter(c=>c.state==='pending').length:null);
  const params={query:{organization_id:'lefteria_fc'}};
  const headers={'X-Lefteria-Admin':'1'};
  const abort=new AbortController();
  const options=()=>({signal:AbortSignal.any([abort.signal,AbortSignal.timeout(15_000)]),
    credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,headers});
  function result<T>(r:{data?:T;response:Response}, settlement=false):T {
    if(abort.signal.aborted)throw Error();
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
      const response=await api.GET('/api/admin/footvers/world',options());
      const data=result(response);
      if(!Array.isArray(data.businesses)||data.businesses.some(b=>!b?.id||!b.state||!Array.isArray(b.campaigns)||
        b.campaigns.some(c=>!c?.id||!c.state||!c.kind))){
        throw Error('Δεν επαληθεύτηκαν τα στοιχεία των επιχειρήσεων.');
      }
      if(!denied){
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
      const current=result(await api.GET('/api/admin/footvers/settings',{...options(),params}));
      if (!Number.isSafeInteger(current.revision)||keys.some(([k])=>typeof current[k]!=='boolean'))
        throw Error('Δεν ήταν δυνατή η επαλήθευση των ρυθμίσεων.');
      stored=current;draft={...current};
      if(needsCommerce) await loadCommerce();
    } catch(e){error=e instanceof Error?e.message:'Αδυναμία φόρτωσης.';}
    finally{busy=false;}
  }
  async function save(){
    if(!draft || !dirty || busy || denied) return;
    if(!await reviewDialog.ask('Αλλαγές στο FootVers',
      changed.map(([k,v])=>v+' · '+(draft?.[k]?'Ενεργό':'Ανενεργό')).join('\n'), 'Αποθήκευση ρυθμίσεων')) return;
    if(!draft || !dirty || busy || denied || abort.signal.aborted || $auth.busy) return;
    busy=true;error='';notice='';
    try{
      const saved=result(await api.PUT('/api/admin/footvers/settings',{...options(),params,body:{...draft}}));
      if(!stored || saved.revision<=stored.revision || keys.some(([k])=>draft?.[k]!==saved[k]))
        throw Error('Ανανέωσε τη σελίδα για επιβεβαίωση.');
      stored=saved;draft={...saved};notice='Οι αλλαγές αποθηκεύτηκαν.';
      // A fresh commerce snapshot is fetched when the operator opens that
      // section. Never infer sponsorship from these feature flags alone.
    }catch(e){error=e instanceof Error?e.message:'Δεν επιβεβαιώθηκε η αποθήκευση.';}
    finally{busy=false;}
  }
  async function review(body:Review){
    if(busy || denied) return false;
    expirePayment();
    const pricing=body.decision==='quote' || body.decision==='settle';
    if(pricing && !paymentCurrent()) {
      error='Έληξε η επιβεβαίωση του λογιστηρίου. Ανανέωσε τα στοιχεία πληρωμών.';
      return false;
    }
    busy=true;error='';notice='';
    try {
      const settlement=body.decision==='settle';
      const update=result(await api.POST('/api/admin/footvers/world/review',{...options(),body}),settlement);
      if (!update.updated) throw Error('Δεν επιβεβαιώθηκε η ενέργεια.');
      notice=settlement ? 'Ο έλεγχος παραστατικού ολοκληρώθηκε. Δες το υπόλοιπο της σελίδας και την κατάσταση της προβολής.' : 'Η απόφαση καταχωρίστηκε.';
      await loadCommerce();
      return true;
    }catch(e){
      error=e instanceof Error && !(e instanceof TypeError) ? e.message : 'Η ενέργεια δεν επιβεβαιώθηκε. Ανανέωσε πριν δοκιμάσεις ξανά.';
      if(!denied && pricing)await loadCommerce();
      return false;
    }
    finally{busy=false;}
  }
  beforeNavigate(({cancel})=>{
    if(!denied && dirty && !confirm('Υπάρχουν μη αποθηκευμένες αλλαγές. Θέλεις να φύγεις;')) cancel();
  });
  function deny(){denied=true;stored=null;draft=null;businesses=null;}
  // Each section is mounted separately. Never preload businesses, payment
  // evidence or member lists for editors who just opened the fixture picker.
  let navigation = $state<HTMLElement>();
  onMount(()=>{
    const active=navigation?.querySelector('a[aria-current]');
    if(navigation && active && navigation.scrollWidth>navigation.clientWidth)
      navigation.scrollLeft=active.getBoundingClientRect().left-navigation.getBoundingClientRect().left-8;
    if(needsSettings) void load();
    return ()=>abort.abort();
  });
  let reviewDialog: ActionReview;
</script>

<ActionReview bind:this={reviewDialog} disabled={busy||denied||$auth.busy||!dirty}
  context={JSON.stringify([$auth.session?.user.id,current,stored?.revision,draft])}/>

<section class="fv-console" data-testid="footvers-admin">
  <header class="mast">
    <a class="brand" href="/footvers-admin">
      <img src="/footvers/icon-192.png" alt="" width="58" height="58"/>
      <span><strong>Foot<b>Vers</b></strong><small>powered by ΛΕΥΤΕΡΙΑ FC</small></span>
    </a>
    <div class="account">
      <a href="/admin/profile" aria-label="Ο λογαριασμός μου">{$auth.session?.user.name || $auth.session?.user.username}</a>
      <button class="admin-secondary" disabled={$auth.busy} onclick={()=>void auth.logout()}>Αποσύνδεση</button>
    </div>
  </header>
  {#if denied}
    <p class="admin-error" role="alert">Δεν έχεις πλέον πρόσβαση.</p>
  {:else}
    <nav bind:this={navigation} aria-label="Διαχείριση FootVers">
      {#each Object.entries(tabs) as [id,name]}
        <a aria-current={current===id?'page':undefined} href={'/footvers-admin?section='+id}>
          <PublicIcon name={icons[id]} size={19}/>{name}
        </a>
      {/each}
    </nav>
    <div class="workspace">
      <header class="heading">
        <h1>{tabs[current]}</h1>
        {#if needsSettings}<button class="admin-secondary" disabled={busy} onclick={()=>void load()}>Ανανέωση</button>{/if}
      </header>
      {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
      {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
      {#if busy}<p role="status">Ενημέρωση στοιχείων…</p>{/if}
      {#if current==='pages'}<FootVersOfficialPages {auth} onDenied={deny}/>
      {:else if current==='advertising'}<FootVersAdvertising {auth} onDenied={deny}/>
      {:else if current==='members'}<AdminFanNetworkReview footVers/>
      {:else if current==='safety'}<AdminFanModerationPolicy {auth} footVers/>
      {:else if current==='reports'}<FootVersReports {auth} onDenied={deny}/>
      {:else if current==='content'}<AdminFanContentReview {auth} footVers/>
      {:else if stored && draft}
        {#if current==='overview'}
          {#if !busy}
            <AdminDashboardSummary title="Έλεγχοι και λειτουργίες"
              context={businesses?'Έως 200 σελίδες και 30 προβολές ανά σελίδα · μόνο όσα φορτώθηκαν':undefined}>
              <AdminStatTile icon="bag" label="Σελίδες προς έλεγχο" value={pendingPages} highlight={!!pendingPages}
                href="?section=business&status=pending" reload={false}/>
              <AdminStatTile icon="pin" label="Νέα αιτήματα προβολής" value={pendingCampaigns} highlight={!!pendingCampaigns}
                href="?section=campaigns&status=pending" reload={false}/>
              <AdminStatTile icon="scale" label="Παραστατικά προς έλεγχο" value={delivery?.invoices.size??null}
                highlight={!!delivery?.invoices.size} href="?section=campaigns&status=funding" reload={false}/>
              <AdminStatTile icon="more" label="Ενεργές λειτουργίες" href="?section=settings" reload={false}
                value={keys.filter(([key])=>stored?.[key]).length+' / '+keys.length}/>
            </AdminDashboardSummary>
          {/if}
          {#if commerceError}
            <p class="admin-error" role="alert">{commerceError}</p>
            <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void refreshCommerce()}>Νέα φόρτωση επιχειρήσεων</button>
          {/if}
          {#if delivery}
            <h2>Πληρωμένες προβολές</h2>
            <div class="cards">
              {#each delivery.groups as group}
                {@const target='?section=campaigns&kind='+group.kind}
                <section class="placements" aria-label={group.title}>
                  <a class="open-group" href={target}>
                    <b>{group.title}</b><PublicIcon name="arrow" size={18}/>
                  </a>
                  <small>{group.enabled?'Η λειτουργία είναι ανοικτή':'Η λειτουργία είναι κλειστή'}</small>
                  <div class="statuses">
                    {#if group.refresh}
                      <span>Ενεργές · —</span>
                      <a href={target+'&status=refresh'}>Για ανανέωση · {group.refresh}</a>
                    {:else}
                      <a href={target+'&status=active'}>Ενεργές · {group.active}</a>
                    {/if}
                    <a href={target+'&status=paused'}>Σε παύση · {group.paused}</a>
                    <a href={target+'&status=expired'}>Έληξαν · {group.expired}</a>
                    {#if group.kind==='ad'}
                      <a href={target+'&status=exhausted'}>Στο όριο · {group.exhausted}</a>
                      <a href={target+'&status=unfunded'}>Χωρίς υπόλοιπο · {group.unfunded}</a>
                    {/if}
                  </div>
                </section>
              {/each}
            </div>
            <div class="tasks"><a href="?section=advertising"><PublicIcon name="scale" size={19}/>Τιμή ανά εμφάνιση και αιτήματα πίστωσης διαφημίσεων</a></div>
          {/if}
          <h2>Κοινότητα</h2>
          <div class="tasks">
            <a href="?section=pages"><PublicIcon name="shield" size={19}/>Κοινοποίηση αγώνα από τις επίσημες σελίδες</a>
            <a href="?section=members">Προφίλ και δυνατότητα επικοινωνίας</a>
            <a href="?section=content">Έλεγχος αναρτήσεων και σχολίων</a>
            <a href="?section=reports">Αναφορές φιλάθλων</a>
            <a href="?section=safety">Λέξεις, φράσεις και φίλτρα</a>
            {#if $auth.session?.user.role==='super_admin'}
              <a href="/admin/users">Ανάθεση ρόλου διαχειριστή FootVers</a>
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
            <button class="admin-primary" disabled={busy||!dirty||(draft.meetups&&!draft.paid_listings)} onclick={()=>void save()}>Αποθήκευση ρυθμίσεων</button>
          </footer>
        {:else if businesses && delivery}
          {#key current}<FootVersCampaigns {businesses} {delivery} {busy} {review} {paymentStatus} {paidUntil} bind:kind bind:filter
            clubId={params.query.organization_id} refresh={refreshCommerce} campaignsOnly={current==='campaigns'}/>{/key}
        {:else if commerceError}<p class="admin-error" role="alert">{commerceError}</p>{/if}
      {/if}
    </div>
  {/if}
</section>

<style>
  .fv-console{display:grid;grid-template-columns:var(--admin-nav-width) minmax(0,1fr);grid-template-rows:auto 1fr;
    column-gap:var(--admin-gutter);min-height:100dvh;color:var(--admin-text);padding-inline:var(--admin-gutter)}
  .mast,.heading,.account,.brand,footer,.tasks a,label{display:flex;align-items:center;gap:1rem}
  .mast,.heading,.account{justify-content:space-between;flex-wrap:wrap}
  .mast{grid-column:1/-1;padding-block:1rem;border-bottom:1px solid var(--admin-line)}
  .brand strong{display:block;font:800 clamp(1.9rem,4vw,2.4rem)/1 var(--admin-display);color:var(--admin-text)}
  .brand small{font-size:.875rem;display:block;font-weight:600}
  a{color:inherit;text-decoration:none}
  .mast b,.tasks a:hover{color:var(--admin-gold)}
  .account a{display:flex;align-items:center;min-height:44px}
  .account a:hover{text-decoration:underline}
  .heading{margin-block-end:1.3rem}
  .heading h1{
    flex:1 1 auto;min-inline-size:0;max-inline-size:100%;margin:0;
    font:800 clamp(1.75rem,4vw,2.5rem)/1.1 var(--admin-display);
    padding-block:.125em;padding-inline-end:.15em;overflow-wrap:anywhere;letter-spacing:normal
  }
  .workspace{min-width:0;padding-block:var(--admin-gutter) 3rem}
  nav{align-self:start;display:grid;gap:.25rem;padding-block:var(--admin-gutter);position:sticky;top:0;max-height:100dvh;overflow:auto}
  nav a{display:flex;align-items:center;gap:.65rem;min-height:44px;padding:.7rem;font-weight:650;font-size:.95rem;
    color:var(--admin-muted);border-inline-start:3px solid transparent;border-radius:var(--admin-radius)}
  nav a :global(svg){flex:none}
  nav a[aria-current],nav a:hover{color:var(--admin-gold);background:var(--admin-tint)}
  nav a[aria-current]{border-color:currentColor}
  nav a:focus-visible {outline-offset:-3px}
  .fv-console>.admin-error{grid-column:1/-1;align-self:start}
  footer small+button{margin-left:auto}
  .cards,.switches{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,14rem),1fr));gap:.8rem}
  .placements,label{padding:1rem;background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius)}
  .open-group,.statuses a,.statuses span{display:flex;align-items:center;gap:8px;min-height:44px}
  .open-group{justify-content:space-between;color:var(--admin-accent);font:700 1.125rem var(--admin-display)}
  .statuses{display:flex;flex-wrap:wrap;gap:6px;margin-top:12px}
  .statuses a,.statuses span{background:var(--admin-soft);padding:6px 10px;font-size:.875rem;border-radius:var(--admin-radius);font-variant-numeric:tabular-nums}
  .statuses span{color:var(--admin-muted)}
  .placements a:hover,.placements a:focus-visible{color:var(--admin-accent);text-decoration:underline}
  .placements a:focus-visible{outline:2px solid var(--admin-accent);outline-offset:2px}
  .tasks a:hover{border-color:var(--admin-gold)}
  small{color:var(--admin-muted);font-size:.875rem}
  .cards~h2{margin-top:1.75rem}
  .tasks a{padding:1rem 0;border-block-end:1px solid var(--admin-line)}
  .switches{grid-template-columns:repeat(auto-fit,minmax(min(100%,25rem),1fr))}
  label{justify-content:space-between;cursor:pointer} label small{display:block;margin-top:.35rem;line-height:1.45}
  label input{flex:0 0 2.8rem;appearance:none;min-height:0;width:2.8rem;height:1.6rem;border-radius:2rem;cursor:pointer;padding:3px;background:var(--admin-border)}
  label input:before{content:'';display:block;width:1.2rem;height:1.2rem;background:var(--admin-rail);border-radius:100%}
  label input:checked{background:var(--admin-gold)} label input:checked:before{transform:translateX(1.2rem)}
  footer{position:sticky;bottom:0;padding:1rem 0;background:var(--admin-canvas);flex-wrap:wrap}
  @media(max-width:850px){
    .fv-console{display:block}
    nav{display:flex;position:static;overflow-x:auto;gap:.5rem;padding-block:.65rem;border-bottom:1px solid var(--admin-line)}
    nav a{flex:none;white-space:nowrap;border-inline-start:0}
    nav a[aria-current]{box-shadow:inset 0 -2px var(--admin-gold)}
  }
  @media(max-width:500px){.account{width:100%;gap:.5rem}.mast,footer{gap:.5rem}.mast img{width:42px;height:42px}footer small{width:100%}}
</style>
