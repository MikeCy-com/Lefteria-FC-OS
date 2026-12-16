<script lang="ts">
  import {buildFacilityDirectory,type FacilityKind,type FacilityOrganization,type FacilityRecord} from './facility-directory.ts';

  let {organizationId,scopeId,cityId,locationId,kind,records,playingFields,contextItems}:{
    organizationId:FacilityOrganization;
    scopeId:string;
    cityId:string|null;
    locationId:string|null;
    kind:FacilityKind;
    records:readonly FacilityRecord[];
    playingFields:readonly FacilityRecord[];
    contextItems:readonly {label:string;value:string}[];
  }=$props();
  let query=$state(''),selectedId=$state<string|null>(null);
  const directory=$derived(buildFacilityDirectory({organizationId,scopeId,cityId,locationId,kind,records,playingFields},query));
  const selected=$derived(directory.visibleEntries.find(entry=>entry.id===selectedId)??directory.visibleEntries[0]??null);
  const kindLabel=$derived(kind==='playing_field'?'Γήπεδο αγώνα':'Βάση προπονήσεων');
  const detailId=$derived('facility-selected-'+kind);

  function showFocusedRecord(event:FocusEvent){
    const button=event.target;
    if(!(button instanceof HTMLButtonElement)||button.parentElement?.parentElement!==event.currentTarget)return;
    button.scrollIntoView({block:'nearest',inline:'nearest',behavior:'instant'});
  }
</script>

