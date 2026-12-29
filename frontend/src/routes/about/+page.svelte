<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import PublicSectionLinks from '../../lib/public/PublicSectionLinks.svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import type { PublicIconName } from '../../lib/public/icon-types';
  import type { PublicPageData } from '../../lib/public/types';
  let { data }: { data: PublicPageData & {aboutIntro: {heading:string;description:string}|null; aboutHistory: {heading:string;paragraphs:[string,string,string]}|null} } = $props();
  const city = $derived(data.site?.club?.organization_id === data.organization ? data.site.club.city?.trim() : null);
  const values: {icon: PublicIconName;title:string;desc:string}[] = [{"title": "Αριστεία", "desc": "Επιδιώκουμε την αριστεία σε όλα όσα κάνουμε, εντός και εκτός γηπέδου.", "icon": "trophy"}, {"title": "Πάθος", "desc": "Το ποδόσφαιρο είναι περισσότερο από ένα παιχνίδι - είναι το πάθος και ο τρόπος ζωής μας.", "icon": "heart"}, {"title": "Φιλοδοξία", "desc": "Θέτουμε υψηλούς στόχους και εργαζόμαστε ακούραστα για να τους επιτύχουμε.", "icon": "target"}];
</script>
<svelte:head>
  <title>Η ιστορία και οι αξίες μας | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Γνωρίστε την ιστορία, τις αξίες και την ταυτότητα της ομάδας ΛΕΥΤΕΡΙΑ FC, της ποδοσφαιρικής ομάδας και ακαδημίας στην Κύπρο." />
  <meta property="og:title" content="Η ιστορία και οι αξίες μας | ΛΕΥΤΕΡΙΑ FC" />
  <meta property="og:description" content="Γνωρίστε την ιστορία, τις αξίες και την ταυτότητα της ομάδας ΛΕΥΤΕΡΙΑ FC, της ποδοσφαιρικής ομάδας και ακαδημίας στην Κύπρο." />
  <meta property="og:type" content="website" />
  <meta property="og:site_name" content="ΛΕΥΤΕΡΙΑ FC" />
  <meta property="og:locale" content="el_CY" />
  <meta property="og:url" content="https://lefteriafc.cy/about" />
  <meta property="og:image" content="https://lefteriafc.cy/club/logo512.png" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="Η ιστορία και οι αξίες μας | ΛΕΥΤΕΡΙΑ FC" />
  <meta name="twitter:description" content="Γνωρίστε την ιστορία, τις αξίες και την ταυτότητα της ομάδας ΛΕΥΤΕΡΙΑ FC, της ποδοσφαιρικής ομάδας και ακαδημίας στην Κύπρο." />
  <meta name="twitter:image" content="https://lefteriafc.cy/club/logo512.png" />
