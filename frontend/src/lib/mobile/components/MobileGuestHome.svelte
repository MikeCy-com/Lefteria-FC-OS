<script lang="ts">
  import { getContext, type Snippet } from 'svelte';
  import { FOOTVERS_CONTEXT, type FootVersClient, footVersTab } from '../footvers/client';
  const footVers = getContext<FootVersClient|null>(FOOTVERS_CONTEXT);
  import MobileShell from './MobileShell.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type { PublicMatchReturn } from '../public-card-return';
  import MobilePublicContent from './MobilePublicContent.svelte';
  import MobileFanClubFeed from './MobileFanClubFeed.svelte';
  import type { MobileIconName } from './component-types.ts';
  import type { ClubHomePreview } from '../club-home.ts';
  import type {MobilePublicView} from '../../server/mobile-public-content';
  import { GUEST_PRIMARY_TABS, GUEST_PUBLIC_LINKS, guestLoginHref, guestPublicLink } from '../guest-navigation.ts';
  import {page} from '$app/state';
  import { TAB_NAMES, rosterReturnHref, type MobileTab } from '../navigation.ts';
  import type { ClubBrand } from '../club-branding.ts';
  import AppInstallButton from '../../public/AppInstallButton.svelte';
  import { goto } from '$app/navigation';

  let { activeTab, brand, publicView, footVersEntry, matchReturn=null, matchId=null, clubHome=null }: {
    activeTab: MobileTab; brand: ClubBrand | null; publicView:MobilePublicView; matchReturn?:PublicMatchReturn|null;
    matchId?:string|null;
    footVersEntry:Snippet;
    clubHome?:ClubHomePreview|null
  } = $props();
  const rosterBack=$derived(activeTab==='team'?rosterReturnHref(page.url.searchParams):null);
  const academyBack=$derived(activeTab==='contact' && (publicView.kind==='contact'
    ? !!publicView.group : publicView.kind==='unavailable' && publicView.academyReturn));
  const shopBack=$derived(activeTab==='contact'
    ? publicView.kind==='contact' ? publicView.enquiry?.backHref
      : publicView.kind==='unavailable' ? publicView.shopReturn : undefined
    : undefined);
  const destination = $derived(guestPublicLink(activeTab));
  const restrictedTabs = ['profile', 'notifications', 'hub', 'gamehub', 'potm'] as const;

  const icons: Partial<Record<MobileTab,MobileIconName>> = {
    fixtures:'calendar',standings:'chart',team:'users',potm:'trophy',academy:'book',events:'star',
    about:'crest',contact:'phone',profile:'user',notifications:'bell',hub:'book',gamehub:'gamepad'
  };

  async function openTab(tab: MobileTab) {
    if(tab==='academy' && academyBack)return goto('/app?tab=academy',{replace:true});
    if(tab==='shop' && shopBack)return goto(shopBack,{replace:true});
    const link = guestPublicLink(tab);
    if (link) {
      await goto(link.href);
      return;
    }
    if (tab === 'home' || tab === 'more') {
      await goto(tab === 'home' ? '/app' : '/app?tab=more');
      return;
    }
    await goto(guestLoginHref(tab));
  }
</script>

<!-- Guest navigation is deliberately separate from every authenticated
     dashboard and does not receive a mobile auth controller or user object. -->
