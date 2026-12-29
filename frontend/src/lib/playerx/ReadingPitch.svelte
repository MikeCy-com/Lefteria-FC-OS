<script lang="ts">
  import {kinds,type Lesson} from './reading.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  let {scene,focus,target=0,onLook}:{
    scene:Lesson;focus:number;target?:number;onLook:(number:number)=>void
  }=$props();
  const me=$derived(scene.markers.find(m=>m.kind==='self')!);
  const end=$derived(scene.markers.find(m=>m.number===target));
  const point=$derived(scene.markers.find(m=>m.number===focus)??me);
  const dir=$derived(end?Math.atan2((end.y-me.y)*4,(end.x-me.x)*6):0);
  const description=$props.id();
</script>

<div class="field-wrap">
  <div class="direction"><span>Η εστία μας</span><strong>Επίθεση <PublicIcon name="arrow" size={18}/></strong></div>
  <div class="pitch" role="group" aria-label="Διάγραμμα της φάσης. Επιλέγεις έναν αριθμό για να μάθεις τι συμβαίνει.">
    <svg viewBox="0 0 600 400" fill="none" aria-hidden="true">
      <g stroke="currentColor" stroke-width="1.7">
        <path d="M17 16H583V384H17Z M300 16V384 M17 92H103V308H17 M583 92H497V308H583 M17 154H46V246H17 M583 154H554V246H583"/>
        <circle cx="300" cy="200" r="52"/>
        <path d="M103 160a50 50 0 0 1 0 80 M497 160a50 50 0 0 0 0 80 M17 16a12 12 0 0 0 12 12 M17 384a12 12 0 0 1 12-12 M583 16a12 12 0 0 1-12 12 M583 384a12 12 0 0 0-12-12"/>
        <path d="M17 178H5V222H17 M583 178H595V222H583" stroke-width="3"/>
      </g>
      <g fill="currentColor"><circle cx="300" cy="200" r="3"/><circle cx="75" cy="200" r="3"/><circle cx="525" cy="200" r="3"/></g>
      {#if end}
        {@const x=end.x*6-31*Math.cos(dir)}
        {@const y=end.y*4-31*Math.sin(dir)}
        <g stroke="var(--playerx-green)" stroke-width="4" stroke-linecap="round">
          <line class="movement" x1={me.x*6} y1={me.y*4} x2={x} y2={y} stroke-dasharray="9 10"/>
          <path d="M-11 -7L0 0L-11 7" transform={'translate('+x+' '+y+') rotate('+(dir*180/Math.PI)+')'}/>
          <circle cx={end.x*6} cy={end.y*4} r="29" stroke-width="2"/>
        </g>
      {/if}
    </svg>
    {#each scene.markers as m (m.number)}
      <button class="marker" class:here={point.number===m.number} class:goal={m.number===target}
        style:left={m.x+'%'} style:top={m.y+'%'} aria-pressed={point.number===m.number}
        aria-label={m.number+' · '+kinds[m.kind]+' · '+m.label+(m.number===scene.ball?' · Με την μπάλα':'')}
        aria-controls={description} onclick={()=>onLook(m.number)}>
        <span class={m.kind}>{m.number}</span>
        {#if m.number===scene.ball}<i aria-hidden="true"></i>{/if}
      </button>
    {/each}
  </div>
  <div class="key">
    <span><i class="self"></i> Εσύ · {me.number}</span><span><i class="teammate"></i> Ομάδα</span>
    <span><i class="opponent"></i> Αντίπαλοι</span>
    {#if scene.markers.some(m=>m.kind==='space')}<span><i class="space"></i> Χώρος</span>{/if}
    <span><i class="ball"></i> Μπάλα · {scene.ball}</span>
  </div>
  <div class="cue" id={description} aria-live="polite" aria-atomic="true">
    <span class="number">{point.number}</span>
    <div><strong>{point.label}</strong><p>{point.cue}</p></div>
  </div>
</div>

<style>
  .field-wrap{min-width:0;color:var(--lf-text,var(--admin-text));font-family:var(--club-font-body,system-ui)}
  .direction,.key,.key span,.direction strong,.cue{display:flex;align-items:center}
  .direction{margin:0 0 8px;justify-content:space-between;font-size:.81rem;color:var(--lf-muted,var(--admin-muted))}
  .direction strong{gap:7px;color:var(--playerx-green)}
  .pitch{container-type:inline-size;position:relative;isolation:isolate;width:100%;aspect-ratio:3/2;overflow:hidden;border:1px solid var(--playerx-edge);
    background:repeating-linear-gradient(90deg,transparent 0 10%,#ffffff07 10% 20%),radial-gradient(ellipse at 50% 45%,#1a553d,#0b3529 62%,#051e18)}
  .pitch svg{position:absolute;inset:0;width:100%;height:100%;color:#e1ffed7d}
  .field-wrap button.marker{position:absolute;display:grid;place-items:center;transform:translate(-50%,-50%);background:transparent;
    border:0;padding:0;width:clamp(34px,9cqw,56px);height:auto;min-width:0;min-height:0;aspect-ratio:1;cursor:pointer;color:inherit;box-shadow:none;border-radius:50%}
  .marker span{display:grid;place-items:center;width:clamp(24px,6.6cqw,44px);aspect-ratio:1;font-size:clamp(.813rem,3cqw,1.21rem);font-weight:850;line-height:1;border:2px solid currentColor;box-shadow:0 3px 6px #0007}
  .marker:focus-visible{outline:3px solid white;z-index:3;outline-offset:0}
  .marker.here span,.marker:hover span{outline:2px solid white;outline-offset:3px}
  .marker.goal span{outline-color:var(--playerx-green)}
  .self,.teammate,.opponent,.space{border-radius:50%}
  .self{background:var(--playerx-green);color:var(--playerx-black)}
  .teammate{color:var(--playerx-green);background:var(--playerx-black)}
  .opponent{color:var(--playerx-black);background:white;border-radius:23%}
  .space{background:#103b29;color:white;border-style:dashed!important}
  .key{gap:7px 16px;flex-wrap:wrap;font-size:.81rem;margin:14px 0;color:var(--lf-muted,var(--admin-muted))}
  .key span{gap:6px;white-space:nowrap}.key i{width:13px;height:13px;border:1.6px solid currentColor}
  .marker i,.key i.ball{background:radial-gradient(circle,#111 0 24%,white 27% 62%,#101010 65%);border-radius:50%;border:1px solid white}
  .marker i{position:absolute;top:2%;left:71%;width:clamp(12px,2.4cqw,18px);aspect-ratio:1}
  .cue{gap:13px;align-items:flex-start;padding:15px 0;border-top:1px solid var(--lf-line,var(--admin-line))}
  .cue p{margin:4px 0 0;font-size:.95rem;line-height:1.45;color:var(--lf-muted,var(--admin-muted))}
  .number{font-size:1.18rem;line-height:1;color:var(--playerx-green);border:1px solid var(--playerx-edge);width:38px;min-height:38px;display:grid;place-items:center;font-weight:800;flex-shrink:0}
  @media(prefers-reduced-motion:no-preference){.movement{animation:move 1.15s linear 2}@keyframes move{to{stroke-dashoffset:-38}}}
</style>
