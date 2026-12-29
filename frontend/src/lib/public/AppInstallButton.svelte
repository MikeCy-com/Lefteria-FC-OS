<script lang="ts">
  import { onDestroy } from 'svelte';
  import { lockPageScroll } from './dialog-scroll';
  import { appInstall } from '../mobile/app-install';
  import Icon from './PublicIcon.svelte';
  let { footer = false, compact = false, footVers = false }: { footer?: boolean; compact?: boolean; footVers?: boolean } = $props();
  const instance = $props.id();
  const titleId = `${instance}-app-install-title`;
  const descriptionId = `${instance}-app-install-description`;
  let dialog: HTMLDialogElement;
  let releaseScroll: (() => void) | undefined;
  function restoreScroll() { releaseScroll?.(); releaseScroll = undefined; }
  onDestroy(restoreScroll);
  function showGuidance() {
    if (!dialog.open) { dialog.showModal(); releaseScroll = lockPageScroll(document); }
  }
  async function installCurrentSite() {
    const result = await appInstall.install();
    if (result === 'help') showGuidance();
    else if (result === 'prompted' && dialog.open) dialog.close();
  }
  function install() {
    // Trigger the browser-owned OS/PWA install prompt directly in the click
    // gesture. An external APK belongs to a different app and is never used.
    void installCurrentSite();
  }
</script>