</svelte:head>
<PublicShell site={data.site} organization={data.organization} navigationGroups={data.navigationGroups} branding={data.branding}>
  <div class="source-about pt-24 min-h-screen" data-testid="about-page">

    <section class="about-intro about-dark-surface">
      <div class="max-w-7xl mx-auto">
        <span class="badge badge-secondary mb-4">Ο ΣΥΛΛΟΓΟΣ</span>
        <h1 class="text-4xl md:text-5xl about-copy-primary mb-6">
          {#if data.aboutIntro}{data.aboutIntro.heading}{:else}Σχετικά με την <span class="about-brand-accent">ΛΕΥΤΕΡΙΑ FC</span>{/if}
        </h1>
        <p class="text-xl about-copy-body max-w-3xl">
          {data.aboutIntro?.description ?? 'Ιδρύθηκε το 2024, η ΛΕΥΤΕΡΙΑ FC ενσαρκώνει το πνεύμα του πάθους, της αριστείας και της κοινότητας στο κυπριακό ποδόσφαιρο.'}
        </p>
        <div class="about-community-actions">
          <a class="public-button" href="/join">Δοκιμαστικά Ακαδημίας <PublicIcon name="arrow" size={17} /></a>
          <a class="public-button public-button-outline" href="/events">Εκδηλώσεις <PublicIcon name="arrow" size={17} /></a>
        </div>
      </div>
      <span class="about-city" aria-hidden="true">{city?.toLocaleUpperCase('el-CY') || 'ΛΕΜΕΣΟΣ'}</span>
    </section>
    <PublicSectionLinks label="Γνώρισε τον σύλλογο" links={[
      {label:'Ιστορία', href:'#club-history', icon:'clock'},
      {label:'Αξίες', href:'#club-values', icon:'shield'},
      {label:'Έδρα', href:'#club-ground', icon:'pin'}
    ]} />

    <section id="club-history" class="py-10 md:py-20 px-4 md:px-6 about-history">
      <div class="max-w-7xl mx-auto grid lg:grid-cols-2 gap-6 lg:gap-12 items-center">
        <div>
          <p data-section-eyebrow>Η ταυτότητα του συλλόγου</p>
          <h2 class="text-4xl about-copy-primary mb-6 section-heading" data-section-title>{data.aboutHistory?.heading ?? 'Η Ιστορια μας'}</h2>
          <div class="space-y-4 about-copy-body">
            {#if data.aboutHistory}
              {#each data.aboutHistory.paragraphs as paragraph, index (index)}
                <p>{paragraph}</p>
              {/each}
            {:else}
            <p>
              Η ΛΕΥΤΕΡΙΑ FC ιδρύθηκε με όραμα να δημιουργήσει έναν ποδοσφαιρικό σύλλογο που συνδυάζει
              την επαγγελματική αριστεία με τις κοινοτικές αξίες. Το περιστέρι στο έμβλημά μας
              συμβολίζει την ελευθερία και την ειρήνη, ενώ το στεφάνι δάφνης αντιπροσωπεύει
              τη νίκη και το επίτευγμα.
            </p>
            <p>
              Με έδρα τη Λεμεσό της Κύπρου, αγωνιζόμαστε στον Α' Όμιλο του ΠΑΑΟΚ.
            </p>
            <p>
              Το όνομά μας "ΛΕΥΤΕΡΙΑ" σημαίνει "Ελευθερία" στα ελληνικά, αντιπροσωπεύοντας τη
              φιλοσοφία μας για ελεύθερο, επιθετικό ποδόσφαιρο και την ελευθερία που δίνουμε
              στους παίκτες μας να εκφραστούν.
            </p>
            {/if}
          </div>
        </div>
        <div class="relative">
          <PublicImage
            src={data.site?.club?.logo_url || "/club/logo512.png"}
            alt="Έμβλημα ΛΕΥΤΕΡΙΑ FC"
            class="w-full max-w-md mx-auto"
          />
        </div>
      </div>
    </section>


    <section id="club-values" class="py-10 md:py-20 px-4 md:px-6 about-dark-surface about-values">
      <div class="max-w-7xl mx-auto">
        <p class="text-center" data-section-eyebrow>Η φιλοσοφία μας</p>
        <h2 class="text-4xl about-copy-primary mb-12 text-center" data-section-title>Οι Αξιες μας</h2>
        <div class="grid md:grid-cols-3 gap-8">
          {#each values as value, i}
<div class="card p-8 text-center">
              <PublicIcon name={value.icon} size={48} />
              <h3 class="text-2xl about-copy-primary mb-3">{value.title}</h3>
              <p class="about-copy-dim">{value.desc}</p>
            </div>
{/each}
        </div>
      </div>
    </section>


    <section id="club-ground" class="py-10 md:py-20 px-4 md:px-6">
      <div class="max-w-7xl mx-auto">
        <div class="grid lg:grid-cols-2 gap-6 lg:gap-12 items-center">
          <div>
            <p data-section-eyebrow>Έδρα</p>
            <h2 class="text-4xl about-copy-primary mb-6 section-heading" data-section-title>Γηπεδο Αετου</h2>
            <div class="space-y-4 about-copy-body">
              <p>
                Η έδρα μας, το Γήπεδο Αετού, βρίσκεται στην καρδιά της Λεμεσού.
                Το γήπεδο διαθέτει σύγχρονες εγκαταστάσεις και φιλοξενεί τους
                εντός έδρας αγώνες της ομάδας μας.
              </p>
              <ul class="space-y-2">
                <li class="flex items-center gap-3">
                  <PublicIcon name="star" size={18} />
                  <span>Φυσικός χλοοτάπητας</span>
                </li>
                <li class="flex items-center gap-3">
                  <PublicIcon name="star" size={18} />
                  <span>Σύγχρονες προπονητικές εγκαταστάσεις</span>
                </li>
                <li class="flex items-center gap-3">
                  <PublicIcon name="star" size={18} />
                  <span>Αποδυτήρια υψηλών προδιαγραφών</span>
                </li>
                <li class="flex items-center gap-3">
                  <PublicIcon name="star" size={18} />
                  <span>Χώροι φιλοξενίας θεατών</span>
                </li>
              </ul>
            </div>
            <a class="ground-schedule" href="/team?tab=schedule">Πρόγραμμα αγώνων <PublicIcon name="arrow" size={18}/></a>
          </div>
          <div class="aspect-video about-image-surface rounded-none overflow-hidden">
            <svg class="ground-markings" aria-hidden="true" viewBox="0 0 320 180" fill="none" stroke="currentColor" stroke-width="1.5">
              <path d="M20 14H300V166H20ZM160 14V166M20 48H62V132H20ZM300 48H258V132H300ZM20 69H37V111H20ZM300 69H283V111H300Z"/>
              <circle cx="160" cy="90" r="22"/><circle cx="160" cy="90" r="2" fill="currentColor"/>
            </svg>
            <PublicImage
              src={data.site?.club?.stadium_image_url || 'https://customer-assets.emergentagent.com/job_club-academy-portal/artifacts/vq6hm4ij_unnamed%20%282%29.webp'}
              alt="Γήπεδο Αετού"
              class="w-full h-full object-cover"
            />
          </div>
        </div>
      </div>
    </section>
  </div>
</PublicShell>

<style>
  /* Legacy Tailwind paint classes previously bypassed published design colors.
     These semantic roles keep the source composition and original fallbacks. */
  .about-dark-surface { background:var(--lf-color-bg,#0a0a0a); }
  .about-image-surface { background:var(--lf-color-surface,#1f1f1f); }
  .about-brand-accent { color:var(--lf-color-accent,#f6bb38); }
  .about-copy-primary { color:var(--lf-color-text,#ffffff); }
  .about-copy-body { color:var(--lf-color-muted,#d4d4d8); }
  .about-copy-dim { color:var(--lf-color-muted,#a1a1aa); }
  :global(.public-site[data-route="/about"]) .source-about .about-intro:first-child {
    display:grid;
    grid-template-columns:minmax(0,1.35fr) minmax(0,1fr);
    gap:clamp(16px,3vw,40px);
    align-items:center;
    padding:clamp(45px,6vw,94px) var(--club-page-padding,5vw);
    background:
      linear-gradient(95deg,var(--lf-color-bg) 14%,color-mix(in srgb,var(--lf-color-bg) 80%,transparent) 55%,transparent),
      linear-gradient(0deg,color-mix(in srgb,var(--lf-color-bg) 29%,transparent),color-mix(in srgb,var(--lf-color-bg) 73%,transparent)),
      url('/club/harbour.svg') center bottom/cover no-repeat;
  }
  .source-about .about-intro > div {min-width:0;margin:0}
  .source-about .about-intro .badge {color:var(--lf-color-accent);font-weight:800;letter-spacing:.08em}
  :global(.public-site[data-route="/about"]) .source-about .about-intro:first-child h1 {
    font:800 clamp(40px,5.6vw,82px)/.98 var(--club-display);
    letter-spacing:-.02em;overflow-wrap:anywhere;max-width:18ch;text-wrap:balance;
  }
  .about-city {
    justify-self:center;min-width:0;max-width:100%;text-align:center;overflow-wrap:anywhere;text-wrap:balance;
    border-bottom:4px solid var(--lf-color-accent);
    color:var(--lf-color-text);
    font:italic 900 clamp(36px,6vw,96px)/1.2 var(--club-display);
    text-shadow:0 3px 20px var(--lf-color-bg);
  }
  .source-about section[id] {scroll-margin-top:calc(var(--public-header,64px) + 10px)}
  .ground-schedule {
    display:inline-flex;align-items:center;gap:12px;min-height:44px;
    margin-top:12px;color:var(--lf-color-accent);font-weight:700;text-underline-offset:5px;
  }
  .about-image-surface {position:relative}
  .ground-markings {width:100%;height:100%;color:var(--lf-color-accent)}
  .about-image-surface :global(img) {position:absolute;inset:0}
  .about-image-surface :global(img[data-fallback="true"]) {display:none}
  .about-community-actions {display:flex;flex-wrap:wrap;gap:8px;margin-block-start:18px}
  /* About used a legacy text-4xl utility without a matching public sizing
     rule, leaving section H2 at 16–18px. Use the shared Academy section
     hierarchy, without changing body copy, imagery or page layout. */
  .source-about h2 {
    font-family:'Fira Sans Extra Condensed',sans-serif;
    font-size:clamp(22px,2vw,29px);
    font-weight:700;
    line-height:1.2;
    text-wrap:balance;
    overflow-wrap:anywhere;
  }
  .source-about section[id] > .max-w-7xl {max-width:var(--club-page-width);margin-inline:auto;}
  .source-about section[id] {padding-inline:var(--club-page-padding)}
  .source-about .about-community-actions {gap:12px;}
  .about-history>.max-w-7xl {
    display:grid;grid-template-columns:minmax(0,1.3fr) minmax(0,.7fr);
    gap:var(--lf-layout-section-gap,36px);
  }
  .about-history .about-copy-body {max-width:64ch;line-height:1.75}
  .about-history .relative {
    border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);
    background:var(--lf-color-surface);padding:clamp(14px,4vw,36px)
  }
  .about-values .card {
    min-width:0;text-align:start;border-radius:var(--club-card-radius);
    border-block-start:3px solid var(--lf-color-accent);padding:clamp(16px,2.4vw,32px);
  }
  .about-values .card p {max-width:52ch;line-height:1.6}
  .about-values .card :global(svg) {color:var(--lf-color-accent);margin-inline:0;margin-block-end:16px}
  @media(max-width:767px){
    .about-history>.max-w-7xl,
    :global(.public-site[data-route="/about"]) .source-about .about-intro:first-child {grid-template-columns:minmax(0,1fr)}
    .about-city {display:none}
    .about-community-actions a {flex:1 1 152px}
    .source-about .about-intro .about-copy-body {color:var(--lf-color-text);line-height:1.55}
  }
</style>
