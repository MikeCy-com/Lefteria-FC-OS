<script lang="ts">
  import Icon from '../../../lib/public/PublicIcon.svelte';
</script>

<svelte:head>
  <title>Πληρωμή σε επαλήθευση | Λευτεριά FC</title>
  <meta name="robots" content="noindex,nofollow" />
</svelte:head>

<main class="payment-return" data-testid="payabl-public-return">
  <header class="payment-brand">
    <img src="/mobile/club-logo.png" width="38" height="44" alt="" />
    <a href="/">ΛΕΥΤΕΡΙΑ FC</a>
  </header>
  <section class="payment-card" aria-labelledby="payment-return-title">
    <div role="status">
      <p class="payment-status"><Icon name="clock" size={19} />Σε επαλήθευση</p>
      <h1 id="payment-return-title">Επιστροφή από πληρωμή</h1>
      <p>Η επιστροφή από τη σελίδα πληρωμής δεν αποτελεί επιβεβαίωση εξόφλησης. Ο σύλλογος ελέγχει την επίσημη επιβεβαίωση του παρόχου.</p>
    </div>
    <div class="payment-actions">
      <a class="payment-contact" href="/contact"><Icon name="mail" size={18} />Επικοινωνία με τη γραμματεία</a>
      <a href="/">Επιστροφή στην αρχική</a>
    </div>
  </section>
</main>

<style>
  .payment-return { display:grid; align-content:start; min-height:100dvh; color:var(--lf-color-text,#ffffff); background:var(--lf-color-bg,#080808); }
  .payment-brand { display:flex; align-items:center; gap:9px; min-height:68px; padding:8px clamp(14px,5vw,58px); border-bottom:1px solid var(--lf-color-border,#393939); }
  .payment-brand img { object-fit:contain; }
  .payment-brand a { display:inline-flex; align-items:center; min-height:44px; color:inherit; font:800 22px/1 'Fira Sans Extra Condensed',sans-serif; text-decoration:none; }
  .payment-card { width:min(calc(100% - 32px),700px);margin:clamp(16px,3vw,36px) auto;padding:clamp(14px,2vw,20px);background:var(--lf-color-surface,#171717);
    border-block-start:3px solid var(--lf-color-accent,#f6bb38);border-block-end:1px solid var(--lf-color-border,#3e3e3e); }
  .payment-return {padding-block:env(safe-area-inset-top,0px) max(16px,env(safe-area-inset-bottom,0px));}
  .payment-card {box-sizing:border-box;min-width:0;padding:clamp(16px,3vw,32px);overflow-wrap:anywhere;}
  .payment-card h1 {margin:12px 0 16px;font:800 clamp(2rem,4vw,3rem)/1.08 var(--club-font-display);text-wrap:balance;}
  .payment-card .payment-actions {padding-top:16px;border-block-start:1px solid var(--lf-color-border,currentColor);}
  .payment-actions a {min-width:0;max-width:100%;overflow-wrap:anywhere;text-wrap:balance;}
  .payment-card p { margin:12px 0; color:var(--lf-color-muted,#d5d5d5); font-size:clamp(15px,2vw,18px); line-height:1.55; }
  .payment-card .payment-status { display:flex;align-items:center;gap:8px;margin:0 0 10px;color:var(--lf-color-accent,#f6bb38);font-size:16px;font-weight:700; }
  .payment-actions { display:flex; flex-wrap:wrap; gap:8px; margin-top:16px; }
  .payment-actions a { display:inline-flex;align-items:center;min-height:48px;gap:9px;padding:10px 14px;border:1px solid var(--lf-color-border,#555555);border-radius:var(--lf-layout-button-radius,0);color:inherit;font-weight:700;text-decoration:none; }
  .payment-actions .payment-contact { border-color:var(--lf-color-accent,#f6bb38); background:var(--lf-color-accent,#f6bb38); color:var(--lf-color-on-accent,#100d05); }
  .payment-return a:focus-visible { outline:2px solid var(--lf-color-accent,#f6bb38); outline-offset:3px; }
  .payment-actions a:hover { outline:1px solid currentColor;outline-offset:2px; }
  @media(max-width:600px) {
    .payment-actions { display:grid; }
    .payment-actions a { justify-content:center;text-align:center; }
    .payment-actions :global(svg) { flex:none; }
  }
</style>
