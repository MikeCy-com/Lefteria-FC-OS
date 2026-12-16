<script lang="ts">
 import {onDestroy,untrack} from 'svelte';
 import DrillPerspectivePitch from './DrillPerspectivePitch.svelte';
 import type {TacticalCamera} from './drill-perspective.ts';
 import {drillInsertionPoint} from './drill-scene-input.ts';
 import {objectKinds,emptyAnimation,addObject,removeObject,addFrame,moveObject,animationAt,animationSeconds,type DrillAnimation,type ObjectKind} from './drill-animation.ts';
 let {animation=$bindable(undefined),readonly=false,disabled=false}:{animation?:DrillAnimation;readonly?:boolean;disabled?:boolean}=$props();
 const names:Record<ObjectKind,string>={player:'Παίκτης',opponent:'Αντίπαλος',keeper:'Τερματοφύλακας',ball:'Μπάλα',cone:'Κώνος',mannequin:'Ομοίωμα',goal:'Εστία'};
 const colors:Record<ObjectKind,string>={player:'#f6c231',opponent:'#ef7070',keeper:'#65b788',ball:'#fff',cone:'#ef8338',mannequin:'#ad94ed',goal:'#ddd'};
 let frame=$state(0),selected=$state(0),kind=$state<ObjectKind>('player'),playing=$state(false),paused=$state(false),elapsed=$state(0),speed=$state(1);
 // Catalogue previews are light until opened explicitly. Editors start with
 // the same real players as the school, close enough to place on a phone.
 let camera=$state<'top'|TacticalCamera>(untrack(()=>readonly?'top':'diagonal'));
 let focused=$state(true),zoom=$state(1);
 let ticker:ReturnType<typeof setInterval>|null=null;
 const current=$derived(animation?.frames[Math.min(frame,animation.frames.length-1)]);
 const positions=$derived(animation?(playing||paused?animationAt(animation,elapsed):current?.positions??[]):[]);
 const locked=$derived(readonly||disabled||playing||paused);
 function stop(){if(ticker!==null)clearInterval(ticker);ticker=null;playing=false;}
 onDestroy(stop);
 function play(){if(!animation||playing)return;if(!paused)elapsed=0;paused=false;playing=true;let previous=performance.now();ticker=setInterval(()=>{const now=performance.now();elapsed+=(now-previous)/1000*speed;previous=now;if(animation&&elapsed>=animationSeconds(animation)){frame=animation.frames.length-1;paused=false;stop();}},33);}
 function pause(){if(playing){stop();paused=true;}}
 function chooseFrame(i:number){stop();paused=false;frame=i;elapsed=0;}
 function place(index:number,x:number,y:number){if(!animation||locked||!Number.isInteger(index)||index<0||index>=animation.objects.length||!Number.isFinite(x)||!Number.isFinite(y))return;animation=moveObject(animation,frame,index,{x:Math.max(0,Math.min(100,Math.round(x))),y:Math.max(0,Math.min(100,Math.round(y)))});}
 function position(x:number,y:number){place(selected,x,y);}
 function selectObject(index:number){if(disabled||playing||paused||!animation||index<0||index>=animation.objects.length)return;selected=index;}
 function create(){if(disabled||readonly)return;animation=emptyAnimation();frame=0;selected=0;camera='diagonal';focused=true;zoom=1;}
 function pitchClick(e:MouseEvent){if(locked||!animation||e.detail===0)return;const r=e.currentTarget as HTMLButtonElement;const bounds=r.getBoundingClientRect();position((e.clientX-bounds.left)/bounds.width*100,(e.clientY-bounds.top)/bounds.height*100);}
 function insert(){if(!animation||locked||animation.objects.length>=16)return;animation=addObject(animation,kind,drillInsertionPoint(current?.positions??[]));selected=animation.objects.length-1;focused=true;zoom=1;}
 function remove(){if(!animation||locked)return;animation=removeObject(animation,selected);selected=Math.min(selected,animation.objects.length-1);}
 function newFrame(){if(!animation||locked||animation.frames.length>=12)return;animation=addFrame(animation,frame);frame++;}
 function deleteFrame(){if(!animation||locked||animation.frames.length<=1)return;animation={...animation,frames:animation.frames.filter((_,i)=>i!==frame)};frame=Math.min(frame,animation.frames.length-1);}
 function duration(seconds:number){if(!animation||locked||!Number.isInteger(seconds)||seconds<1||seconds>10)return;animation={...animation,frames:animation.frames.map((f,i)=>i===frame?{...f,seconds}:f)};}
