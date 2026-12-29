<script lang="ts">
  import { page } from '$app/state';
  import { publicNavigation, navigationLinkCurrent, matchNavigationKey, type PublicNavigationItem, type PublicMenuLink } from './navigation';
  import { MediaQuery } from 'svelte/reactivity';
  import type { PublicClub, PublicGroup, PublicOrganization, PublicSite } from './types';
  import { contactLink } from './content';
  import { publicImages } from './images';
  import PublicImage from './PublicImage.svelte';
  import Icon from './PublicIcon.svelte';
  import type { PublicIconName } from './icon-types';
  import { footerSocialGroups } from './footer-socials.mjs';
  let { club, site = null, websiteNavigation = publicNavigation, groups = [], organization = 'lefteria_fc' }: { club: PublicClub | null; site?: PublicSite | null; websiteNavigation?: readonly PublicNavigationItem[]; groups?: PublicGroup[]; organization?: PublicOrganization } = $props();
  const clubLinks = [
    ['home','Αρχική','/'],
    ['about','Ο σύλλογος','/about'],
    ['team','Πρώτη ομάδα','/team'],
    ['academy','Ακαδημία','/academy'],
    ['matches','Αγώνες','/team?tab=schedule'],
    ['news','Νέα','/news'],
    ['events','Εκδηλώσεις','/events'],
    ['shop','Κατάστημα','/shop'],
    ['contact','Επικοινωνία','/contact'],
    ['registration','Εγγραφές','/academy/registration'],
    ['seasons','Παλαιότερες σεζόν','/seasons'],
    ['partners','Συνεργάτες','/partners']
  ];
  const academyLinks = [
    ['home','Αρχική','/'],
    ['academy','Ακαδημία','/academy'],
    ['groups','Ηλικιακά τμήματα','/academy/groups'],
    ['philosophy','Η φιλοσοφία μας','/academy/philosophy'],
    ['registration','Εγγραφές','/academy/registration'],
    ['partners','Συνεργάτες Ακαδημίας','/partners?scope=academy'],
    ['sponsors','Χορηγοί Ακαδημίας','/sponsors/academy'],
    ['contact','Επικοινωνία',contactLink('lefteria_fc_academy')],
    ['about','Ο σύλλογος','/about']
  ];
  const isAcademy = $derived(organization === 'lefteria_fc_academy');
  // Keep the familiar shortcut slots, resolving edited labels, aliases and
  // ordering from the same organization-specific projection as the rail.
  const destinations = $derived(websiteNavigation.flatMap<PublicMenuLink>(item =>
    item.items ?? [[item.id, item.label, item.path]]));
  const links = $derived.by(() => {
    const slots = isAcademy ? academyLinks : clubLinks;
    const teams = site?.teams ?? [];
    return slots.flatMap(([id, label, href]) => {
      const match = matchNavigationKey(href, teams);
      const rank = destinations.findIndex(([, , path]) => match ? matchNavigationKey(path, teams) === match : path === href);
      if (rank < 0) return [];
      const [key, title, path] = destinations[rank];
      const root = websiteNavigation.find(item => item.id === id);
      const original = publicNavigation.find(item => item.id === id);
      const edited = root && root.label !== original?.label ? root.label : undefined;
      return [{ rank, link:[id, key.startsWith('custom-') ? title : (edited ?? label), path] as PublicMenuLink }];
    }).sort((a,b) => a.rank - b.rank).map(row => row.link);
  });
  const morePages = $derived.by(() => {
    const seen = new Set(links.map(([, , path]) => path));
    return destinations.filter(([id, , path]) => {
      if ((!id.startsWith('page-') && !id.startsWith('custom-')) || seen.has(path)) return false;
      seen.add(path);
      return true;
    });
  });
  const current = (path: string) => navigationLinkCurrent(path, page.url, groups, site?.teams ?? []);
  const compact = new MediaQuery('(max-width:767px)');
  const shortcuts = $derived(isAcademy ? ['groups','registration','contact'] : ['matches','registration','contact']);
  const secondary = $derived(compact.current ? links.filter(([id])=>!shortcuts.includes(id)) : links);
  let showLinks = $state(false);
  let showServices = $state(false);
  const cityBannerImage = $derived(isAcademy
    ? site?.academy_groups?.find(group => group.organization_id === 'lefteria_fc_academy' && group.banner_url)?.banner_url ?? null
    : publicImages.city);
  const services: [string,string,string,PublicIconName][] = [
    ['profile','Σύνδεση με κινητό','/app/login','user'],
    ['access','Επιλογές πρόσβασης','/login','lock'],
    ['tickets','Κατάλογος εισιτηρίων','/shop','calendar'],
    ['cart','Ρουχισμός και προϊόντα','/shop?tab=merchandise','bag']
  ];
  const socialIcons: Record<string, PublicIconName> = { facebook: 'facebook', instagram: 'instagram', youtube: 'youtube', twitter: 'twitter', tiktok: 'tiktok' };
  const socialLabels: Record<string, string> = { facebook: 'Facebook', instagram: 'Instagram', youtube: 'YouTube', twitter: 'X', tiktok: 'TikTok' };
  const name = $derived(club?.name || 'ΛΕΥΤΕΡΙΑ FC');
  // Imported branding keeps the original three groups. Without it, the edited
  // club profile remains the single public group. Nothing is invented.
  const socialGroups = $derived(footerSocialGroups(site ?? { club }));
  const hasPublicSocials = $derived(socialGroups.length > 0);
  function top() {
    document.getElementById('public-main')?.focus({ preventScroll: true });
    window.scrollTo({ top: 0, behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' });
  }
</script>
<footer class="public-footer" data-organization={organization} data-testid="footer">
  <div class="public-city-banner" style:--city-cover={cityBannerImage ? `url("${cityBannerImage}")` : 'none'} data-testid="public-city-banner">
    {#if isAcademy}<strong>ΑΚΑΔΗΜΙΑ</strong><p>ΔΙΑΠΛΑΣΗ.<br />ΑΝΑΠΤΥΞΗ.<br />ΟΝΕΙΡΑ.</p>
    {:else}<strong>ΛΕΜΕΣΟΣ</strong><p>Η ΠΟΛΗ ΜΑΣ.<br />Η ΟΙΚΟΓΕΝΕΙΑ ΜΑΣ.<br />ΤΟ ΜΕΛΛΟΝ ΜΑΣ.</p>{/if}
  </div>
  <div class="club-footer-content">
  {#if compact.current}
    <nav class="footer-shortcuts" aria-label="Γρήγορη πρόσβαση" data-testid="footer-shortcuts">
      {#each shortcuts as key (key)}
        {@const link=links.find(([id])=>id===key)}
        {#if link}<a href={link[2]} aria-current={current(link[2])} data-testid={`footer-nav-${key}`}>{key==='groups'?'Τμήματα':link[1]}</a>{/if}
      {/each}
    </nav>
  {/if}
  <div class="public-footer-grid">
    <section class="public-footer-about"><a href="/" class="public-footer-brand" data-testid="footer-logo"><PublicImage src={club?.logo_url} alt="" /><div><strong>{name}</strong><span>ΙΔΡ. {club?.founded || '2024'}</span></div></a>
      <p data-testid="footer-description">{club?.description || 'Αφοσιωμένοι στην αριστεία εντός και εκτός γηπέδου. Χτίζουμε πρωταθλητές μέσα από πάθος, πειθαρχία και ομαδικότητα.'}</p>
      {#if club?.address}<p data-testid="footer-address"><Icon name="pin" size={14} />{club.address}</p>{/if}
      {#if club?.email}<a href={`mailto:${club.email}`} data-testid="footer-email"><Icon name="mail" size={14} />{club.email}</a>{/if}
      {#if club?.phone}<a href={`tel:${club.phone}`} data-testid="footer-phone"><Icon name="phone" size={14} />{club.phone}</a>{/if}
    </section>
    <section class="public-footer-quick">
      <h2 id="footer-links-title">
        {#if compact.current}
          <button type="button" class="footer-toggle" aria-expanded={showLinks} aria-controls="footer-links" onclick={()=>showLinks=!showLinks}>
            Περισσότερες σελίδες <Icon name="chevron" size={16}/>
          </button>
        {:else}ΓΡΗΓΟΡΟΙ ΣΥΝΔΕΣΜΟΙ{/if}
      </h2>
      <nav id="footer-links" aria-labelledby="footer-links-title" class="public-footer-links" hidden={compact.current&&!showLinks}>
        {#each secondary as [id,label,path]}<a href={path} aria-current={current(path)} data-testid={`footer-nav-${id}`}>{label}</a>{/each}
        {#if morePages.length}
          <details class="footer-pages">
            <summary>Άλλες σελίδες ({morePages.length})</summary>
            {#each morePages as [,label,path] (path)}
              <a href={path} aria-current={current(path)}>{label}</a>
            {/each}
          </details>
        {/if}
      </nav>
    </section>
    <section class="footer-services">
      <h2>
        {#if compact.current}
          <button type="button" class="footer-toggle" aria-expanded={showServices} aria-controls="footer-services" onclick={()=>showServices=!showServices}>
            Υπηρεσίες <Icon name="chevron" size={16}/>
          </button>
        {:else}ΥΠΗΡΕΣΙΕΣ{/if}
      </h2>
      <div class="public-footer-account" id="footer-services" hidden={compact.current&&!showServices}>
        {#each services as [id,label,path,icon]}
          <a href={path} target={id === 'profile' ? '_blank' : undefined}
            rel={id === 'profile' ? 'noopener noreferrer' : undefined} data-testid={`footer-account-${id}`}>
            <Icon name={icon} size={17} />{label}
          </a>
        {/each}
        <a href="/app/login?mode=register" data-testid="footer-fan-register">Εγγραφή φιλάθλου</a>
        <a href="/academy/registration" data-testid="footer-customer-register">Εγγραφή αθλητή</a>
      </div>
    </section>
    <section class="public-footer-follow" data-testid="footer-follow"><h2>{hasPublicSocials ? 'ΑΚΟΛΟΥΘΗΣΕ ΜΑΣ' : 'ΜΕΙΝΕ ΕΝΗΜΕΡΟΣ'}</h2>
      {#if hasPublicSocials}{#each socialGroups as group (group.id)}<div class="public-footer-social-group"><p class="public-footer-social-label">{group.label}</p><div>{#each group.links as link (link.platform)}<a href={link.url} target="_blank" rel="noreferrer" aria-label={`${group.label} · ${socialLabels[link.platform]}`} title={socialLabels[link.platform]} data-testid={link.testId}><Icon name={socialIcons[link.platform]} size={21} /></a>{/each}</div></div>{/each}{:else}<div class="public-footer-follow-empty" data-testid="footer-social-fallback">
        <a href="/news">ΤΕΛΕΥΤΑΙΑ ΝΕΑ <Icon name="arrow" size={15} /></a>
        <a href="/events">ΕΚΔΗΛΩΣΕΙΣ <Icon name="arrow" size={15} /></a>
      </div>{/if}
      <button class="public-back-top" type="button" onclick={top} aria-label="Επιστροφή στην κορυφή" title="Επιστροφή στην κορυφή" data-testid="public-back-top"><Icon name="up" size={22} /></button>
    </section>
  </div>
  <section class="public-footer-app" aria-labelledby="footer-app-title">
    <img class="footer-app-icon" src="/club/app-icon.svg" width="72" height="72" loading="lazy" alt="" />
    <div>
      <h2 id="footer-app-title">Η ΕΠΙΣΗΜΗ ΕΦΑΡΜΟΓΗ ΤΗΣ ΛΕΥΤΕΡΙΑΣ FC</h2>
      <p>Πρόγραμμα, αποτελέσματα και νέα της ομάδας με ειδοποιήσεις στο κινητό σου.</p>
    </div>
    <a class="public-app-open" href="/app" data-testid="footer-app-link">
      Άνοιγμα εφαρμογής <Icon name="arrow" size={20} />
    </a>
  </section>
  <div class="public-footer-bottom"><a href="/privacy" data-testid="footer-privacy-link">Πολιτική απορρήτου</a><a href="/terms" data-testid="footer-terms-link">Όροι χρήσης</a><span>© {club?.founded || '2024'} ΛΕΥΤΕΡΙΑ FC. Με επιφύλαξη κάθε δικαιώματος.</span></div>
  </div>
</footer>

<style>
  .public-footer :is(.public-footer-links,.footer-shortcuts) a[aria-current] {
    color:var(--lf-color-accent);text-decoration:underline;text-underline-offset:4px;
  }
  .public-footer :is(.public-footer-links,.footer-shortcuts) a {min-width:0;white-space:normal;overflow-wrap:anywhere}
  .footer-pages {grid-column:1/-1;min-width:0}
  .footer-pages summary {padding-block:12px;min-height:44px;color:var(--lf-color-accent);cursor:pointer}
  .footer-pages a {display:flex;align-items:center;border-block-start:1px solid var(--lf-color-border)}
  .public-footer :is(a,summary,button):focus-visible {outline:2px solid currentColor;outline-offset:2px}
  .public-footer .public-footer-grid [hidden] {display:none}
  .public-footer .public-footer-follow-empty {display:flex;flex-wrap:wrap;gap:8px}
  .public-footer .public-footer-follow-empty a {min-height:44px;flex:auto;gap:8px;margin:0}
  .public-footer .public-footer-grid :is(.public-footer-links,.public-footer-account) a,
  .public-footer .public-footer-bottom a,.public-footer .public-footer-about > a {min-height:44px}
  :global(.public-site[data-experience="club"]) .public-footer .public-footer-grid {
    padding-block:var(--lf-layout-page-gap,20px);
  }
  :global(.public-site[data-experience="club"]) .public-footer .public-footer-app {
    padding-block:16px;gap:var(--lf-layout-card-gap,16px);
  }
  @media(max-width:767px) {
    .footer-shortcuts {display:flex;flex-wrap:wrap;gap:8px;padding-top:16px}
    .footer-shortcuts a {
      display:grid;place-items:center;min-height:44px;flex:auto;
      padding:6px 8px;border:1px solid var(--lf-color-border);background:var(--lf-color-surface);
      color:var(--lf-color-link);font-weight:700;text-decoration:none;
    }
    .footer-shortcuts a:hover {border-color:var(--lf-color-accent)}
    :global(.public-site[data-experience="club"]) .public-footer .public-footer-grid {
      gap:10px;grid-template-columns:minmax(0,1fr);padding-block:16px;
    }
    .public-footer .public-footer-grid > section {grid-column:1/-1}
    .public-footer .public-footer-about .public-footer-brand {margin-bottom:4px}
    .public-footer .public-footer-grid .public-footer-about p {margin-block:4px}
    .public-footer .public-footer-grid :is(.public-footer-quick,.footer-services) h2 {margin:0}
    .footer-toggle {
      width:100%;display:flex;align-items:center;justify-content:space-between;min-height:44px;
      padding:0;border-top:1px solid var(--lf-color-border);color:var(--lf-color-text);
      font:700 16px/1.3 var(--club-display);cursor:pointer;
    }
    .footer-toggle[aria-expanded="true"] :global(svg) {transform:rotate(90deg)}
    .public-footer .public-footer-grid :is(.public-footer-links,.public-footer-account) {
      grid-template-columns:repeat(2,minmax(0,1fr));column-gap:8px;
    }
    .public-footer .public-footer-follow {gap:8px;align-items:center}
    .public-footer .public-footer-follow .public-footer-follow-empty {flex:1;min-width:0}
    .public-footer .public-footer-follow-empty a {width:auto;padding-inline:8px}
    :global(.public-site[data-experience="club"]) .public-footer .public-footer-app {gap:10px}
    .public-footer .public-footer-app h2 {font-size:18px;margin:0}
    .public-footer .public-footer-app p {margin:4px 0 0}
    :global(.public-site[data-experience="club"]) .public-footer .public-footer-bottom {padding-block:8px;gap:8px}
  }
</style>
