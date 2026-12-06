<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import Icon from '../../lib/public/PublicIcon.svelte';
  import type { PublicPageData } from '../../lib/public/types';
  import './checkout-state.css';
  let { data }: { data: PublicPageData } = $props();
</script>
<svelte:head><title>Ολοκλήρωση παραγγελίας | ΛΕΥΤΕΡΙΑ FC</title><meta name="robots" content="noindex" /></svelte:head>
<PublicShell site={data.site} branding={data.branding} navigationGroups={data.navigationGroups} organization="lefteria_fc">
  <section class="order-state" aria-labelledby="checkout-title" data-testid="checkout-page">
    <header class="order-state-heading">
      <a href="/shop?tab=merchandise" class="order-state-back"><Icon name="back" size={18} />Κατάστημα</a>
      <h1 id="checkout-title">Ολοκλήρωση παραγγελίας</h1>
    </header>
    <div class="order-state-card">
      <div role="status" data-testid="checkout-unavailable">
        <h2>Η ολοκλήρωση παραγγελίας δεν είναι ακόμη διαθέσιμη</h2>
        <p>Οι λογαριασμοί πελατών και η πληρωμή με κάρτα δεν είναι ενεργοί σε αυτή την έκδοση. Δεν έχει γίνει καμία χρέωση.</p>
      </div>
      <div class="order-state-actions">
        <a href="/shop?tab=merchandise" class="order-state-primary" data-testid="checkout-back-shop">Δείτε τα προϊόντα <Icon name="arrow" size={17} /></a>
        <a href="/shop">Δείτε τα εισιτήρια</a>
      </div>
    </div>
  </section>
</PublicShell>
