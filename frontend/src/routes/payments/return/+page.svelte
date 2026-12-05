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
      <p class="payment-status">Σε επαλήθευση</p>
      <h1 id="payment-return-title">Επιστροφή από πληρωμή</h1>
      <p>Η επιστροφή από τη σελίδα πληρωμής δεν αποτελεί επιβεβαίωση εξόφλησης. Ο σύλλογος ελέγχει την επίσημη επιβεβαίωση του παρόχου.</p>
    </div>
    <p>Για πληροφορίες σχετικά με την κατάσταση της συναλλαγής σας, επικοινωνήστε με τη γραμματεία του συλλόγου.</p>
    <div class="payment-actions">
      <a class="payment-contact" href="/contact">Επικοινωνία με τη γραμματεία</a>
      <a href="/">Επιστροφή στην αρχική</a>
    </div>
  </section>
</main>

<style>
  .payment-return { display:grid; align-content:start; min-height:100dvh; color:var(--lf-color-text,#ffffff); background:var(--lf-color-bg,#080808); }
  .payment-brand { display:flex; align-items:center; gap:9px; min-height:68px; padding:8px clamp(14px,5vw,58px); border-bottom:1px solid var(--lf-color-border,#393939); }
  .payment-brand img { object-fit:contain; }
  .payment-brand a { display:inline-flex; align-items:center; min-height:44px; color:inherit; font:800 22px/1 'Fira Sans Extra Condensed',sans-serif; text-decoration:none; }
  .payment-card { width:min(calc(100% - 28px),740px); margin:clamp(24px,8vw,112px) auto; padding:clamp(18px,5vw,44px); border:1px solid var(--lf-color-border,#3e3e3e); border-top:3px solid var(--lf-color-accent,#f6bb38); border-radius:12px; background:var(--lf-color-surface,#171717); }
  .payment-card h1 { margin:8px 0 15px; font:800 clamp(34px,6vw,58px)/1.02 'Fira Sans Extra Condensed',sans-serif; }
  .payment-card p { margin:12px 0; color:var(--lf-color-muted,#d5d5d5); font-size:clamp(15px,2vw,18px); line-height:1.55; }
  .payment-card .payment-status { display:inline-block; padding:4px 8px; border:1px solid color-mix(in srgb,var(--lf-color-accent,#f6bb38) 50%,transparent); border-radius:6px; color:var(--lf-color-accent,#f6bb38); font-size:13px; font-weight:700; }
  .payment-actions { display:flex; flex-wrap:wrap; gap:8px; margin-top:21px; }
  .payment-actions a { display:inline-flex; align-items:center; min-height:44px; padding:8px 12px; border:1px solid var(--lf-color-border,#555555); border-radius:8px; color:inherit; font-weight:700; text-decoration:none; }
  .payment-actions .payment-contact { border-color:var(--lf-color-accent,#f6bb38); background:var(--lf-color-accent,#f6bb38); color:var(--lf-color-on-accent,#100d05); }
  .payment-return a:focus-visible { outline:2px solid var(--lf-color-accent,#f6bb38); outline-offset:3px; }
</style>
