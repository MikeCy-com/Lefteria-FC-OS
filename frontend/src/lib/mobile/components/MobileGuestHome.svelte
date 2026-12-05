<script lang="ts">
  import MobileShell from './MobileShell.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobilePublicContent from './MobilePublicContent.svelte';
  import type {MobilePublicView} from '../../server/mobile-public-content';
  import { GUEST_PUBLIC_LINKS, guestLoginHref, guestPublicLink } from '../guest-navigation.ts';
  import { TAB_NAMES, type MobileTab } from '../navigation.ts';
  import type { ClubBrand } from '../club-branding.ts';
  import AppInstallButton from '../../public/AppInstallButton.svelte';
  import { goto } from '$app/navigation';

  let { activeTab, brand, publicView }: { activeTab: MobileTab; brand: ClubBrand | null; publicView:MobilePublicView } = $props();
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
  onCreatePost={() => openTab('profile')}>
  <div class="guest-content" data-testid="guest-home">
    {#if activeTab === 'home' || activeTab === 'more'}
      <section class="app-hero guest-welcome" class:has-photo={activeTab === 'home'} aria-labelledby="guest-heading">
        <p class="app-kicker">Εφαρμογή συλλόγου</p>
        <h1 id="guest-heading">{activeTab === 'home' ? 'Η Λευτεριά στο κινητό σου' : 'Περισσότερα'}</h1>
        <p>Δες νέα και αγώνες. Συνδέσου για πρόσβαση στο προφίλ σου και στις υπηρεσίες μελών.</p>
        <a class="sign-in" href={guestLoginHref('home')} data-testid="guest-login">Σύνδεση ή εγγραφή <MobileIcon name="arrow" size={19} /></a>
      </section>

      <section class="app-surface guest-public" aria-labelledby="guest-public-heading">
        <h2 id="guest-public-heading">Ο σύλλογός μας</h2>
        <ul class="guest-links">
          {#each GUEST_PUBLIC_LINKS as link (link.tab)}
            <li><a href={link.href} data-testid={'guest-public-'+link.tab}>{link.label}<MobileIcon name="arrow" size={17} /></a></li>
          {/each}
        </ul>
      </section>

      <div class="guest-side">
        <section class="app-surface guest-member" aria-labelledby="guest-member-heading">
          <h2 id="guest-member-heading">Για μέλη & φιλάθλους</h2>
          <p>Συνδέσου για να συνεχίσεις.</p>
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
      <MobilePublicContent tab={destination.tab} view={publicView} guest={true}/>
    {/if}
  </div>
</MobileShell>

<style>
  .guest-content, .guest-side { display:grid; gap:16px; }
  .guest-welcome { grid-column:1/-1; }
  .guest-welcome.has-photo { background-image:linear-gradient(90deg,#0b0b0cf9 12%,#0b0b0ce8 34%,#0b0b0c5c 78%), url('/club/sideline-background.webp'); }
  .guest-content h2 { font-size:clamp(23px,3vw,30px); }
  .guest-member p { margin:0 0 8px; }
  .guest-links { list-style:none; display:grid; gap:0 16px; margin:0; padding:0; }
  .guest-links a, .sign-in { display:flex; align-items:center; justify-content:space-between; gap:10px; min-height:46px; font-size:15px; font-weight:600; text-decoration:none; }
  .guest-links a { min-height:49px; padding:8px 0; border-top:1px solid var(--lf-line); color:var(--lf-text); }
  .guest-links a :global(svg) { flex-shrink:0; color:var(--lf-accent); }
  .guest-links a:hover { color:var(--lf-accent-bright); }
  .sign-in { width:fit-content; padding:8px 14px; border-radius:8px; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; }
  .sign-in:hover { background:var(--lf-accent-bright); }
  @media(min-width:660px) and (max-width:1023px), (min-width:1220px) {
    .guest-public .guest-links { grid-template-columns:repeat(2,minmax(0,1fr)); }
  }
  @media(min-width:780px) {
    .guest-content:has(.guest-public) { grid-template-columns:minmax(0,1.8fr) minmax(0,1fr); align-items:start; }
  }
  @media(max-width:550px) {
    .guest-welcome.has-photo { background-image:linear-gradient(90deg,#0b0b0ced 4%,#0b0b0ca1 58%,#0b0b0c55),linear-gradient(0deg,#0b0b0cec 0%,transparent 90%),url('/club/sideline-background.webp'); }
  }
</style>
