<script lang="ts">
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import Unavailable from '../../../lib/public/Unavailable.svelte';
</script>

<svelte:head><title>ΗΛΙΚΙΑΚΑ ΤΜΗΜΑΤΑ | ΛΕΥΤΕΡΙΑ FC</title><meta name="robots" content="noindex" /></svelte:head>
<PublicShell site={null} branding={null} organization="lefteria_fc_academy">
  <section class="academy-intro" data-testid="academy-groups-hero">
    <div class="academy-groups-hero-copy">
      <p class="public-eyebrow">Ακαδημία Λευτεριάς FC</p>
      <h1>ΗΛΙΚΙΑΚΑ ΤΜΗΜΑΤΑ</h1>
      <p class="intro-copy">Γνώρισε τα τμήματά μας και βρες τις πληροφορίες προπονήσεων και αγώνων για κάθε ηλικιακή ομάδα.</p>
      <nav class="academy-section-links" aria-label="Ακαδημία">
        <a href="/academy/groups#groups-heading">Κατάλογος τμημάτων</a>
        <a href="/academy/registration">Εγγραφή αθλητή</a>
        <a href="/academy/philosophy">Η φιλοσοφία μας</a>
      </nav>
    </div>
  </section>
  <section class="academy-directory" aria-labelledby="groups-heading">
    <div class="directory-heading">
      <div>
        <p class="public-eyebrow" data-section-eyebrow>ΚΑΤΑΛΟΓΟΣ ΤΜΗΜΑΤΩΝ</p>
        <h2 id="groups-heading" data-section-title>Ηλικιακές κατηγορίες</h2>
      </div>
    </div>
    <Unavailable />
  </section>
</PublicShell>
