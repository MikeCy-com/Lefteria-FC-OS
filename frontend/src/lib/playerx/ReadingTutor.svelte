<script lang="ts">
  import {themes,type Lesson} from './reading.ts';
  import type {Step} from './guided.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  let {lesson,guide,position,following,onNext,disabled}:{
    lesson:Lesson;guide:Step;position:string;following?:{lesson:Lesson;step:Step};onNext:()=>void;disabled:boolean;
  }=$props();
  let selected=$state<'hint'|'ask'|'stretch'|'next'>('hint');
  const prompts=[
    ['hint','Τι να προσέξω;'],['ask','Ρώτησέ με'],['stretch','Μια πρόκληση'],['next','Τι ακολουθεί;']
  ] as const;
  const panel=$props.id();
</script>

<section aria-label="Προσωπικός προπονητής">
  <header><PublicIcon name="target" size={19}/> Ο προπονητής μου <span>· {position}</span></header>
  <div class="choices" role="group" aria-label="Ζήτησε βοήθεια">
    {#each prompts as [view,label]}
      <button aria-pressed={selected===view} aria-controls={panel} onclick={()=>selected=view}>{label}</button>
    {/each}
  </div>
  <div id={panel} aria-live="polite">
    {#if selected==='next'}
      {#if following}
        <b>{themes[following.lesson.category]} · {following.lesson.title}</b>
        <p>{following.step.reason}</p>
        <button class="arrow" disabled={disabled} onclick={onNext}>Άνοιξε τη φάση <PublicIcon name="arrow" size={17}/></button>
      {:else}
        <p>Προς το παρόν έχεις μόνο αυτή τη φάση. Δοκίμασε την πρόκληση από άλλη θέση.</p>
      {/if}
    {:else if selected==='ask'}
      <b>Σκέψου δυνατά</b><p>{guide.question}</p>
      <button class="arrow" onclick={()=>selected='hint'}>Χρειάζομαι βοήθεια</button>
    {:else if selected==='stretch'}
      <b>{lesson.last_correct===false?'Ένα βήμα τη φορά':'Δες το αλλιώς'}</b><p>{guide.challenge}</p>
    {:else}
      <p>{guide.observe}</p>
      {#if lesson.last_correct===false&&lesson.reminder}<p class="reminder">{lesson.reminder}</p>{/if}
    {/if}
  </div>
</section>
<style>
  section{margin-top:24px;border-top:1px solid var(--lf-line);padding:18px 0 0;font-size:1rem}
  header,.choices,button{display:flex;align-items:center;flex-wrap:wrap;gap:8px}
  header,.arrow,b{font-weight:750;color:var(--lf-accent)}
  header span,.reminder{color:var(--lf-muted);font-weight:500}
  .choices{margin:12px 0 16px}
  button{font:650 .9rem var(--lf-body);background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);
    padding:10px 12px;min-height:44px;cursor:pointer}
  button[aria-pressed=true],button:hover{border-color:var(--lf-accent);color:var(--lf-accent)}
  button[aria-pressed=true]{background:var(--lf-accent-wash)}
  button:focus-visible{outline:2px solid var(--lf-text);outline-offset:3px}
  .arrow{padding:8px 0;background:none;border:0}
  p{margin:5px 0 8px;line-height:1.55}
</style>
