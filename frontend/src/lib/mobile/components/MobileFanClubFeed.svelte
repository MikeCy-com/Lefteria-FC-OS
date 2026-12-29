<script module lang="ts">
  // Used only by client effects. Returning from the arena remounts this
  // component, but must not reuse the original page's expired deadline.
  let firstFeedRead = true;
</script>

<script lang="ts">
  import '../feed-stage.css';
  import {guestMix} from '../fan-social-feed.ts';
  import {freshMix,type MixSession} from '../fan-feed-mix.ts';
  import {feedStage} from '../feed-stage.ts';
  import MobileFeedFixture from './MobileFeedFixture.svelte';
  import MobileFeedPublication from './MobileFeedPublication.svelte';
  import {readingInterrupted,watchActiveView} from '../../active-view';
  import { onMount, tick, untrack } from 'svelte';
  import { page } from '$app/state';
  import { greekDate } from '../../public/content.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import type { MobileAuthController } from '../controller.ts';
  import MobilePolls from './MobilePolls.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobileClubPreview from './MobileClubPreview.svelte';
  import { guestLoginHref, type FanMemberChannel } from '../guest-navigation.ts';
  import { publicAppHref } from '../navigation.ts';
  import type { ClubHomePreview } from '../club-home.ts';
  import { FAN_PUBLICATION_LABELS, publicationKey, sponsorWebsiteLabel, publicProductFacts, type FanPublication, type FanPublicationKind, type FanPublishingFeed } from '../fan-club-publications.ts';

  import MobileReelVideo from './MobileReelVideo.svelte';
  import type {FanReel} from '../fan-reels.ts';
  let latestReel=$state<FanReel|null>(null);
  let { headingId, preview, controller, guest = false }: {
    headingId: string; preview: ClubHomePreview | null; controller?: MobileAuthController; guest?: boolean
  } = $props();
  let feed = $state<FanPublishingFeed | null>(null);
  let failed = $state(false);
  let loading = $state(true);
  let limit = $state(8);
  let discovery=$state<MixSession>({seed:0,policy:null});
  let locked=$state<string[]>([]);
  let query = $state('');
  const upcoming = $derived([preview?.next, preview?.scheduled].filter(item => item !== undefined)
    .filter((match,index,list)=>list.findIndex(other=>other.slug===match.slug&&other.date===match.date)===index));
  function revealNearBottom(event: Event) {
    if(loading||failed||loadedRoute!==routeKey)return;
    const view = event.currentTarget;
    if (view instanceof HTMLElement && view.scrollTop+view.clientHeight>=view.scrollHeight-120 && limit<listSize)
      limit+=8;
  }
  let pending: AbortController | null = null;
  let pendingKey:string|null=null;
  let pageSuspended=false;
  const filters = Object.entries(FAN_PUBLICATION_LABELS) as [FanPublicationKind,string][];
  const filter = $derived(filters.find(([kind]) => kind === page.url.searchParams.get('channel'))?.[0] ?? null);
  const selectedKey = $derived(page.url.searchParams.get('publication'));
  const routeKey = $derived(page.url.pathname+page.url.search);
  let loadedRoute=$state<string|null>(null);
  let feedViewport=$state<HTMLElement>();
  type ReturnAnchor={origin:string;detail:string;key:string;guest:boolean;controller:MobileAuthController|undefined;limit:number;offset:number;entered:boolean};
  let returnAnchor:ReturnAnchor|null=null;
  let latestRead:AbortController|null=null;
  const sponsorKey=$derived(isSponsorKey(selectedKey));
  let loadedKey=$state<string|null>(null);
  const selected = $derived(!loading&&!failed&&loadedKey===selectedKey&&loadedRoute===routeKey?
    feed?.items.find(item => publicationKey(item) === selectedKey):undefined);
  const productFacts=$derived(selected?.kind==='product'?
    publicProductFacts(selected.priceEur,selected.inStock,selected.sizes):null);
  const euro=new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'});
  const stage = $derived(guest && !filter && !selectedKey);
  const guestHome = $derived(stage && page.data.isFootVers === true);
  const guestCards=$derived(stage?guestMix({publications:feed?.items??[],preview:preview??null},discovery,locked):[]);
  const filtered = $derived((feed?.items ?? []).filter(item => filter ? item.kind === filter : !guest || item.kind!=='sponsor'));
  const listSize=$derived(stage?guestCards.length:filtered.length);

  function memberHref(channel: FanMemberChannel) {
    return guest ? guestLoginHref('home', channel) : '/app?' + new URLSearchParams({ tab: 'home', channel });
  }
  function feedHref(channel: FanPublicationKind | null, publication?: string) {
    const params = new URLSearchParams({ tab:'home' });
    if (channel) params.set('channel', channel);
    if (publication) params.set('publication', publication);
    return '/app?' + params;
  }
  function detailHref(item: FanPublication) {
    return item.kind === 'story'||item.kind === 'announcement' ? publicAppHref('news', { article:item.articleSlug ?? item.id, organization_id:item.owner })
      : feedHref(filter, publicationKey(item));
  }
  // Store only navigation geometry and the exact public key, never publication data.
  function scrollHost(view:HTMLElement):HTMLElement {
    for(let node:HTMLElement|null=view;node;node=node.parentElement){
      if(/^(auto|scroll)$/.test(getComputedStyle(node).overflowY)&&node.clientHeight>0)return node;
    }
    return (document.scrollingElement as HTMLElement|null) ?? document.documentElement;
  }
  function hostTop(host:HTMLElement) {
    return host===document.scrollingElement?0:host.getBoundingClientRect().top+host.clientTop;
  }
  function rememberReturn(event:MouseEvent,item:FanPublication) {
    if(event.defaultPrevented||event.button!==0||event.ctrlKey||event.metaKey||event.altKey||event.shiftKey)return;
    returnAnchor=null;
    if(!filter||!['sponsor','product'].includes(item.kind)||loading||failed||feed?.partial!==false||loadedRoute!==routeKey||!feedViewport)return;
    const link=event.currentTarget;
    if(!(link instanceof HTMLAnchorElement))return;
    const card=link.closest<HTMLElement>('.publication');if(!card)return;
    const host=scrollHost(feedViewport);
    returnAnchor={origin:routeKey,detail:detailHref(item),key:publicationKey(item),guest,controller,limit,offset:card.getBoundingClientRect().top-hostTop(host),entered:false};
  }
  function routeAnchor():ReturnAnchor|null {
    const anchor=returnAnchor;if(!anchor)return null;
    if(anchor.guest!==guest||anchor.controller!==controller){returnAnchor=null;return null;}
    if(!anchor.entered&&routeKey===anchor.detail&&selectedKey===anchor.key){anchor.entered=true;return null;}
    if(anchor.entered&&routeKey===anchor.origin&&!selectedKey){returnAnchor=null;return anchor;}
    returnAnchor=null;return null;
  }
  async function restoreReturn(anchor:ReturnAnchor,request:AbortController,valid:boolean) {
    await tick();
    if(request.signal.aborted||latestRead!==request||routeKey!==anchor.origin||selectedKey||anchor.guest!==guest||anchor.controller!==controller||!feedViewport)return;
    const host=scrollHost(feedViewport);
    const cards=Array.from(feedViewport.querySelectorAll<HTMLElement>('[data-publication-key]')).filter(card=>card.dataset.publicationKey===anchor.key);
    if(!valid||cards.length!==1){host.scrollTop=0;return;}
    const card=cards[0];
    const offset=Math.max(-card.offsetHeight,Math.min(host.clientHeight,anchor.offset));
    host.scrollTop=Math.max(0,Math.min(host.scrollHeight-host.clientHeight,host.scrollTop+card.getBoundingClientRect().top-hostTop(host)-offset));
  }
  const ownerName = (item: FanPublication) => item.owner === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία';

  function isSponsorKey(key:string|null) {
    return !!key&&/^sponsor:(?:lefteria_fc|lefteria_fc_academy):.+$/.test(key);
  }
  function invalidateSponsor() {
    if(!isSponsorKey(selectedKey))return;
    pending?.abort();pending=null;pendingKey=null;
    loadedKey=null;loading=true;failed=false;
  }
  function resumeSponsor() {
    if(!isSponsorKey(selectedKey)||pageSuspended||document.visibilityState!=='visible'||navigator.onLine===false)return;
    if(pending&&pendingKey===selectedKey)return;
    void loadFeed();
  }
  // Keep the first visible card in place when new releases precede it.
  // Never scroll a reader away from the top or jump to a withdrawn card.
  function visibleCard(){
    if(!feedViewport || selectedKey)return null;
    const host=scrollHost(feedViewport);
    if(host.scrollTop<1)return null;
    const top=hostTop(host);
    const card=Array.from(feedViewport.querySelectorAll<HTMLElement>('[data-publication-key]')).find(el=>{
      const rect=el.getBoundingClientRect();
      return rect.bottom>top && rect.top<top+host.clientHeight;
    });
    if(!card)return null;
    return {host,card,offset:card.getBoundingClientRect().top-top};
  }
  async function readPublications(signal: AbortSignal): Promise<FanPublishingFeed> {
    const result = await fetch('/app/fan-feed.json', { credentials:'omit', cache:'no-store', signal });
    if (!result.ok) throw new Error('Publications unavailable');
    return result.json();
  }
  async function readGuestHome(signal: AbortSignal, initial: boolean) {
    const navigation = initial && performance.getEntriesByType('navigation')[0];
    const launch = initial && (!navigation || navigation.name.split('#')[0] === location.href.split('#')[0]);
    const deadline = (launch ? 0 : performance.now()) + 5_000;
    const remaining = deadline - performance.now();
    if (signal.aborted || remaining <= 0) throw new Error('Guest feed unavailable');
    // Keep ownership of the request on timeout so loadFeed can end loading
    // and offer recovery. Bound the body too, even if cancellation is ignored.
    const transport = new AbortController();
    const cancel = () => transport.abort();
    signal.addEventListener('abort', cancel, { once:true });
    const timer = setTimeout(cancel, remaining);
    try {
      const data = await Promise.race([
        readPublications(transport.signal),
        new Promise<never>((_, reject) => transport.signal.addEventListener('abort',
          () => reject(new Error('Guest feed cancelled')), { once:true }))
      ]);
      if (performance.now() >= deadline) throw new Error('Guest feed elapsed');
      return data;
    } finally {
      clearTimeout(timer);
      signal.removeEventListener('abort', cancel);
    }
  }
  async function loadFeed(anchor:ReturnAnchor|null=null,passive?:AbortSignal) {
    pending?.abort();
    const requestedKey=selectedKey,requestedRoute=routeKey,requestedGuest=guest,requestedController=controller;
    const isCurrent=()=>!request.signal.aborted&&!passive?.aborted&&pending===request&&requestedKey===selectedKey&&requestedRoute===routeKey&&requestedGuest===guest&&requestedController===controller;
    if(isSponsorKey(requestedKey)&&(pageSuspended||document.visibilityState!=='visible'||navigator.onLine===false)){
      invalidateSponsor();
      if(navigator.onLine===false){loading=false;failed=true;}
      return;
    }
    const request = new AbortController();
    pending = request;latestRead=request;pendingKey=requestedKey;
    if(!passive){loading = true;failed = false;}
    let restore=false;
    const signal=passive?AbortSignal.any([passive,request.signal]):request.signal;
    try {
      const initial = firstFeedRead;
      firstFeedRead = false;
      const data = guestHome && !passive ? await readGuestHome(signal, initial) : await readPublications(signal);
      if (isCurrent()) {
        if(!Array.isArray(data.items)||new Set(data.items.map(publicationKey)).size!==data.items.length)throw new Error('Ambiguous publications');
        if(anchor){
          const items=data.items.filter(item=>item.kind===filter);
          const index=items.findIndex(item=>publicationKey(item)===anchor.key);
          restore=data.partial===false&&index>=0;
          limit=restore?Math.min(items.length,Math.max(8,anchor.limit,index+1)):8;
        }
        if(passive && (readingInterrupted()||document.hidden||pageSuspended))return;
        const pin=passive ? visibleCard() : null;
        if(stage){
          locked=passive?guestCards.slice(0,limit).map(card=>card.key):[];
          discovery=passive?{seed:discovery.seed,policy:data.mix??null}:freshMix(data.mix??null);
          if(!passive){limit=8;if(feedViewport)feedViewport.scrollTop=0;}
        }
        if(pin&&!stage){
          const index=data.items.filter(row=>!filter||row.kind===filter)
            .findIndex(item=>publicationKey(item)===pin.card.dataset.publicationKey);
          if(index>=limit)limit=index+1;
        }
        failed=false;
        feed=data;loadedKey=requestedKey;loadedRoute=requestedRoute;
        if(pin){
          await tick();
          if(isCurrent() && pin.card.isConnected && pin.host.isConnected)
            pin.host.scrollTop+=pin.card.getBoundingClientRect().top-hostTop(pin.host)-pin.offset;
        }
      }
    } catch {
      if (isCurrent()){failed=true;if(anchor)limit=8;}
    } finally {
      if (pending===request){
        const current=isCurrent();pending=null;pendingKey=null;
        if(current){loading=false;if(anchor)void restoreReturn(anchor,request,restore);}
      }
    }
  }
  // A new exact publication key always gets its own fresh public read.
  $effect(()=>{
    void routeKey;void guest;void controller;
    untrack(()=>{
      const anchor=routeAnchor();
      if(!selectedKey&&!anchor)limit=8;
      void loadFeed(anchor);
    });
  });
  onMount(() => {
    let active=true;
    const stop=watchActiveView(async signal=>{
      // The unfiltered signed-in stream contains live ballots. Leave these,
      // media playback and navigation requests to their own lifecycle.
      if(pending||pageSuspended||loading||(!guest&&!filter&&!selectedKey))return;
      await loadFeed(null,signal);
    },true);
    if(!guest)void controller?.getFanReels().then(page=>{if(active)latestReel=page.items[0]??null;}).catch(()=>{});
    const visibility=()=>{if(document.visibilityState==='visible')resumeSponsor();else invalidateSponsor();};
    const pagehide=()=>{pageSuspended=true;invalidateSponsor();};
    const pageshow=(event:PageTransitionEvent)=>{const resumed=pageSuspended||event.persisted;pageSuspended=false;if(resumed)resumeSponsor();};
    const offline=()=>{if(isSponsorKey(selectedKey)){invalidateSponsor();loading=false;failed=true;}};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',pagehide);window.addEventListener('pageshow',pageshow);
    window.addEventListener('online',resumeSponsor);window.addEventListener('offline',offline);
    return () => {
      active=false;stop();pending?.abort();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',pagehide);window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('online',resumeSponsor);window.removeEventListener('offline',offline);
    };
  });
