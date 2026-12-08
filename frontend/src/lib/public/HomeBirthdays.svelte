<script lang="ts">
  import type { HomeBirthday } from './types';
  let { birthdays }: { birthdays: HomeBirthday[] } = $props();
  const monthLabel = new Intl.DateTimeFormat('el-CY', {month:'long',timeZone:'UTC'});
  const month = $derived(birthdays.length ? monthLabel.format(new Date(Date.UTC(2000,birthdays[0].month-1,1))) : '');
</script>
{#if birthdays.length}
  <section class="birthdays" aria-labelledby="home-birthday-heading" data-testid="birthday-section">
    <header class="public-section-heading"><div>
      <p class="public-eyebrow" data-section-eyebrow>ΓΕΝΕΘΛΙΑ · {month.toLocaleUpperCase('el')}</p>
      <h2 id="home-birthday-heading" data-section-title>ΧΡΟΝΙΑ <span>ΠΟΛΛΑ!</span></h2>
    </div></header>
    <ul aria-label="Γενέθλια παικτών του μήνα">
      {#each birthdays as birthday}
        <li class:today={birthday.today}>
          <span class="day">{birthday.day}/{birthday.month}</span>
          <div><strong>{birthday.name}</strong>{#if birthday.today}<small>Γιορτάζει σήμερα</small>{/if}</div>
        </li>
      {/each}
    </ul>
  </section>
{/if}
<style>
  .birthdays { margin-block:clamp(24px,4vw,52px); }
  header { margin-bottom:16px; }
  h2 span,.day,small { color:var(--public-gold); }
  ul { display:flex; gap:12px; overflow-x:auto; margin:0; padding:0 0 8px; list-style:none; }
  li { flex:none; display:flex; align-items:center; gap:12px; padding:12px 16px; border:1px solid var(--public-line); }
  .today { border-color:var(--public-gold); }
  .day { font:700 1.5rem/1 var(--club-display); font-variant-numeric:tabular-nums; }
  li div { display:grid; }
  strong { font:700 1.1rem/1.2 var(--club-display); }
  small { margin-top:4px; }
</style>
