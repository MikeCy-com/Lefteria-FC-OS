<script lang="ts">
  import MobileShell from './MobileShell.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobilePublicContent from './MobilePublicContent.svelte';
  import MobileClubPreview from './MobileClubPreview.svelte';
  import type { ClubHomePreview } from '../club-home.ts';
  import type {MobilePublicView} from '../../server/mobile-public-content';
  import { GUEST_PRIMARY_TABS, GUEST_PUBLIC_LINKS, guestLoginHref, guestPublicLink } from '../guest-navigation.ts';
  import { TAB_NAMES, type MobileTab } from '../navigation.ts';
  import type { ClubBrand } from '../club-branding.ts';
  import AppInstallButton from '../../public/AppInstallButton.svelte';
  import { goto } from '$app/navigation';

  let { activeTab, brand, publicView, matchId=null, clubHome=null, clubHomeLoading=false }: {
    activeTab: MobileTab; brand: ClubBrand | null; publicView:MobilePublicView;
    matchId?:string|null;
    clubHome?:ClubHomePreview|null; clubHomeLoading?:boolean
  } = $props();
  const destination = $derived(guestPublicLink(activeTab));
  const restrictedTabs = ['profile', 'notifications', 'hub', 'gamehub', 'potm'] as const;

  async function openTab(tab: MobileTab) {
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
<MobileShell guest role="fan" {activeTab} availableRoles={[]} userName="?"
  clubName={brand?.name ?? 'ΛΕΥΤΕΡΙΑ FC'} clubLogoUrl={brand?.logoUrl ?? '/mobile/club-logo.png'}
  onTabChange={openTab} onRoleChange={() => openTab('profile')}
  onNotifications={() => openTab('notifications')} onProfile={() => openTab('profile')}
  >
  <div class="guest-content" data-testid="guest-home">
    {#if activeTab === 'home'}
      <section class="app-hero guest-welcome" aria-labelledby="guest-heading">
        <h1 id="guest-heading">Λευτεριά FC</h1>
        <div class="guest-actions">
          <a class="sign-in" href={guestLoginHref('home')} data-testid="guest-login">Σύνδεση ή εγγραφή <MobileIcon name="arrow" size={19} /></a>
        </div>
      </section>
      <MobileClubPreview preview={clubHome} loading={clubHomeLoading} />
    {:else if activeTab === 'more'}
      <header class="app-workspace-heading"><h1>Σύλλογος</h1></header>
      <section class="app-surface guest-public" aria-labelledby="guest-public-heading">
        <h2 id="guest-public-heading">Ο σύλλογός μας</h2>
        <ul class="guest-links">
          {#each GUEST_PUBLIC_LINKS.filter(link => !GUEST_PRIMARY_TABS.includes(link.tab)) as link (link.tab)}
            <li><a href={link.href} data-testid={'guest-public-'+link.tab}>{link.label}<MobileIcon name="arrow" size={17} /></a></li>
          {/each}
        </ul>
      </section>

      <div class="guest-side">
        <section class="app-surface guest-member" aria-labelledby="guest-member-heading">
          <h2 id="guest-member-heading">Για μέλη & φιλάθλους</h2>
          <ul class="guest-links">
            {#each restrictedTabs as tab (tab)}
              <li><a href={guestLoginHref(tab)} data-testid={'guest-restricted-'+tab}>{TAB_NAMES[tab]}<MobileIcon name="arrow" size={17} /></a></li>
            {/each}
          </ul>
        </section>

        <section class="app-surface guest-install" aria-labelledby="guest-install-heading">
          <h2 id="guest-install-heading">Πρόσβαση από την αρχική οθόνη</h2>
          <AppInstallButton />
        </section>
      </div>
    {:else if destination}
      <MobilePublicContent tab={destination.tab} view={publicView} guest={true} {matchId}/>
    {/if}
  </div>
</MobileShell>

<style>
  .guest-content, .guest-side { display:grid; gap:16px; }
  .guest-welcome { grid-column:1/-1; min-height:clamp(210px,26vw,340px); background:#080808; border-bottom:1px solid var(--lf-line); }
  .guest-content h2 { font-size:clamp(23px,3vw,30px); }
  .guest-links { list-style:none; display:grid; gap:0 16px; margin:0; padding:0; }
  .guest-links a, .sign-in { display:flex; align-items:center; justify-content:space-between; gap:10px; min-height:46px; font-size:15px; font-weight:600; text-decoration:none; }
  .guest-links a { min-height:49px; padding:8px 0; border-top:1px solid var(--lf-line); color:var(--lf-text); }
  .guest-links a :global(svg) { flex-shrink:0; color:var(--lf-accent); }
  .guest-links a:hover { color:var(--lf-accent-bright); }
  .guest-actions { display:flex; flex-wrap:wrap; gap:8px; margin-top:10px; }
  .sign-in { width:fit-content; padding:8px 14px; border:1px solid var(--lf-accent); border-radius:3px; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; }
  .sign-in:hover { background:var(--lf-accent-bright); }
  @media(max-width:767px) {
    .guest-welcome { display:flex; align-items:center; justify-content:space-between; gap:12px; min-height:0; padding:0 0 16px; background:none; }
    .guest-welcome::after { display:none; }
    .guest-welcome h1 { margin:0; font-size:26px; }
    .guest-actions { margin:0; }
    .sign-in { font-size:13px; border-radius:8px; }
    .guest-content h2 { font-size:16px; }
    .guest-public, .guest-member { padding:0; border:0; background:transparent; }
    .guest-links a { font:600 14px/1.3 var(--lf-heading); }
  }
  @media(min-width:660px) and (max-width:1023px), (min-width:1220px) {
    .guest-public .guest-links { grid-template-columns:repeat(2,minmax(0,1fr)); }
  }
  @media(min-width:780px) {
    .guest-content:has(.guest-public) { grid-template-columns:minmax(0,1.8fr) minmax(0,1fr); align-items:start; }
  }
</style>
