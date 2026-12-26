<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {reelEmbedUrl,reelUuid,type FanReel} from '../fan-reels.ts';
  import MobileReelVideo from './MobileReelVideo.svelte';
  import MobileReelComments from './MobileReelComments.svelte';
  let {controller,selectedId=null}:{controller:MobileAuthController;selectedId?:string|null}=$props();
  let slides=$state<HTMLDivElement>(), rows=$state<FanReel[]>([]), active=$state(0), next=$state<number|null>(null);
  let comments=$state<string|null>(null), loading=$state(true), liking=$state<string|null>(null), error=$state('');
  let reduced=$state(true), playingProvider=$state<string|null>(null), unavailable=$state(false);
  let revision = 0, mounted = false;
  let retryPage: 'current' | 'next' | 'advance' = 'current';
  const labels={youtube:'YouTube',tiktok:'TikTok',instagram:'Instagram',facebook:'Facebook',direct:'Λευτεριά FC'};

  function responseStatus(cause: unknown) {
    return cause && typeof cause === 'object' && 'status' in cause ? cause.status : undefined;
  }

  function clearViewer() {
    revision++;
    playingProvider = null;
    comments = null;
    liking = null;
    rows = [];
    active = 0;
    next = null;
    unavailable = false;
    loading = false;
    error = '';
    retryPage = 'current';
  }

  function denied(cause: unknown) {
    const status = responseStatus(cause);
    if (status !== 401 && status !== 403) return false;
    clearViewer();
    error = 'Απαιτείται ενεργή πρόσβαση φιλάθλου.';
    return true;
  }

  async function openFeed() {
    clearViewer();
    const request = revision;
    loading = true;
    let selected: FanReel | null = null;
    try {
      if (selectedId !== null) {
        if (!reelUuid(selectedId)) {
          unavailable = true;
          return;
        }
        selected = await controller.getFanReel(selectedId);
        if (request !== revision) return;
        rows = [selected];
      }
      const page = await controller.getFanReels();
      if (request !== revision) return;
      next = page.next_offset;
      if (!selected) {
        rows = page.items;
        return;
      }
      // Keep any like or comment update made while the surrounding feed loaded.
      const chosen = rows[0];
      const position = page.items.findIndex(row => row.id === chosen.id);
      if (position < 0) {
        rows = [chosen, ...page.items];
      } else {
        active = position;
        rows = page.items.map(row => row.id === chosen.id ? chosen : row);
        if (position > 0) {
          await tick();
          if (request === revision && slides)
            slides.scrollTo({ top: position * slides.clientHeight, behavior: 'instant' });
        }
      }
    } catch (cause) {
      if (request !== revision || denied(cause)) return;
      if (selectedId !== null && !selected && responseStatus(cause) === 404) {
        unavailable = true;
      } else {
        error = 'Τα βίντεο δεν είναι διαθέσιμα αυτή τη στιγμή.';
      }
    } finally {
      if (request === revision) loading = false;
    }
  }

  async function loadMore(advance = false) {
    if (loading || next === null) return;
    const request = revision;
    loading = true;
    error = '';
    retryPage = 'current';
    try {
      const page = await controller.getFanReels(next);
      if (request !== revision) return;
      const merged = new Map(rows.map(row => [row.id, row]));
      const firstNew = rows.length;
      for (const row of page.items) {
        if (!merged.has(row.id)) merged.set(row.id, row);
      }
      rows = [...merged.values()];
      next = page.next_offset;
      if (advance && rows.length > firstNew) {
        await tick();
        if (request === revision) move(firstNew);
      }
    } catch (cause) {
      if (request !== revision || denied(cause)) return;
      retryPage = advance ? 'advance' : 'next';
      error = 'Τα επόμενα βίντεο δεν φορτώθηκαν.';
    } finally {
      if (request === revision) loading = false;
    }
  }
  function move(index:number) {
    if(index<0)return;
    if(index>=rows.length){if(next!==null)void loadMore(true);return;}
    slides?.children[index]?.scrollIntoView({block:'nearest',behavior:reduced?'instant':'smooth'});
  }
  function syncPosition() {
    if(slides?.clientHeight){
      const index=Math.min(rows.length-1,Math.max(0,Math.round(slides.scrollTop/slides.clientHeight)));
      if(index!==active){playingProvider=null;active=index;}
    }
    if(active===rows.length-1&&next!==null&&!loading&&!error)void loadMore();
  }
  function key(event:KeyboardEvent) {
    if(comments||!(event.target instanceof Element)||!event.target.closest('[data-testid="fan-reels"]')||event.target instanceof HTMLVideoElement)return;
    if(event.key==='ArrowDown'||event.key==='ArrowUp'){event.preventDefault();move(active+(event.key==='ArrowDown'?1:-1));}
  }
  function withdrawn(id: string) {
    if (!mounted) return;
    if (id.toLowerCase() === selectedId?.toLowerCase()) {
      clearViewer();
      unavailable = true;
    } else {
      void openFeed();
    }
  }

  async function like(row: FanReel) {
    if (liking) return;
    const request = revision;
    liking = row.id;
    error = '';
    retryPage = 'current';
    try {
      const result = await controller.setReelLike(row.id, !row.liked);
      if (request === revision)
        rows = rows.map(item => item.id === row.id ? { ...item, ...result } : item);
    } catch (cause) {
      if (request !== revision || denied(cause)) return;
      if (responseStatus(cause) === 404) withdrawn(row.id);
      else error = 'Το «μου αρέσει» δεν επιβεβαιώθηκε.';
    } finally {
      if (request === revision) liking = null;
    }
  }

  async function refreshVisible(id: string) {
    const request = revision;
    if (comments !== id) return;
    try {
      const current = await controller.getFanReel(id);
      if (request === revision && comments === id)
        rows = rows.map(item => item.id === id ? current : item);
    } catch (cause) {
      if (request !== revision || comments !== id || denied(cause)) return;
      if (responseStatus(cause) === 404) withdrawn(id);
      else {
        retryPage = 'current';
        error = 'Η ανανέωση των σχολίων δεν επιβεβαιώθηκε.';
      }
    }
  }
  onMount(()=>{
    const pref=matchMedia('(prefers-reduced-motion: reduce)');
    const update=()=>{reduced=pref.matches;};
    const onVisibility=()=>{if(document.hidden)playingProvider=null;};
    update();pref.addEventListener('change',update);document.addEventListener('visibilitychange',onVisibility);
    mounted=true;void openFeed();
    return ()=>{mounted=false;revision++;pref.removeEventListener('change',update);document.removeEventListener('visibilitychange',onVisibility);};
  });
