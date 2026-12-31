<script lang="ts">
  import ExpandableText from '../../lib/ui/ExpandableText.svelte';
  import AcademyGroupLinks from '../../lib/public/AcademyGroupLinks.svelte';
  import NativeRouteSections from '../../lib/public/NativeRouteSections.svelte';
  import PublicSectionLinks from '../../lib/public/PublicSectionLinks.svelte';
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import { publicImages } from '../../lib/public/images';
  import EditorialPhoto from '../../lib/public/EditorialPhoto.svelte';
  import Fixtures from '../../lib/public/Fixtures.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import type { PublicSectionPageData } from '../../lib/public/sections-types';
  import { academyGroupLink } from '../../lib/public/navigation';
  import { buildAcademyTerritoryDirectory } from '../../lib/public/academy-territory-directory';
  import type { PublicGroup } from '../../lib/public/types';
  import OrganizationSponsorStrip from '../../lib/public/OrganizationSponsorStrip.svelte';
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import PublicContactForm from '../../lib/public/PublicContactForm.svelte';
  import { publishedHomeReviews, reviewRoleLabel, reviewSummary } from '../../lib/public/home-reviews';
  import type { PublicIconName } from '../../lib/public/icon-types';
  let { data }: { data: PublicSectionPageData & { editorialLead: string|null } } = $props();
  const academyImages = $derived([...new Set((data.site?.academy_groups ?? [])
    .filter(group=>group.organization_id==='lefteria_fc_academy'&&group.banner_url)
    .map(group=>group.banner_url as string))]);
  const academyBanner = $derived(academyImages[0] ?? null);
  // Original Academy training and stadium photographs from the club's published site.
  const referenceTrainingPhoto = publicImages.academy;
  const referenceStadiumPhoto = publicImages.pitch;
  const stadiumPhoto = $derived(
    (data.site?.club?.organization_id === 'lefteria_fc_academy' && data.site.club.stadium_image_url)
      || referenceStadiumPhoto
  );
  const registrationPhoto = $derived(academyBanner || referenceTrainingPhoto);
  const academyStats = $derived(data.sections?.academy_stats?.organization_id === 'lefteria_fc_academy' ? data.sections.academy_stats : null);
  // The public sections endpoint is already publication-allowlisted. Do not
  // fetch private CRM reviews, invent aggregate ratings, or borrow club reviews.
  const academyReviews = $derived(publishedHomeReviews(undefined, data.sections?.reviews));
  const summary = $derived(reviewSummary(academyReviews));
  const averageRating = $derived(summary
    ? new Intl.NumberFormat('el-GR', { maximumFractionDigits: 2 }).format(summary.average)
    : '');
  const scopedGroups = $derived((data.site?.academy_groups ?? []).filter(group => group.organization_id === 'lefteria_fc_academy'));
  // One verified, shared hierarchy for both Academy landing and directory.
  // Imported legacy text is unassigned until an administrator verifies IDs.
  const publishedGroupIds = $derived(new Set(scopedGroups.map(group => group.id)));
  const academyFixtures = $derived((data.site?.fixtures ?? []).filter(fixture =>
    fixture.organization_id === 'lefteria_fc_academy' &&
    typeof fixture.academy_group_id === 'string' &&
    publishedGroupIds.has(fixture.academy_group_id)));
  const academyTerritory = $derived(buildAcademyTerritoryDirectory(scopedGroups));
  const academyCities = $derived(academyTerritory.cities);
  const academyLocationsCount = $derived(academyCities.reduce(
    (count,city) => count + city.locations.length, 0));
  const academySeasons = $derived([...new Set(scopedGroups.map(group=>group.season).filter(Boolean))].slice(0,2));
  const academyAges = $derived([...new Set(scopedGroups.map(group=>group.age_range).filter(Boolean))].slice(0,3));
  const destinations: { href: string; icon: PublicIconName; title: string; description: string }[] = [
    { href: '/academy/philosophy', icon: 'heart', title: 'Η ΦΙΛΟΣΟΦΙΑ ΜΑΣ', description: 'Γνώρισε τις αξίες και την προσέγγισή μας στην ανάπτυξη νέων παικτών.' },
    { href: '/academy/groups', icon: 'users', title: 'ΗΛΙΚΙΑΚΑ ΤΜΗΜΑΤΑ', description: 'Βρες το τμήμα που ταιριάζει στο παιδί σου και δες το πρόγραμμα προπονήσεών του.' },
    { href: '/academy/registration', icon: 'trophy', title: 'ΕΓΓΡΑΦΕΣ', description: 'Δες πώς μπορείς να εγγράψεις έναν αθλητή στην Ακαδημία μας.' },
    { href: '/team', icon: 'shield', title: 'Η ΠΡΩΤΗ ΟΜΑΔΑ', description: 'Γνώρισε την πρώτη ομάδα του συλλόγου ΛΕΥΤΕΡΙΑ FC.' }
  ];
</script>
<svelte:head>
  <title>Ακαδημία ποδοσφαίρου | ΛΕΥΤΕΡΙΑ FC Academy</title>
  <meta name="description" content="Γνωρίστε την Ακαδημία ΛΕΥΤΕΡΙΑ FC, τα ηλικιακά τμήματα, το πρόγραμμα προπονήσεων, τη φιλοσοφία ανάπτυξης και τις πληροφορίες εγγραφής." />
  <meta property="og:title" content="Ακαδημία ποδοσφαίρου | ΛΕΥΤΕΡΙΑ FC Academy" />
  <meta property="og:description" content="Γνωρίστε την Ακαδημία ΛΕΥΤΕΡΙΑ FC, τα ηλικιακά τμήματα, το πρόγραμμα προπονήσεων, τη φιλοσοφία ανάπτυξης και τις πληροφορίες εγγραφής." />
  <meta property="og:type" content="website" />
  <meta property="og:site_name" content="ΛΕΥΤΕΡΙΑ FC" />
  <meta property="og:locale" content="el_CY" />
  <meta property="og:url" content="https://lefteriafc.cy/academy" />
  <meta property="og:image" content="https://lefteriafc.cy/club/logo512.png" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="Ακαδημία ποδοσφαίρου | ΛΕΥΤΕΡΙΑ FC Academy" />
  <meta name="twitter:description" content="Γνωρίστε την Ακαδημία ΛΕΥΤΕΡΙΑ FC, τα ηλικιακά τμήματα, το πρόγραμμα προπονήσεων, τη φιλοσοφία ανάπτυξης και τις πληροφορίες εγγραφής." />
  <meta name="twitter:image" content="https://lefteriafc.cy/club/logo512.png" />
