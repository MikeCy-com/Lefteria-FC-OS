<script lang="ts">
  const searchId = $props.id();
  import ChoiceSearch from '../../ui/ChoiceSearch.svelte';
  import type { Snippet } from 'svelte';
  import { buildAcademyTerritoryDirectory, filterAcademyDirectory } from '../../public/academy-territory-directory';
  import { groupChoices, selectGroups } from '../../public/academy-group-finder';
  import type { PublicGroup } from '../../public/types';
  import MobileIcon from './MobileIcon.svelte';

  let { groups, children }: { groups: PublicGroup[]; children: Snippet<[PublicGroup[]]> } = $props();
  let query = $state('');
  let field = $state<HTMLInputElement>();
  let age = $state(''), season = $state(''), place = $state(''), year = $state('');
  const directory = $derived(buildAcademyTerritoryDirectory(groups));
  const options = $derived(groupChoices(directory));
  const active = $derived(Boolean(query.trim() || age || season || place || year));
  const facets = $derived(Boolean(options.ages.length || options.locations.length || options.seasons.length || options.birthYears.length));
  const visible = $derived.by(() => {
    if (!active) return groups;
    const matches = selectGroups(filterAcademyDirectory(directory, query), season, age, place, year);
    // Keep the club's published order even when a group has no verified venue.
    const ids = new Set(matches.unassigned.map(group => group.id));
    for (const city of matches.cities) {
      for (const location of city.locations) for (const group of location.groups) ids.add(group.id);
    }
    return groups.filter(group => ids.has(group.id));
  });
  // Retain a family's selection across refreshes unless that option was withdrawn.
  $effect(() => {
    if (age && !options.ages.includes(age)) age = '';
    if (year && !options.birthYears.includes(year)) year = '';
    if (season && !options.seasons.includes(season)) season = '';
    if (place && !options.locations.some(option => option.value === place)) place = '';
  });
  function reset() {
    query = age = season = place = year = '';
    field?.focus();
  }
</script>

{#if groups.length > 1 || active}
  <section class="finder" aria-label="Αναζήτηση τμήματος" data-testid="mobile-academy-finder">
    <label class="lf-field-caption" for={searchId}>Αναζήτηση τμήματος</label>
      <div class="app-search-frame">
      <MobileIcon name="search" size={18}/>
      <input id={searchId} type="search" autocomplete="off" maxlength="80" aria-label="Τμήμα, ηλικία, πόλη ή γήπεδο"
        placeholder="Τμήμα, ηλικία, πόλη ή γήπεδο" bind:this={field} bind:value={query}
        onkeydown={event => {
          if (event.key === 'Escape' && active && !event.isComposing) {
            event.preventDefault();
            event.stopPropagation();
            reset();
          }
        }}/>
    </div>
    {#if facets}
      <details>
        <summary>Φίλτρα τμημάτων
          {#if age || year || season || place}
            <span>{[age, year, season, options.locations.find(row => row.value === place)?.label].filter(Boolean).join(' · ')}</span>
          {/if}
        </summary>
        <div class="options">
          {#if options.ages.length}
            <label>Ηλικιακή κατηγορία
              <select bind:value={age}>
                <option value="">Όλες οι ηλικίες</option>
                {#each options.ages as value (value)}<option {value}>{value}</option>{/each}
              </select>
            </label>
          {/if}
          {#if options.birthYears.length}
            <ChoiceSearch title="Έτος γέννησης">
              <label>Έτος γέννησης
                <select bind:value={year}>
                  <option value="">Όλα τα έτη</option>
                  {#each options.birthYears as value (value)}<option {value}>{value}</option>{/each}
                </select>
              </label>
            </ChoiceSearch>
          {/if}
          {#if options.locations.length}
            <ChoiceSearch title="Τοποθεσία προπόνησης">
              <label>Τοποθεσία προπόνησης
                <select bind:value={place}>
                  <option value="">Όλες οι τοποθεσίες</option>
                  {#each options.locations as row (row.value)}<option value={row.value}>{row.label}</option>{/each}
                </select>
              </label>
            </ChoiceSearch>
          {/if}
          {#if options.seasons.length}
            <ChoiceSearch title="Σεζόν">
              <label>Σεζόν
                <select bind:value={season}>
                  <option value="">Όλες οι σεζόν</option>
                  {#each options.seasons as value (value)}<option {value}>{value}</option>{/each}
                </select>
              </label>
            </ChoiceSearch>
          {/if}
        </div>
      </details>
    {/if}
    <div class="results">
      <span role="status" aria-atomic="true">
        {#if !visible.length}Δεν βρέθηκε τμήμα.
        {:else}{#if active}{visible.length} από {/if}{groups.length} {groups.length === 1 ? 'τμήμα' : 'τμήματα'}{/if}
      </span>
      {#if active}<button type="button" onclick={reset}><MobileIcon name="close" size={16}/>Καθαρισμός</button>{/if}
    </div>
  </section>
{/if}
{#if visible.length || !groups.length}{@render children(visible)}{/if}

<style>
  .finder { min-width:0;display:grid;grid-template-columns:minmax(0,1fr);gap:4px; }
  .app-search-frame input { color:var(--lf-text);background:none;border:none;padding-inline:0; }
  .app-search-frame input::placeholder { color:var(--lf-muted);opacity:1; }
  summary { min-height:44px;padding:12px 4px;color:var(--lf-text);cursor:pointer;font-weight:700; }
  summary span { display:block;margin-block-start:4px;color:var(--lf-accent);font-weight:500;overflow-wrap:anywhere; }
  .options { display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,200px),1fr));gap:12px;padding:8px 0 16px; }
  label { display:grid;gap:4px;min-width:0;font-size:.875rem; }
  select { width:100%;min-width:0;min-height:44px;color:var(--lf-text);background:var(--lf-surface);padding:8px;
    font:500 1rem/1.2 var(--lf-heading);border:1px solid var(--lf-line);border-radius:var(--lf-radius); }
  .results { display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:4px 12px;
    color:var(--lf-muted);font-size:.9375rem;font-variant-numeric:tabular-nums; }
  button { display:flex;align-items:center;gap:4px;min-height:44px;padding:8px 4px;
    color:var(--lf-accent);background:transparent;font:inherit;font-weight:700;border:none;cursor:pointer; }
  :is(select,button,summary):focus-visible { outline:2px solid var(--lf-accent);outline-offset:2px; }
</style>
