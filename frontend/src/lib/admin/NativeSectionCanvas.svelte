<script lang="ts">
  import {canvasDrag,slotAt,type CanvasDrag} from './canvas-drag';
  import {fixed,canMove,nextSlot} from './native-section-order';
  export type NativeSectionPlacement = {
    id: string;
    label: string;
    required: boolean;
    movable?: boolean;
    enabled: boolean;
  };

  type Props = {
    sections: NativeSectionPlacement[];
    writable: boolean;
    sourceLinks?: Partial<Record<string,string>>;
    onToggle: (id: string, enabled: boolean) => void;
    onReorder: (from: number, to: number) => void;
  };

  const sources: Record<string,string> = {
    'academy-stats':'Δημοσιευμένα στατιστικά', 'academy-enquiry':'Εγγραφές και επικοινωνία',
    'academy-sponsors':'Χορηγοί Ακαδημίας', 'academy-reviews':'Δημοσιευμένες κριτικές',
    'academy-program':'Τμήματα και σεζόν', 'academy-groups':'Τμήματα και δημόσιο ωράριο',
    editorial:'Κείμενα και εικόνες σελίδας', destinations:'Πλοήγηση ιστοσελίδας',
    'academy-story':'Πληροφορίες Ακαδημίας', 'academy-fixtures':'Αγώνες Ακαδημίας',
    'contact-content':'Στοιχεία συλλόγου', 'shop-content':'Δημοσιευμένος κατάλογος',
    'news-content':'Δημοσιευμένα άρθρα', 'events-content':'Ημερολόγιο εκδηλώσεων',
    hero:'Αρχική και αγώνες', news:'Δημοσιευμένα άρθρα', 'match-center':'Διαχείριση αγώνων',
    standings:'Βαθμολογία διοργάνωσης', 'team-content':'Στοιχεία ομάδας και αγώνων',
    sponsors:'Χορηγοί', birthdays:'Γενέθλια με συγκατάθεση', 'player-of-the-month':'Ψηφοφορία',
    'academy-spotlight':'Ακαδημία', reviews:'Δημοσιευμένες κριτικές', 'sideline-promo':'Καμπάνια καταστήματος'
  };
  let { sections, writable, sourceLinks={}, onToggle, onReorder }: Props = $props();
  let dragging = $state<number | null>(null);
  let dropTarget = $state<number | null>(null);

  function startDrag(event: DragEvent, index: number) {
    if (!writable) {
      event.preventDefault();
      return;
    }
    dragging = index;
    if (event.dataTransfer) {
      event.dataTransfer.effectAllowed = 'move';
      event.dataTransfer.setData('text/plain', 'lf-native-section');
    }
  }

  function allowDrop(event: DragEvent, index: number) {
    if (!writable || dragging === null || !canReorder(dragging, index)) {
      dropTarget = null;
      return;
    }
    event.preventDefault();
    dropTarget = index;
    if (event.dataTransfer) event.dataTransfer.dropEffect = 'move';
  }

  function canReorder(from:number,to:number){return canMove(sections,from,to);}
  function grip(index:number):CanvasDrag {
    return {
      start(){
        if(!writable||dragging!==null||fixed(sections[index]))return false;
        dragging=index;
        return true;
      },
      move(x,y,handle){
        const target=slotAt(handle,x,y);
        dropTarget=target!==null&&canReorder(index,target)?target:null;
      },
      end(commit){
        const target=dropTarget;
        finishDrag();
        if(commit&&writable&&target!==null&&canReorder(index,target))onReorder(index,target);
      }
    };
  }

  function finishDrag() {
    dragging = null;
    dropTarget = null;
  }

  function drop(event: DragEvent, index: number) {
    if (!writable || dragging === null || !canReorder(dragging, index)) {
      finishDrag();
      return;
    }
    event.preventDefault();
    const from = dragging;
    finishDrag();
    onReorder(from, index);
  }
</script>

