<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import { personPublicLink } from '../../lib/public/public-urls';
  import { potmMonthLabel } from '../../lib/public/potm';
  import type { PotmPageData } from './+page.server';

  let { data }: { data: PotmPageData } = $props();
  const result = $derived(data.potm);
  const month = $derived(potmMonthLabel(result.monthKey));
  const snapshot = $derived(result.snapshotAt ? new Intl.DateTimeFormat('el-GR', {
    dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Nicosia'
  }).format(new Date(result.snapshotAt)) : null);
</script>

<svelte:head>
  <title>ΠΑΙΚΤΗΣ ΤΟΥ ΜΗΝΑ | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Δημοσιευμένοι ποδοσφαιριστές της πρώτης ομάδας και διαθέσιμα αποτελέσματα του παίκτη του μήνα." />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc" navigationGroups={data.navigationGroups}>
  <div class="potm-page" data-testid="potm-page">
    <section class="potm-heading" aria-labelledby="potm-title">
      <p class="public-eyebrow">ΛΕΥΤΕΡΙΑ FC · ΠΡΩΤΗ ΟΜΑΔΑ</p>
      <h1 id="potm-title">ΠΑΙΚΤΗΣ <span>ΤΟΥ ΜΗΝΑ</span></h1>
      {#if month}<p class="month" data-testid="potm-month">{month}</p>{/if}
      <p class="vote-notice" role="status" data-testid="potm-voting-disabled">Όταν η ψηφοφορία είναι ανοικτή, ψηφίζεις μόνο στην εφαρμογή με επαληθευμένο λογαριασμό φιλάθλου.</p>
      <div class="links">
        <a class="public-button" href="/app?tab=potm">Ψηφοφορία στην εφαρμογή ↗</a>
        <a class="public-button public-button-outline" href="/team?tab=roster">Ρόστερ ↗</a>
        <a class="all-polls" href="/polls">Δημοσκοπήσεις →</a>
      </div>
    </section>

    <section class="potm-results" aria-labelledby="potm-results-title">
      <p data-section-eyebrow>{month || 'Παίκτης του μήνα'}</p>
      <h2 id="potm-results-title" data-section-title>{result.status === 'published' ? 'ΔΗΜΟΣΙΕΥΜΕΝΑ ΑΠΟΤΕΛΕΣΜΑΤΑ' : 'ΠΟΔΟΣΦΑΙΡΙΣΤΕΣ ΠΡΩΤΗΣ ΟΜΑΔΑΣ'}</h2>
      {#if result.status === 'published'}
        {#if result.source === 'native-closed'}
          <p class="tally" data-testid="potm-total-votes"><strong>{result.totalVotes}</strong> έγκυρες καταχωρημένες ψήφοι στο κλείσιμο της περιόδου</p>
          <p class="snapshot" data-testid="potm-native-closed">Η περίοδος έχει κλείσει. Η καταμέτρηση αφορά μόνο τις τελικές επιλογές στην εφαρμογή της Λευτεριάς FC. Δεν ανακηρύσσεται νικητής από αυτή τη σελίδα.</p>
          <p class="snapshot">Εγκεκριμένο στιγμιότυπο ρόστερ: {snapshot} · Ώρα Κύπρου.</p>
        {:else}
          <p class="tally" data-testid="potm-total-votes"><strong>{result.totalVotes}</strong> καταγεγραμμένες ψήφοι στο δημοσιευμένο στιγμιότυπο</p>
          <p class="snapshot">Στιγμιότυπο: {snapshot} · Ώρα Κύπρου. Δεν πρόκειται για ζωντανή καταμέτρηση ή τελικό νικητή.</p>
        {/if}
      {:else if result.status === 'not-published'}
        <p class="state" role="status" data-testid="potm-no-published-results">Δεν υπάρχουν δημοσιευμένα αποτελέσματα για τον μήνα αυτό.</p>
      {:else}
        <p class="state" role="status" data-testid="potm-results-unavailable">Τα αποτελέσματα δεν είναι προσωρινά διαθέσιμα ή δεν έχουν πλήρως επαληθευτεί.</p>
      {/if}

      {#if result.candidates.length}
        <div class="candidate-grid" class:tally-grid={result.status === 'published'} data-testid="potm-candidates">
          {#each result.candidates as player (player.id)}
            <article class="candidate" data-testid="potm-candidate">
              <div class="portrait"><PublicImage src={player.imageUrl} alt={player.name} /></div>
              <div class="candidate-details">
                <p class="number">#{player.number}{player.position ? ' · ' + player.position : ''}</p>
                <h3><a href={personPublicLink('player', player)}>{player.name}</a></h3>
                {#if result.status === 'published' && player.votes !== null}
                  <p class="candidate-votes" data-testid="potm-candidate-votes">{player.votes} ψήφοι</p>
                {/if}
              </div>
            </article>
          {/each}
        </div>
      {:else}
        <p class="state" data-testid="potm-roster-empty">Δεν υπάρχουν διαθέσιμοι δημοσιευμένοι ποδοσφαιριστές.</p>
      {/if}
    </section>
  </div>
</PublicShell>

<style>
  .candidate-grid.tally-grid {grid-template-columns:repeat(2,minmax(0,1fr))}
  .tally-grid .candidate {display:grid;grid-template-columns:70px minmax(0,1fr);align-items:center}
  .tally-grid .portrait {height:100%;aspect-ratio:auto}
  .tally-grid .candidate-votes {font-variant-numeric:tabular-nums}
  @media(max-width:600px){.candidate-grid.tally-grid{grid-template-columns:minmax(0,1fr)}}
  .potm-page{width:min(100%,var(--club-page-width));margin:auto;padding:clamp(16px,3vw,40px) var(--club-page-padding);box-sizing:border-box}
  .potm-heading{padding:clamp(20px,4vw,48px);background:var(--lf-color-surface,#151719);border:1px solid var(--lf-color-border,#3b3830);border-radius:var(--lf-layout-card-radius,10px)}
  .potm-heading h1{margin:8px 0 12px;font-size:clamp(30px,5vw,52px);line-height:1.08;overflow-wrap:anywhere}
  .potm-heading h1 span,.month,.number,.tally strong{color:var(--lf-color-accent,#f6bb38)}
  .potm-heading p,.snapshot,.state{line-height:1.55}
  .month{font-weight:700;text-transform:capitalize}
  .links{display:flex;flex-wrap:wrap;gap:8px;margin-top:12px}
  .potm-page .potm-heading {
    background:linear-gradient(110deg,var(--lf-color-surface) 56%,transparent),
      repeating-linear-gradient(110deg,var(--lf-color-surface) 0 22px,var(--lf-color-bg) 22px 40px);
    border-radius:0;border-top:3px solid var(--lf-color-accent)
  }
  .links .all-polls {display:inline-flex;align-items:center;min-height:44px;padding:8px;color:var(--lf-color-text);font-weight:700;text-underline-offset:4px}
  .potm-results{margin-top:24px}
  .vote-notice{max-width:60ch;margin:0;color:var(--lf-color-muted)}
  @media(max-width:600px){
    .potm-page .potm-heading{padding:16px}
    .links a:first-child{width:100%;justify-content:center}
    .links a{flex:auto;justify-content:center;min-height:44px}
    .potm-results{margin-top:16px}
  }
  .potm-results h2{font-size:clamp(23px,3vw,34px);line-height:1.2}
  .snapshot,.state{color:var(--lf-color-muted,#b9bbbc);font-size:14px}
  .candidate-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,220px),1fr));gap:var(--lf-layout-card-gap,14px);margin-top:20px}
  .candidate{min-width:0;display:grid;grid-template-columns:74px minmax(0,1fr);align-items:center;gap:14px;padding:14px;background:var(--lf-color-surface,#151719);border:1px solid var(--lf-color-border,#343434);border-radius:var(--lf-layout-card-radius,8px)}
  .portrait{width:74px;aspect-ratio:1;overflow:hidden;border-radius:6px}
  .portrait :global(img){width:100%;height:100%;object-fit:cover;object-position:center top}
  .portrait :global(img[data-fallback="true"]){object-fit:contain;object-position:center;padding:12px}
  .candidate-grid .candidate {position:relative;border-radius:var(--club-card-radius)}
  .candidate-grid .candidate:focus-within,.candidate-grid .candidate:hover {border-color:var(--lf-color-accent)}
  .candidate-details h3 a::after {content:'';position:absolute;inset:0}
  .candidate-details h3 a:focus-visible::after {outline:2px solid var(--lf-color-accent);outline-offset:-3px}
  .candidate-details {min-width:0}
  .tally-grid .candidate-details .candidate-votes {color:var(--lf-color-accent);font:700 1.125rem/1.2 var(--club-display)}
  .candidate-details h3{margin:5px 0;font-size:19px;line-height:1.15;overflow-wrap:anywhere}
  .candidate-details a{color:var(--lf-color-text,#ffffff);text-decoration:none}
  .candidate-details a:focus-visible,.candidate-details a:hover{color:var(--lf-color-accent,#f6bb38)}
  .number,.candidate-votes{margin:0;font-size:13px;font-weight:600;overflow-wrap:anywhere}
</style>
