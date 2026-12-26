<script lang="ts">
  import LegalPage from '../../lib/public/LegalPage.svelte';
  import { privacyIntroduction, privacySections } from '../../lib/public/privacy-policy.svelte';
  import type { PublicPageData } from '../../lib/public/types';
  let { data }: { data: PublicPageData } = $props();
  const contents = [
    ['privacy-section-controller','Υπεύθυνος επεξεργασίας'],
    ['privacy-section-data','Δεδομένα που συλλέγουμε'],
    ['privacy-section-purpose','Σκοπός και νομική βάση'],
    ['privacy-section-retention','Διατήρηση δεδομένων'],
    ['privacy-section-rights','Δικαιώματα'],
    ['privacy-section-security','Ασφάλεια και διαβίβαση'],
    ['privacy-section-cookies','Cookies'],
    ['privacy-section-minors','Ανήλικοι'],
    ['privacy-section-contact','Αλλαγές και επικοινωνία']
  ] as const;
</script>
<LegalPage kind="privacy" {data} {contents} intro={privacyIntroduction} title="Πολιτική Απορρήτου" description="Πολιτική Απορρήτου και προστασία προσωπικών δεδομένων της Λευτεριά FC σύμφωνα με τον GDPR και την Κυπριακή νομοθεσία." icon="shield" testid="privacy-page">
  {@render privacySections()}
  <div class="legal-other"><a href="/terms" data-testid="link-to-terms">Δείτε επίσης τους Όρους Χρήσης →</a></div>
</LegalPage>
