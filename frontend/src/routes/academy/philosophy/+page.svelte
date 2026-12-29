<script lang="ts">
  import AcademyCover from '../../../lib/public/AcademyCover.svelte';
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import PublicSectionLinks from '../../../lib/public/PublicSectionLinks.svelte';
  import PublicIcon from '../../../lib/public/PublicIcon.svelte';
  import type { PublicIconName } from '../../../lib/public/icon-types';
  import type { PublicPageData } from '../../../lib/public/types';

  let { data }: { data: PublicPageData & { editorialLead: string|null } } = $props();

  // Source-parity content: Lefteria-FC/frontend/src/pages/AcademyPhilosophyPage.jsx.
  const values: { icon: PublicIconName; title: string; description: string }[] = [
    { icon: 'heart', title: 'ΠΑΘΟΣ', description: 'Καλλιεργούμε την αγάπη για το ποδόσφαιρο. Κάθε προπόνηση είναι μια ευκαιρία να ζήσεις τη χαρά του αθλήματος.' },
    { icon: 'shield', title: 'ΠΕΙΘΑΡΧΙΑ', description: 'Μαθαίνουμε στους νέους αθλητές τη σημασία της δέσμευσης, της συνέπειας και του σεβασμού.' },
    { icon: 'users', title: 'ΟΜΑΔΙΚΟΤΗΤΑ', description: 'Το ποδόσφαιρο είναι ομαδικό άθλημα. Χτίζουμε δεσμούς, εμπιστοσύνη και συνεργασία.' },
    { icon: 'target', title: 'ΑΝΑΠΤΥΞΗ', description: 'Κάθε παίκτης έχει ατομικό πλάνο ανάπτυξης. Εστιάζουμε στη βελτίωση, όχι μόνο στο αποτέλεσμα.' },
    { icon: 'star', title: 'ΑΡΙΣΤΕΙΑ', description: 'Στοχεύουμε στο υψηλότερο επίπεδο σε ό,τι κάνουμε, από την προπόνηση μέχρι τη συμπεριφορά.' },
    { icon: 'zap', title: 'ΚΑΙΝΟΤΟΜΙΑ', description: 'Χρησιμοποιούμε σύγχρονες μεθόδους προπόνησης και τεχνολογία για την ανάπτυξη των αθλητών.' }
  ];

  const approaches = [
    { title: 'Εξατομικευμένη ανάπτυξη', description: 'Κάθε παίκτης αξιολογείται ξεχωριστά. Δημιουργούμε ατομικά πλάνα ανάπτυξης με βάση τις ανάγκες και τα δυνατά σημεία του κάθε αθλητή.' },
    { title: 'Δομημένο πρόγραμμα', description: 'Ακολουθούμε ένα επιστημονικά τεκμηριωμένο πρόγραμμα προπόνησης που εξελίσσεται ανάλογα με την ηλικία και το επίπεδο κάθε ομάδας.' },
    { title: 'Ασφαλές περιβάλλον', description: 'Η ασφάλεια και η ευημερία των αθλητών μας είναι η πρώτη μας προτεραιότητα. Κάθε παιδί πρέπει να νιώθει ασφαλές.' },
    { title: 'Συνεργασία με γονείς', description: 'Οι γονείς είναι αναπόσπαστο μέρος της διαδρομής. Παρέχουμε τακτική ενημέρωση, αξιολογήσεις και ανοιχτή επικοινωνία.' }
  ];
</script>

