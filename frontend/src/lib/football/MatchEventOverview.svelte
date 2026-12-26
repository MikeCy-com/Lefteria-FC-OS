<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import {eventLabels,clockText,type AnalysisEvent,type Point} from './match-analysis.ts';
  import {mappedEventOverview,pitchGridColumns,pitchGridRows,type PitchOrientation} from './match-event-overview.ts';
  import type {PitchMappingDraft} from './match-pitch-mapping.ts';
  let {events,drafts,orientations,onJump}:{events:readonly AnalysisEvent[];drafts:Readonly<Partial<Record<number,PitchMappingDraft>>>;orientations:Readonly<Partial<Record<number,PitchOrientation>>>;onJump:(id:number)=>void}=$props();
  type Mode='points'|'density'|'vectors';
  let mode=$state<Mode>('points');
  const overview=$derived(mappedEventOverview(events,drafts,orientations));
  const modes:{id:Mode;label:string}[]=[{id:'points',label:'Σημεία'},{id:'density',label:'Πυκνότητα σημάνσεων'},{id:'vectors',label:'Πάσες / σουτ'}];
  const px=(p:Point)=>({x:20+p.x*600,y:20+p.y*380});
  const cw=600/pitchGridColumns,ch=380/pitchGridRows;
  const percent=(v:number)=>Math.round(v*100)+'%';
  function arrowHead(from:Point,to:Point){
    const a=px(from),b=px(to),angle=Math.atan2(b.y-a.y,b.x-a.x);
    return 'M'+(b.x-12*Math.cos(angle-.55))+' '+(b.y-12*Math.sin(angle-.55))+' L'+b.x+' '+b.y+' L'+(b.x-12*Math.cos(angle+.55))+' '+(b.y-12*Math.sin(angle+.55));
  }