</script>
<svelte:window onkeydown={key}/>
<section class="reels" data-testid="fan-reels">
  <header><a href="/app?tab=home">‹ Κερκίδα</a><h1>Βίντεο συλλόγου</h1></header>
  {#if rows.length}
    <div class="progress" aria-hidden="true"><span style:width={((active+1)/rows.length*100)+'%'}></span></div>
    <div class="slides" bind:this={slides} onscroll={syncPosition} role="region" aria-label="Βίντεο συλλόγου">
      {#each rows as row,i (row.id)}
        <article aria-current={i===active?'true':undefined} aria-label={row.title}>
          {#if row.provider==='direct'}
            <MobileReelVideo src={row.media_url} title={row.title} active={i===active&&!comments}/>
          {:else}
            {@const playerUrl=reelEmbedUrl(row.provider,row.media_url)}
            <div class="provider">
              {#if playerUrl && playingProvider===row.id && i===active && !comments}
                <iframe title={row.title+' · '+labels[row.provider]} src={playerUrl} allow="autoplay; encrypted-media; picture-in-picture; fullscreen"
                  referrerpolicy="strict-origin-when-cross-origin" sandbox="allow-scripts allow-same-origin allow-presentation"></iframe>
              {:else if playerUrl}
                <div class="mark" aria-hidden="true"><img src="/club/logo512.png" alt=""/></div>
                <button class="play" disabled={i!==active} onclick={()=>playingProvider=row.id}>Αναπαραγωγή εδώ · {labels[row.provider]}</button>
                <small>Η αναπαραγωγή συνδέεται με το {labels[row.provider]}.</small>
              {:else}
                <p role="status" data-testid="fan-reel-embed-unavailable">Η αναπαραγωγή αυτού του βίντεο δεν υποστηρίζεται μέσα στην εφαρμογή.</p>
              {/if}
            </div>
          {/if}
          <div class="caption"><small>{row.organization_id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</small>
            <time datetime={row.published_at}>{new Date(row.published_at).toLocaleDateString('el-GR',{day:'numeric',month:'short',year:'numeric',timeZone:'Asia/Nicosia'})}</time>
            <h2>{row.title}</h2>{#if row.caption}<p>{row.caption}</p>{/if}
            <div class="actions"><button aria-pressed={row.liked} disabled={liking!==null} onclick={()=>like(row)}>Μου αρέσει · {row.likes_count}</button>
              <button onclick={()=>{playingProvider=null;comments=row.id;}}>Σχόλια · {row.comments_count}</button></div>
          </div>
        </article>
      {/each}
    </div>
    <nav aria-label="Πλοήγηση βίντεο"><button disabled={active<=0} onclick={()=>move(active-1)}>Προηγούμενο</button>
      <span class="position" aria-live="polite" aria-atomic="true">{active+1} / {rows.length}{next!==null?'+':''}</span>
      <button disabled={loading||(active>=rows.length-1&&next===null)} onclick={()=>move(active+1)}>Επόμενο</button></nav>
  {:else if unavailable}
    <p role="status">Το βίντεο δεν είναι πλέον διαθέσιμο.</p>
    <a href="/app?tab=home&channel=reels">Δες όλα τα βίντεο</a>
  {:else if !loading && !error}<p>Δεν έχουν δημοσιευτεί βίντεο.</p>{/if}
  {#if loading}<p role="status">Φόρτωση βίντεο…</p>{/if}
  {#if error}<p role="alert">{error}</p><button disabled={loading} onclick={()=>retryPage==='current'?openFeed():loadMore(retryPage==='advance')}>Δοκίμασε ξανά</button>{/if}
</section>
{#if comments}
  {@const reelId = comments}
  {#key reelId}
    <MobileReelComments id={reelId} {controller} onClose={()=>{if(comments===reelId) comments=null;}}
      onWithdrawn={()=>{if(comments===reelId) withdrawn(reelId);}}
      onDenied={(cause)=>{if(mounted && comments===reelId) denied(cause);}}
      onChanged={()=>void refreshVisible(reelId)}/>
  {/key}
{/if}
<style>
  .reels { width:min(100%,65rem); margin:0 auto; color:var(--lf-text); }
  header,nav,.actions { display:flex; align-items:center; justify-content:space-between; gap:8px; }
  h1,h2 { font:700 clamp(22px,4vw,32px)/1.12 var(--lf-heading); margin:0; }
  header { margin-bottom:10px; }
  .progress { height:3px; background:var(--lf-line); }
  .progress span { display:block; height:100%; background:var(--lf-accent); }
  .slides { height:clamp(23rem,calc(100dvh - 298px),42rem); overflow-y:auto; scroll-snap-type:y mandatory; overscroll-behavior:contain; scrollbar-width:thin; background:#101010; }
  article { height:100%; scroll-snap-align:start; display:grid; grid-template-rows:minmax(0,1fr) auto; grid-template-columns:minmax(0,1fr); overflow:hidden; }
  .provider { display:flex; flex-direction:column; justify-content:safe center; align-items:center; gap:8px; min-height:0; min-width:0; overflow:auto; background:linear-gradient(180deg,#05050599,#060606f2),url('/club/harbour.svg') center/cover; }
  .provider small { color:#eee; text-align:center; font:400 14px/1.3 var(--lf-body); padding:0 10px; }
  .mark { flex-shrink:1; min-height:0; height:clamp(48px,12dvh,106px); }
  .mark img { display:block; height:100%; width:auto; }
  iframe { width:100%; min-height:0; flex:1; border:0; background:#101010; }
  .caption { padding:16px; max-height:clamp(11rem,28dvh,17rem); overflow:auto; overflow-wrap:anywhere; background:linear-gradient(110deg,#161616 78%,#1b1b1b 78% 80%,#161616 80% 82%,#1b1b1b 82% 84%,#161616 84%); }
  .caption p { margin:6px 0; white-space:pre-line; font:400 16px/1.4 var(--lf-body); }
  .caption small,.position { color:var(--lf-accent); font:700 16px var(--lf-heading); }
  time { margin-inline-start:10px; color:var(--lf-muted); font:400 14px var(--lf-body); }
  h2 { margin-top:5px; }
  .actions { margin-top:14px; flex-wrap:wrap; }
  .actions button { flex:auto; }
  a,button { display:inline-flex; align-items:center; justify-content:center; min-height:44px; padding:6px 10px; border:1px solid var(--lf-line); color:var(--lf-text); background:var(--lf-bg); font:700 16px/1.2 var(--lf-heading); text-decoration:none; cursor:pointer; }
  button:disabled { opacity:.55; cursor:default; }
  [aria-pressed=true],.play { background:var(--lf-accent); color:var(--lf-on-accent); }
  .play { gap:10px; padding-inline:16px; }
  .play::before { content:''; border:6px solid transparent; border-left:10px solid; }
  nav { display:grid; grid-template-columns:1fr auto 1fr; gap:12px; margin-top:10px; }
  nav button { background:var(--lf-surface); }
  :is(a,button:not(:disabled)):hover { border-color:var(--lf-accent); }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:-3px; }
  .play:focus-visible,[aria-pressed=true]:focus-visible { outline-color:var(--lf-on-accent); }
  @media(min-width:1024px){
    .slides { height:clamp(20rem,calc(100dvh - 246px),40rem); }
    article { grid-template-columns:minmax(0,1.4fr) minmax(0,1fr); grid-template-rows:minmax(0,1fr); }
    .caption { align-self:stretch; max-height:none; padding:clamp(20px,3vw,36px); display:flex; flex-wrap:wrap; align-content:safe center; align-items:center; }
    .caption :is(h2,p,.actions) { width:100%; }
    .actions { border-top:1px solid var(--lf-line); padding-top:18px; }
  }
  @media(prefers-reduced-motion:reduce){.slides{scroll-snap-type:y proximity}}
</style>
