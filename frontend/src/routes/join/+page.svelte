<script lang="ts">
  import PublicJourney from '../../lib/public/PublicJourney.svelte';
  import type { PublicPageData } from '../../lib/public/types';
  let {data}:{data:PublicPageData & {partnerReferral?:string|null}}=$props();
</script>
<svelte:head>
  <title>ΔΟΚΙΜΑΣΤΙΚΑ | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Γνώρισε από κοντά τη ΛΕΥΤΕΡΙΑ FC Academy μέσα από προπονήσεις και μάθε για τα ηλικιακά τμήματα, τους προπονητές και την καθημερινότητά μας." />
</svelte:head>
<PublicJourney {data} eyebrow="ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑ FC" title="ΔΟΚΙΜΑΣΤΙΚΑ" description="Γνώρισε από κοντά τη ΛΕΥΤΕΡΙΑ FC Academy μέσα από προπονήσεις και μάθε για τα ηλικιακά τμήματα, τους προπονητές και την καθημερινότητά μας."
  status="Βρες το τμήμα που ταιριάζει στην ηλικία του παιδιού σου και στείλε μας μήνυμα για να μάθεις πότε μπορεί να δοκιμάσει." primaryHref="/academy/groups" primaryLabel="ΔΕΣ ΤΑ ΤΜΗΜΑΤΑ"
  secondaryHref="/contact?organization_id=lefteria_fc_academy&topic=academy" secondaryLabel="ΕΠΙΚΟΙΝΩΝΙΑ ΜΕ ΑΚΑΔΗΜΙΑ"
  organization="lefteria_fc_academy" partnerReferral={data.partnerReferral ?? null} />
