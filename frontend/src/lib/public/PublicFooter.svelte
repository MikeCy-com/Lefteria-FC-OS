<script lang="ts">
  import type { PublicClub, PublicOrganization, PublicSite } from './types';
  import { contactLink } from './content';
  import { publicImages } from './images';
  import PublicImage from './PublicImage.svelte';
  import Icon from './PublicIcon.svelte';
  import type { PublicIconName } from './icon-types';
  import { footerSocialGroups } from './footer-socials.mjs';
  let { club, site = null, organization = 'lefteria_fc' }: { club: PublicClub | null; site?: PublicSite | null; organization?: PublicOrganization } = $props();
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
  const links = $derived(isAcademy ? academyLinks : clubLinks);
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
  <div class="public-footer-grid">
    <section class="public-footer-about"><a href="/" class="public-footer-brand" data-testid="footer-logo"><PublicImage src={club?.logo_url} alt="" /><div><strong>{name}</strong><span>ΙΔΡ. {club?.founded || '2024'}</span></div></a>
      <p data-testid="footer-description">{club?.description || 'Αφοσιωμένοι στην αριστεία εντός και εκτός γηπέδου. Χτίζουμε πρωταθλητές μέσα από πάθος, πειθαρχία και ομαδικότητα.'}</p>
      {#if club?.address}<p data-testid="footer-address"><Icon name="pin" size={14} />{club.address}</p>{/if}
      {#if club?.email}<a href={`mailto:${club.email}`} data-testid="footer-email"><Icon name="mail" size={14} />{club.email}</a>{/if}
      {#if club?.phone}<a href={`tel:${club.phone}`} data-testid="footer-phone"><Icon name="phone" size={14} />{club.phone}</a>{/if}
    </section>
    <section class="public-footer-quick">
      <h2 id="footer-links-title">ΓΡΗΓΟΡΟΙ ΣΥΝΔΕΣΜΟΙ</h2>
      <nav aria-labelledby="footer-links-title" class="public-footer-links">
        {#each links as [id,label,path]}<a href={path} data-testid={`footer-nav-${id}`}>{label}</a>{/each}
      </nav>
    </section>
    <section>
      <h2>ΥΠΗΡΕΣΙΕΣ</h2>
      <div class="public-footer-account">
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
        <p>Ανακοινώσεις και εκδηλώσεις από τον επίσημο ιστότοπο του συλλόγου.</p>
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
