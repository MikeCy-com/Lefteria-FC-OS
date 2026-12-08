<script lang="ts">
  import PublicShell from '../../../lib/public/PublicShell.svelte';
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
      <div class="philosophy-container">
        <p class="philosophy-eyebrow">Ακαδημία Λευτεριά FC</p>
        <h1 id="philosophy-heading" class="philosophy-title">
          Η ΦΙΛΟΣΟΦΙΑ <span>ΜΑΣ</span>
        </h1>
        <p class="philosophy-lead">
          {data.editorialLead ?? 'Πιστεύουμε ότι κάθε νέος αθλητής αξίζει ένα περιβάλλον που τον βοηθά να αναπτυχθεί ολόπλευρα, τεχνικά, τακτικά, σωματικά και ψυχολογικά.'}
        </p>
      </div>
    </section>
    <div class="philosophy-container"><div class="philosophy-divider" aria-hidden="true"></div></div>

    <section class="philosophy-section" aria-labelledby="philosophy-values-heading">
      <div class="philosophy-container">
        <p class="public-eyebrow" data-section-eyebrow>ΠΑΙΔΕΙΑ ΚΑΙ ΠΟΔΟΣΦΑΙΡΟ</p>
        <h2 id="philosophy-values-heading" class="philosophy-section-title" data-section-title>ΟΙ ΑΞΙΕΣ <span>ΜΑΣ</span></h2>
        <div class="philosophy-accent-bar" aria-hidden="true"></div>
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
        <div class="philosophy-accent-bar" aria-hidden="true"></div>
        <div class="philosophy-approaches">
          {#each approaches as approach (approach.title)}
            <article class="philosophy-card philosophy-approach-card">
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
  .philosophy-actions {display:flex;flex-wrap:wrap;gap:12px;margin-top:24px}
</style>

