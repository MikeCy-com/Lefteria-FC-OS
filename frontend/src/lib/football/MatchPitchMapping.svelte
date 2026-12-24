<script lang="ts">
  import {mappedPitchEvent,pitchCornerNames,type PitchMappingDraft,type PitchPickMode} from './match-pitch-mapping.ts';
  import {normalizedPoint,type Point} from './match-analysis.ts';
  import AdminDrillAnimation from '../admin/AdminDrillAnimation.svelte';
  import type {DrillAnimation} from '../admin/drill-animation.ts';
  import {mappedDrillPreview,type MappedDrillObject} from './match-drill-preview.ts';
  let {draft,enabled,mode,error,onMode,onPick,onReset}:{draft:PitchMappingDraft;enabled:boolean;mode:PitchPickMode|null;error:string;
    onMode:(mode:PitchPickMode|null)=>void;onPick:(point:Point)=>void;onReset:()=>void}=$props();
  let x=$state<number|undefined>(10),y=$state<number|undefined>(10);
  const mapped=$derived(mappedPitchEvent(draft));
  let objectKind=$state<MappedDrillObject>('ball'),seconds=$state(3);
  let preview=$state<DrillAnimation|null>(null);
  const draftKey=$derived(JSON.stringify(draft));
  const candidate=$derived(mappedDrillPreview(draft,objectKind,seconds));
  $effect(()=>{void draftKey;void enabled;preview=null;});
  function openPreview(){if(enabled&&candidate)preview=candidate;}
  function submitPoint(){
    if(!enabled||!mode||x===undefined||y===undefined)return;
    const point=normalizedPoint(x,y,100,100);if(point)onPick(point);
  }
  const percent=(n:number)=>Math.round(n*100)+'%';
</script>
<section class="pitch-mapping" aria-label="Χειροκίνητη χαρτογράφηση φάσης" data-testid="analysis-pitch-mapping">
  <h3>Χαρτογράφηση φάσης · 2D</h3>
  <p>Στο ίδιο παγωμένο καρέ, επίλεξε τις τέσσερις ορατές γωνίες του γηπέδου με σταθερό προσανατολισμό. Αν δεν είναι ορατές όλες, μην κάνεις βαθμονόμηση. Χρησιμοποίησε μόνο σημεία στο έδαφος, όχι στον αέρα ή στο σώμα παίκτη.</p>
  <p class="hint">Σχετική θέση στο γήπεδο, όχι μέτρα, αυτόματη ανίχνευση ή παρακολούθηση. Η βαθμονόμηση ισχύει μόνο για αυτή τη φάση.</p>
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
  {:else}<p>Δεν έχει καταχωριστεί έγκυρο σημείο φάσης.</p>{/if}
  {#if mapped?.target}
    <section class="shared-drill" aria-label="Προεπισκόπηση υπάρχοντος διαγράμματος άσκησης" data-testid="analysis-shared-drill">
      <h3>Μεταφορά στο υπάρχον γήπεδο ασκήσεων</h3>
      <p>Δοκιμαστική αναπαράσταση μόνο της επιλεγμένης διαδρομής. Ο προπονητής επιλέγει αντικείμενο και ενδεικτική διάρκεια. Δεν ανακατασκευάζονται αυτόματα πραγματικοί παίκτες ή η κίνηση του αγώνα.</p>
      <div class="actions">
        <label>Αντικείμενο προεπισκόπησης<select aria-label="Αντικείμενο προεπισκόπησης" bind:value={objectKind} onchange={()=>preview=null} disabled={!enabled}><option value="ball">Μπάλα</option><option value="player">Ενδεικτικός παίκτης</option></select></label>
        <label>Ενδεικτική διάρκεια<select aria-label="Ενδεικτική διάρκεια" bind:value={seconds} onchange={()=>preview=null} disabled={!enabled}>{#each [1,2,3,4,5,6,7,8,9,10] as n}<option value={n}>{n}″</option>{/each}</select></label>
        <button type="button" disabled={!enabled||!candidate} aria-expanded={!!preview&&enabled} onclick={()=>{if(preview)preview=null;else openPreview();}}>{preview?'Κλείσιμο προεπισκόπησης':'Προεπισκόπηση στο γήπεδο 3D'}</button>
      </div>
      {#if !candidate}<p>Τα σημεία πρέπει να διαφέρουν στο πλέγμα της υπάρχουσας άσκησης.</p>{/if}
      {#if preview&&enabled}
        <p class="hint">Χρησιμοποιείται το ίδιο διάγραμμα, οι κάμερες και τα 3D αντικείμενα του υπάρχοντος Drill Builder. Δεν αποθηκεύεται ούτε ανατίθεται άσκηση.</p>
        {#key preview}<AdminDrillAnimation animation={preview} readonly/>{/key}
      {/if}
    </section>
  {/if}
</section>
<style>
  .pitch-mapping{display:grid;gap:10px;min-width:0;border:1px solid #86764b;border-radius:10px;padding:12px}
  h3,p{margin:0}p{font-size:.85rem;line-height:1.55}.hint{opacity:.82}
  .actions{display:flex;flex-wrap:wrap;gap:8px}.coordinates{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}.coordinates button{grid-column:1/-1}
  label{display:grid;gap:4px;min-width:0;font-size:.8rem}button,input{font:inherit;min-height:44px;min-width:0;max-width:100%;padding:8px;border:1px solid #86764b;border-radius:7px;box-sizing:border-box;color:inherit;background:var(--lf-elevated,var(--admin-soft,#20272c))}
  button{cursor:pointer}button:disabled{opacity:.5;cursor:default}button[aria-pressed=true]{background:#65e7db;color:#142b24;font-weight:700}
  button:focus-visible,input:focus-visible{outline:2px solid #f6c231;outline-offset:2px}
  .mapped-pitch{display:block;width:100%;max-width:100%;height:auto}
  .shared-drill{display:grid;gap:10px;min-width:0;border-top:1px solid #86764b;padding-top:12px;--admin-text:var(--lf-text,#fff);--admin-soft:var(--lf-elevated,#20272c);--admin-border:#86764b;--admin-radius:7px;--admin-gold:var(--lf-accent,#f6c231);--admin-muted:var(--lf-text,#ddd);--admin-ink:#111;--admin-success-fill:#204d35}
  .shared-drill select{font:inherit;min-height:44px;min-width:0;max-width:100%;padding:8px;color:inherit;background:var(--admin-soft);border:1px solid #86764b;border-radius:7px}
</style>
