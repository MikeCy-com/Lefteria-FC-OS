<script lang="ts">
  import {themes,type Lesson} from './reading.ts';
  import {focusFor,type Track} from './guided.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  let {tracks,active,lessons,current,busy,choose,start}:{
    tracks:Track[];active:Track;lessons:Lesson[];current:Lesson;busy:boolean;
    choose:(track:Track)=>void;start:(lesson:Lesson)=>void;
  }=$props();
  const gap=$derived(focusFor(lessons,active));
  const picks=$derived(active.steps.slice(0,3));
  const map=$derived(new Map(lessons.map(l=>[l.topic,l])));
  const lines=[[30],[9,23,37,51],[14,30,46],[15,30,45]];
  const across=[11,29,55,80];
</script>

<section class="academies" aria-label="Ακαδημίες ανά θέση">
  <div class="strip">
    <strong>Ακαδημίες ανά θέση</strong>
    {#if gap}<span>Για εξάσκηση · <b>{themes[gap]}</b></span>{/if}
  </div>
  <div class="roles" role="group" aria-label="Διάλεξε θέση">
    {#each tracks as track,i}
      {@const core=track.steps.filter(s=>s.core)}
      <button aria-pressed={active.position===track.position} disabled={busy} onclick={()=>choose(track)}>
        <svg viewBox="0 0 96 60" aria-hidden="true" fill="none">
          <g stroke="currentColor" opacity=".42">
            <path d="M1 1H95V59H1Z M48 1V59 M1 15H15V45H1 M95 15H81V45H95"/><circle cx="48" cy="30" r="8"/>
          </g>
          {#each lines as line,n}
            {#each line as y}
              <circle cx={across[n]} cy={y} r={n===i?4.3:2.1} fill="currentColor" opacity={n===i?1:.36}/>
            {/each}
          {/each}
        </svg>
        <span>
          <strong>{track.title}</strong>
          <small>{core.length?core.filter(s=>s.attempts).length+' / '+core.length+' βασικές φάσεις':'Κοινές φάσεις'}</small>
        </span>
      </button>
    {/each}
  </div>
  <p class="focus">{active.focus}</p>
  <div class="sequence" role="group" aria-label="Προτεινόμενη σειρά">
    {#each picks as step,i}
      {@const lesson=map.get(step.topic)}
      {#if lesson}
        <button class="part" aria-current={current.topic===step.topic?'step':undefined} disabled={busy} onclick={()=>start(lesson)}>
          <span class="digit">0{i+1}</span>
          <span><small>{i===0?'Πρόταση για σένα':step.core?'Βασική φάση':'Εφαρμογή'} · {themes[lesson.category]}</small>
            <strong>{lesson.title}</strong></span>
          <PublicIcon name="arrow" size={18}/>
        </button>
      {/if}
    {/each}
  </div>
</section>
<style>
  .academies{margin-block:24px;min-width:0}
  .strip,.roles button,.part{display:flex;align-items:center;gap:12px}
  .strip{justify-content:space-between;flex-wrap:wrap;margin-bottom:12px;font-size:1rem}
  .strip span,.focus,small{color:var(--lf-muted)}
  .strip b,.part[aria-current] .digit,.part[aria-current] :global(svg){color:var(--lf-accent)}
  .roles,.sequence{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:10px}
  button{font:500 1rem/1.35 var(--lf-body);background:var(--lf-surface);border:1px solid var(--lf-line);
    color:var(--lf-text);text-align:left;padding:14px;cursor:pointer;min-height:44px}
  button:hover,button[aria-pressed=true]{border-color:var(--lf-accent)}
  button:focus-visible{outline:2px solid var(--lf-text);outline-offset:3px}
  button[aria-pressed=true]{background:var(--lf-accent-wash);color:var(--lf-accent)}
  button:disabled{opacity:.6;cursor:default}
  button strong,small{display:block}
  button strong{font:750 1.15rem/1.25 var(--lf-heading)}
  small{font-size:.875rem;line-height:1.35;margin-top:3px}
  .roles svg{width:clamp(54px,6vw,88px);flex:none}
  .focus{margin:12px 0 18px;font-size:1rem}
  .sequence{grid-template-columns:repeat(auto-fit,minmax(min(100%,255px),1fr));gap:1px;background:var(--lf-line)}
  .part{border:0;border-bottom:3px solid transparent;align-items:center;gap:14px}
  .part span+span{flex:1}
  .part[aria-current],.part:hover{border-bottom-color:var(--lf-accent)}
  .part small{margin:0 0 4px}.part strong{font-size:1.08rem}
  .digit{font:750 1.65rem/1 var(--lf-heading);color:var(--lf-muted)}
  @media(max-width:980px){
    .roles{grid-template-columns:repeat(2,minmax(0,1fr))}
    .sequence{grid-template-columns:repeat(auto-fit,minmax(min(100%,195px),1fr))}
  }
  @media(max-width:640px){
    .roles button{padding:10px;display:grid;justify-items:start;gap:6px}
    .roles strong{font-size:1rem}.roles svg{width:58px}.focus{margin-bottom:12px}
    .sequence{grid-template-columns:1fr}.part{padding:10px 12px}.digit{font-size:1.25rem}
  }
</style>
