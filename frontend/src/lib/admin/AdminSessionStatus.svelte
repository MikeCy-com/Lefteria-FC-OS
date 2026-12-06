<script lang="ts">
  let { unavailable, busy, error, onRetry, onLogout }: {
    unavailable: boolean; busy: boolean; error: string | null;
    onRetry: () => void; onLogout: () => void;
  } = $props();
</script>

<main class="admin-signin">
  <a class="admin-home-link" href="/">← Ιστοσελίδα συλλόγου</a>
  <section class="admin-panel admin-session-panel" aria-busy={busy}>
    <img src="/mobile/club-logo.png" alt="Λευτεριά FC" width="53" height="62" />
    <h1>Διαχείριση συλλόγου</h1>
    {#if unavailable}
      <p class="admin-error" role="alert">{error}</p>
      <div class="admin-actions">
        <button class="admin-primary" type="button" disabled={busy} onclick={onRetry}>Δοκιμή ξανά</button>
        <button class="admin-secondary" type="button" disabled={busy} onclick={onLogout}>Αποσύνδεση</button>
      </div>
    {:else}<p role="status" class="admin-session-check">Έλεγχος σύνδεσης…</p>{/if}
  </section>
</main>