<MobileShell guest role="fan" {activeTab} userName="?"
  clubName={brand?.name ?? 'ΛΕΥΤΕΡΙΑ FC'} clubLogoUrl={brand?.logoUrl ?? '/mobile/club-logo.png'}
  primaryDetail={!!shopBack||!!rosterBack} locationTitle={rosterBack?'Προφίλ παίκτη':undefined}
  onBack={rosterBack ? () => goto(rosterBack!,{replace:true}) : academyBack ? () => openTab('academy') : shopBack ? () => openTab('shop') : undefined}
  onTabChange={openTab}
  onNotifications={() => openTab('notifications')} onProfile={() => openTab('profile')}
  >
  <div class="guest-content" data-testid="guest-home">
    {#if activeTab === 'home'}
      {#if footVers}
        <MobileFanClubFeed guest headingId="guest-feed-heading" preview={clubHome}/>
      {:else}
        <div class="club-home">
          <section class="app-surface club-welcome" aria-labelledby="guest-heading">
            <img src={brand?.logoUrl ?? '/mobile/club-logo.png'} alt="" width="84" height="84"/>
            <h1 id="guest-heading">Ομάδα & Ακαδημία</h1>
            <p>Συνδέσου για να δεις το πρόγραμμά σου και τις ανακοινώσεις της ομάδας σου.</p>
            <a class="sign-in" href="/app/login"><MobileIcon name="user" size={18}/>Σύνδεση στον σύλλογο</a>
          </section>
          {@render footVersEntry()}
        </div>
      {/if}
    {:else if activeTab === 'more'}
      <h1 class="shell-title">Ενότητες συλλόγου</h1>
      <section class="app-surface guest-public" aria-labelledby="guest-public-heading">
        <div class="guest-heading">
          <h2 id="guest-public-heading">Χωρίς σύνδεση</h2>
          <a class="sign-in" href="/app/login" data-testid="guest-sign-in"><MobileIcon name="user" size={18}/>Σύνδεση</a>
        </div>
        <ul class="guest-links">
          {#each GUEST_PUBLIC_LINKS.filter(link => footVers || !GUEST_PRIMARY_TABS.includes(link.tab)) as link (link.tab)}
            <li><a href={link.href} data-testid={'guest-public-'+link.tab}>
              <MobileIcon name={icons[link.tab]??'grid'} size={18}/><span>{link.label}</span><MobileIcon name="arrow" size={16}/>
            </a></li>
          {/each}
        </ul>
      </section>

      <div class="guest-side">
        <section class="app-surface guest-member" aria-labelledby="guest-member-heading">
          <h2 id="guest-member-heading">Με σύνδεση</h2>
          <ul class="guest-links">
            {#each restrictedTabs.filter(tab=>footVers ? footVersTab(tab) : tab!=='gamehub' && tab!=='potm') as tab (tab)}
              <li><a href={guestLoginHref(tab)} data-testid={'guest-restricted-'+tab}>
                <MobileIcon name={icons[tab]??'shield'} size={18}/>
                <span>{tab==='potm'?'Παίκτης του μήνα · ψηφοφορία':tab==='hub'?'Εκπαίδευση · HUB':TAB_NAMES[tab]}</span>
                <MobileIcon name="arrow" size={16}/>
              </a></li>
            {/each}
          </ul>
        </section>

        <section class="app-surface guest-install" aria-labelledby="guest-install-heading">
          <h2 id="guest-install-heading">{footVers?'FootVers':'Επίσημη εφαρμογή'}</h2>
          <AppInstallButton footVers={!!footVers} />
        </section>
      </div>
    {:else if destination}
      <MobilePublicContent tab={destination.tab} view={publicView} guest={true} {matchId} {matchReturn}/>
    {/if}
  </div>
</MobileShell>

<style>
  .club-home{display:grid;gap:16px;width:min(100%,36rem);margin:clamp(0px,4vh,36px) auto}
  .club-welcome{display:grid;justify-items:center;gap:12px;padding:24px;text-align:center;border-top:3px solid var(--lf-accent)}
  .club-welcome img{object-fit:contain}
  .club-welcome h1{margin:0;font:700 var(--lf-workspace-title)/1.15 var(--lf-heading)}
  .club-welcome p{margin:0;max-width:34ch;line-height:1.55;color:var(--lf-muted)}
  .club-welcome .sign-in{margin-top:4px;justify-content:center;min-height:48px;width:100%;border-radius:var(--lf-radius)}
  .guest-heading { display:flex; align-items:center; justify-content:space-between; gap:8px; flex-wrap:wrap; }
  .guest-heading h2 { margin:0; }
  .guest-content,.guest-side{display:grid;min-width:0;gap:10px}
  .sign-in{display:inline-flex;align-items:center;gap:7px;min-height:44px;background:var(--lf-accent);color:var(--lf-on-accent);padding:8px 14px;text-decoration:none;font-weight:700}
  .guest-content h2{font-size:var(--lf-workspace-section)}
  .guest-links{display:grid;list-style:none;padding:0;gap:8px;margin:8px 0 0}
  .guest-links a{display:grid;grid-template-columns:auto minmax(0,1fr) auto;align-items:center;gap:10px;min-height:50px;height:100%;padding:10px 12px;color:var(--lf-text);font-size:15px;font-weight:600;background:var(--lf-bg);text-decoration:none;border:1px solid var(--lf-line)}
  .guest-links a :global(svg){color:var(--lf-accent)}
  .guest-links a :global(svg:last-child){color:var(--lf-muted)}
  .guest-links a:hover{color:var(--lf-accent-bright);border-color:var(--lf-brand-edge)}
  .guest-member{border-block-start:2px solid var(--lf-accent)}
  @media(min-width:640px) and (max-width:849px),(min-width:1000px){
    .guest-public .guest-links{grid-template-columns:repeat(2,minmax(0,1fr))}
    .guest-public .guest-links a{min-height:78px;font-size:16px}
  }
  @media(min-width:850px){
    .guest-content:has(.guest-public){grid-template-columns:minmax(0,1.55fr) minmax(0,1fr);align-items:start}
  }
  @media(max-width:639px){
    .sign-in{padding-inline:10px}
    .guest-public .guest-links{grid-template-columns:repeat(2,minmax(0,1fr))}
    .guest-public .guest-links a{grid-template-columns:minmax(0,1fr) auto;gap:6px;padding:10px;font-size:14px;align-content:space-between}
    .guest-public .guest-links span{grid-row:2;grid-column:1/-1}
    .guest-links a{font-size:14px}
  }
  @media(min-width:380px) and (max-width:729px){
    .guest-public .guest-links{grid-template-columns:repeat(3,minmax(0,1fr))}
    .guest-public .guest-links a{display:flex;flex-direction:column;justify-content:center;align-items:center;gap:6px;padding:6px 4px;min-height:82px;text-align:center;text-wrap:balance;font:600 15px/1.25 var(--lf-heading)}
    .guest-public .guest-links a :global(svg:last-child){display:none}
  }
</style>
