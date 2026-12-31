<script lang="ts">
  import {untrack} from 'svelte';
  import {dims,move,seats,shirt,type Material} from './playerx-studio.ts';
  import {positions,type Position} from '../playerx/studio-positions.ts';
  let {value=$bindable(),role,editable,resize}:{value:Material;role:Position;editable:boolean;resize:(n:number)=>void}=$props();
  let selected=$state(untrack(()=>value.controlled)),drag=$state(-1),angle=$state(0),spatial=$state(false);
  let surface=$state<HTMLDivElement>(),canvas=$state<HTMLCanvasElement>(),issue=$state(''),pending=$state(false);
  let index=$derived(Math.min(selected,value.players.length-1)),point=$derived(value.players[index]),n=$derived(value.size);
  let dimensions=$derived(dims[n]);
  function start(e:PointerEvent,i:number){
    selected=i;
    if(editable&&e.isPrimary){drag=i;(e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);}
  }
  function place(e:PointerEvent){
    if(!editable||drag<0||!surface||!e.isPrimary)return;
    const rect=surface.getBoundingClientRect();
    move(value,drag,100*(e.clientX-rect.left)/rect.width,100*(e.clientY-rect.top)/rect.height);
  }
  function step(e:KeyboardEvent,i:number){
    if(!editable||!['ArrowLeft','ArrowUp','ArrowDown','ArrowRight'].includes(e.key))return;
    e.preventDefault();selected=i;
    const p=value.players[i];move(value,i,p.x+Number(e.key==='ArrowRight')-Number(e.key==='ArrowLeft'),
      p.y+Number(e.key==='ArrowDown')-Number(e.key==='ArrowUp'));
  }
  $effect(()=>{
    if(!canvas||!spatial)return;
    let live=true,close:(()=>void)|undefined;
    const host=canvas;const model=$state.snapshot(value),yaw=angle;
    issue='';pending=true;
    import('./studio-model').then(({draw})=>{
      if(!live)return;
      close=draw(host,model,yaw);pending=false;
    }).catch(()=>{if(live){pending=false;issue='Η συσκευή δεν υποστηρίζει προβολή 3D. Χρησιμοποιήστε την κάτοψη.';}});
    return ()=>{live=false;close?.();};
  });
</script>

<div class="field-tools">
  <strong>{n}v{n} · {dimensions[0]} × {dimensions[1]} μ.</strong>
  <div class="modes">
    <button aria-pressed={!spatial} onclick={()=>spatial=false}>Κάτοψη</button>
    <button aria-pressed={spatial} onclick={()=>spatial=true}>3D</button>
  </div>
