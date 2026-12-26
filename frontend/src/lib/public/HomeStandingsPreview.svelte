<script lang="ts">
  import type { PublicSectionStanding } from './types';
  import { clubRow } from './team-tables';
  import PublicImage from './PublicImage.svelte';
  import Icon from './PublicIcon.svelte';

  let { standings = [], available = true, compact = false }: { standings: PublicSectionStanding[]; available?: boolean; compact?: boolean } = $props();
  const rows = $derived(standings.slice(0, 5));
  const board = $derived(rows[0]);
</script>

<section class="home-standings" class:compact aria-labelledby="home-standings-title" data-testid="home-standings-preview">
  <header>
    <div><p class="public-eyebrow" data-section-eyebrow>{[board?.competition || 'ΠΡΩΤΗ ΟΜΑΔΑ', board?.season].filter(Boolean).join(' · ')}</p><h2 id="home-standings-title" data-section-title>ΒΑΘΜΟΛΟΓΙΑ</h2></div>
    <a href="/team/standings">ΠΛΗΡΗΣ ΒΑΘΜΟΛΟΓΙΑ <Icon name="arrow" size={17} /></a>
  </header>
  {#if rows.length}
    <!-- svelte-ignore a11y_no_noninteractive_tabindex (Allow keyboard users to scroll the table on narrow screens.) -->
    <div class="home-standings-scroll" role="region" tabindex="0" aria-label="Οριζόντια κύλιση βαθμολογίας">
      <table>
        <caption class="sr-only">Δημοσιευμένη βαθμολογία πρώτης ομάδας</caption>
        <thead><tr><th scope="col">Θ.</th><th scope="col">ΟΜΑΔΑ</th><th scope="col">ΑΓ</th><th scope="col">Ν</th><th scope="col">Ι</th><th scope="col">Η</th><th scope="col">ΔΓ</th><th scope="col">ΒΑΘ</th></tr></thead>
        <tbody>
          {#each rows as row, index (row.id)}
            <tr class:club-row={clubRow(row.team_name)}>
              <td>{index + 1}</td>
              <th scope="row"><span class="standing-team">{#if row.team_logo}<PublicImage src={row.team_logo} alt="" />{/if}<span>{row.team_name}</span></span></th>
              <td>{row.played}</td><td>{row.won}</td><td>{row.drawn}</td><td>{row.lost}</td>
              <td class:positive={Number(row.goals_for) > Number(row.goals_against)} class:negative={Number(row.goals_for) < Number(row.goals_against)}>
                {Number(row.goals_for) > Number(row.goals_against) ? '+' : ''}{Number(row.goal_difference)}
              </td>
              <td class="points">{row.points}</td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  {:else}
    <p class="home-standings-empty" role="status">{available ? 'Δεν έχει δημοσιευτεί επίσημη βαθμολογία.' : 'Η βαθμολογία δεν είναι προσωρινά διαθέσιμη.'}</p>
  {/if}
</section>

<style>
  .home-standings{min-width:0;padding:24px 0;border-block:1px solid var(--lf-color-border,#303030);color:var(--lf-color-text,#fff)}
  header{display:flex;align-items:end;justify-content:space-between;gap:18px;margin:0 0 18px}
  header .public-eyebrow{margin:0 0 7px;color:var(--lf-color-accent,#f6bb38);font-size:11px;font-weight:700;letter-spacing:.08em}
  h2{margin:0;font:700 clamp(24px,3vw,34px)/1 var(--club-display,'Fira Sans Extra Condensed',sans-serif)}
  header a{display:flex;align-items:center;gap:8px;color:var(--lf-color-accent,#f6bb38);font-size:12px;font-weight:700;text-decoration:none}
  .home-standings-scroll{overflow:auto;overscroll-behavior-inline:contain}
  table{width:100%;min-width:580px;border-collapse:collapse;text-align:start;font-size:13px;font-variant-numeric:tabular-nums}
  thead{color:var(--lf-color-accent,#f6bb38);background:#111}
  th,td{padding:12px 10px;border-bottom:1px solid var(--lf-color-border,#303030);white-space:nowrap}
  tbody th{font-weight:600}
  .standing-team{display:flex;align-items:center;gap:10px;min-width:0}
  .standing-team :global(img){width:27px;height:27px;object-fit:contain;flex:none}
  .points{color:var(--lf-color-accent,#f6bb38);font-weight:800}
  .positive{color:#56c680}.negative{color:#ee6671}
  tr.club-row{background:color-mix(in srgb,var(--lf-color-accent,#f6bb38) 9%,transparent)}
  .home-standings-empty{margin:0;padding:22px 0;color:var(--lf-color-muted,#aaa)}
  @media(max-width:600px){header{align-items:start;flex-direction:column} th,td{padding:11px 8px}}
  .compact { padding:clamp(12px,1.5vw,20px);background:var(--lf-color-surface);border:1px solid var(--lf-color-border); }
  .compact header { align-items:center;gap:8px; }
  .compact header a { min-height:44px; }
  .compact h2 { font-size:clamp(20px,2vw,28px); }
  .compact table { min-width:0; }
  .compact :is(td,th) { padding:10px 4px;white-space:normal;overflow-wrap:anywhere; }
  .compact tr > :nth-child(n+4):nth-child(-n+6) { display:none; }
  .compact .standing-team { gap:4px; }
  .compact .standing-team :global(img) { width:21px;height:21px; }
  .compact tr.club-row { background:var(--lf-color-text);color:var(--lf-color-bg); }
  .compact tr.club-row td { color:inherit; }
</style>
