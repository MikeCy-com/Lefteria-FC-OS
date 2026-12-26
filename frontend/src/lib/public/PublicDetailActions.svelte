<script lang="ts">
  import Icon from './PublicIcon.svelte';
  let { back, label, canonical }: { back: string; label: string; canonical?: string } = $props();
  let copied = $state('');
  let manual = $state<{path: string; url: string} | null>(null);

  async function copyLink(path: string) {
    // Share only the canonical, public route. Keep preview links on the preview host.
    const url = new URL(path, window.location.origin);
    if (url.origin !== window.location.origin) return;
    copied = '';
    manual = null;
    try {
      await navigator.clipboard.writeText(url.href);
      if (canonical === path) copied = path;
    } catch {
      if (canonical === path) manual = {path, url:url.href};
    }
  }
</script>

<footer class="detail-actions">
  <a href={back}><Icon name="back" size={18}/>{label}</a>
  {#if canonical}
    {@const path = canonical}
    <button type="button" onclick={() => copyLink(path)}>
      <Icon name="external" size={17}/>Αντιγραφή συνδέσμου
    </button>
    <div role="status">
      {#if copied === path}
        Ο σύνδεσμος αντιγράφηκε.
      {:else if manual?.path === path}
        <label>Αντιγράψτε τον σύνδεσμο
          <input readonly value={manual.url} onfocus={(event) => event.currentTarget.select()} />
        </label>
      {/if}
    </div>
  {/if}
</footer>

<style>
  .detail-actions {
    display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;
    column-gap:16px;margin-block:clamp(24px,4vw,48px) 16px;padding-block:12px;
    border-block:1px solid var(--lf-color-border);color:var(--lf-color-text);
  }
  .detail-actions :is(a,button) {
    display:inline-flex;align-items:center;min-height:44px;gap:8px;
    background:transparent;border:0;padding:0;color:inherit;
    font:700 16px/1.3 var(--club-display);text-decoration:none;cursor:pointer;
  }
  .detail-actions a {color:var(--lf-color-accent)}
  .detail-actions :is(a,button):is(:hover,:focus-visible) {text-decoration:underline;text-underline-offset:4px}
  .detail-actions :is(a,button,input):focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  [role="status"] {width:100%;font-size:15px;color:var(--lf-color-muted)}
  [role="status"]:not(:empty) {padding:8px 0}
  input {display:block;width:100%;margin-top:6px;min-height:44px;font-size:16px;padding:8px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);color:var(--lf-color-text)}
</style>
