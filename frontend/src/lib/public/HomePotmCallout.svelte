<script lang="ts">
  import type { PublicHomePotm } from './types';
  import PublicImage from './PublicImage.svelte';
  import { personPublicLink } from './public-urls';
  import { potmMonthLabel } from './potm';
  import Icon from './PublicIcon.svelte';

  let { potm, available = true }: { potm: PublicHomePotm; available?: boolean } = $props();
  const month = $derived(potmMonthLabel(potm.monthKey));
  const voting = $derived(available && potm.status === 'not-published' && potm.votingOpen === true);
  const candidate = $derived(available && potm.status === 'published' ? potm.candidates[0] : null);
</script>

<section class="home-potm" aria-labelledby="home-potm-title" data-testid="home-potm-callout">
  <div class="potm-label"><p class="public-eyebrow" data-section-eyebrow>ΨΗΦΟΦΟΡΙΑ</p><h2 id="home-potm-title" data-section-title>ΠΑΙΚΤΗΣ <span class="title-accent">ΤΟΥ ΜΗΝΑ</span></h2>{#if month}<p class="potm-month">{month}</p>{/if}</div>
  {#if candidate}
    <a class="potm-player" href={personPublicLink('player', candidate)}>
      <PublicImage src={candidate.imageUrl} alt={candidate.name} />
      <span><small>ΔΗΜΟΣΙΕΥΜΕΝΑ ΑΠΟΤΕΛΕΣΜΑΤΑ</small><strong>{candidate.name}</strong>{#if candidate.position}<small>{candidate.position}</small>{/if}</span>
    </a>
  {:else}
    <p class="potm-state" role="status">{potm.status === 'unavailable' || !available ? 'Τα αποτελέσματα δεν είναι προσωρινά διαθέσιμα.' : voting ? 'Η ψηφοφορία για τον παίκτη του μήνα είναι ανοιχτή.' : 'Δες στην εφαρμογή πότε ανοίγει η ψηφοφορία.'}</p>
  {/if}
  <a class="potm-link" href={candidate ? '/vote' : '/app?tab=potm'}>{candidate ? 'ΔΕΣ ΤΑ ΑΠΟΤΕΛΕΣΜΑΤΑ' : voting ? 'ΨΗΦΙΣΕ ΣΤΗΝ ΕΦΑΡΜΟΓΗ' : 'ΔΕΣ ΤΗΝ ΕΦΑΡΜΟΓΗ'} <Icon name="arrow" size={18}/></a>
</section>

<style>
  .home-potm{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr) auto;align-items:center;gap:22px;padding:20px 0;border-block:1px solid var(--lf-color-border,#303030);color:var(--lf-color-text,#fff)}
  .public-eyebrow{margin:0 0 7px;color:var(--lf-color-accent,#f6bb38);font-size:11px;font-weight:700;letter-spacing:.08em}
  h2{margin:0;font:700 clamp(22px,2.4vw,32px)/1.04 var(--club-display,'Fira Sans Extra Condensed',sans-serif)}
  h2 span{color:var(--lf-color-accent,#f6bb38)}
  .potm-month{margin:7px 0 0;color:var(--lf-color-muted,#aaa);font-size:13px;text-transform:capitalize}
  .potm-player{display:flex;align-items:center;gap:12px;min-width:0;text-decoration:none}
  .potm-player :global(img){width:54px;height:54px;object-fit:cover;background:#171717}
  .potm-player>span{display:grid;gap:3px;min-width:0}
  .potm-player small{color:var(--lf-color-muted,#aaa);font-size:10px;letter-spacing:.04em}
  .potm-player strong{font:700 19px/1.1 var(--club-display,'Fira Sans Extra Condensed',sans-serif);overflow-wrap:anywhere}
  .potm-state{color:var(--lf-color-muted,#aaa);font-size:13px}
  .potm-link{display:flex;align-items:center;justify-content:flex-end;gap:8px;color:var(--lf-color-accent,#f6bb38);font-size:12px;font-weight:700;text-decoration:none}
  @media(max-width:720px){.home-potm{grid-template-columns:minmax(0,1fr) auto;gap:12px}.potm-label{grid-column:1/-1}.potm-player{grid-column:1}.potm-link{grid-column:1/-1;justify-content:flex-start}.potm-state{grid-column:1}}
</style>