</script>
<section class="event-overview" aria-label="Κοινός χάρτης χειροκίνητων σημάνσεων" data-testid="analysis-event-overview">
  <div class="analysis-heading">
    <h3>Χάρτης σημάνσεων</h3>
    <ContextHint label="Ποιες φάσεις εμφανίζονται στον χάρτη" context={mode} text="Ο χάρτης ακολουθεί τα φίλτρα της λίστας φάσεων. Μόνο έγκυρες χειροκίνητες θέσεις με επιβεβαιωμένο κοινό προσανατολισμό εμφανίζονται."/>
  </div>
  <p data-testid="analysis-overview-counts">Χαρτογραφημένες {overview.mapped.length} / {overview.total} · Χωρίς θέση {overview.unmapped} · Χωρίς προσανατολισμό {overview.unconfirmed}</p>
  <div class="actions" role="group" aria-label="Προβολή χάρτη">
    {#each modes as choice}<button type="button" aria-pressed={mode===choice.id} onclick={()=>mode=choice.id}>{choice.label}</button>{/each}
  </div>
  <p class="hint">{mode==='density'?'Η ένταση δείχνει αριθμό χειροκίνητων σημάνσεων ανά ζώνη, όχι χρόνο παραμονής ή διαδρομές παίκτη.':mode==='vectors'?'Μόνο σημάνσεις πάσας ή σουτ με διαφορετικό αρχικό και τελικό σημείο. Δεν επιβεβαιώνεται η έκβαση.':'Κάθε σημείο αντιστοιχεί στην αρχική θέση μίας καταγεγραμμένης φάσης.'} Δεν είναι αυτόματο tracking ή επίσημα στατιστικά.</p>
  <svg viewBox="0 0 640 420" class="overview-pitch" role="img" aria-label="Σχετικός χάρτης καταγεγραμμένων φάσεων" data-testid="analysis-overview-pitch">
    <rect width="640" height="420" rx="10" fill="#204d35"/>
    {#each [0,2,4,6,8] as stripe}<rect x={20+stripe*60} y="20" width="60" height="380" fill="#fff" opacity=".045"/>{/each}
    {#if mode==='density'}
      {#each overview.cells as cell}
        <rect x={20+cell.column*cw} y={20+cell.row*ch} width={cw} height={ch} fill={cell.count?'#f6c231':'#10271a'} opacity={cell.count&&overview.maximum>0 ? .15+.72*cell.count/overview.maximum : .16} stroke="#bcd1bf" stroke-width=".6" data-testid="analysis-overview-cell" data-count={cell.count}/>
        {#if cell.count}<text x={20+(cell.column+.5)*cw} y={20+(cell.row+.5)*ch+6} font-size="21" font-weight="800" text-anchor="middle" fill="#101d15" stroke="#f6c231" stroke-width=".4">{cell.count}</text>{/if}
      {/each}
    {/if}
    <g fill="none" stroke="#dbe8d6" stroke-width="2" opacity=".85">
      <rect x="20" y="20" width="600" height="380"/><path d="M320 20V400 M20 100H115V320H20 M620 100H525V320H620 M20 160H55V260H20 M620 160H585V260H620"/>
      <circle cx="320" cy="210" r="52"/>
    </g>
    {#if mode==='points'}
      {#each overview.mapped as event (event.id)}
        {@const a=px(event.origin)}
        <circle cx={a.x} cy={a.y} r="7" fill="#f6c231" stroke="#17271f" stroke-width="1.5" data-testid="analysis-overview-point"><title>{eventLabels[event.kind]} · {clockText(event.timeMs)}</title></circle>
      {/each}
    {:else if mode==='vectors'}
      {#each overview.vectors as event (event.id)}
        {#if event.target}
          {@const a=px(event.origin)}{@const b=px(event.target)}{@const color=event.kind==='shot'?'#f6c231':'#65e7db'}
          <g data-testid="analysis-overview-vector">
            <title>{eventLabels[event.kind]} · {clockText(event.timeMs)}</title>
            <circle cx={a.x} cy={a.y} r="4" fill={color}/><line x1={a.x} y1={a.y} x2={b.x} y2={b.y} stroke={color} stroke-width="3"/><path d={arrowHead(event.origin,event.target)} fill="none" stroke={color} stroke-width="3"/>
          </g>
        {/if}
      {/each}
    {/if}
  </svg>
  {#if mode==='vectors'}<p data-testid="analysis-overview-vector-count">Διαδρομές με δύο σημεία: {overview.vectors.length} · Πάσες: τιρκουάζ · Σουτ: κίτρινο</p>{/if}
  {#if mode==='density'}<p>Μέγιστος αριθμός σημάνσεων σε μία ζώνη: {overview.maximum}</p>{/if}
  {#if overview.mapped.length}
    <details><summary>Φάσεις στον χάρτη · {overview.mapped.length}</summary>
      <div class="event-list">{#each overview.mapped as event (event.id)}
        <button type="button" onclick={()=>onJump(event.id)}>{clockText(event.timeMs)} · {eventLabels[event.kind]} · X {percent(event.origin.x)} Y {percent(event.origin.y)}</button>
      {/each}</div>
    </details>
  {:else}<p>Δεν υπάρχουν επιβεβαιωμένες θέσεις για τα επιλεγμένα φίλτρα.</p>{/if}
</section>
<style>
  .analysis-heading{display:flex;align-items:center;gap:6px;min-width:0}
  .event-overview{display:grid;gap:10px;min-width:0;padding:12px;border:1px solid #86764b;border-radius:8px}
  h3,p{margin:0}p{font-size:.85rem;line-height:1.55}.hint{opacity:.82}
  .actions,.event-list{display:flex;flex-wrap:wrap;gap:8px}.event-list{max-height:240px;overflow:auto;padding-top:6px}
  button{font:inherit;min-height:44px;min-width:0;max-width:100%;padding:8px;border:1px solid #86764b;border-radius:7px;box-sizing:border-box;color:inherit;background:var(--lf-elevated,var(--admin-soft,#20272c));cursor:pointer}
  button[aria-pressed=true]{background:#65e7db;color:#142b24;font-weight:700}button:focus-visible{outline:2px solid #f6c231;outline-offset:2px}
  .overview-pitch{display:block;width:100%;height:auto;max-width:100%}summary{cursor:pointer;padding:7px 0}
</style>
