<script lang="ts">
  import { onMount } from 'svelte';
  // Original components/CookieConsent.jsx: same key, text and choices; the choice stays in this browser.
  const KEY = 'lefteria-analytics-consent';
  let visible = $state(false);
  onMount(() => { try { visible = !localStorage.getItem(KEY); } catch { visible = true; } });
  function decide(value: 'granted' | 'denied') {
    try { localStorage.setItem(KEY, value); } catch { /* storage unavailable: hide for this view only */ }
    visible = false;
  }
</script>
{#if visible}
  <div class="cookie-consent" data-testid="cookie-consent" lang="el">
    <div class="cookie-consent-card">
      <div class="cookie-consent-copy">
        <h3>Cookies και στατιστικά</h3>
        <p>Με τη συγκατάθεσή σου μετράμε ανώνυμα τη χρήση του ιστοτόπου. <a href="/privacy">Πολιτική απορρήτου</a></p>
      </div>
      <div class="cookie-consent-actions">
        <button type="button" class="cookie-consent-accept" onclick={() => decide('granted')} data-testid="consent-accept">Αποδοχή</button>
        <button type="button" class="cookie-consent-decline" onclick={() => decide('denied')} data-testid="consent-decline">Απόρριψη</button>
      </div>
    </div>
  </div>
{/if}

<style>
  :global(.public-site) .cookie-consent {
    inset:auto clamp(10px,2vw,24px) max(10px,env(safe-area-inset-bottom)) auto;
    width:min(calc(100% - 20px),465px);
    padding:0;
  }
  :global(.public-site) .cookie-consent-card {
    display:grid;gap:9px;width:100%;margin:0;padding:14px 15px;
    background:var(--lf-color-bg);border:1px solid var(--lf-color-border);
    border-block-start:3px solid var(--lf-color-accent);border-radius:0;
  }
  .cookie-consent-copy h3 { margin:0;font:800 21px/1.1 'Fira Sans Extra Condensed',sans-serif; }
  .cookie-consent-copy p { margin:6px 0 0;color:var(--lf-color-muted);font-size:13px;line-height:1.45; }
  .cookie-consent-copy a { color:var(--lf-color-link);text-decoration:underline;text-underline-offset:2px; }
  :global(.public-site) .cookie-consent-actions { display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:7px; }
  :global(.public-site) .cookie-consent-actions button { min-height:44px;padding:8px 11px;border-radius:var(--lf-layout-button-radius,0); }
  @media (max-width: 700px) {
    :global(.public-site) .cookie-consent {
      position: static;
      margin: 12px auto;
      max-width: 100%;
    }
  }
</style>
