<script lang="ts">
 import {onDestroy} from 'svelte';
 import DrillPerspectivePitch from './DrillPerspectivePitch.svelte';
 import type {TacticalCamera} from './drill-perspective.ts';
 import {objectKinds,emptyAnimation,addObject,removeObject,addFrame,moveObject,animationAt,animationSeconds,type DrillAnimation,type ObjectKind} from './drill-animation.ts';
 let {animation=$bindable(undefined),readonly=false,disabled=false}:{animation?:DrillAnimation;readonly?:boolean;disabled?:boolean}=$props();
 const names:Record<ObjectKind,string>={player:'Παίκτης',opponent:'Αντίπαλος',keeper:'Τερματοφύλακας',ball:'Μπάλα',cone:'Κώνος',mannequin:'Ομοίωμα',goal:'Εστία'};
 const colors:Record<ObjectKind,string>={player:'#f9c537',opponent:'#ef7070',keeper:'#55d8ee',ball:'#fff',cone:'#ff983a',mannequin:'#ad94ed',goal:'#ddd'};
 let frame=$state(0),selected=$state(0),kind=$state<ObjectKind>('player'),playing=$state(false),paused=$state(false),elapsed=$state(0),speed=$state(1);
 let camera=$state<'top'|TacticalCamera>('top');
 let ticker:ReturnType<typeof setInterval>|null=null;
 const current=$derived(animation?.frames[Math.min(frame,animation.frames.length-1)]);
 const positions=$derived(animation?(playing||paused?animationAt(animation,elapsed):current?.positions??[]):[]);
 const locked=$derived(readonly||disabled||playing||paused);
 function stop(){if(ticker!==null)clearInterval(ticker);ticker=null;playing=false;}
 onDestroy(stop);
 function play(){if(!animation||playing)return;if(!paused)elapsed=0;paused=false;playing=true;let previous=performance.now();ticker=setInterval(()=>{const now=performance.now();elapsed+=(now-previous)/1000*speed;previous=now;if(animation&&elapsed>=animationSeconds(animation)){frame=animation.frames.length-1;paused=false;stop();}},33);}
 function pause(){if(playing){stop();paused=true;}}
 function chooseFrame(i:number){stop();paused=false;frame=i;elapsed=0;}
 function position(x:number,y:number){if(!animation||locked)return;animation=moveObject(animation,frame,selected,{x:Math.max(0,Math.min(100,Math.round(x))),y:Math.max(0,Math.min(100,Math.round(y)))});}
 function pitchClick(e:MouseEvent){if(locked||!animation||e.detail===0)return;const r=e.currentTarget as HTMLButtonElement;const bounds=r.getBoundingClientRect();position((e.clientX-bounds.left)/bounds.width*100,(e.clientY-bounds.top)/bounds.height*100);}
 function insert(){if(!animation||locked)return;animation=addObject(animation,kind,{x:50,y:50});selected=animation.objects.length-1;}
 function remove(){if(!animation||locked)return;animation=removeObject(animation,selected);selected=Math.min(selected,animation.objects.length-1);}
 function newFrame(){if(!animation||locked||animation.frames.length>=12)return;animation=addFrame(animation,frame);frame++;}
 function deleteFrame(){if(!animation||locked||animation.frames.length<=1)return;animation={...animation,frames:animation.frames.filter((_,i)=>i!==frame)};frame=Math.min(frame,animation.frames.length-1);}
 function duration(seconds:number){if(!animation||locked||!Number.isInteger(seconds)||seconds<1||seconds>10)return;animation={...animation,frames:animation.frames.map((f,i)=>i===frame?{...f,seconds}:f)};}
