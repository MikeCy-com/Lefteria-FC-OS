<script lang="ts">
  import Arena from './Arena.svelte';
  import type { Snippet } from 'svelte';
  import { page } from '$app/state';
  import MobileIcon from '../components/MobileIcon.svelte';
  import type { UiAction } from '../components/component-types';
  import type { MobileTab } from '../navigation';
  import { socialHref, type FootVersClient } from './client';

  let { client, guest, activeTab, busy, onBack, onCreatePost, children }: {
    client:FootVersClient; guest:boolean; activeTab:MobileTab; busy:boolean;
    onBack?:()=>UiAction; onCreatePost?:()=>UiAction; children:Snippet
  } = $props();

  const view = $derived(page.url.searchParams.get('view'));
  const stadium = $derived((guest||onCreatePost) && activeTab==='home' && view==='arena' && !page.url.searchParams.has('channel') && !page.url.searchParams.has('publication'));
  const selected = $derived(activeTab!=='home' ? activeTab :
    stadium?'arena':view==='world'?'world':
    page.url.searchParams.get('channel')==='members' ? 'friends' :
    view==='discover' || view==='friends' || view==='activity' ? view : 'home');
  const route = (view:'discover'|'friends'|'activity') => guest ? '/app/login?fv_view='+view : socialHref(view);
  const title = $props.id();
</script>