<section class="native-section-editor" aria-labelledby="native-section-title" data-testid="native-section-canvas">
  <header class="native-section-head">
    <div>
      <p class="native-section-kicker">ΣΥΝΘΕΣΗ ΣΕΛΙΔΑΣ</p>
      <h3 id="native-section-title">Ενότητες σελίδας</h3>
      <p class="native-section-description">Σύρε τις ενότητες ή χρησιμοποίησε τα βέλη. Οι σύνδεσμοι ανοίγουν την πηγή των δεδομένων. Η σειρά και η ορατότητα αλλάζουν στο πρόχειρο.</p>
    </div>
    <span class="native-section-count">{sections.filter(section => section.enabled).length}<span> / {sections.length} ενεργές</span></span>
  </header>

  <ol data-sort-surface class="native-section-list" aria-label="Σειρά ενοτήτων σελίδας">
    {#each sections as section, index (section.id)}
      {@const up=nextSlot(sections,index,-1)}
      {@const down=nextSlot(sections,index,1)}
      <li data-drop-slot={index}
        class="native-section-row"
        class:disabled={!section.enabled}
        class:dragging={dragging === index}
        class:drop-target={dropTarget === index}
        ondragover={event => allowDrop(event, index)}
        ondrop={event => drop(event, index)}
      >
        <div class="native-section-order" aria-hidden="true">{String(index + 1).padStart(2, '0')}</div>
        {#if writable}
          <button
            class="native-section-grip"
            type="button"
            disabled={fixed(section)} draggable={!fixed(section)}
            use:canvasDrag={grip(index)}
            ondragstart={event => startDrag(event, index)}
            ondragend={finishDrag}
            aria-label={fixed(section) ? section.label + ' · σταθερή θέση' : 'Σύρετε για μετακίνηση: ' + section.label}
            title={fixed(section) ? 'Η βασική ενότητα διατηρεί τη θέση της' : 'Σύρετε για μετακίνηση'}
          >⠿</button>
        {:else}
          <span class="native-section-grip is-static" aria-hidden="true">⠿</span>
        {/if}

        <div class="native-section-copy">
          <strong>{section.label}</strong>
          {#if sourceLinks[section.id]}
            <a href={sourceLinks[section.id]}>{sources[section.id]} ↗</a>
          {:else}
            <small>{sources[section.id] ?? 'Διαχείριση ιστοσελίδας'}</small>
          {/if}
          <span>{section.required ? 'Βασική ενότητα' : 'Προαιρετική ενότητα'}</span>
        </div>

        {#if writable}
          <div class="native-section-tools">
            <div class="native-section-reorder" role="group" aria-label={'Σειρά ενότητας: ' + section.label}>
              <button type="button" aria-label={'Μετακίνηση ' + section.label + ' πάνω'} title="Πάνω"
                disabled={up<0} onclick={() => onReorder(index, up)}>↑</button>
              <button type="button" aria-label={'Μετακίνηση ' + section.label + ' κάτω'} title="Κάτω"
                disabled={down<0} onclick={() => onReorder(index, down)}>↓</button>
            </div>
            <label class="native-section-toggle" class:locked={section.required}>
              <input
                type="checkbox"
                checked={section.enabled}
                disabled={section.required}
                aria-label={section.required ? section.label + ' (υποχρεωτική)' : 'Εμφάνιση: ' + section.label}
                onchange={event => onToggle(section.id, event.currentTarget.checked)}
              />
              <span>{section.enabled ? 'Εμφανίζεται' : 'Κρυφή'}</span>
            </label>
          </div>
        {:else}
          <span class="native-section-state">{section.enabled ? 'Εμφανίζεται' : 'Κρυφή'}</span>
        {/if}
      </li>
    {/each}
  </ol>
  {#if !writable}<p class="native-section-readonly">Έχεις δικαίωμα προβολής. Η διάταξη είναι μόνο για ανάγνωση.</p>{/if}
</section>

<style>
  .native-section-editor {
    --nse-gold: var(--admin-gold, #e1b356);
    --nse-bg: var(--admin-surface, #131313);
    --nse-rail: var(--admin-rail, #101010);
    --nse-line: var(--admin-line, #303030);
    --nse-text: var(--admin-text, #fff);
    --nse-muted: var(--admin-muted, #bcbcbc);
    min-width: 0;
    overflow: hidden;
    border: 1px solid var(--nse-line);
    border-radius: 6px;
    background: var(--nse-bg);
    color: var(--nse-text);
  }
  .native-section-head {
    display: flex;
    justify-content: space-between;
    align-items: flex-start;
    gap: 16px;
    padding: 18px 20px;
    border-bottom: 1px solid var(--nse-line);
    background: linear-gradient(110deg, #1a1711, var(--nse-rail) 68%);
  }
  .native-section-kicker {
    margin: 0 0 5px;
    color: var(--nse-gold);
    font: 700 .68rem/1.2 'Fira Sans', system-ui, sans-serif;
    letter-spacing: .13em;
  }
  .native-section-head h3 {
    margin: 0;
    font: 800 1.35rem/1.1 'Fira Sans Extra Condensed', 'Fira Sans', sans-serif;
    letter-spacing: .02em;
  }
  .native-section-description {
    margin: 7px 0 0;
    color: var(--nse-muted);
    font-size: .82rem;
    line-height: 1.45;
  }
  .native-section-count {
    flex: none;
    display: inline-flex;
    align-items: baseline;
    gap: 5px;
    padding: 7px 9px;
    border: 1px solid #6b542b;
    border-radius: 4px;
    color: var(--nse-gold);
    font-size: .8rem;
    font-weight: 800;
    white-space: nowrap;
  }
  .native-section-count span { color: var(--nse-muted); font-weight: 500; }
  .native-section-list { display: grid; gap: 1px; margin: 0; padding: 8px; list-style: none; background: var(--nse-line); }
  .native-section-row {
    display: grid;
    grid-template-columns: 38px 28px minmax(0, 1fr) auto;
    align-items: center;
    gap: 10px;
    min-width: 0;
    padding: 10px 12px;
    background: var(--nse-bg);
    transition: opacity .18s ease, background-color .18s ease, box-shadow .18s ease, transform .18s ease;
  }
  .native-section-row.drop-target { box-shadow: inset 0 2px var(--nse-gold); background: #201b11; }
  .native-section-row.dragging { opacity: .48; }
  .native-section-row.disabled { opacity: .65; }
  .native-section-order { color: var(--nse-gold); font: 700 1rem/1 'Fira Sans Extra Condensed', sans-serif; font-variant-numeric: tabular-nums; }
  .native-section-grip, .native-section-reorder button {
    display: inline-grid;
    place-items: center;
    width: 34px;
    height: 34px;
    padding: 0;
    color: var(--nse-muted);
    border: 1px solid var(--nse-line);
    border-radius: 4px;
    background: var(--nse-rail);
    font-size: 1.1rem;
  }
  .native-section-grip[draggable='true'] { cursor: grab; touch-action:none;user-select:none;min-height:44px; }
  .native-section-grip[draggable='true']:active { cursor: grabbing; }
  .native-section-grip:focus-visible, .native-section-reorder button:focus-visible, .native-section-toggle input:focus-visible {
    outline: 2px solid var(--nse-gold);
    outline-offset: 2px;
  }
  .native-section-copy { display: grid; gap: 3px; min-width: 0; }
  .native-section-copy strong { overflow-wrap: anywhere; font-size: .9rem; font-weight: 700; }
  .native-section-copy span { color: var(--nse-muted); font-size: .72rem; }
  .native-section-tools { display: flex; align-items: center; gap: 10px; }
  .native-section-reorder { display: flex; gap: 4px; }
  .native-section-reorder button { width: 30px; height: 30px; font-size: .95rem; }
  .native-section-reorder button:not(:disabled):hover { color: var(--nse-gold); border-color: #806334; }
  .native-section-reorder button:disabled { opacity: .35; }
  .native-section-toggle { display: flex; align-items: center; gap: 7px; color: var(--nse-muted); font-size: .75rem; white-space: nowrap; }
  .native-section-toggle input { width: 17px; height: 17px; margin: 0; accent-color: var(--nse-gold); }
  .native-section-toggle.locked input { cursor: not-allowed; }
  .native-section-state { color: var(--nse-muted); font-size: .75rem; }
  .native-section-readonly { margin: 0; padding: 10px 16px; border-top: 1px solid var(--nse-line); color: var(--nse-muted); font-size: .78rem; }
  @media (max-width: 700px) {
    .native-section-head { padding: 15px; }
    .native-section-description { max-width: 35ch; }
    .native-section-row { grid-template-columns: 28px 26px minmax(0, 1fr); gap: 7px; padding: 10px 8px; }
    .native-section-tools { grid-column: 3; justify-content: space-between; width: 100%; padding-top: 5px; }
    .native-section-state { grid-column: 3; }
  }
  @media (prefers-reduced-motion: reduce) { .native-section-row { transition: none; } }
</style>