<svelte:head>
  <title>Η ΦΙΛΟΣΟΦΙΑ ΜΑΣ | ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Οι αξίες και η προπονητική προσέγγιση της Ακαδημίας Λευτεριά FC." />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc_academy" navigationGroups={data.navigationGroups}>
  <div class="academy-philosophy" data-testid="philosophy-page">
    <section class="philosophy-hero" aria-labelledby="philosophy-heading">
      <AcademyCover groups={data.site?.academy_groups ?? data.navigationGroups}/>
      <div class="philosophy-container">
        <a class="philosophy-back" href="/academy"><PublicIcon name="back" size={18}/>Ακαδημία Λευτεριά FC</a>
        <h1 id="philosophy-heading" class="philosophy-title">
          Η ΦΙΛΟΣΟΦΙΑ <span>ΜΑΣ</span>
        </h1>
        <p class="philosophy-lead">
          {data.editorialLead ?? 'Πιστεύουμε ότι κάθε νέος αθλητής αξίζει ένα περιβάλλον που τον βοηθά να αναπτυχθεί ολόπλευρα, τεχνικά, τακτικά, σωματικά και ψυχολογικά.'}
        </p>
      </div>
    </section>
    <PublicSectionLinks label="Η φιλοσοφία της Ακαδημίας" links={[
      {label:'Οι αξίες μας', href:'#philosophy-values-heading', icon:'heart'},
      {label:'Η προσέγγισή μας', href:'#philosophy-approach-heading', icon:'target'},
      {label:'Βρες τμήμα', href:'/academy/groups', icon:'users'}
    ]} />

    <section class="philosophy-section" aria-labelledby="philosophy-values-heading">
      <div class="philosophy-container">
        <p class="public-eyebrow" data-section-eyebrow>ΠΑΙΔΕΙΑ ΚΑΙ ΠΟΔΟΣΦΑΙΡΟ</p>
        <h2 id="philosophy-values-heading" class="philosophy-section-title" data-section-title>ΟΙ ΑΞΙΕΣ <span>ΜΑΣ</span></h2>
        <div class="philosophy-values">
          {#each values as value, i (value.title)}
            <article class="philosophy-card" data-testid={'value-' + i}>
              <div class="philosophy-card-icon"><PublicIcon name={value.icon} size={24} /></div>
              <h3 class="philosophy-card-title">{value.title}</h3>
              <p class="philosophy-card-description">{value.description}</p>
            </article>
          {/each}
        </div>
      </div>
    </section>
    <div class="philosophy-container"><div class="philosophy-divider" aria-hidden="true"></div></div>

    <section class="philosophy-section" aria-labelledby="philosophy-approach-heading" data-testid="approach-section">
      <div class="philosophy-container">
        <p class="public-eyebrow" data-section-eyebrow>ΠΡΟΠΟΝΗΤΙΚΗ ΜΕΘΟΔΟΣ</p>
        <h2 id="philosophy-approach-heading" class="philosophy-section-title" data-section-title>Η ΠΡΟΣΕΓΓΙΣΗ <span>ΜΑΣ</span></h2>
        <div class="philosophy-approaches">
          {#each approaches as approach, index (approach.title)}
            <article class="philosophy-card philosophy-approach-card">
              <strong class="approach-number" aria-hidden="true">{String(index + 1).padStart(2,'0')}</strong>
              <div>
                <h3 class="philosophy-card-title">{approach.title}</h3>
                <p class="philosophy-card-description">{approach.description}</p>
              </div>
            </article>
          {/each}
        </div>
        <div class="philosophy-actions">
          <a class="public-button" href="/academy/groups">Βρες τμήμα <PublicIcon name="external" size={16}/></a>
          <a class="public-button public-button-outline" href="/academy/registration">Εγγραφή αθλητή <PublicIcon name="arrow" size={16}/></a>
        </div>
      </div>
    </section>
  </div>
</PublicShell>

<style>
  .academy-philosophy .philosophy-container {max-width:var(--club-page-width);padding-inline:var(--club-page-padding);}
  .philosophy-hero {
    position:relative;isolation:isolate;
    --cover-position:75% 42%;
    --cover-shade:linear-gradient(90deg,var(--lf-color-bg) 4%,color-mix(in srgb,var(--lf-color-bg) 94%,transparent) 34%,color-mix(in srgb,var(--lf-color-bg) 28%,transparent));
  }
  .philosophy-back {
    display:inline-flex;align-items:center;gap:8px;min-height:44px;
    color:var(--public-gold);font-weight:700;text-decoration:none;
  }
  .philosophy-back:hover {text-decoration:underline;text-underline-offset:4px}
  .philosophy-hero .philosophy-title {margin-block:14px;font:800 clamp(40px,6vw,80px)/1 var(--club-display)}
  .philosophy-hero .philosophy-lead {max-width:min(53ch,62%);color:var(--lf-color-text);line-height:1.55}
  .philosophy-section-title {scroll-margin-top:calc(var(--public-header,64px) + 52px)}
  .philosophy-values .philosophy-card {background:var(--lf-color-surface);border:0;border-top:2px solid var(--lf-color-accent)}
  .philosophy-card .philosophy-card-description {font-size:16px;line-height:1.5}
  .philosophy-approaches .philosophy-approach-card {
    display:grid;grid-template-columns:auto minmax(0,1fr);gap:20px;
    padding-inline:0;border:0;border-top:1px solid var(--lf-color-border)
  }
  .approach-number {font:italic 800 clamp(36px,4vw,60px)/1 var(--club-display);color:var(--public-gold)}
  @media(max-width:680px) {
    .philosophy-hero {
      padding:24px 0 34px;
      --cover-shade:linear-gradient(0deg,color-mix(in srgb,var(--lf-color-bg) 94%,transparent),color-mix(in srgb,var(--lf-color-bg) 66%,transparent));
    }
    .philosophy-hero .philosophy-lead {max-width:none;color:var(--lf-color-text)}
    .philosophy-actions a {flex:1 1 190px}
    .philosophy-values .philosophy-card {display:grid;grid-template-columns:auto minmax(0,1fr);gap:0 15px;padding:18px}
    .philosophy-values .philosophy-card-icon {grid-row:span 2}
  }
  .philosophy-actions {display:flex;flex-wrap:wrap;gap:12px;margin-top:24px}
</style>