<div class="lf-mobile-theme mobile-shell footvers" data-testid="footvers" data-mobile-role={guest?undefined:'fan'} data-mobile-tab={activeTab}>
  <a class="skip" href={'#'+title}>Στο περιεχόμενο</a>
  <header>
    {#if onBack}
      <button type="button" aria-label="Πίσω" disabled={busy} onclick={onBack}><MobileIcon name="back" size={23}/></button>
    {/if}
    <a class="wordmark" href="/app" aria-label="FootVers powered by ΛΕΥΤΕΡΙΑ FC">
      <img src="/footvers/logo-512.png" width="60" height="60" alt=""/>
      <small>powered by <b>ΛΕΥΤΕΡΙΑ FC</b></small>
    </a>
    <a class="stadium" href="/app?view=arena" aria-label="Εικονικό στάδιο 3D" aria-current={stadium?'page':undefined}>
      <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round" aria-hidden="true">
        <path d="m12 2 9 5v10l-9 5-9-5V7zM3 7l9 5 9-5m-9 5v10"/>
      </svg>3D
    </a>
    <a class="world" href={guest?'/app/login?fv_view=world':'/app?tab=home&channel=community&view=world'} aria-label="Χάρτης, φίλοι και επιχειρήσεις" aria-current={selected==='world'?'page':undefined}>
      <MobileIcon name="target" size={23}/><span>Χάρτης</span>
    </a>
    <a class="club" aria-label={'Ενότητες · '+client.club_name} href="/app?tab=more" aria-current={selected==='more'?'page':undefined}>
      <MobileIcon name="grid" size={21}/><span>{client.club_name}</span>
    </a>
    {#if guest}
      <a class="signin" href="/app/login">Σύνδεση</a>
    {:else}
      <a aria-label="Δραστηριότητα" href={route('activity')} aria-current={selected==='activity'?'page':undefined}>
        <MobileIcon name="bell" size={22}/>
      </a>
    {/if}
  </header>

  <nav aria-label="FootVers" data-testid="bottom-nav">
    <a href="/app" aria-current={selected==='home'?'page':undefined}><MobileIcon name="home" size={23}/>Feed</a>
    <a href={route('discover')} aria-current={selected==='discover'?'page':undefined}><MobileIcon name="search" size={23}/>Αναζήτηση</a>
    {#if guest}
      <a class="compose" href="/app/login" aria-label="Σύνδεση για ανάρτηση"><span><MobileIcon name="plus" size={25}/></span></a>
    {:else}
      <button type="button" class="compose" disabled={busy||!onCreatePost} aria-label="Δημιουργία ανάρτησης" onclick={()=>void onCreatePost?.()}>
        <span><MobileIcon name="plus" size={25}/></span>
      </button>
    {/if}
    <a href={route('friends')} aria-current={selected==='friends'?'page':undefined}><MobileIcon name="messages" size={23}/>Μηνύματα</a>
    <a href={guest?'/app/login?return_tab=profile':'/app?tab=profile'} aria-current={selected==='profile'?'page':undefined}><MobileIcon name="user" size={23}/>Προφίλ</a>
    <div class="extra">
      <a href="/app?tab=matches" aria-current={activeTab==='matches'?'page':undefined}><MobileIcon name="trophy" size={21}/>Αγώνες</a>
      <a href="/app?tab=shop" aria-current={activeTab==='shop'?'page':undefined}><MobileIcon name="bag" size={21}/>Κατάστημα</a>
      <a href="/app?tab=more" aria-current={activeTab==='more'?'page':undefined}><MobileIcon name="grid" size={21}/>Σύλλογος</a>
    </div>
  </nav>

  <main class="mobile-content" class:immersive={stadium} id={title} tabindex="-1">
    {#if stadium}<Arena {guest}/>{:else}{@render children()}{/if}
  </main>
</div>

<style>
  .footvers{--app-bar:64px;--app-bottom-bar:64px;min-height:100dvh}
  header,nav{display:flex;align-items:center;background:var(--lf-bg);z-index:45}
  header{position:sticky;top:0;gap:.375rem;height:calc(var(--app-bar) + env(safe-area-inset-top,0px));
    padding:env(safe-area-inset-top,0px) max(.75rem,env(safe-area-inset-right,0px)) 0 max(.75rem,env(safe-area-inset-left,0px));border-bottom:1px solid var(--lf-line)}
  :is(header,nav) :is(a,button){border:0;background:none;color:var(--lf-text);cursor:pointer;text-decoration:none;display:inline-flex;
    align-items:center;justify-content:center;min-height:44px;min-width:44px;font:600 1rem/1.1 var(--lf-body);padding:0}
  header .wordmark{gap:.5rem;margin-inline-end:auto;min-width:0}
  .wordmark img{min-width:0;object-fit:contain}
  .wordmark small{font:500 .6875rem/1.25 var(--lf-body);color:var(--lf-muted);white-space:nowrap}
  .wordmark b{display:block;color:var(--lf-text)}
  :is(nav,header) :is(a,button):is(:hover,[aria-current]){color:var(--lf-accent)}
  .footvers header .stadium{gap:.25rem;font:800 .85rem/1 var(--lf-body);padding:0 .375rem}
  .footvers header .stadium[aria-current]{color:var(--lf-accent)}
  .footvers header .signin{min-height:44px;padding-inline:.75rem;color:var(--lf-on-accent);background:var(--lf-accent);font-size:.875rem;border-radius:var(--lf-radius)}
  header .signin:hover{background:var(--lf-accent-bright);color:var(--lf-on-accent)}
  .club span,.world span,.extra{display:none}
  .footvers main.immersive{padding:0}
  .footvers nav :is(a,button){min-height:var(--app-bottom-bar);font-size:clamp(.65rem,2.9vw,.8125rem)}
  header .world{color:var(--lf-accent);gap:.375rem}
  @media(min-width:640px){.world span{display:inline}}
  @media(max-width:465px){.wordmark small{font-size:.625rem}
    .extra{display:none}header{gap:0;padding-inline:.375rem}}
  @media(max-width:465px){header:has(>button) .wordmark small{display:none}}
  @media(max-width:375px){.wordmark small{display:none}.footvers header .signin{padding-inline:.4rem}}
  nav{position:fixed;inset:auto 0 0;display:grid;grid-template-columns:repeat(5,minmax(0,1fr));border-top:1px solid var(--lf-line);
    padding:0 env(safe-area-inset-right,0px) env(safe-area-inset-bottom,0px) env(safe-area-inset-left,0px)}
  nav :is(a,button){flex-direction:column;gap:.25rem;font-size:clamp(.65rem,2.9vw,.8125rem);min-height:var(--app-bottom-bar);color:var(--lf-muted)}
  nav .compose span{display:grid;place-items:center;min-width:46px;min-height:36px;border-radius:.625rem;color:var(--lf-on-accent);background:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  .skip{position:fixed;top:-10rem;z-index:50;padding:.75rem;color:var(--lf-on-accent);background:var(--lf-accent)}
  .skip:focus{top:0}
  :is(nav,header) :focus-visible{outline:2px solid var(--lf-accent);outline-offset:-2px}
  .mobile-content{min-width:0;padding:.625rem max(.75rem,env(safe-area-inset-right,0px)) calc(var(--app-bottom-bar) + 1rem + env(safe-area-inset-bottom,0px)) max(.75rem,env(safe-area-inset-left,0px))}
  /* The standalone navigation replaces the embedded club shortcuts. Keep
     feed filters and the refresh action available at every screen size. */
  .footvers :global(.community-rail),.footvers :global(.community-top .top-actions a){display:none}
  .footvers :global(.community){grid-template-columns:minmax(0,660px) minmax(180px,230px);justify-content:center}
  @media(max-width:1250px){.footvers :global(.community){grid-template-columns:minmax(0,680px)}}
  @media(min-width:640px){.club span{display:block;padding-inline:.625rem;font-size:.875rem}}
  @media(min-width:1024px){
    .footvers{display:grid;grid-template-columns:14rem minmax(0,1fr);grid-template-rows:auto 1fr}
    header{grid-column:1/-1;padding-inline:1.5rem}
    nav{grid-column:1;position:sticky;top:var(--app-bar);align-self:start;display:flex;flex-direction:column;align-items:stretch;
      height:calc(100dvh - var(--app-bar));overflow-y:auto;border:0;border-inline-end:1px solid var(--lf-line);padding:1rem}
    .footvers nav :is(a,button){flex-direction:row;justify-content:flex-start;gap:.875rem;min-height:52px;font-size:1rem;padding-inline:.75rem}
    nav .compose{order:1;margin-top:1rem}
    nav .compose span{width:100%;height:44px;display:flex;justify-content:center;gap:.5rem}
    nav .compose span::after{content:'Ανάρτηση'}
    nav [aria-current]{background:var(--lf-accent-wash)}
    .extra{display:flex;flex-direction:column;margin-top:1rem;padding-top:1rem;border-block-start:1px solid var(--lf-line)}
    .mobile-content{grid-column:2;padding:1rem clamp(1rem,3vw,3rem) 2rem}
  }
</style>