</div>
{#if spatial}
  <div class="render">
    <canvas bind:this={canvas} aria-label="Τρισδιάστατη διάταξη των δύο ομάδων"></canvas>
    {#if issue}<p role="alert">{issue}</p>{:else if pending}<p role="status">Προετοιμασία γηπέδου…</p>{/if}
  </div>
  <div class="modes">{#each [-38,0,38] as a}
    <button aria-pressed={angle===a} onclick={()=>angle=a}>{a<0?'Αριστερά':a?'Δεξιά':'Κέντρο'}</button>
  {/each}</div>
  <div class="legend"><span>● Μαθητής · {value.controlled+1}</span><span>▼ Μπάλα · {shirt(value.owner,n)}</span></div>
  <p>Προεπισκόπηση διάταξης. Η άσκηση παίζεται στον προσομοιωτή Unity.</p>
{:else}
  <div class="direction"><span>Η εστία μας</span><strong>Επίθεση →</strong></div>
  <div class="pitch" bind:this={surface} style:aspect-ratio={Math.min(1.7,dimensions[0]/dimensions[1]+.14)} role="group" aria-label="Διάταξη παικτών">
    <svg viewBox="0 0 600 400" fill="none" preserveAspectRatio="none" aria-hidden="true">
      <g stroke="currentColor" stroke-width="1.8">
        <path d="M12 12H588V388H12ZM300 12V388M12 102H106V298H12M588 102H494V298H588M12 155H50V245H12M588 155H550V245H588"/>
        <circle cx="300" cy="200" r="52"/>
        <path d="M106 161Q145 200 106 239M494 161Q455 200 494 239M12 175H2V225H12M588 175H598V225H588"/>
      </g>
      <circle cx="300" cy="200" r="3" fill="currentColor"/>
    </svg>
    {#each value.players as p,i}
      <button class="player" class:opponent={i>=n} class:learner={i===value.controlled} class:active={index===i}
        style:left={p.x+'%'} style:top={p.y+'%'} class:draggable={editable}
        aria-label={shirt(i,n)+(i===value.controlled?' · μαθητής':'')+(i===value.owner?' · με την μπάλα':'')}
        aria-pressed={index===i} onpointerdown={e=>start(e,i)} onpointermove={place}
        onpointerup={()=>drag=-1} onlostpointercapture={()=>drag=-1} onpointercancel={()=>drag=-1}
        onclick={()=>selected=i} onkeydown={e=>step(e,i)}>
        {i%n+1}{#if i===value.owner}<span aria-hidden="true"></span>{/if}
      </button>
    {/each}
  </div>
  <div class="legend"><span>● Μαθητής · {value.controlled+1}</span><span>○ Ομάδα</span><span>■ Αντίπαλοι</span><span>◉ Μπάλα · {value.owner%n+1}</span></div>
  {#if editable}
    <p>Σύρετε έναν παίκτη ή επιλέξτε τον από τη λίστα και χρησιμοποιήστε τα βέλη.</p>
    <div class="pair">
      <label>Μετακίνηση<select value={index} onchange={e=>selected=Number(e.currentTarget.value)}>
        {#each value.players as _,i}<option value={i}>{shirt(i,n)}</option>{/each}
      </select></label>
      <button class="ball" aria-pressed={value.owner===index} onclick={()=>value.owner=index}>{value.owner===index?'Έχει την μπάλα':'Δώσε την μπάλα'}</button>
    </div>
    <div class="pair">
      <label>Οριζόντια · {point.x}%<input type="range" min="4" max="96" disabled={index%n===0} value={point.x} oninput={e=>move(value,index,+e.currentTarget.value,point.y)}/></label>
      <label>Κάθετα · {point.y}%<input type="range" min={index%n?4:45} max={index%n?96:55} value={point.y} oninput={e=>move(value,index,point.x,+e.currentTarget.value)}/></label>
    </div>
  {/if}
{/if}
{#if editable}
  <div class="pair">
    <label>Μορφή παιχνιδιού<select value={n} onchange={e=>{resize(+e.currentTarget.value);selected=value.controlled;e.currentTarget.value=String(value.size);}}>
      {#each [5,7,9,11] as size}<option value={size}>{size}v{size}</option>{/each}
    </select></label>
    <label>Μαθητής · {positions[role]}<select bind:value={value.controlled}>
      {#each seats(role,n) as i}<option value={i}>{shirt(i,n)}</option>{/each}
    </select></label>
  </div>
{:else}
  <p>{positions[role]} · Αριθμός {value.controlled+1} · Μπάλα στον παίκτη {shirt(value.owner,n)}</p>
{/if}
<style>
  .field-tools,.direction,.legend,.modes{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap}
  .legend,.direction,p{font-size:.87rem;color:#c3cdc6;line-height:1.55}.direction{margin:14px 0 6px}
  .legend{margin-top:12px}.legend span:first-child,.direction strong{color:var(--playerx-green)}
  .pair{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(158px,100%),1fr));gap:14px;align-items:end;margin-top:12px}
  .pitch,.render{position:relative;margin:8px auto;background:#0d3529;isolation:isolate;border-radius:6px}
  .pitch{color:#c3efd985;background:repeating-linear-gradient(90deg,#124834 0 10%,#105039 10% 20%);container-type:inline-size}
  svg,canvas{display:block;width:100%;height:100%}.render{aspect-ratio:1.5}.render p{position:absolute;inset:23% 10%;text-align:center}
  .modes{justify-content:center;gap:6px}.modes button{min-height:39px}
  .pitch .player{position:absolute;transform:translate(-50%,-50%);border-radius:50%;border:2px solid #6aff46;background:#111917;color:#81ff5b;padding:0;
    width:clamp(22px,6.6cqw,38px);height:clamp(22px,6.6cqw,38px);min-height:0;
    font-size:clamp(11px,3cqw,17px);box-shadow:0 4px 6px #0007;font-weight:800;line-height:1;user-select:none;display:grid;place-items:center}
  .pitch .draggable{cursor:grab;touch-action:none}.pitch .draggable:active{cursor:grabbing}
  .pitch .opponent{border-color:#0a1210;border-radius:24%;background:#fff;color:#0a1210}
  .pitch .learner{color:#071005;background:var(--playerx-green);border-color:#142915;outline:2px solid var(--playerx-green);outline-offset:2px}
  .pitch .active{box-shadow:0 0 0 3px #fff,0 0 0 8px #fff3;z-index:2}
  .player span{border:3px solid white;box-shadow:0 0 0 1px #111;border-radius:50%;width:12px;height:12px;background:black;position:absolute;right:-7px;top:-6px}
  .pitch button:focus-visible{outline:3px dashed #fff;outline-offset:5px}
</style>