</script>
<section class="animation" aria-label="Διάγραμμα και κίνηση άσκησης" data-testid="drill-animation-editor">
 {#if !animation}
  {#if !readonly}<button type="button" {disabled} onclick={()=>{animation=emptyAnimation();frame=0;selected=0;}}>+ Δημιουργία διαγράμματος</button>{/if}
 {:else}
  <div class="toolbar">
   <button type="button" disabled={playing} onclick={play}>▶ {paused?'Συνέχεια':'Αναπαραγωγή'}</button>
   <button type="button" disabled={!playing} onclick={pause}>Παύση</button>
   <button type="button" onclick={()=>chooseFrame(0)}>↺ Αρχή</button>
   <label>Ταχύτητα <select aria-label="Ταχύτητα" bind:value={speed}><option value={0.5}>0.5×</option><option value={1}>1×</option><option value={2}>2×</option></select></label>
   <span>{animationSeconds(animation)}″ · {playing||paused?Math.min(animationSeconds(animation),Math.floor(elapsed)):frame+1}{playing||paused?'″':' / '+animation.frames.length+' βήματα'}</span>
  </div>
  <div class="toolbar" aria-label="Κάμερα γηπέδου"><button type="button" aria-pressed={camera==='top'} onclick={()=>camera='top'}>2D · Κάτοψη</button><button type="button" aria-pressed={camera==='sideline'} onclick={()=>camera='sideline'}>3D · Πλάγια</button><button type="button" aria-pressed={camera==='diagonal'} onclick={()=>camera='diagonal'}>3D · Διαγώνια</button></div>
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
    <DrillPerspectivePitch {positions} objects={animation.objects} {camera}/>
    {#if !readonly}<p>Για τοποθέτηση με κλικ, επιστρέψτε στην κάτοψη 2D.</p>{/if}
  {/if}
  <div class="timeline" aria-label="Βήματα κίνησης">
   {#each animation.frames as f,i}<button type="button" aria-pressed={frame===i&&!playing&&!paused} onclick={()=>chooseFrame(i)}>{i+1} · {f.seconds}″</button>{/each}
   {#if !readonly}<button type="button" disabled={locked||animation.frames.length>=12} onclick={newFrame}>+ Βήμα</button>{/if}
  </div>
  {#if !readonly&&current}
   <div class="toolbar">
    <label>Αντικείμενο <select aria-label="Αντικείμενο" data-testid="animation-object-kind" bind:value={kind} disabled={locked}>{#each objectKinds as k}<option value={k}>{names[k]}</option>{/each}</select></label>
    <button type="button" disabled={locked||animation.objects.length>=16} onclick={insert}>+ Προσθήκη</button>
    <label>Διάρκεια βήματος <select aria-label="Διάρκεια βήματος" value={current.seconds} disabled={locked} onchange={e=>duration(Number(e.currentTarget.value))}>{#each Array.from({length:10},(_,i)=>i+1) as s}<option value={s}>{s}″</option>{/each}</select></label>
    <button type="button" disabled={locked||animation.frames.length<=1} onclick={deleteFrame}>Διαγραφή βήματος</button>
   </div>
   <div class="timeline" aria-label="Επιλογή αντικειμένου">
    {#each animation.objects as k,i}<button type="button" disabled={locked} aria-pressed={selected===i} onclick={()=>selected=i}><span style:color={colors[k]}>●</span> {i+1}. {names[k]}</button>{/each}
   </div>
   {#if current.positions[selected]}
    <div class="toolbar"><label>X <input aria-label="X" type="range" min="0" max="100" step="1" value={current.positions[selected].x} disabled={locked} oninput={e=>position(e.currentTarget.valueAsNumber,current?.positions[selected].y??0)}/></label><label>Y <input aria-label="Y" type="range" min="0" max="100" step="1" value={current.positions[selected].y} disabled={locked} oninput={e=>position(current?.positions[selected].x??0,e.currentTarget.valueAsNumber)}/></label><button type="button" disabled={locked||animation.objects.length<=1} onclick={remove}>Αφαίρεση αντικειμένου</button></div>
   {/if}
   <p>Επιλέξτε αντικείμενο και θέση στο γήπεδο. Προσθέστε βήμα και αλλάξτε θέσεις για κίνηση. Το διάγραμμα αποθηκεύεται με την έκδοση της άσκησης.</p>
   <button type="button" disabled={locked} onclick={()=>{stop();animation=undefined;frame=0;selected=0;}}>Αφαίρεση διαγράμματος</button>
  {/if}
 {/if}
</section>
<style>
 .animation{display:grid;gap:12px;min-width:0}.toolbar,.timeline{display:flex;align-items:center;gap:8px;flex-wrap:wrap}.animation button,.animation select{min-height:40px;padding:7px 10px;color:inherit;background:#212121;border:1px solid #666;border-radius:6px;cursor:pointer}.animation button[aria-pressed=true]{border-color:#f6bb38;color:#f6bb38}.animation button:disabled{opacity:.55;cursor:default}.animation label{display:flex;gap:6px;align-items:center}.animation p{font-size:.85rem;color:#aaa;margin:0}.animation .pitch{display:block;width:100%;padding:0;aspect-ratio:3/2;overflow:hidden;border:0;background:#287748}.animation .pitch:disabled{opacity:1}.pitch svg{display:block;width:100%;height:100%}.animation input{max-width:125px;accent-color:#f6bb38}
</style>
