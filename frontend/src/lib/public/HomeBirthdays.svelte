<script lang="ts">
  import type { HomeBirthday } from './types';
  import { CLUB_TIME_ZONE } from './fixture-clock';
  let { birthdays, available, pending=false, snapshot=null }: {
    birthdays: HomeBirthday[]; available: boolean; pending?: boolean; snapshot?: number|null
  } = $props();
  const monthLabel = new Intl.DateTimeFormat('el-CY', {month:'long',timeZone:CLUB_TIME_ZONE});
  const currentMonth = $derived(snapshot === null ? '' : monthLabel.format(snapshot));
  const month = $derived((birthdays.length
    ? monthLabel.format(new Date(Date.UTC(2000,birthdays[0].month-1,1)))
    : currentMonth).toLocaleUpperCase('el'));
</script>

<section class="birthdays" aria-labelledby="home-birthday-heading" data-testid="birthday-section">
  <header class="public-section-heading"><div>
    <p class="public-eyebrow" data-section-eyebrow>ΓΕΝΕΘΛΙΑ{month?' · '+month:''}</p>
    <h2 id="home-birthday-heading" data-section-title>ΧΡΟΝΙΑ <span>ΠΟΛΛΑ!</span></h2>
  </div></header>
  {#if pending}
    <p class="birthday-state" role="status">Ενημέρωση γενεθλίων…</p>
  {:else if !available}
    <p class="birthday-state" role="status" data-testid="birthday-unavailable">
      Η ενότητα γενεθλίων δεν είναι προσωρινά διαθέσιμη. Δοκιμάστε ξανά αργότερα.
    </p>
  {:else if birthdays.length === 0}
    <p class="birthday-state" role="status" data-testid="birthday-empty">
      Δεν υπάρχουν δημοσιευμένα γενέθλια για αυτόν τον μήνα.
    </p>
  {:else}
    <ul aria-label="Γενέθλια παικτών του μήνα">
      {#each birthdays as birthday}
        <li class:today={birthday.today}>
          <span class="day">{birthday.day}/{birthday.month}</span>
          <div><strong>{birthday.name}</strong>{#if birthday.today}<small>Γιορτάζει σήμερα</small>{/if}</div>
        </li>
      {/each}
    </ul>
  {/if}
</section>
<style>
  .birthdays { margin-block:clamp(24px,4vw,52px); }
  header { margin-bottom:16px; }
  h2 span,.day,small { color:var(--public-gold); }
  .birthday-state { margin:0; padding:clamp(16px,2.4vw,24px); border:1px solid var(--public-line); color:var(--public-muted); font-size:14px; line-height:1.6; }
  ul { display:flex; gap:12px; overflow-x:auto; margin:0; padding:0 0 8px; list-style:none; }
  li { flex:none; display:flex; align-items:center; gap:12px; padding:12px 16px; border:1px solid var(--public-line); }
  .today { border-color:var(--public-gold); }
  .day { font:700 1.5rem/1 var(--club-display); font-variant-numeric:tabular-nums; }
  li div { display:grid; }
  strong { font:700 1.1rem/1.2 var(--club-display); }
  small { margin-top:4px; }
</style>
