<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import {mappedPitchEvent,pitchCornerNames,type PitchMappingDraft,type PitchPickMode} from './match-pitch-mapping.ts';
  import {normalizedPoint,type Point} from './match-analysis.ts';
  import type {PitchOrientation} from './match-event-overview.ts';
  let {draft,orientation,enabled,mode,error,onMode,onPick,onReset,onOrientation}:{draft:PitchMappingDraft;orientation?:PitchOrientation;enabled:boolean;mode:PitchPickMode|null;error:string;
    onMode:(mode:PitchPickMode|null)=>void;onPick:(point:Point)=>void;onReset:()=>void;onOrientation:(value:PitchOrientation|null)=>void}=$props();
  let x=$state<number|undefined>(10),y=$state<number|undefined>(10);
  const mapped=$derived(mappedPitchEvent(draft));
  function submitPoint(){
    if(!enabled||!mode||x===undefined||y===undefined)return;
    const point=normalizedPoint(x,y,100,100);if(point)onPick(point);
  }
  const percent=(n:number)=>Math.round(n*100)+'%';
  function orient(e:Event){const value=(e.currentTarget as HTMLSelectElement).value;onOrientation(value==='reference'||value==='rotated'?value:null);}
</script>
<section class="pitch-mapping" aria-label="Χειροκίνητη χαρτογράφηση φάσης" data-testid="analysis-pitch-mapping">
  <div class="analysis-heading">
    <h3>Χαρτογράφηση φάσης · 2D</h3>
    <ContextHint label="Πώς διαβάζονται οι θέσεις" text="Σχετική θέση στο γήπεδο, όχι μέτρα, αυτόματη ανίχνευση ή παρακολούθηση. Η βαθμονόμηση ισχύει μόνο για αυτή τη φάση."/>
  </div>
  <p>Στο ίδιο παγωμένο καρέ, επίλεξε τις τέσσερις ορατές γωνίες του γηπέδου με σταθερό προσανατολισμό. Αν δεν είναι ορατές όλες, μην κάνεις βαθμονόμηση. Χρησιμοποίησε μόνο σημεία στο έδαφος, όχι στον αέρα ή στο σώμα παίκτη.</p>
  {#if !enabled}<p role="status">Πάγωσε τη φάση και περίμενε να ολοκληρωθεί η μετακίνηση του βίντεο.</p>{/if}
  <div class="actions">
    <button type="button" disabled={!enabled||draft.corners.length===4} aria-pressed={mode==='corner'} onclick={()=>onMode(mode==='corner'?null:'corner')}>Επιλογή γωνιών · {draft.corners.length}/4</button>
    <button type="button" disabled={!enabled||draft.corners.length!==4} aria-pressed={mode==='origin'} onclick={()=>onMode(mode==='origin'?null:'origin')}>Αρχικό σημείο</button>
    <button type="button" disabled={!enabled||!draft.origin} aria-pressed={mode==='target'} onclick={()=>onMode(mode==='target'?null:'target')}>Τελικό σημείο</button>
    <button type="button" disabled={!draft.corners.length&&!mode} onclick={onReset}>Εκκαθάριση χάρτη</button>
  </div>
  {#if mode==='corner'}<p>Επόμενη γωνία: {pitchCornerNames[draft.corners.length]}</p>{/if}
  {#if mode&&enabled}
    <div class="coordinates">
      <label>X εικόνας (%)<input type="number" min="0" max="100" step="any" bind:value={x}/></label>
      <label>Y εικόνας (%)<input type="number" min="0" max="100" step="any" bind:value={y}/></label>
      <button type="button" onclick={submitPoint}>Καταχώριση σημείου χάρτη</button>
    </div>
  {/if}
  {#if error}<p role="alert">{error}</p>{/if}
  <svg class="mapped-pitch" viewBox="0 0 640 420" role="img" aria-label="Σχετική χαρτογράφηση φάσης στο γήπεδο" data-testid="analysis-mapped-pitch">
    <rect width="640" height="420" rx="10" fill="#204d35"/>
    {#each [0,2,4,6,8] as stripe}<rect x={20+stripe*60} y="20" width="60" height="380" fill="#fff" opacity=".045"/>{/each}
    <g fill="none" stroke="#dbe8d6" stroke-width="2" opacity=".85">
      <rect x="20" y="20" width="600" height="380"/><path d="M320 20V400 M20 100H115V320H20 M620 100H525V320H620 M20 160H55V260H20 M620 160H585V260H620"/>
      <circle cx="320" cy="210" r="52"/>
    </g>
    {#if mapped}
      {@const a={x:20+mapped.origin.x*600,y:20+mapped.origin.y*380}}
      {#if mapped.target}
        {@const b={x:20+mapped.target.x*600,y:20+mapped.target.y*380}}
        <line x1={a.x} y1={a.y} x2={b.x} y2={b.y} stroke="#65e7db" stroke-width="4" stroke-dasharray="8 5"/>
        <circle cx={b.x} cy={b.y} r="9" fill="#65e7db" stroke="#142b24" stroke-width="2"/>
      {/if}
      <circle cx={a.x} cy={a.y} r="10" fill="#f6c231" stroke="#142b24" stroke-width="2"/>
    {/if}
  </svg>
  {#if mapped}
    <p data-testid="analysis-mapped-coordinates">Αρχικό: X {percent(mapped.origin.x)} · Y {percent(mapped.origin.y)}{#if mapped.target} | Τελικό: X {percent(mapped.target.x)} · Y {percent(mapped.target.y)}{/if}</p>
    <label>Προσανατολισμός κοινού χάρτη
      <select aria-label="Προσανατολισμός κοινού χάρτη" value={orientation??''} disabled={!enabled||!!mode} onchange={orient}>
        <option value="">Χωρίς επιβεβαίωση</option><option value="reference">Ίδια εστία αριστερά και ίδια πλευρά πάνω</option><option value="rotated">Περιστροφή 180° σε σχέση με την αναφορά</option>
      </select>
    </label>
    <p class="hint">Χρησιμοποίησε την ίδια φυσική εστία και την ίδια πλάγια γραμμή ως αναφορά σε όλες τις φάσεις. Αν η αντιστοίχιση είναι αβέβαιη, άφησε τη φάση εκτός κοινού χάρτη. Αλλαγή σημείων απαιτεί νέα επιβεβαίωση.</p>
  {:else}<p>Δεν έχει καταχωριστεί έγκυρο σημείο φάσης.</p>{/if}
</section>
<style>
  .analysis-heading{display:flex;align-items:center;gap:6px;min-width:0}
  .pitch-mapping{display:grid;gap:10px;min-width:0;border:1px solid #86764b;border-radius:10px;padding:12px}
  h3,p{margin:0}p{font-size:.85rem;line-height:1.55}.hint{opacity:.82}
  .actions{display:flex;flex-wrap:wrap;gap:8px}.coordinates{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}.coordinates button{grid-column:1/-1}
  label{display:grid;gap:4px;min-width:0;font-size:.8rem}button,input,select{font:inherit;min-height:44px;min-width:0;max-width:100%;padding:8px;border:1px solid #86764b;border-radius:7px;box-sizing:border-box;color:inherit;background:var(--lf-elevated,var(--admin-soft,#20272c))}
  button{cursor:pointer}button:disabled{opacity:.5;cursor:default}button[aria-pressed=true]{background:#65e7db;color:#142b24;font-weight:700}
  button:focus-visible,input:focus-visible,select:focus-visible{outline:2px solid #f6c231;outline-offset:2px}
  .mapped-pitch{display:block;width:100%;max-width:100%;height:auto}
</style>
