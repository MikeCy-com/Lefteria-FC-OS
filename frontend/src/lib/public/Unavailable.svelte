<section class="public-unavailable availability-notice" data-testid="public-content-unavailable">
  <div role="status">
    <h2>Το περιεχόμενο δεν είναι διαθέσιμο</h2>
    <p>Δοκιμάστε ξανά σε λίγο.</p>
  </div>
  <button type="button" class="public-button public-button-outline" onclick={() => window.location.reload()}>Φόρτωση ξανά <span aria-hidden="true">→</span></button>
</section>

<style>
  :global(.public-site[data-experience="club"]) .availability-notice {
    display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:14px;
    padding:clamp(15px,3vw,26px);border:0;border-inline-start:3px solid var(--lf-color-accent);
    border-radius:0;text-align:start;background:var(--lf-color-surface);
  }
  .availability-notice h2 { margin:0; }
  .availability-notice p { margin:5px 0 0;color:var(--lf-color-muted); }
  .availability-notice button { margin:0; }
</style>