</script>
<section class="animation" aria-label="Διάγραμμα και κίνηση άσκησης" data-testid="drill-animation-editor">
 {#if !animation}
  {#if !readonly}<div class="empty-diagram"><strong>Σχεδίασε την άσκηση στο γήπεδο.</strong><p>Τοποθέτησε παίκτες και εξοπλισμό και όρισε τα βήματα κίνησης.</p><button type="button" {disabled} onclick={create}>+ Δημιουργία διαγράμματος</button></div>{/if}
 {:else}
  <div class="toolbar">
   <button type="button" disabled={playing} onclick={play}>▶ {paused?'Συνέχεια':'Αναπαραγωγή'}</button>
   <button type="button" disabled={!playing} onclick={pause}>Παύση</button>
   <button type="button" onclick={()=>chooseFrame(0)}>↺ Αρχή</button>
   <label>Ταχύτητα <select aria-label="Ταχύτητα" bind:value={speed}><option value={0.5}>0.5×</option><option value={1}>1×</option><option value={2}>2×</option></select></label>
   <span>{animationSeconds(animation)}″ · {playing||paused?Math.min(animationSeconds(animation),Math.floor(elapsed)):frame+1}{playing||paused?'″':' / '+animation.frames.length+' βήματα'}</span>
  </div>
  {#if !readonly}
   <div class="toolbar object-tools">
    <label>Αντικείμενο <select aria-label="Αντικείμενο" data-testid="animation-object-kind" bind:value={kind} disabled={locked}>{#each objectKinds as k}<option value={k}>{names[k]}</option>{/each}</select></label>
    <button type="button" class="add-object" disabled={locked||animation.objects.length>=16} onclick={insert}>+ Προσθήκη</button>
    <span class="object-count">{animation.objects.length} / 16</span>
   </div>
  {/if}
  <div class="toolbar camera-tools" aria-label="Κάμερα γηπέδου"><button type="button" aria-pressed={camera==='top'} onclick={()=>camera='top'}>2D · Κάτοψη</button><button type="button" aria-pressed={camera==='sideline'} onclick={()=>camera='sideline'}>3D · Πλάγια</button><button type="button" aria-pressed={camera==='diagonal'} onclick={()=>camera='diagonal'}>3D · Διαγώνια</button></div>
  {#if camera!=='top'}
   <div class="toolbar view-tools" aria-label="Κάδρο γηπέδου">
    <button type="button" aria-pressed={!focused} onclick={()=>{focused=false;zoom=1;}}>Όλο το γήπεδο</button>
    <button type="button" aria-pressed={focused} onclick={()=>{focused=true;zoom=1;}}>Επιλεγμένο αντικείμενο</button>
    <button type="button" aria-label="Απομάκρυνση κάμερας" disabled={!focused||zoom<=.65} onclick={()=>zoom=Math.max(.65,zoom-.2)}>−</button>
    <button type="button" aria-label="Προσέγγιση κάμερας" disabled={!focused||zoom>=2} onclick={()=>zoom=Math.min(2,zoom+.2)}>+</button>
   </div>
  {/if}
  {#if camera==='top'}
  <button type="button" class="pitch" aria-label="Γήπεδο · επιλέξτε θέση ή χρησιμοποιήστε τα πεδία συντεταγμένων" disabled={locked} onclick={pitchClick}>
   <svg viewBox="0 0 600 400" aria-hidden="true">
    <rect width="600" height="400" fill="#287748"/>
    {#each [0,2,4,6,8] as stripe}<rect x={stripe*60} width="60" height="400" fill="#ffffff" opacity=".045"/>{/each}
    <g fill="none" stroke="#e9f2d5" stroke-width="2" opacity=".8"><rect x="12" y="12" width="576" height="376"/><path d="M300 12V388 M12 100H100V300H12 M588 100H500V300H588 M12 155H44V245H12 M588 155H556V245H588"/><circle cx="300" cy="200" r="52"/></g>
    {#if !playing&&!paused&&current&&animation.frames[frame+1]}
     {#each current.positions as p,i}
      {@const n=animation.frames[frame+1].positions[i]}
      {#if p.x!==n.x||p.y!==n.y}<line x1={p.x*6} y1={p.y*4} x2={n.x*6} y2={n.y*4} stroke={colors[animation.objects[i]]} stroke-width="3" stroke-dasharray="6 5"/><circle cx={n.x*6} cy={n.y*4} r="4" fill={colors[animation.objects[i]]}/>{/if}
     {/each}
    {/if}
    {#each positions as p,i}
     {@const k=animation.objects[i]}
     <g transform={'translate('+p.x*6+' '+p.y*4+')'}>
      {#if !readonly&&!playing&&!paused&&selected===i}<circle r="17" fill="none" stroke="#fff" stroke-width="2"/>{/if}
      {#if k==='cone'}<path d="M0 -10 L9 8 L-9 8 Z" fill={colors[k]} stroke="#212121"/>
      {:else if k==='goal'}<rect x="-15" y="-10" width="30" height="20" fill="none" stroke={colors[k]} stroke-width="3"/>
      {:else if k==='mannequin'}<rect x="-7" y="-12" width="14" height="24" rx="3" fill={colors[k]} stroke="#212121"/>
      {:else}<circle r={k==='ball'?6:12} fill={colors[k]} stroke="#212121" stroke-width="1.5"/>{#if k!=='ball'}<text text-anchor="middle" y="4" font-size="12" font-weight="bold" fill="#171717">{i+1}</text>{/if}{/if}
     </g>
    {/each}
   </svg>
  </button>
  {:else}
    <DrillPerspectivePitch {positions} objects={animation.objects} {camera} {selected} {focused} {zoom} {playing}
      editable={!locked} frameIndex={frame} nextPositions={!playing&&!paused?animation.frames[frame+1]?.positions:undefined}
      onselect={selectObject} onposition={(index,point)=>place(index,point.x,point.y)} onfallback={()=>camera='top'}/>
  {/if}
  <div class="timeline object-selection" aria-label="Επιλογή αντικειμένου">
   {#each animation.objects as k,i}<button type="button" disabled={disabled||playing||paused} aria-pressed={selected===i} onclick={()=>selectObject(i)}><span class="kit-dot" style:background={colors[k]} aria-hidden="true"></span> {i+1}. {names[k]}</button>{/each}
  </div>
  <div class="timeline" aria-label="Βήματα κίνησης">
   {#each animation.frames as f,i}<button type="button" aria-pressed={frame===i&&!playing&&!paused} onclick={()=>chooseFrame(i)}>{i+1} · {f.seconds}″</button>{/each}
   {#if !readonly}<button type="button" disabled={locked||animation.frames.length>=12} onclick={newFrame}>+ Βήμα</button>{/if}
  </div>
  {#if !readonly&&current}
   <div class="toolbar">
    <label>Διάρκεια βήματος <select aria-label="Διάρκεια βήματος" value={current.seconds} disabled={locked} onchange={e=>duration(Number(e.currentTarget.value))}>{#each Array.from({length:10},(_,i)=>i+1) as s}<option value={s}>{s}″</option>{/each}</select></label>
    <button type="button" disabled={locked||animation.frames.length<=1} onclick={deleteFrame}>Διαγραφή βήματος</button>
   </div>
   {#if current.positions[selected]}
    <div class="toolbar"><label>X <input aria-label="X" type="range" min="0" max="100" step="1" value={current.positions[selected].x} disabled={locked} oninput={e=>position(e.currentTarget.valueAsNumber,current?.positions[selected].y??0)}/></label><label>Y <input aria-label="Y" type="range" min="0" max="100" step="1" value={current.positions[selected].y} disabled={locked} oninput={e=>position(current?.positions[selected].x??0,e.currentTarget.valueAsNumber)}/></label><button type="button" disabled={locked||animation.objects.length<=1} onclick={remove}>Αφαίρεση αντικειμένου</button></div>
   {/if}
   <p>Επίλεξε αντικείμενο και πάτησε τη θέση του ή σύρε το στο 3D γήπεδο. Πρόσθεσε βήμα για την επόμενη κίνηση. Οι θέσεις αποθηκεύονται με την έκδοση της άσκησης.</p>
   <button type="button" disabled={locked} onclick={()=>{stop();animation=undefined;frame=0;selected=0;}}>Αφαίρεση διαγράμματος</button>
  {/if}
 {/if}
</section>
<style>
 .animation{display:grid;gap:12px;min-width:0}.toolbar,.timeline{display:flex;align-items:center;gap:8px;flex-wrap:wrap;min-width:0}
 .animation button,.animation select{min-height:44px;padding:8px 12px;color:var(--admin-text);background:var(--admin-soft);border:1px solid var(--admin-border);border-radius:var(--admin-radius);font:inherit;font-size:.8125rem;line-height:1.35;cursor:pointer;max-width:100%}
 .animation button[aria-pressed=true]{border-color:var(--admin-gold);color:var(--admin-gold)}.animation button:focus-visible,.animation select:focus-visible,.animation input:focus-visible{outline:2px solid var(--admin-gold);outline-offset:3px}
 .animation button:disabled{opacity:.55;cursor:default}.animation label{display:flex;gap:6px;align-items:center;min-width:0;font-size:.8125rem;white-space:nowrap}.animation p{font-size:.8125rem;line-height:1.5;color:var(--admin-muted);margin:0}
 .animation .pitch{display:block;width:100%;padding:0;aspect-ratio:3/2;overflow:hidden;border:0;background:var(--admin-success-fill)}.animation .pitch:disabled{opacity:1}.pitch svg{display:block;width:100%;height:100%}.animation input{min-height:44px;max-width:125px;accent-color:var(--admin-gold)}
 .object-tools{padding-block:12px;border-block:1px solid var(--admin-border)}.object-tools .add-object{background:var(--admin-gold);border-color:var(--admin-gold);color:var(--admin-ink);font-weight:700}.object-count{margin-left:auto;color:var(--admin-muted);font-size:.75rem}
 .camera-tools{gap:4px}.camera-tools button{flex:1;min-width:90px}.view-tools{gap:6px}.view-tools button{min-width:44px}.view-tools button:nth-child(-n+2){flex:1}
 .object-selection{padding-bottom:12px;border-bottom:1px solid var(--admin-border)}.kit-dot{display:inline-block;width:8px;height:8px;border-radius:50%;margin-right:3px}.object-selection button{display:inline-flex;gap:4px;align-items:center}
 .empty-diagram{display:grid;gap:12px;justify-items:start;padding:20px;border:1px dashed var(--admin-border);border-radius:var(--admin-radius);background:var(--admin-soft)}.empty-diagram strong{color:var(--admin-text);font-size:1rem}
 @media(max-width:600px){.animation button,.animation select{padding:8px 10px;font-size:.75rem}.camera-tools button{min-width:82px;padding-inline:5px}.object-tools{gap:6px}.object-tools label{flex:1;flex-wrap:wrap}.object-tools select{flex:1;min-width:120px}.object-count{font-size:.6875rem}.view-tools button:nth-child(-n+2){font-size:.6875rem}.object-selection{gap:6px}.animation input{max-width:110px}}
</style>