</script>

{#snippet arenaEntry()}
  {#if guestHome}
    <a class="arena-link" href="/app?view=arena">Μπες στο στάδιο 3D <MobileIcon name="arrow" size={18}/></a>
  {/if}
{/snippet}

{#snippet feedPolls()}
  {#if controller && !filter}
    <MobilePolls {controller} inFeed organization="lefteria_fc" title="Ψηφοφορίες συλλόγου"/>
    <MobilePolls {controller} inFeed organization="lefteria_fc_academy" title="Ψηφοφορίες Ακαδημίας"/>
  {/if}
{/snippet}

<div class="fan-feed" class:guest data-testid="mobile-club-preview">
  {#if selectedKey}
    <a class="back" href={feedHref(filter)}><MobileIcon name="back" size={18}/> Πίσω στη ροή</a>
    {#if selected}
      <article class="publication-detail" data-testid="fan-publication-detail">
        <p class="byline">{ownerName(selected)} · {FAN_PUBLICATION_LABELS[selected.kind]}</p>
        <h1 id={headingId}>{selected.title}</h1>
        {#if selected.image}<div class="detail-media"><PublicImage src={selected.image} alt={selected.title} eager/></div>{/if}
        {#if selected.date}<time datetime={selected.date}>{greekDate(selected.date)}</time>{/if}
        {#if selected.summary}<p class="body">{selected.summary}</p>{/if}
        {#if selected.kind==='product'&&productFacts}
          <dl class="product-facts" data-testid="fan-product-facts">
            <div><dt>Τιμή καταλόγου</dt><dd data-testid="fan-product-price">{productFacts.priceEur===undefined?'Μη διαθέσιμη':euro.format(productFacts.priceEur)}</dd></div>
            <div><dt>Διαθεσιμότητα</dt><dd data-testid="fan-product-stock">{productFacts.inStock===true?'Διαθέσιμο':productFacts.inStock===false?'Εξαντλήθηκε':'Μη επιβεβαιωμένη'}</dd></div>
            <div><dt>Μεγέθη</dt><dd data-testid="fan-product-sizes">{productFacts.sizes.length?productFacts.sizes.join(' · '):'Δεν έχουν καταχωριστεί'}</dd></div>
          </dl>
          <p class="product-note">Τα στοιχεία προέρχονται από τον δημοσιευμένο κατάλογο. Δεν αποτελούν κράτηση προϊόντος.</p>
          <button type="button" class="action" onclick={()=>void loadFeed()} data-testid="fan-product-refresh">Ανανέωση στοιχείων</button>
          <a class="action" href={publicAppHref('shop',{catalog:'merchandise',organization_id:selected.owner})}>Επίσημο κατάστημα <MobileIcon name="arrow" size={17}/></a>
        {/if}
        {#if selected.kind==='sponsor'}<button type="button" class="action" onclick={()=>void loadFeed()} data-testid="fan-sponsor-refresh">Ανανέωση στοιχείων</button>{/if}
        {#if selected.website}<div class="sponsor-website" data-testid="fan-sponsor-website-in-app"><strong>Ιστότοπος χορηγού</strong><span>{sponsorWebsiteLabel(selected.website)}</span><small>Οι εξωτερικοί ιστότοποι δεν ανοίγουν μέσα από την εφαρμογή.</small></div>{/if}
      </article>
    {:else}
      <h1 id={headingId}>Δημοσίευση</h1>
      {#if loading||(!failed&&loadedKey!==selectedKey)}<p role="status">Φόρτωση δημοσίευσης…</p>
      {:else if failed || feed?.partial}<p role="status">Η δημοσίευση δεν είναι διαθέσιμη αυτή τη στιγμή.</p><button onclick={() => void loadFeed()}>Δοκίμασε ξανά</button>
      {:else}<p>Η δημοσίευση δεν βρέθηκε.</p>{#if sponsorKey}<button type="button" class="action" onclick={()=>void loadFeed()} data-testid="fan-sponsor-refresh">Ανανέωση στοιχείων</button>{/if}{/if}
    {/if}
  {:else}
    <div class="feed-window" class:immersive={stage}>
    {#if !guest}
      <form class="fan-search" action="/app" method="get" role="search">
        <input type="hidden" name="tab" value="home"/><input type="hidden" name="channel" value="members"/><input type="hidden" name="view" value="discover"/>
        <label><MobileIcon name="search" size={16}/><input name="q" type="search" bind:value={query}
          aria-label="Αναζήτηση φιλάθλων" placeholder="Βρες φίλαθλο" maxlength="30" required/></label>
        <button type="submit" disabled={query.trim().length<2}>Αναζήτηση</button>
        <a href="/app?tab=home&channel=members&view=following" aria-label="Επαφές για μηνύματα"><MobileIcon name="messages" size={18}/></a>
      </form>
    {/if}
    <div class="feed-tools">
      <details class="feed-sections">
        <summary><MobileIcon name="grid" size={17}/>Ενότητες κερκίδας<MobileIcon name="chevron" size={16}/></summary>
        <nav class="channels" aria-label="Δημοσιεύσεις συλλόγου">
          {#if !guest}
            <a href={memberHref('members')}>Κερκίδα</a>
            <a href={memberHref('mine')}>Οι αναρτήσεις μου</a>
          {/if}
          <a href={feedHref(null)} aria-current={!filter?'page':undefined} onclick={() => {returnAnchor=null;limit=8;}}>Όλα</a>
          {#each filters as [kind,label] (kind)}
            <a href={feedHref(kind)} aria-current={filter===kind?'page':undefined} onclick={() => {returnAnchor=null;limit=8;}}>{label}</a>
          {/each}
        </nav>
      </details>
      {#if guest}
        <a class="guest-login" href={guestLoginHref('home')} data-testid="guest-login">Σύνδεση ή εγγραφή</a>
      {/if}
      <button type="button" disabled={loading} aria-label="Ανανέωση ροής" onclick={()=>void loadFeed()}><MobileIcon name="refresh" size={18}/></button>
    </div>
    <header class="feed-heading">
        {#if stage}
          <h1 id={headingId}>Feed</h1>
          <a class="all-reels" href={publicAppHref('team')}>Παίκτες <MobileIcon name="users" size={18}/></a>
        {:else}
          <a class="all-reels" href={memberHref('reels')}>Βίντεο συλλόγου <MobileIcon name="arrow" size={16}/></a>
          <h1 id={headingId}>{filter ? FAN_PUBLICATION_LABELS[filter] : 'Για εσένα'}</h1>
        {/if}
    </header>
    <!-- svelte-ignore a11y_no_noninteractive_tabindex (Scrollable feed supports keyboard paging.) -->
    <section class="feed-viewport" class:club-stage={stage} use:feedStage={stage} tabindex="0" bind:this={feedViewport} aria-label="Δημοσιεύσεις συλλόγου" onscroll={revealNearBottom}>
      {#if !guest && !filter && latestReel}
        <article class="publication reel-teaser" data-testid="fan-reel-preview">
          {#if latestReel.provider==='direct'}<div class="teaser-media"><MobileReelVideo src={latestReel.media_url} title={latestReel.title}/></div>{/if}
          <a href={'/app?tab=home&channel=reels&reel='+encodeURIComponent(latestReel.id)}><span>Βίντεο συλλόγου</span><strong>{latestReel.title}</strong>
            <span>Προβολή βίντεο <MobileIcon name="arrow" size={20}/></span></a>
        </article>
      {/if}
      {#if !filter && !stage && !(guest && failed)}
        {#each upcoming as match}
          <MobileFeedFixture {match} member={!guest&&!!controller}/>
        {/each}
      {/if}
      {#if loading||(!failed&&loadedRoute!==routeKey)}<p role="status">Φόρτωση δημοσιεύσεων…</p>
      {:else if failed}
        <p role="status">Οι δημοσιεύσεις δεν είναι διαθέσιμες αυτή τη στιγμή.</p>
        {@render arenaEntry()}
        <button onclick={() => void loadFeed()}>Δοκίμασε ξανά</button>
        {#if guest && preview && !filter}<MobileClubPreview {preview}/>{/if}
      {:else}
        {#if feed?.partial}<p role="status">Ορισμένες δημοσιεύσεις δεν είναι διαθέσιμες αυτή τη στιγμή.</p><button onclick={() => void loadFeed()} disabled={loading}>Ανανέωση</button>{/if}
        {#if stage}
          {#each guestCards.slice(0,limit) as card,index (card.key)}
            {#if card.kind==='publication'}
              <MobileFeedPublication item={card.publication} href={detailHref(card.publication)} eager={index===0}/>
            {:else}
              <MobileFeedFixture match={card.match} member={false}/>
            {/if}
          {:else}
            {#if !feed?.partial}<p role="status">Δεν υπάρχουν ακόμη δημόσιες αναρτήσεις.</p>{/if}
            {@render arenaEntry()}
          {/each}
        {:else}
        <div class="stream">
          {#each filtered.slice(0,limit) as item,index (publicationKey(item))}
            <article class="publication" class:illustrated={!!item.image} data-kind={item.kind} data-publication-key={publicationKey(item)}>
              <a href={detailHref(item)} data-testid="fan-publication-link" onclick={(event)=>rememberReturn(event,item)}>
                {#if item.image}
                  <div class="frame"><PublicImage src={item.image} alt="" eager={index===0}/></div>
                {:else}
                  <div class="club-art" aria-hidden="true">
                    <img src="/club/logo512.png" alt="" width="96" height="96" loading={index===0 ? 'eager' : 'lazy'} />
                  </div>
                {/if}
                <div class="caption"><div>
                  <p class="byline"><span>{FAN_PUBLICATION_LABELS[item.kind]}</span><span>{ownerName(item)}</span></p>
                  <h2>{item.title}</h2>
                  {#if item.summary}<p class="excerpt">{item.summary}</p>{/if}
                  {#if item.date}<time datetime={item.date}>{greekDate(item.date)}</time>{/if}
                </div><MobileIcon name="arrow" size={21}/></div>
              </a>
            </article>
            {#if index===1}{@render feedPolls()}{/if}
          {:else}{#if !feed?.partial}<div class="empty-feed"><span><MobileIcon name="users" size={22}/></span>
            <h2>{filter ? 'Δεν υπάρχουν δημοσιεύσεις σε αυτή την ενότητα.' : 'Η ποδοσφαιρική ροή ξεκινά εδώ'}</h2>
            {#if !filter}<p>Οι δημόσιες αναρτήσεις θα εμφανιστούν εδώ μόλις τις μοιραστεί ο σύλλογος.</p>{/if}</div>{/if}{/each}
        </div>
        {/if}
        {#if filtered.length<2}{@render feedPolls()}{/if}
        {#if listSize>limit}<button class="more" onclick={() => limit+=8}>Εμφάνιση επόμενων δημοσιεύσεων</button>{/if}
        {#if filter==='story'}<a class="action" href={publicAppHref('news')}>Αρχείο ειδήσεων <MobileIcon name="arrow" size={17}/></a>{/if}
      {/if}
    </section>
    </div>
    {#if !filter && preview?.socials?.length}
      <nav class="social-links" aria-label="Κοινωνικά δίκτυα του συλλόγου">
        {#each preview.socials as group}
          <div><strong>{group.label}</strong>
            {#each group.links as link}<span class="social-platform">{link.platform}</span>{/each}
          </div>
        {/each}
        <p class="social-notice" role="status">Οι εξωτερικοί λογαριασμοί δεν ανοίγουν εκτός της εφαρμογής.</p>
      </nav>
    {/if}
  {/if}
</div>

<style>
  .feed-window { display:contents; }
  .arena-link { display:flex; align-items:center; justify-content:center; gap:8px; min-height:44px;
    border-radius:var(--lf-radius); background:var(--lf-accent); color:var(--lf-on-accent); font:700 1rem var(--lf-heading); }
  .arena-link:focus-visible { outline:2px solid var(--lf-on-accent); outline-offset:-4px; }
  .guest .feed-tools { grid-template-columns:minmax(0,1fr) auto auto;align-items:center; }
  .guest-login { display:inline-flex;align-items:center;min-height:44px;padding-inline:6px;color:var(--lf-accent);font-weight:600; }
  .all-reels {display:inline-flex;align-items:center;gap:5px;min-height:44px;color:var(--lf-accent);font:600 1rem var(--lf-heading);}
  .publication.reel-teaser{display:grid;grid-template-rows:auto auto;align-content:end;}
  .teaser-media{height:clamp(160px,32dvh,350px);}
  .publication.reel-teaser a {display:grid;align-content:end;gap:12px;padding:24px;background:#141414;border-top:2px solid var(--lf-accent);color:var(--lf-text);}
  .reel-teaser strong {font:700 2rem/1 var(--lf-heading);}

  .social-links div {display:flex;align-items:center;gap:12px;flex-wrap:wrap;font-size:.9rem}
  .social-links .social-platform {color:var(--lf-accent);text-transform:capitalize;padding-block:12px}
  .social-links .social-notice {flex-basis:100%;margin:4px 0;color:var(--lf-muted);font-size:12px}
  .sponsor-website {display:grid;gap:4px;padding:12px 0;color:var(--lf-muted);font-size:12px}
  .sponsor-website strong {color:var(--lf-text)}
  .fan-feed { grid-column:1/-1; width:min(100%,48rem); min-width:0; justify-self:center; color:var(--lf-text); }
  .fan-search, .fan-search label, .fan-search a, .feed-tools button { display:flex; align-items:center; gap:8px; }
  .fan-search { padding:8px 0; }
  .fan-search label { flex:1; min-width:0; padding:0 8px; border:1px solid #ffffff1a; border-radius:var(--lf-radius); color:var(--lf-muted); }
  .fan-search input[type='search'] { min-width:0; width:100%; min-height:44px; padding:6px 0; border:0; color:var(--lf-text); background:none; font:400 13px var(--lf-body); }
  .fan-search a, .fan-search button, .feed-tools button { min-width:44px; min-height:44px; margin:0; justify-content:center; border:1px solid #ffffff1a; border-radius:var(--lf-radius); background:#121212; color:var(--lf-accent); }
  .fan-search a { text-decoration:none; }
  .fan-search button { padding:0 10px; color:var(--lf-text); font-size:12px; }
  .feed-tools { display:grid; grid-template-columns:minmax(0,1fr) auto; align-items:start; gap:8px; margin-top:8px; }
  .feed-tools button { background:transparent; color:var(--lf-text); }
  .feed-sections summary { display:flex; align-items:center; gap:8px; list-style:none; min-height:44px; }
  .feed-sections summary::-webkit-details-marker { display:none; }
  .feed-sections summary :global(svg:last-child) { transform:rotate(-90deg); }
  .feed-sections[open] summary :global(svg:last-child) { transform:none; }
  .feed-heading { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:6px; margin:14px 0 12px; border-bottom:1px solid var(--lf-line); }
  .feed-heading h1 { order:-1; border-inline-start:3px solid var(--lf-accent); padding-inline-start:10px; font:700 var(--lf-workspace-title)/1.2 var(--lf-heading); margin:0; }
  .empty-feed { display:grid; justify-items:center; align-content:center; min-height:190px; padding:24px; text-align:center; border:1px dashed #ffffff26; border-radius:var(--lf-radius); background:rgb(255 255 255 / 2%); }
  .empty-feed span { width:48px; height:48px; display:grid; place-items:center; margin-bottom:12px; border-radius:var(--lf-radius); background:color-mix(in srgb,var(--lf-accent) 8%,transparent); color:var(--lf-accent); }
  .empty-feed p { margin:8px 0 0; color:var(--lf-muted); font-size:14px; }
  .publication-detail { padding-top:8px; }
  .product-facts{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,130px),1fr));gap:10px;margin:16px 0}
  .product-facts>div{border:1px solid var(--lf-line);border-radius:8px;padding:12px;min-width:0}
  .product-facts dt,.product-note{font-size:12px;color:var(--lf-muted)}
  .product-facts dd{margin:6px 0 0;font-weight:700;overflow-wrap:anywhere}
  button.action{margin-right:12px;background:transparent;color:var(--lf-accent);border:1px solid var(--lf-line);border-radius:8px;padding:8px 12px;cursor:pointer}
  h1 { margin:0 0 12px; font:800 var(--lf-workspace-title)/1.2 var(--lf-heading); }
  .feed-sections { min-width:0; }
  .feed-sections summary { width:fit-content; color:var(--lf-accent); font:600 16px/1.2 var(--lf-heading); padding:6px 0; cursor:pointer; }
  .channels { display:flex; gap:4px; flex-wrap:wrap; min-width:0; padding-block:6px 10px; border-bottom:1px solid var(--lf-line); }
  a { color:inherit; text-decoration:none; }
  .channels a, .back, .action { display:inline-flex; align-items:center; gap:8px; min-height:44px; }
  .channels a { max-width:100%; padding:6px 12px; border:1px solid var(--lf-line); background:var(--lf-surface); color:var(--lf-text); font:600 16px/1.2 var(--lf-heading); }
  .channels a:hover { border-color:var(--lf-accent); }
  .channels a[aria-current] { background:var(--lf-accent); color:var(--lf-on-accent); }
  .feed-tools:has(details[open]) { grid-template-columns:minmax(0,1fr) auto; align-items:start; }
  .feed-tools:has(details[open]) details { grid-column:1/-1; grid-row:1; }
  .feed-tools:has(details[open]) button { grid-column:2; grid-row:1; }
  .feed-tools:has(details[open]) summary { max-width:calc(100% - 54px); }
  .caption { display:flex; align-items:center; justify-content:space-between; gap:16px; }
  time { color:var(--lf-muted); font-size:12px; }
  .stream { display:grid; gap:12px; margin-top:12px; }
  .publication { min-width:0; overflow:hidden; border:1px solid #262626; border-radius:var(--lf-radius); background:#121212; }
  .publication:focus-within { outline:2px solid var(--lf-accent); }
  .publication a { display:block; }
  .club-art { isolation:isolate; overflow:hidden; position:relative; display:grid; place-items:center; min-height:108px; background:
    linear-gradient(115deg,transparent 58%,#ffffff0d 58% 60%,transparent 60% 61%,#ffffff0d 61% 68%,transparent 68%),
    repeating-linear-gradient(115deg,transparent 0 18px,#ffffff08 18px 19px),
    radial-gradient(ellipse at center,var(--lf-elevated),var(--lf-bg)); }
  .club-art::before { content:''; position:absolute; inset:0; z-index:-1; background:radial-gradient(circle at center,transparent 0 56px,var(--lf-brand-edge) 57px,transparent 58px 81px,#ffffff20 82px,transparent 83px),linear-gradient(115deg, transparent 46%,#f6bb3817 46% 54%, transparent 54%); }
  .club-art img { object-fit:contain; }
  .publication .caption > div { min-width:0; }
  .publication h2 { font-size:clamp(20px,2vw,26px); }
  @media(min-width:840px) {
    .publication:has(.club-art) a { display:grid; grid-template-columns:160px minmax(0,1fr); align-items:stretch; }
    .club-art { min-height:144px; border-inline-end:2px solid var(--lf-accent); }
    .fan-search label { padding-inline:14px; }
    .fan-search button { font:600 16px/1.2 var(--lf-heading); padding-inline:20px; }
    .fan-search button:not(:disabled) { color:var(--lf-on-accent); background:var(--lf-accent); }
    .fan-search input[type='search'] { font-size:16px; }
    .publication:has(.club-art) .caption { padding:18px; }
  }
  .publication a:hover { background:#171717; }
  .publication .byline { display:flex; gap:8px; flex-wrap:wrap; margin:0 0 6px; font-size:13px; line-height:1.3; font-weight:700; color:var(--lf-muted); }
  .byline span:first-child { color:var(--lf-accent); letter-spacing:.13em; text-transform:uppercase; }
  .frame { width:100%; height:176px; overflow:hidden; background:#0a0a0a; }
  .frame :global(img), .detail-media :global(img) { display:block; width:100%; height:100%; object-fit:cover; }
  .publication[data-kind='photo'] .frame { height:clamp(250px,56svh,620px); }
  .publication[data-kind='photo'] .frame :global(img), .detail-media :global(img) { object-fit:contain; }
  .publication[data-kind='sponsor'] a { display:flex; align-items:center; gap:12px; padding:12px; }
  .publication[data-kind='sponsor'] .frame { flex:0 0 48px; width:48px; height:48px; padding:4px; border-radius:var(--lf-radius); background:white; }
  .publication[data-kind='sponsor'] .frame :global(img) { object-fit:contain; }
  .publication[data-kind='sponsor'] .caption { flex:1; padding:0; }
  .caption { padding:16px; }
  h2 { margin:0; font:700 16px/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .excerpt { display:-webkit-box; line-clamp:3; -webkit-line-clamp:3; -webkit-box-orient:vertical; overflow:hidden; overflow-wrap:anywhere; margin:8px 0; color:var(--lf-muted); font-size:15px; line-height:1.45; }
  .detail-media { margin:16px 0; max-height:72svh; }
  .detail-media :global(img) { max-height:72svh; width:auto; max-width:100%; margin:auto; }
  .body { white-space:pre-line; overflow-wrap:anywhere; line-height:1.55; }
  .more, button { margin:10px 0; min-height:44px; padding:8px 12px; border:1px solid var(--lf-line); background:var(--lf-surface); color:var(--lf-text); cursor:pointer; }
  .more { width:100%; }
  @media(max-width:839px) {
    .fan-feed { padding-inline:2px; }
    .fan-search { align-items:stretch; padding:0; }
    .fan-search input[type='search'] { font-size:16px; line-height:20px; }
    .fan-search input[type='search']::placeholder { color:var(--lf-muted); }
    .fan-search button { padding:0 12px; border:0; border-radius:var(--lf-radius); background:#ffffff1a; font-weight:600; line-height:16px; }
    .fan-search a { min-width:46px; border-radius:var(--lf-radius); background:transparent; }
    .feed-viewport {
      --slide-height:max(15rem,calc(100dvh - 19rem - env(safe-area-inset-top,0px) - env(safe-area-inset-bottom,0px)));
      block-size:var(--slide-height);margin-top:8px;overflow-y:auto;scroll-snap-type:y mandatory;scrollbar-width:thin;
      border-radius:var(--lf-radius);
    }
    @supports (height: 100cqh) {
      .feed-window {
        display:flex;
        flex-direction:column;
        /* Reserve space for fixed tabs. Search and filters share this height with the feed. */
        block-size:calc(100dvh - var(--app-bar) - 92px - env(safe-area-inset-top,0px) - env(safe-area-inset-bottom,0px));
        min-block-size:20rem;
      }
      .feed-viewport {
        container-type:size;
        flex:1 0 10rem;
        block-size:auto;
        --slide-height:100cqh;
      }
    }
    .publication,.more,.action { scroll-snap-align:start; }
    .publication { position:relative;isolation:isolate;min-block-size:var(--slide-height);border:1px solid var(--lf-line);border-radius:var(--lf-radius); }
    .publication a,.publication[data-kind='sponsor'] a { display:flex;flex-direction:column;align-items:stretch;justify-content:flex-end;
      min-block-size:var(--slide-height);padding:0; }
    .publication .frame,.publication[data-kind='photo'] .frame,.publication[data-kind='sponsor'] .frame {
      position:absolute;inset:0;z-index:-1;width:100%;height:100%;padding:0;border-radius:0;background:var(--lf-bg);
    }
    .publication.illustrated a:hover {background:transparent}
    .publication.illustrated:not([data-kind='sponsor']) .frame :global(img) { object-fit:cover; }
    .publication[data-kind='sponsor'] .frame { padding:16px 12% 34%;background:var(--lf-paper); }
    .publication .caption,.publication[data-kind='sponsor'] .caption {flex:none;position:relative;align-items:flex-end;padding:24px 18px; }
    .publication.illustrated .caption { background:linear-gradient(transparent,rgba(0,0,0,.9) 34%);padding-top:64px; }
    .club-art { flex:1; min-height:0; }
    .club-art::before { transform:scale(1.45); }
    .guest .feed-tools:not(:has(details[open])) summary { gap:4px; font-size:15px; }
    .club-art img { width:clamp(70px,17dvh,148px); height:auto; }
    .publication:not(.illustrated):has(.club-art) .caption { border-top:3px solid var(--lf-accent); background:var(--lf-surface); padding:18px; }
    .publication .byline {color:#e5e5e5}
    .publication h2 {font-size:clamp(22px,6vw,32px);line-height:1.07}
    .publication .excerpt {color:#e5e5e5}
    .publication .caption :global(svg) {flex:none}

    .feed-heading { margin:0; }
    .stream { margin-top:0; }
    .fan-search label { padding-inline:12px; border-radius:var(--lf-radius); background:rgb(0 0 0 / 35%); }
    .fan-search label :global(svg) { flex:none; }
    .fan-search button:not(:disabled) { background:var(--lf-accent); color:var(--lf-on-accent); }
    .empty-feed { padding:32px; min-height:0; }
    .empty-feed p { color:#a1a1aa; line-height:1.45; }
    .empty-feed span { border-radius:var(--lf-radius); background:color-mix(in srgb,var(--lf-accent) 10%,transparent); }
  }
  @media (prefers-reduced-motion:reduce) {
    .feed-viewport { scroll-snap-type:none; }
  }
  @media (prefers-reduced-motion:no-preference) {
    .caption :global(svg) { transition:transform 150ms ease; }
    .publication a:hover .caption :global(svg), .publication a:focus-visible .caption :global(svg) { transform:translateX(3px); }
  }
  .feed-window.immersive{display:block;min-block-size:0;block-size:auto}
  /* The immersive window is a block, so its viewport needs the measured
     stage height even when the non-immersive flex layout supports cqh. */
  .immersive .feed-viewport.club-stage{container-type:normal;margin-top:0;block-size:var(--slide-height)}
  .immersive .feed-heading{margin:0 0 8px;align-items:center}
  .immersive .feed-heading h1{font-size:var(--lf-workspace-title)}
  .fan-feed:has(.immersive){width:min(100%,39rem)}
</style>