{#if footer}
{#if $appInstall.installed}
  <a href="/app" class="public-app-open footer-app-open" data-testid="official-app-open"><Icon name="external" size={18} /><span>Άνοιγμα επίσημης εφαρμογής</span></a>
{:else}
  <button type="button" class="public-app-open footer-app-open" onclick={install} disabled={$appInstall.busy} aria-haspopup="dialog" aria-label="Εγκατάσταση επίσημης εφαρμογής" data-testid="official-app-install"><Icon name="download" size={18} /><span>{$appInstall.busy ? 'Άνοιγμα εγκατάστασης…' : 'Εγκατάσταση εφαρμογής'}</span></button>
  <a href="/app" class="public-app-browser" data-testid="official-app-browser">Άνοιγμα στον browser <Icon name="arrow" size={14}/></a>
{/if}

{:else}
{#if $appInstall.installed}
  <a href="/app" class="public-app-open" data-testid="official-app-open"><Icon name="external" size={21} />{compact ? 'Άνοιγμα εφαρμογής' : 'Άνοιξε την επίσημη εφαρμογή'}</a>
{:else}
  <button type="button" class="public-app-open" onclick={install} disabled={$appInstall.busy} aria-haspopup="dialog" data-testid="official-app-install"><Icon name="download" size={21} />{$appInstall.busy ? 'Αναμονή επιβεβαίωσης…' : compact ? 'Εγκατάσταση' : 'Εγκατάσταση επίσημης εφαρμογής'}</button>
{/if}

{/if}

<dialog bind:this={dialog} onclose={restoreScroll} aria-labelledby={titleId} aria-describedby={descriptionId}>
  <div class="install-heading"><h2 id={titleId}>{footVers?'Εγκατάσταση FootVers':'Η επίσημη εφαρμογή Λευτεριά FC'}</h2><button type="button" onclick={() => dialog.close()} aria-label="Κλείσιμο οδηγιών εγκατάστασης"><Icon name="close" size={18} /></button></div>
  <p id={descriptionId}>Πρόσθεσε {footVers?'το FootVers':'τη Λευτεριά FC'} στην αρχική οθόνη της συσκευής σου.</p>
  {#if $appInstall.android}
    <section aria-label={footVers?'Εγκατάσταση FootVers στο Android':'Εγκατάσταση ΛΕΥΤΕΡΙΑ FC στο Android'}>
      <h3>{footVers?'FootVers':'Επίσημη εφαρμογή ΛΕΥΤΕΡΙΑ FC'}</h3>
      <p>Εγκατέστησε την εφαρμογή που χρησιμοποιείς τώρα. Δεν απαιτείται λήψη APK από άλλη ιστοσελίδα.</p>
      {#if $appInstall.available}
        <button type="button" class="install-open" onclick={installCurrentSite}
          disabled={$appInstall.busy} data-testid="current-site-install">
          Εγκατάσταση τώρα
        </button>
      {/if}
    </section>
  {/if}
  {#if $appInstall.ios}
    <p>Το iPhone δεν επιτρέπει σε μια ιστοσελίδα να ανοίξει αυτόματα την επιβεβαίωση εγκατάστασης.</p>
    <ol><li>Άνοιξε αυτή τη σελίδα στο Safari.</li><li>Πάτησε <strong>Κοινοποίηση</strong> και <strong>Προσθήκη στην οθόνη Αφετηρίας</strong>.</li><li>Επιβεβαίωσε με <strong>Προσθήκη</strong> και άνοιξε το εικονίδιο {footVers?'FootVers':'ΛΕΥΤΕΡΙΑ FC'}.</li></ol>
  {:else}
    <ol><li>Άνοιξε το μενού του προγράμματος περιήγησης.</li><li>Επίλεξε <strong>Εγκατάσταση εφαρμογής</strong> ή <strong>Προσθήκη στην αρχική οθόνη</strong>, εφόσον εμφανίζεται.</li><li>Επιβεβαίωσε την εγκατάσταση στη συσκευή σου.</li></ol>
    <p>Αν δεν εμφανίζεται αυτή η επιλογή, δοκίμασε Chrome ή Edge, ή συνέχισε από το πρόγραμμα περιήγησης.</p>
  {/if}
  <p class="install-note">Η εγκατάσταση εξαρτάται από τις δυνατότητες του browser και χρειάζεται τη δική σου επιβεβαίωση. Δεν χρησιμοποιείται η παλιά εφαρμογή ή εξωτερικό APK.</p>
  <a href="/app" class="install-open" onclick={() => dialog.close()}>Συνέχεια στην εφαρμογή →</a>
</dialog>

<style>
  button.public-app-open { font: inherit; font-weight: 700; cursor: pointer; background: var(--public-gold, var(--lf-color-accent,#f6bb38)); color: var(--lf-color-bg,#090909); border-color: var(--public-gold, var(--lf-color-accent,#f6bb38)); border-radius: 5px; }
  .public-app-open.footer-app-open { display:flex;align-items:center;justify-content:center;gap:10px;width:100%;min-width:0;box-sizing:border-box;min-height:48px;padding:12px 18px;font:inherit;font-weight:700;line-height:1.3;text-align:center;cursor:pointer;background:var(--public-gold,var(--lf-color-accent,#f6bb38));color:var(--lf-color-on-accent,#090909);border:1px solid var(--public-gold);border-radius:var(--lf-layout-button-radius,6px);text-decoration:none; }
  .public-app-open.footer-app-open:hover {background:color-mix(in srgb,var(--public-gold) 88%,var(--lf-color-text,#ffffff));color:var(--lf-color-on-accent,#090909)}
  .public-app-open.footer-app-open span {min-width:0;overflow-wrap:anywhere}
  .public-app-open.footer-app-open :global(svg),.public-app-browser :global(svg){flex-shrink:0}
  .public-app-browser {display:flex;align-items:center;justify-content:center;gap:8px;min-height:36px;color:var(--lf-color-muted,#cccccc);font:inherit;text-decoration:none;text-align:center}
  .public-app-browser:hover {color:var(--public-gold);text-decoration:underline}

  button.public-app-open:disabled { opacity: .65; cursor: wait; }
  dialog { width:min(calc(100vw - 24px),560px);max-height:calc(100dvh - 24px);overflow:auto;
    overscroll-behavior:contain;padding:clamp(16px,4vw,25px);
    color:var(--lf-color-text,#ffffff);background:var(--lf-color-bg,#080808);
    border:1px solid var(--lf-color-border,#393939);border-block-start:3px solid var(--lf-color-accent,#f6bb38); }
  dialog::backdrop { background: color-mix(in srgb,var(--lf-color-bg,#000000) 73.333%,transparent); }
  .install-heading { display:flex;align-items:center;justify-content:space-between;gap:12px;padding-bottom:9px;border-bottom:1px solid var(--lf-color-border,#393939); }
  .install-heading h2 { margin:0;font:800 clamp(22px,6vw,32px)/1.07 var(--lf-h2-family,'Fira Sans Extra Condensed',sans-serif); }
  .install-heading button { display:grid;place-items:center;flex:none;width:44px;height:44px;background:transparent;
    border:1px solid var(--lf-color-border,#393939);color:inherit;cursor:pointer; }
  p, li { line-height: 1.6; }
  ol { padding-left: 24px; }
  li + li { margin-top: 10px; }
  h3 { color: var(--public-gold, var(--lf-color-accent,#f6bb38)); }
  button.install-open { font: inherit; cursor: pointer; border: 0; }
  .install-note { color: var(--lf-color-muted,#bbbbbb); font-size: 14px; }
  .install-open { display: inline-block; padding: 12px 18px; color: var(--lf-color-bg,#090909); background: var(--public-gold, var(--lf-color-accent,#f6bb38)); border-radius: 5px; font-weight: 700; text-decoration: none; }
  button:focus-visible, a:focus-visible { outline: 3px solid var(--lf-color-text,#ffffff); outline-offset: 3px; }
</style>