<section class="facility-directory" aria-label={kind==='playing_field'?'Κατάλογος γηπέδων αγώνων':'Κατάλογος βάσεων προπονήσεων'} data-testid="facility-directory">
  <div class="facility-toolbar">
    <label>Αναζήτηση εγκατάστασης
      <input type="search" maxlength="500" bind:value={query} placeholder="Όνομα ή διεύθυνση" data-testid="facility-search"/>
    </label>
    <button type="button" class="admin-secondary" onclick={()=>query=''} disabled={!query} data-testid="facility-clear">Καθαρισμός</button>
    <p class="facility-count" data-testid="facility-count">{directory.filteredCount} από {directory.total} {kind==='playing_field'?'γήπεδα':'βάσεις'}</p>
  </div>

  {#if directory.total===0}
    <p class="facility-empty" data-testid="facility-empty">{kind==='playing_field'?'Δεν υπάρχουν διαθέσιμα γήπεδα σε αυτόν τον κατάλογο.':'Δεν υπάρχουν διαθέσιμες βάσεις προπονήσεων σε αυτόν τον κατάλογο.'}</p>
  {:else if directory.filteredCount===0}
    <p class="facility-empty" role="status" data-testid="facility-no-match">Δεν βρέθηκαν εγκαταστάσεις με αυτή την αναζήτηση.</p>
  {:else}
    <div class="facility-layout">
      <ul class="facility-list" aria-label={kind==='playing_field'?'Διαθέσιμα γήπεδα αγώνων':'Διαθέσιμες βάσεις προπονήσεων'} onfocusin={showFocusedRecord} data-testid="facility-list">
        {#each directory.visibleEntries as entry (entry.id)}
          <li>
            <button type="button" aria-pressed={selected?.id===entry.id} aria-controls={detailId}
              onclick={()=>selectedId=entry.id} data-testid={'facility-select-'+entry.id}>
              <strong>{entry.name}</strong>
              <span>{entry.address??'Δεν έχει καταχωριστεί διεύθυνση'}</span>
            </button>
          </li>
        {/each}
      </ul>

      {#if selected}
        <article class="facility-detail" id={detailId} aria-labelledby={'facility-title-'+selected.id} data-testid="facility-detail">
          <header>
            <p class="facility-kind">{kindLabel}</p>
            <h3 id={'facility-title-'+selected.id}>{selected.name}</h3>
          </header>
          <section class="facility-section" aria-label="Στοιχεία τοποθεσίας">
            <h4>Τοποθεσία</h4>
            <dl class="facility-facts">
              {#each contextItems as item (item.label)}
                <div><dt>{item.label}</dt><dd>{item.value||'Δεν είναι διαθέσιμη'}</dd></div>
              {/each}
              <div><dt>Διεύθυνση</dt><dd data-testid="facility-address">{selected.address??'Δεν έχει καταχωριστεί'}</dd></div>
              <div><dt>Χάρτης</dt><dd data-testid="facility-map-state" data-state={selected.mapStatus}>
                {#if selected.mapUrl}
                  <a href={selected.mapUrl} target="_blank" rel="noopener noreferrer" data-testid="facility-map">Άνοιγμα στο Google Maps ↗</a>
                {:else if selected.mapStatus==='missing'}Δεν έχει καταχωριστεί
                {:else}Ο σύνδεσμος χάρτη δεν είναι διαθέσιμος{/if}
              </dd></div>
            </dl>
          </section>
          {#if kind==='training_base'}
            <section class="facility-section facility-relation" aria-label="Συνδεδεμένο γήπεδο">
              <h4>Συνδεδεμένο γήπεδο</h4>
              <p data-testid="facility-linked-field" data-state={selected.linkedFieldStatus}>
                {#if selected.linkedFieldStatus==='available'&&selected.linkedField}{selected.linkedField.name}
                {:else if selected.linkedFieldStatus==='none'}Δεν έχει συνδεθεί γήπεδο
                {:else}Το συνδεδεμένο γήπεδο δεν είναι διαθέσιμο στον τρέχοντα κατάλογο{/if}
              </p>
            </section>
          {/if}
        </article>
      {/if}
    </div>
  {/if}
</section>

<style>
  .facility-directory{display:grid;gap:20px;min-width:0;padding-block-start:12px}
  .facility-toolbar{display:flex;align-items:end;flex-wrap:wrap;gap:12px;min-width:0}
  .facility-toolbar label{display:grid;gap:6px;flex:1 1 240px;min-width:0}
  .facility-toolbar input{min-width:0;max-width:100%}
  .facility-toolbar button{flex:0 0 auto}
  .facility-count{margin:0 0 10px auto;font-size:13px;font-variant-numeric:tabular-nums;color:var(--admin-muted)}
  .facility-layout{display:grid;grid-template-columns:minmax(210px,300px) minmax(0,1fr);align-items:start;gap:24px;min-width:0}
  .facility-list{display:grid;gap:0;min-width:0;max-height:30rem;overflow:auto;overscroll-behavior:contain;list-style:none;padding:0;margin:0}
  .facility-list li{min-width:0}
  .facility-list button{display:grid;gap:6px;width:100%;min-width:0;padding:12px;text-align:start;white-space:normal;border:0;border-inline-start:2px solid transparent;border-block-end:1px solid var(--admin-line);border-radius:0;background:transparent;color:var(--admin-text)}
  .facility-list button[aria-pressed=true]{border-inline-start-color:var(--admin-accent);background:var(--admin-tint)}
  .facility-list button:focus-visible{outline-offset:-3px}
  .facility-list strong{font:700 17px/1.25 var(--admin-display);overflow-wrap:anywhere}
  .facility-list span{font-size:12px;font-weight:400;color:var(--admin-muted);overflow-wrap:anywhere}
  .facility-detail{display:grid;gap:20px;min-width:0;padding-inline-start:24px;border-inline-start:1px solid var(--admin-line)}
  .facility-detail header{display:grid;gap:6px;padding-block-end:16px;border-block-end:1px solid var(--admin-line)}
  .facility-detail h3{margin:0;font:700 clamp(1.5rem,2.4vw,2rem)/1.15 var(--admin-display);color:var(--admin-text);overflow-wrap:anywhere}
  .facility-kind{margin:0;font-size:12px;font-weight:700;color:var(--admin-accent)}
  .facility-section{display:grid;gap:12px;min-width:0}
  .facility-section h4{margin:0;font:700 17px/1.2 var(--admin-display)}
  .facility-facts{display:grid;gap:12px;margin:0;min-width:0}
  .facility-facts>div{display:grid;grid-template-columns:minmax(100px,140px) minmax(0,1fr);gap:12px;min-width:0}
  .facility-facts dt{color:var(--admin-muted);font-size:13px}
  .facility-facts dd{min-width:0;margin:0;overflow-wrap:anywhere}
  .facility-facts a{display:inline-flex;align-items:center;min-height:44px;margin-block:-10px}
  .facility-relation{padding-block-start:16px;border-block-start:1px solid var(--admin-line)}
  .facility-relation p{margin:0;overflow-wrap:anywhere}
  .facility-empty{margin:0;padding-block:12px;color:var(--admin-muted)}
  @media(max-width:900px){
    .facility-layout{grid-template-columns:minmax(0,1fr);gap:20px}
    .facility-list{max-height:18rem}
    .facility-detail{padding-inline-start:0;padding-block-start:20px;border-inline-start:0;border-block-start:1px solid var(--admin-line)}
  }
  @media(max-width:480px){
    .facility-toolbar label{flex-basis:100%}
    .facility-count{align-self:center;margin-block:0}
    .facility-facts>div{grid-template-columns:minmax(0,1fr);gap:4px}
  }
</style>
