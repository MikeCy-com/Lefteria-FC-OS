<script lang="ts">
  import { invalidate } from '$app/navigation';
  import { onMount } from 'svelte';
  import { refreshFootball } from './refresh-football';
  import type { FamilyQuote, TrialSchedule } from './academy-enquiries';
  let { quotes, schedule, compact=false }: {
    quotes:FamilyQuote[]|null; schedule:TrialSchedule; compact?:boolean
  }=$props();

  let players=$state(1);
  let loading=$state(false);
  let expanded=$state(false);
  const quote=$derived(quotes?.find(row=>row.players===players));
  const amount=new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR',maximumFractionDigits:0});
  const price=(value:string|number)=>amount.format(Number(value));
  const date=(day?:string)=>day?.split('-').reverse().join('/') ?? '';
  async function retry(){
    if(loading)return;
    loading=true;
    try{await invalidate('academy:registration-pricing');}catch{ /* The unavailable state remains visible. */ }
    finally{loading=false;}
  }
  onMount(refreshFootball);
</script>

<section id="academy-family-costs" class="family-costs" class:compact aria-label="Δοκιμαστικά και κόστος εγγραφής">
  <div class="entry-status">
    <strong>Δοκιμαστικά</strong>
    {#if schedule.status==='open'}
      <p>Περίοδος αιτημάτων έως και {date(schedule.end)}. Επίλεξε τμήμα για να επικοινωνήσεις με την Ακαδημία.</p>
    {:else if schedule.status==='upcoming'}
      <p>Αιτήματα από {date(schedule.start)} έως και {date(schedule.end)}. Μπορείς ήδη να ζητήσεις πληροφορίες.</p>
    {:else if schedule.status==='closed'}
      <p>Η περίοδος αιτημάτων έληξε στις {date(schedule.end)}. Μπορείς να ζητήσεις πληροφορίες για το επόμενο διάστημα.</p>
    {:else if schedule.status==='unknown'}
      <p>Δεν μπορέσαμε να επιβεβαιώσουμε τις ημερομηνίες. Μπορείς να ρωτήσεις την Ακαδημία για το τμήμα.</p>
    {:else}
      <p>Δεν έχει ανακοινωθεί περίοδος δοκιμαστικών. Επίλεξε τμήμα για πληροφορίες.</p>
    {/if}
    <small>Η επικοινωνία δεν δεσμεύει θέση.</small>
  </div>
  <div class="estimate">
    <div class="heading">
      <strong>Εκτίμηση κόστους</strong>
      {#if quotes}
        <label>Παιδιά
          <select bind:value={players}>
            {#each quotes as tier (tier.players)}<option value={Number(tier.players)}>{tier.players}</option>{/each}
          </select>
        </label>
      {/if}
    </div>
    {#if quote}
      <dl aria-live="polite" aria-atomic="true">
        <div><dt>Αρχικό σύνολο με τον 1ο μήνα</dt><dd>{price(quote.initial_total_eur)}</dd></div>
        <div><dt>Μηνιαία συνδρομή οικογένειας</dt><dd>{price(quote.monthly_eur)}</dd></div>
      </dl>
      <details bind:open={expanded}>
        <summary>Τι περιλαμβάνει το αρχικό σύνολο</summary>
        <dl>
          <div><dt>Εγγραφή</dt><dd>{price(quote.registration_total_eur)}</dd></div>
          <div><dt>Επίσημη στολή</dt><dd>{price(quote.kit_total_eur)}</dd></div>
          <div><dt>Εκτύπωση</dt><dd>{price(quote.printing_total_eur)}</dd></div>
          <div><dt>Πρώτος μήνας</dt><dd>{price(quote.monthly_eur)}</dd></div>
        </dl>
        <small>Η τελική χρέωση επιβεβαιώνεται κατά την εγγραφή.</small>
      </details>
    {:else}
      <p role="status">{loading?'Ανανέωση τιμοκαταλόγου…':'Η εκτίμηση κόστους δεν είναι προσωρινά διαθέσιμη.'}</p>
      <button type="button" disabled={loading} onclick={retry}>Δοκίμασε ξανά</button>
    {/if}
  </div>
</section>
<style>
  .family-costs {
    --gold:var(--lf-color-accent);--line:var(--lf-color-border);--muted:var(--lf-color-muted);
    display:grid;grid-template-columns:repeat(2,minmax(0,1fr));align-items:start;gap:12px;
    margin-block:22px;scroll-margin-top:calc(var(--public-header,64px) + 22px);line-height:1.45;text-align:start;overflow-wrap:anywhere;
  }
  .family-costs.compact {
    --gold:var(--lf-accent-bright);--line:var(--lf-line);--muted:var(--lf-muted);
    grid-template-columns:1fr;margin:0;
  }
  .entry-status,.estimate {padding:clamp(14px,2vw,22px);border:1px solid var(--line);min-width:0}
  .entry-status {border-inline-start:3px solid var(--gold)}
  strong {font-weight:750;font-size:1.1rem}
  p {font-size:.95rem;margin:10px 0}
  small {font-size:.85rem;color:var(--muted)}
  .heading,dl div,label {display:flex;align-items:center;justify-content:space-between;gap:10px}
  .heading {flex-wrap:wrap}
  dl {margin:8px 0} dl div {padding-block:6px;border-bottom:1px solid var(--line)}
  dt,label {font-size:.93rem}
  dd {color:var(--gold);font-size:1.12rem;font-weight:750;margin:0;font-variant-numeric:tabular-nums}
  select,button,summary {font:inherit;min-height:44px;cursor:pointer;color:var(--gold)}
  select,button {border:1px solid var(--line);background:var(--lf-color-surface);padding:4px 12px}
  .compact :is(select,button) {background:var(--lf-surface)}
  summary {padding-block:10px;font-size:.9rem}
  :is(select,summary,button):focus-visible {outline:2px solid var(--gold);outline-offset:3px}
  @media(max-width:800px){.family-costs{grid-template-columns:1fr}}
</style>
