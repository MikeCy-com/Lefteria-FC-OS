<script lang="ts">
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import Icon from '../../../lib/public/PublicIcon.svelte';
  import type { PublicPageData } from '../../../lib/public/types';
  import '../checkout-state.css';
  let { data }: { data: PublicPageData & { hasSession: boolean } } = $props();
  // Original CheckoutSuccessPage error state. Card payment is OFF, so a session can never be confirmed here.
  const message = $derived(data.hasSession ? 'Η πληρωμή με κάρτα δεν είναι ακόμη διαθέσιμη. Δεν έχει γίνει καμία χρέωση.' : 'Δεν βρέθηκε ID συνεδρίας πληρωμής');
</script>
<svelte:head><title>Πληρωμή | ΛΕΥΤΕΡΙΑ FC</title><meta name="robots" content="noindex" /></svelte:head>
<PublicShell site={data.site} branding={data.branding} navigationGroups={data.navigationGroups} organization="lefteria_fc">
  <section class="order-state" aria-labelledby="checkout-result-title" data-testid="stripe-success-page">
    <header class="order-state-heading">
      <a href="/shop?tab=merchandise" class="order-state-back"><Icon name="back" size={18} />Κατάστημα</a>
      <h1 id="checkout-result-title">Κατάσταση πληρωμής</h1>
    </header>
    <div class="order-state-card">
      <div role="status">
        <span class="order-state-icon"><Icon name="info" size={25} /></span>
        <h2>Η πληρωμή δεν επιβεβαιώθηκε</h2>
        <p data-testid="checkout-result-message">{message}</p>
        <a class="order-state-contact" href="/contact"><Icon name="mail" size={17} />Επικοινωνία με τη γραμματεία</a>
      </div>
      <div class="order-state-actions">
        <a href="/shop?tab=merchandise" class="order-state-primary" data-testid="success-back-cart">Επιστροφή στο κατάστημα <Icon name="arrow" size={17} /></a>
        <a href="/login" data-testid="success-view-orders">Σύνδεση μέλους <Icon name="user" size={17} /></a>
      </div>
    </div>
  </section>
</PublicShell>