</svelte:head>
<PublicShell inlineSections site={data.site} branding={data.branding} organization="lefteria_fc_academy" navigationGroups={data.navigationGroups}>
  <section class="public-page-heading academy-intro" data-testid="academy-landing-page">
    <EditorialPhoto src={academyBanner} fallback={publicImages.hero} class="academy-hero-image" eager />
    <div class="academy-intro-copy">
      <h1>ΛΕΥΤΕΡΙΑ FC <span class="academy-title-gold">Ακαδημία</span></h1>

      <p class="academy-description">{data.editorialLead ?? (data.site?.club?.description || 'Η Ακαδημία της ομάδας ΛΕΥΤΕΡΙΑ FC είναι αφιερωμένη στην ανάπτυξη νέων ποδοσφαιριστών. Χτίζουμε χαρακτήρα, πειθαρχία και αγάπη για το άθλημα μέσα από ένα δομημένο πρόγραμμα προπόνησης.')}</p>
      <nav class="academy-actions" aria-label="Υπηρεσίες Ακαδημίας">
        <a class="public-button" href="/academy/registration" data-testid="academy-hero-register">Εγγραφή αθλητή <PublicIcon name="external" size={18} /></a>
        <a class="public-button public-button-outline" href="/academy/groups" data-testid="academy-hero-groups">Τα τμήματά μας <PublicIcon name="arrow" size={18} /></a>
      </nav>
    </div>
  </section>
  <PublicSectionLinks label="Ακαδημία" links={[
    { label:'Γνώρισε την Ακαδημία', href:'#explore', icon:'academy' },
    { label:'Ηλικιακά τμήματα', href:'/academy/groups', icon:'users' },
    { label:'Αγώνες', href:'#academy-fixtures', icon:'calendar' },
    { label:'Νέα Ακαδημίας', href:'/news?organization_id=lefteria_fc_academy', icon:'news' },
    { label:'Συνεργάτες', href:'/partners?scope=academy', icon:'shield' },
    { label:'Επικοινωνία', href:'/contact?organization_id=lefteria_fc_academy', icon:'mail' }
  ]} />
  <section class="public-section academy-explore" id="explore" aria-labelledby="explore-title">
    <div class="academy-section-heading">
      <p class="public-eyebrow" data-section-eyebrow>ΟΔΗΓΟΣ ΑΚΑΔΗΜΙΑΣ</p>
      <h2 id="explore-title" data-section-title>ΕΞΕΡΕΥΝΗΣΕ ΤΗΝ <em>ΑΚΑΔΗΜΙΑ</em></h2>
    </div>
    <div class="academy-destinations">{#each destinations as item (item.href)}<a href={item.href} class="academy-destination"><PublicIcon name={item.icon} size={26} /><h3>{item.title}</h3><p>{item.description}</p><span>ΠΕΡΙΣΣΟΤΕΡΑ <PublicIcon name="arrow" size={18} /></span></a>{/each}</div>
  </section>
  <NativeRouteSections region="canonical-academy-sections" owner="lefteria_fc_academy">
    {#snippet children(section)}
      {#if section==='academy-stats'}
  <section class="academy-key-figures public-section" aria-labelledby="academy-figures-heading" data-testid="academy-stats">
    <div class="academy-section-heading">
      <p class="public-eyebrow" data-section-eyebrow>ΣΤΑΤΙΣΤΙΚΑ</p>
      <h2 id="academy-figures-heading" data-section-title>Η ΑΚΑΔΗΜΙΑ ΣΕ ΑΡΙΘΜΟΥΣ</h2>
    </div>
    <div class="academy-stats-grid">
      <div><strong>{academyStats ? String(academyStats.age_groups) : '—'}</strong><span>ΗΛΙΚΙΑΚΑ ΤΜΗΜΑΤΑ</span></div>
      <div><strong>{academyStats ? String(academyStats.athletes) : '—'}</strong><span>ΑΘΛΗΤΕΣ</span></div>
      <div><strong>{academyStats?.trainings_per_week ?? '—'}</strong><span>ΠΡΟΠΟΝΗΣΕΙΣ / ΕΒΔΟΜΑΔΑ</span></div>
      <div><strong>{academyStats?.dedication_pct != null ? academyStats.dedication_pct + '%' : '—'}</strong><span>ΑΦΟΣΙΩΣΗ</span></div>
    </div>
    {#if !academyStats}<p class="public-empty">Τα επίσημα στατιστικά της Ακαδημίας δεν έχουν δημοσιευτεί ακόμη.</p>{/if}
  </section>
      {:else if section==='academy-enquiry'}
  <section class="academy-enquiry public-section" aria-labelledby="academy-enquiry-heading" data-testid="academy-enquiry-section">
    <div class="academy-enquiry-intro">
      <p class="public-eyebrow" data-section-eyebrow>ΕΝΔΙΑΦΕΡΕΣΑΙ;</p>
      <h2 id="academy-enquiry-heading" data-section-title>Γνώρισε την Ακαδημία</h2>
      <p>Βρες το τμήμα που ταιριάζει στο παιδί σου. Δες πρόγραμμα, κόστος και ημερομηνίες για δοκιμαστικά πριν ξεκινήσεις την εγγραφή.</p>
      <div class="academy-enquiry-actions">
        <a class="public-button" href="/academy/registration" data-testid="academy-registration-cta-btn">ΕΓΓΡΑΦΗ ΑΘΛΗΤΗ <PublicIcon name="arrow" size={18} /></a>
        <a href="/academy/groups#groups-heading" data-testid="academy-trial-finder">ΒΡΕΣ ΤΜΗΜΑ ΚΑΙ ΔΕΣ ΤΟ ΚΟΣΤΟΣ</a>
        <a href="/contact?organization_id=lefteria_fc_academy&topic=academy">ΡΩΤΗΣΕ ΜΑΣ</a>
      </div>
    </div>
    <div class="academy-enquiry-form">
      <PublicContactForm organization="lefteria_fc_academy" initialSubject="Εγγραφή Ακαδημίας" email={data.site?.club?.email} academyTrial />
    </div>
  </section>
      {:else if section==='academy-sponsors'}
  <OrganizationSponsorStrip organization="lefteria_fc_academy" sponsors={data.sections?.sponsors ?? []} />
      {:else if section==='academy-reviews'}
  {#if summary}
    <section class="public-section academy-public-reviews" data-testid="academy-public-reviews"
      aria-labelledby="academy-reviews-heading">
      <div class="academy-reviews-heading">
        <div><p class="public-eyebrow" data-section-eyebrow>ΟΙ ΑΝΘΡΩΠΟΙ ΤΗΣ ΛΕΥΤΕΡΙΑΣ</p>
          <h2 id="academy-reviews-heading" data-section-title>ΤΙ ΛΕΝΕ ΟΙ ΓΟΝΕΙΣ & ΑΘΛΗΤΕΣ</h2>
          <p>Δημοσιευμένες αξιολογήσεις της Ακαδημίας</p></div>
        <div class="academy-reviews-summary" data-testid="academy-published-rating-summary">
          <div class="academy-review-stars" aria-hidden="true">{'★'.repeat(summary.stars)}{'☆'.repeat(5 - summary.stars)}</div>
          <strong aria-hidden="true">{averageRating}/5</strong>
          <span class="sr-only">Μέση βαθμολογία {averageRating} από 5</span>
          <span>{summary.count} {summary.count === 1 ? 'δημοσιευμένη αξιολόγηση' : 'δημοσιευμένες αξιολογήσεις'}</span>
        </div>
      </div>
      <div class="academy-review-grid">
        {#each academyReviews.slice(0,3) as review (review.id)}
          {@const roleLabel = reviewRoleLabel(review.author_role)}
          <blockquote class="academy-review-card">
            <div class="academy-review-stars">
              <span aria-hidden="true">{'★'.repeat(Number(review.rating))}{'☆'.repeat(5 - Number(review.rating))}</span>
              <span class="sr-only">Βαθμολογία {review.rating} από 5</span>
            </div>
            {#if review.title}<h3>{review.title}</h3>{/if}
            <p class="academy-review-body"><ExpandableText text={review.body} context={review.author_name}/></p>
            <footer><strong>{review.author_name}</strong>{#if roleLabel}<span>{roleLabel}</span>{/if}</footer>
            {#if review.response}<div class="academy-review-response"><strong>ΑΠΑΝΤΗΣΗ ΑΚΑΔΗΜΙΑΣ</strong><p>{review.response}</p></div>{/if}
          </blockquote>
        {/each}
      </div>
    </section>
  {/if}
      {:else if section==='academy-program'}
  <section class="academy-program-overview" aria-labelledby="academy-program-title">
    <div>
      <p class="public-eyebrow" data-section-eyebrow>ΠΟΔΟΣΦΑΙΡΙΚΗ ΑΝΑΠΤΥΞΗ</p>
      <h2 id="academy-program-title" data-section-title>ΤΟ ΠΡΟΓΡΑΜΜΑ ΜΑΣ</h2>
    </div>
    <p>Ανάπτυξη με σεβασμό στο παιδί, την ηλικία και τις ανάγκες του κάθε αθλητή.</p>
    <div class="academy-program-facts">
      <div><PublicIcon name="pin" size={27} /><span>ΠΟΛΕΙΣ / ΤΟΠΟΘΕΣΙΕΣ <strong>{academyCities.length
            ? `${academyCities.length} ${academyCities.length === 1 ? 'πόλη' : 'πόλεις'} · ${academyLocationsCount} ${academyLocationsCount === 1 ? 'τοποθεσία' : 'τοποθεσίες'}`
            : 'Καμία επιβεβαιωμένη τοποθεσία'}</strong></span></div>
      <div><PublicIcon name="users" size={27} /><span>ΗΛΙΚΙΕΣ <strong>{academyAges.join(' · ') || 'Αναμένεται δημοσίευση'}</strong></span></div>
      <div><PublicIcon name="calendar" size={27} /><span>ΠΡΟΓΡΑΜΜΑ <strong>{academySeasons.join(' · ') || 'Αναμένεται δημοσίευση'}</strong></span></div>
    </div>
  </section>
  
      {:else if section==='academy-groups'}
  <section class="academy-age-groups public-section" id="groups" aria-labelledby="academy-groups-title" data-testid="academy-age-groups">
    {#snippet ageCard(group: PublicGroup)}
      <article class="academy-age-card">
        <PublicImage src={group.banner_url} alt="" />
        <div class="academy-age-caption">
          <h5><a href={academyGroupLink(group)}>{group.name} <span aria-hidden="true">↗</span></a></h5>
          <strong>{group.age_range || 'ΑΚΑΔΗΜΙΑ'}</strong>
          {#if group.season}<span>{group.season}</span>{/if}
          <a class="academy-card-arrow" href={academyGroupLink(group)} aria-label={`Προβολή ${group.name}`}>→</a>
        </div>
        <AcademyGroupLinks {group}/>
        {#if group.description || group.training_schedule}
          <details class="academy-age-details">
            <summary>{group.training_schedule ? 'Πρόγραμμα προπονήσεων' : 'Περισσότερες πληροφορίες'}</summary>
            {#if group.description}<p>{group.description}</p>{/if}
            {#if group.training_schedule}<p class="preserve-lines">{group.training_schedule}</p>{/if}
          </details>
        {/if}
      </article>
    {/snippet}
    <div class="academy-age-heading">
      <div>
        <p class="public-eyebrow" data-section-eyebrow>ΗΛΙΚΙΑΚΕΣ ΚΑΤΗΓΟΡΙΕΣ</p>
        <h2 id="academy-groups-title" data-section-title>ΤΑ ΤΜΗΜΑΤΑ ΜΑΣ</h2>
      </div>
      <a href="/academy/groups">ΔΕΙΤΕ ΟΛΑ ΤΑ ΤΜΗΜΑΤΑ <PublicIcon name="arrow" size={17}/></a>
    </div>
    {#if academyCities.length || academyTerritory.unassigned.length}
      {#if academyCities.length > 1}
        <nav class="academy-landing-city-index" aria-label="Πόλεις Ακαδημίας" data-testid="academy-landing-city-navigation">
          {#each academyCities as city (city.id)}
            <a href={`#academy-landing-city-${city.slug}`}>{city.name}</a>
          {/each}
        </nav>
      {/if}
      {#each academyCities as city (city.id)}
        <section class="academy-city-block" aria-labelledby={`academy-landing-city-${city.slug}`} data-testid="academy-landing-verified-city">
          <div class="academy-city-heading"><h3 class="academy-city-label" id={`academy-landing-city-${city.slug}`}>{city.name}</h3>
            <a href={`/academy/groups#academy-city-${city.slug}`}>ΤΜΗΜΑΤΑ ΠΟΛΗΣ <PublicIcon name="arrow" size={15} /></a>
          </div>
          {#each city.locations as location (location.id)}
            <section class="academy-location-block" aria-labelledby={`academy-landing-location-${city.slug}-${location.slug}`} data-testid="academy-landing-verified-location">
              <h4 id={`academy-landing-location-${city.slug}-${location.slug}`}>{location.name}</h4>
              <div class="academy-age-grid">
                {#each location.groups as group (group.id)}
                  {@render ageCard(group)}
                {/each}
              </div>
            </section>
          {/each}
        </section>
      {/each}
      {#if academyTerritory.unassigned.length}
        <section class="academy-unassigned-block" aria-labelledby="academy-landing-unassigned" data-testid="academy-landing-unassigned-groups">
          <h3 id="academy-landing-unassigned">ΤΜΗΜΑΤΑ ΧΩΡΙΣ ΕΠΙΒΕΒΑΙΩΜΕΝΗ ΤΟΠΟΘΕΣΙΑ</h3>
          <p>Τα δημοσιευμένα τμήματα εμφανίζονται εδώ μέχρι να αντιστοιχιστούν από τη διοίκηση σε επίσημη πόλη και τοποθεσία.</p>
          <h4 class="sr-only">Δημοσιευμένα τμήματα χωρίς τοποθεσία</h4>
          <div class="academy-age-grid">
            {#each academyTerritory.unassigned as group (group.id)}
              {@render ageCard(group)}
            {/each}
          </div>
        </section>
      {/if}
    {:else}
      <div class="academy-published-empty">
        <p>Τα ηλικιακά τμήματα και οι τοποθεσίες δεν έχουν δημοσιευτεί ακόμη.</p>
        <a href="/academy/groups" class="public-button public-button-outline">ΠΛΗΡΟΦΟΡΙΕΣ ΤΜΗΜΑΤΩΝ <PublicIcon name="arrow" size={17}/></a>
      </div>
    {/if}
  </section>

      {:else if section==='academy-story'}
  <div class="academy-editorial-bands">
  <section class="academy-philosophy public-section" aria-labelledby="academy-philosophy-title" data-testid="academy-development-philosophy">
    <div class="academy-philosophy-copy"><p class="public-eyebrow" data-section-eyebrow>ΦΙΛΟΣΟΦΙΑ ΑΝΑΠΤΥΞΗΣ</p>
      <h2 id="academy-philosophy-title" data-section-title>ΜΕΓΑΛΩΝΟΥΜΕ ΜΑΖΙ.<br/><em>ΜΕΣΑ ΚΑΙ ΕΞΩ ΑΠΟ ΤΟ ΓΗΠΕΔΟ.</em></h2>
      <p>Η ανάπτυξη κάθε παιδιού είναι πάνω από ένα αποτέλεσμα. Δίνουμε έμφαση στην τεχνική, την τακτική κατανόηση, τη συνεργασία και την ψυχολογία της ηλικίας του.</p>
      <ul><li>Ατομική ανάπτυξη πάνω από τα αποτελέσματα στα νεανικά τμήματα.</li>
        <li>Προπόνηση ανάλογα με την ηλικία και τις ανάγκες του κάθε παιδιού.</li>
        <li>Ισορροπία εκπαίδευσης, αθλητισμού και ψυχικής ανθεκτικότητας.</li>
        <li>Σταδιακή εξέλιξη και πορεία προς την πρώτη ομάδα.</li></ul>
      <a class="public-button public-button-outline" href="/academy/philosophy">ΔΕΣ ΤΗ ΦΙΛΟΣΟΦΙΑ ΜΑΣ <PublicIcon name="arrow" size={18} /></a>
    </div>
    <div class="academy-philosophy-art"><PublicImage src={stadiumPhoto} alt="" /></div>
  </section>
  <section class="academy-reference-fees" aria-labelledby="academy-fees-heading">
    <div class="academy-fees-art" aria-hidden="true"><PublicImage src={registrationPhoto} alt="" /></div>
    <div class="academy-fees-copy">
      <div class="academy-fees-heading">
        <p class="public-eyebrow" data-section-eyebrow>ΕΓΓΡΑΦΕΣ</p>
        <h2 id="academy-fees-heading" data-section-title>ΓΙΝΕ ΜΕΛΟΣ<br/>ΤΗΣ ΑΚΑΔΗΜΙΑΣ ΜΑΣ</h2>
      </div>
      <p>Τα ισχύοντα τέλη εγγραφής και προπονήσεων επιβεβαιώνονται από την Ακαδημία κατά την αίτηση. Δεν πραγματοποιείται χρέωση σε αυτή τη σελίδα.</p>
      <a class="academy-fees-action" href="/academy/registration">ΚΑΝΕ ΕΓΓΡΑΦΗ ΤΩΡΑ <PublicIcon name="arrow" size={19}/></a>
    </div>
  </section>

  </div>

      {:else if section==='academy-fixtures'}
  {#if !data.available}
    <div id="academy-fixtures" class="public-section"><Unavailable /></div>
  {:else}
    <section class="public-section section-dark" id="academy-fixtures" aria-labelledby="academy-fixtures-title">
      <div class="academy-section-heading">
        <p class="public-eyebrow" data-section-eyebrow>ΑΓΩΝΙΣΤΙΚΟ ΠΡΟΓΡΑΜΜΑ</p>
        <h2 id="academy-fixtures-title" data-section-title>ΑΓΩΝΕΣ ΑΚΑΔΗΜΙΑΣ</h2>
      </div>
      {#if academyFixtures.length}
        <Fixtures site={data.site} fixtures={academyFixtures} />
      {:else}
        <p class="public-empty">Δεν έχουν καταχωριστεί αγώνες ακαδημίας.</p>
      {/if}
    </section>
  {/if}
      {/if}
    {/snippet}
  </NativeRouteSections>
</PublicShell>


<style>
  :global(.public-site[data-route="/academy"]) .academy-title-gold{color:var(--public-gold)}
  :global(.public-site[data-route="/academy"]) .academy-description{
    max-width:53ch;color:var(--lf-color-text,#eeeeee);font-size:clamp(15px,1.15vw,19px);
    line-height:1.5;text-shadow:0 2px 10px var(--lf-color-bg,#000000);
  }

  .academy-public-reviews{background:var(--lf-color-bg,#0a0a0a);border-top:1px solid var(--lf-color-border,#65501f)}
  .academy-reviews-heading{display:flex;align-items:center;justify-content:space-between;gap:24px;margin-bottom:28px}
  .academy-reviews-heading h2{font:900 clamp(25px,2.5vw,40px)/1.12 'Fira Sans Extra Condensed',sans-serif}
  .academy-reviews-heading p:not(.public-eyebrow){color:var(--lf-color-muted,#bdbdbd);margin-top:8px}
  .academy-reviews-summary{display:flex;flex-direction:column;align-items:flex-end;gap:5px;flex-shrink:0}
  .academy-reviews-summary strong{font:900 36px/1 'Fira Sans Extra Condensed',sans-serif;color:var(--public-gold)}
  .academy-reviews-summary span{color:var(--lf-color-muted,#bdbdbd);font-size:12px}
  .academy-review-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:18px}
  .academy-review-card{display:flex;flex-direction:column;gap:14px;min-width:0;padding:27px 24px;margin:0;background:var(--lf-color-surface,#181818);border:1px solid var(--lf-color-border,#5e4d2d)}
  .academy-review-stars{color:var(--public-gold);font-size:23px;letter-spacing:.06em}
  .academy-review-card h3{font:800 24px/1.15 'Fira Sans Extra Condensed',sans-serif}
  .academy-review-body{font-size:15px;line-height:1.7;color:var(--lf-color-text,#ececec);overflow-wrap:anywhere}
  .academy-review-card footer{margin-top:auto;border-top:1px solid var(--lf-color-border,#444444);padding-top:14px;display:flex;flex-direction:column;gap:5px}
  .academy-review-card footer strong{color:var(--lf-color-text,#ffffff);font-size:14px}
  .academy-review-card footer span{color:var(--lf-color-muted,#bbbbbb);font-size:12px}
  .academy-review-response{padding:14px;background:var(--lf-color-bg,#101010);border-left:3px solid var(--public-gold)}
  .academy-review-response strong{font-size:11px;letter-spacing:.05em;color:var(--public-gold)}
  .academy-review-response p{margin-top:6px;color:var(--lf-color-muted,#cccccc);font-size:13px;line-height:1.6}
  @media(max-width:1000px){.academy-review-grid{grid-template-columns:repeat(2,minmax(0,1fr))}}
  @media(max-width:650px){.academy-review-grid{grid-template-columns:1fr}.academy-reviews-heading{align-items:flex-start;flex-direction:column}.academy-reviews-summary{align-items:flex-start}.academy-review-card{padding:21px 18px}}
  .academy-key-figures{background:var(--lf-color-bg,#090a0b);border-block:1px solid var(--lf-color-border,#3c3528)}
  .academy-stats-grid{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:20px}
  .academy-stats-grid>div{padding:25px 15px;border-left:2px solid var(--public-gold);background:var(--lf-color-surface,#151515);display:flex;flex-direction:column;gap:7px}
  .academy-stats-grid strong{color:var(--public-gold);font:900 clamp(32px,3.3vw,52px)/1 'Fira Sans Extra Condensed',sans-serif}
  .academy-stats-grid span{color:var(--lf-color-muted,#d2d2d2);font-size:13px;font-weight:700}
  .academy-philosophy{display:grid;grid-template-columns:minmax(0,1.08fr) minmax(0,.92fr);gap:45px;align-items:center;background:var(--lf-color-surface,#101111)}
  .academy-philosophy h2,.academy-enquiry h2{font:900 clamp(27px,2.75vw,45px)/1.12 'Fira Sans Extra Condensed',sans-serif}
  .academy-philosophy em{color:var(--public-gold)}
  .academy-philosophy-copy>p:not(.public-eyebrow),.academy-enquiry p:not(.public-eyebrow){line-height:1.7;color:var(--lf-color-muted,#d0d0d0);max-width:67ch;margin:20px 0}
  .academy-philosophy ul{padding:0;list-style:none;display:grid;gap:14px;margin:24px 0}
  .academy-philosophy li{border-left:3px solid var(--public-gold);padding-left:15px;font-size:15px;line-height:1.5;color:var(--lf-color-text,#e7e7e7)}
  .academy-philosophy-art{overflow:hidden;min-height:300px;align-self:stretch}
  .academy-philosophy-art :global(img){width:100%;height:100%;object-fit:cover}
  .academy-enquiry{background:linear-gradient(130deg,var(--lf-color-surface,#12110d),var(--lf-color-bg,#080808));border-block:1px solid var(--lf-color-border,#80662b);display:grid;grid-template-columns:repeat(2,minmax(0,1fr));align-items:start;gap:clamp(24px,5vw,64px)}
  .academy-enquiry-form{min-width:0;padding:0 clamp(16px,2vw,28px) 20px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius)}
  .academy-enquiry-actions{display:flex;flex-wrap:wrap;gap:15px;flex-shrink:0}
  @media(max-width:900px){.academy-stats-grid{grid-template-columns:repeat(2,minmax(0,1fr))}.academy-philosophy{grid-template-columns:1fr}.academy-philosophy-art{max-height:330px}.academy-enquiry{grid-template-columns:minmax(0,1fr)}}
  @media(max-width:500px){.academy-key-figures,.academy-philosophy,.academy-enquiry{padding:30px 18px}.academy-stats-grid{gap:9px}.academy-stats-grid>div{padding:17px 9px}.academy-stats-grid span{font-size:11px}.academy-enquiry-actions{width:100%;flex-direction:column}.academy-enquiry-actions>a{justify-content:center}}

  /* Academy source-image composition: short visual hero, factual programme
     strip, city→location age tiles, player development, membership banner.
     Operational stats, fixtures, editorial destinations remain below. */
  :global(.public-site[data-route="/academy"]) .academy-description{
    max-width:48ch;font-size:clamp(13px,1vw,15px);line-height:1.44;margin:10px 0 14px;
  }
  :global(.public-site[data-route="/academy"]) .academy-actions{gap:9px}
  :global(.public-site[data-route="/academy"]) .academy-actions .public-button{min-height:40px;padding:10px 15px;font-size:13px}
  .academy-program-overview{
    display:grid;grid-template-columns:minmax(205px,.8fr) minmax(220px,1fr) minmax(0,2.2fr);
    align-items:center;gap:20px;padding:15px clamp(24px,3vw,45px);
    min-height:75px;background:var(--lf-color-bg,#0c0d0d);border-block:1px solid var(--lf-color-border,#564524);
  }
  .academy-program-overview h2 {margin:0}
  .academy-program-overview>p{margin:0;max-width:53ch;font-size:12px;line-height:1.45;color:var(--lf-color-text,#dddddd)}
  .academy-program-facts{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));align-items:stretch}
  .academy-program-facts>div{
    display:flex;align-items:center;gap:8px;padding:0 10px;
    border-left:1px solid var(--lf-color-border,#777777);font-family:'Fira Sans Extra Condensed',sans-serif;
  }
  .academy-program-facts :global(svg){color:var(--public-gold);flex-shrink:0}
  .academy-program-facts>div>span{font-size:12px;font-weight:800}
  .academy-program-facts strong{display:block;font:400 11px/1.4 'Fira Sans',sans-serif;color:var(--lf-color-text,#dddddd);overflow-wrap:anywhere}
  .academy-age-groups{background:var(--lf-color-surface,#101111);padding:18px clamp(20px,2.7vw,43px) 22px}
  .academy-age-heading{display:flex;align-items:center;justify-content:space-between;gap:15px;border-bottom:1px solid var(--lf-color-border,#3c3429);padding-bottom:12px}
  .academy-age-heading h2{font:900 clamp(20px,1.6vw,26px)/1 'Fira Sans Extra Condensed',sans-serif;margin:0}
  .academy-age-heading>a{display:flex;align-items:center;gap:9px;color:var(--public-gold);font:800 13px 'Fira Sans Extra Condensed',sans-serif;text-decoration:none}
  .academy-landing-city-index{
    display:flex;align-items:center;flex-wrap:wrap;gap:9px;
    padding:14px 0 5px;margin:0;
  }
  .academy-landing-city-index a{
    display:inline-flex;align-items:center;min-height:44px;padding:10px 16px;
    border:1px solid var(--lf-color-border,#876b38);border-radius:0 8px 0 5px;
    background:linear-gradient(140deg,var(--lf-color-surface,#242117),var(--lf-color-surface,#141515));color:var(--lf-color-accent,#f9d68d);
    font:800 14px/1.2 'Fira Sans Extra Condensed',sans-serif;
    text-decoration:none;
  }
  .academy-landing-city-index a:is(:hover,:focus-visible){
    color:var(--lf-color-bg,#080909);background:var(--public-gold);border-color:var(--public-gold);
  }
  .academy-landing-city-index a:focus-visible{outline:3px solid var(--lf-color-text,#ffffff);outline-offset:3px}
  .academy-city-block{padding:8px 0 12px;border-bottom:1px solid var(--lf-color-border,#34322b);scroll-margin-top:calc(var(--public-header,64px) + 14px)}
  .academy-city-heading{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:10px}
  .academy-city-heading a{
    display:inline-flex;align-items:center;gap:7px;min-height:44px;
    color:var(--public-gold);font:800 13px/1.2 'Fira Sans Extra Condensed',sans-serif;
    text-decoration:none;
  }
  .academy-city-heading a:is(:hover,:focus-visible){color:var(--lf-color-text,#ffffff);text-decoration:underline;text-underline-offset:3px}
  .academy-city-heading a:focus-visible{outline:2px solid var(--public-gold);outline-offset:3px}
  .academy-city-label{scroll-margin-top:calc(var(--public-header,64px) + 14px)}
  .academy-location-block{padding:10px 0 6px;scroll-margin-top:calc(var(--public-header,64px) + 14px)}
  .academy-location-block>h4{
    display:flex;gap:8px;align-items:center;
    font:800 17px/1.3 'Fira Sans Extra Condensed',sans-serif;
    color:var(--lf-color-text,#f3f2ed);margin:0 0 11px;
  }
  .academy-location-block>h4::before{
    content:"";width:var(--club-title-mark);height:1em;flex:none;background:var(--public-gold);
  }
  .academy-age-card:focus-within{border-color:var(--public-gold);box-shadow:0 0 0 1px var(--public-gold)}
  .academy-age-card :is(a,summary):focus-visible{outline:3px solid var(--lf-color-text,#ffffff);outline-offset:3px}
  .academy-unassigned-block{
    padding:20px 18px;margin:18px 0 4px;
    background:linear-gradient(130deg,var(--lf-color-surface,#1e1a14),var(--lf-color-surface,#111313));
    border:1px solid var(--lf-color-border,#8c7549);border-left:4px solid var(--public-gold);
  }
  .academy-unassigned-block h3{
    margin:0 0 8px;color:var(--public-gold);
    font:800 clamp(19px,1.75vw,26px)/1.16 'Fira Sans Extra Condensed',sans-serif;
  }
  .academy-unassigned-block>p{font-size:13px;line-height:1.6;color:var(--lf-color-muted,#ded8cc);max-width:75ch;margin:0 0 16px}
  .academy-city-block{margin-top:12px}
  .academy-city-label{font:800 14px 'Fira Sans Extra Condensed',sans-serif;color:var(--public-gold);margin:0 0 9px}
  .academy-location-block{margin:0 0 10px}
  .academy-location-block>h4{font-size:12px;margin:0 0 7px;color:var(--lf-color-text,#ececec)}
  .academy-age-grid{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:14px}
  .academy-age-card{min-width:0;position:relative;overflow:hidden;border:1px solid var(--lf-color-border,#62605b);background:var(--lf-color-surface,#121212);min-height:143px}
  .academy-age-card>:global(img){position:absolute;inset:0;width:100%;height:100%;object-fit:cover;filter:brightness(.72)}
  .academy-age-card::before{content:"";pointer-events:none;position:absolute;inset:0;z-index:1;background:linear-gradient(90deg,color-mix(in srgb,var(--lf-color-bg,#050606) 94.902%,transparent),transparent 83%),linear-gradient(0deg,color-mix(in srgb,var(--lf-color-bg,#050606) 60.392%,transparent),transparent 45%)}
  .academy-age-caption{position:relative;z-index:2;min-height:143px;padding:12px 14px 9px;display:flex;flex-direction:column;align-items:flex-start}
  .academy-age-caption h5{font:900 clamp(29px,2.3vw,40px)/1 'Fira Sans Extra Condensed',sans-serif;margin:0 0 4px}
  .academy-age-caption h5>a{color:var(--lf-color-text,#ffffff);text-decoration:none}
  .academy-age-caption h5 span{font-size:16px;color:var(--public-gold)}
  .academy-age-caption strong{font:900 15px 'Fira Sans Extra Condensed',sans-serif;color:var(--public-gold)}
  .academy-age-caption>span{font:500 12px 'Fira Sans',sans-serif;color:var(--lf-color-text,#ffffff)}
  .academy-card-arrow{display:grid;place-items:center;margin-top:auto;width:34px;height:26px;border:1px solid var(--lf-color-text,#ffffff);color:var(--lf-color-text,#ffffff)!important;text-decoration:none}
  .academy-age-details{position:relative;z-index:2;padding:7px 14px;font-size:12px;background:color-mix(in srgb,var(--lf-color-bg,#0b0b0b) 96.078%,transparent)}
  .academy-age-details summary{cursor:pointer;color:var(--public-gold)}
  .academy-age-details p{margin:6px 0;color:var(--lf-color-text,#dddddd)}
  .academy-published-empty{display:flex;align-items:center;justify-content:space-between;gap:15px;padding:18px 0}
  .academy-published-empty p{color:var(--lf-color-muted,#bbbbbb);font-size:13px;margin:0}
  .academy-editorial-bands {
    container-type: inline-size;
    width: 100%;
  }
  :global(.public-site[data-route="/academy"]) .academy-philosophy {
    grid-template-columns: minmax(0, 7fr) minmax(0, 3fr);
    gap: 0;
    max-width: none;
    min-height: clamp(265px, 19.5cqi, 410px);
    margin: 0;
    padding: 0;
    border-block: 1px solid var(--lf-color-border);
    background: var(--lf-color-bg);
  }
  .academy-philosophy-copy { padding: clamp(20px, 2.05cqi, 40px) clamp(20px, 2.65cqi, 52px); }
  .academy-philosophy h2 { font-size: clamp(25px, 2cqi, 36px); }
  .academy-philosophy-copy > p:not(.public-eyebrow) { max-width: 510px; font-size: 13px; line-height: 1.5; margin: 10px 0; }
  .academy-philosophy ul { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 7px 18px; margin: 12px 0; }
  .academy-philosophy li { font-size: 13px; padding-left: 10px; }
  .academy-philosophy-art, .academy-fees-art {
    position: relative;
    min-height: 0;
    max-height: none;
    overflow: hidden;
  }
  .academy-philosophy-art { clip-path: polygon(8% 0, 100% 0, 100% 100%, 0 100%); }
  .academy-fees-art { clip-path: polygon(0 0, 100% 0, 90% 100%, 0 100%); }
  .academy-philosophy-art :global(img), .academy-fees-art :global(img) {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    object-fit: cover;
    object-position: center;
  }
  .academy-reference-fees {
    display: grid;
    grid-template-columns: minmax(0, 30fr) minmax(0, 70fr);
    min-height: clamp(250px, 22cqi, 440px);
    margin: 0;
    padding: 0;
    background: var(--public-gold);
    color: var(--lf-color-bg);
  }
  .academy-fees-copy {
    display: grid;
    grid-template-columns: minmax(0, 1.4fr) minmax(0, 1fr) auto;
    align-items: center;
    gap: clamp(16px, 2.4cqi, 44px);
    padding: 24px clamp(16px, 1.6cqi, 32px) 24px 10px;
  }
  .academy-fees-heading { background: var(--lf-color-bg); padding: 12px 16px; justify-self: start; }
  .academy-fees-heading h2 { margin: 0; }
  .academy-fees-copy > p { margin: 0; max-width: 29ch; font-size: 13px; line-height: 1.35; color: inherit; }
  .academy-fees-action {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    gap: 10px;
    min-height: 44px;
    padding: 10px 15px;
    background: var(--lf-color-bg);
    color: var(--lf-color-text);
    text-decoration: none;
    font: 800 14px/1.2 var(--club-display);
  }
  .academy-fees-action :global(svg) { transition: transform 160ms ease; }
  .academy-fees-action:is(:hover, :focus-visible) :global(svg) { transform: translateX(3px); }
  .academy-fees-action:focus-visible { outline: 2px solid var(--lf-color-bg); outline-offset: 3px; }
  @media (prefers-reduced-motion: reduce) {
    .academy-fees-action :global(svg) { transition: none; }
    .academy-fees-action:is(:hover, :focus-visible) :global(svg) { transform: none; }
  }
  @container (max-width: 920px) {
    .academy-fees-copy { grid-template-columns: minmax(0, 1fr) auto; gap: 12px 24px; }
    .academy-fees-heading { grid-column: 1 / -1; }
  }
  @media(max-width:1200px){
    .academy-program-overview{grid-template-columns:1fr;gap:12px}
    .academy-program-facts{max-width:100%}
    .academy-age-grid{grid-template-columns:repeat(2,minmax(0,1fr))}
  }
  @media(max-width:700px){
    .academy-program-overview{padding:20px 16px;gap:10px}
    .academy-program-facts{grid-template-columns:1fr;gap:9px}
    .academy-program-facts>div{padding:8px 0;border-left:0;border-top:1px solid var(--lf-color-border,#444444)}
    .academy-age-groups{padding:20px 16px}
    .academy-landing-city-index{
      flex-wrap:nowrap;overflow-x:auto;padding:12px 1px;
      scrollbar-width:thin;overscroll-behavior-inline:contain;
      scroll-padding-inline:12px;
    }
    .academy-landing-city-index a{flex:none}
    .academy-city-heading{align-items:flex-start}
    .academy-unassigned-block{padding:18px 14px;margin-inline:0}
    .academy-age-grid{grid-template-columns:1fr}
    .academy-age-heading{align-items:flex-start;flex-direction:column}
    .academy-age-card{min-height:170px}
    .academy-age-caption{min-height:170px}
    :global(.public-site[data-route="/academy"]) .academy-philosophy{grid-template-columns:1fr}
    .academy-philosophy ul{grid-template-columns:1fr}
    .academy-philosophy-art{height:clamp(150px,40vw,230px);clip-path:none;}
    .academy-reference-fees{grid-template-columns:1fr}
    .academy-fees-art{height:clamp(160px,48vw,240px);clip-path:none;}
    .academy-fees-copy{grid-template-columns:1fr;justify-items:start;padding:24px 20px;gap:16px}
    .academy-fees-copy p{max-width:48ch}
    .academy-published-empty{align-items:flex-start;flex-direction:column}
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro {
    position:relative;isolation:isolate;overflow:hidden;
    display:grid;place-items:end start;
    grid-template-columns:minmax(0,1fr);
    gap:0;padding:0;min-height:clamp(360px,35vw,510px);
    background:var(--lf-color-bg);
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro::before {
    display:block;position:absolute;inset:0;z-index:1;content:"";
    background:linear-gradient(90deg,var(--lf-color-bg),color-mix(in srgb,var(--lf-color-bg) 86%,transparent) 50%,transparent 100%);
    pointer-events:none;
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro > :global(.academy-hero-image) {
    position:absolute;inset:0;width:100%;height:100%;
    object-fit:cover;object-position:center 42%;filter:none;
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro-copy {
    grid-area:1/1;position:relative;z-index:2;
    min-width:0;width:100%;max-width:min(100%,var(--lf-layout-page-max-width,1280px));margin-inline:auto;
    padding:clamp(30px,6.5vw,90px) var(--club-page-padding) clamp(30px,5vw,68px);
    background:none;text-shadow:none;
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro h1 {
    max-width:15ch;margin:0;font:800 clamp(38px,5.8vw,82px)/.93 var(--club-display);letter-spacing:-.03em;
    text-transform:uppercase;overflow-wrap:anywhere;
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro .academy-description {
    max-width:53ch;color:var(--lf-color-text);font-size:clamp(15px,1.25vw,18px);line-height:1.55;
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-actions {
    display:flex;flex-wrap:wrap;gap:12px;
    margin:24px 0 0;padding:0;background:transparent;border:0;
  }
  :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-actions .public-button {min-height:44px}
  .academy-explore {
    max-width:min(100%,var(--lf-layout-page-max-width,1280px));margin-inline:auto;
    padding:clamp(34px,5vw,68px) var(--club-page-padding);
    scroll-margin-top:var(--public-header,64px);
  }
  .academy-section-heading { margin: 0 0 clamp(20px, 3vw, 34px); }
  .academy-section-heading h2 { margin: 0; }
  .academy-destination {min-width:0;overflow-wrap:anywhere}
  .academy-age-grid {gap:var(--club-card-gap)}
  .academy-age-card {border-radius:var(--club-card-radius)}
  @media(max-width:767px){
    :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro::before {
      background:linear-gradient(0deg,var(--lf-color-bg) 2%,color-mix(in srgb,var(--lf-color-bg) 84%,transparent) 68%,color-mix(in srgb,var(--lf-color-bg) 24%,transparent));
    }
    :global(.public-site[data-experience="club"][data-route="/academy"]) .academy-intro-copy {padding:52px var(--club-page-padding) 30px}
  }
  .academy-age-card .academy-age-caption{min-height:clamp(184px,20vw,290px);padding:20px;gap:6px}
  .academy-age-caption .academy-card-arrow{min-width:44px;min-height:44px;border-color:var(--lf-color-accent);color:var(--lf-color-accent)!important}
  .academy-age-card .academy-age-details{font-size:15px;line-height:1.5}
  .academy-age-card .academy-age-details summary{display:flex;align-items:center;gap:8px;min-height:44px}
  .academy-age-details summary::after{content:'+';margin-left:auto}
  .academy-age-details[open] summary::after{content:'−'}
</style>
