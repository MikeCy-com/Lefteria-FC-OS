<script lang="ts">
  import {onMount} from 'svelte';
  import MobileFootballIqScene from './MobileFootballIqScene.svelte';
  import {passingReviewSummary,passingReviewFocus,type ReviewSpeed} from '../football-iq-review-summary.ts';
  import {createFootballFilm,sampleFilm,highlight} from '../football-iq-film.ts';
  import {createFootballPlayback} from '../football-iq-playback.ts';
  import type {PassingReplay,PassingScenario} from '../football-iq-engine.ts';
  import {passingReviewMoments,reviewLaneDirection,reviewTimeText} from '../football-iq-review.ts';
  let {scenario,replay,onBack}:{scenario:PassingScenario;replay:PassingReplay;onBack:()=>void}=$props();
  const moments=$derived(passingReviewMoments(scenario,replay));
  const last=$derived(replay.frames.length-1);
  let at=$state(0),tick=$derived(Math.floor(at/100)),autoCut=$state(false),selected=$state(-1),playing=$state(false);
  let view=$state<'diagram'|'scene'>('diagram'),speed=$state<ReviewSpeed>(0.5);
  const summary=$derived(passingReviewSummary(scenario,replay));
  function switchView(next:'diagram'|'scene'){pause();autoCut=false;view=next;}
  function changeSpeed(event:Event){autoCut=false;const value=Number((event.currentTarget as HTMLSelectElement).value);if(value===0.25||value===0.5||value===1)speed=value;}
  const film=$derived.by(()=>{
    const take=createFootballFilm(scenario,100);
    for(const frame of replay.frames)take.append(frame);
    return take.frames;
  });
  const image=$derived(sampleFilm(film,at));
  const frame=$derived(image.frame);
  const moment=$derived(selected>=0?moments[selected]:undefined);
  const contact=$derived((moment?.start??moments[0]?.start??0)*100);
  const transport=createFootballPlayback(time=>at=time,()=>playing=false);
  const focus=$derived(passingReviewFocus(scenario,replay,tick));
  const showLanes=$derived(!!moment&&at===moment.start*100);
  const radius=$derived(Math.max(scenario.contact_radius,Math.min(scenario.width,scenario.height)*.034));
  let reviewHeading:HTMLHeadingElement|undefined=$state();
  function pause(){playing=false;transport.stop();}
  function seek(value:number){pause();at=100*Math.max(0,Math.min(last,value));}
  function choose(index:number){const m=moments[index];if(!m)return;selected=index;seek(m.start);}
  function play(){
    if(playing){pause();return;}
    if(document.visibilityState==='hidden'||last<=0)return;
    const end=(moment?.end??last)*100;
    const start=(moment?.start??0)*100;
    if(at>=end||at<start)at=start;
    playing=true;
    transport.play(at,end,time=>autoCut?highlight(time,contact,false).speed:speed);
  }
  function replayCut(){
    pause();view='scene';autoCut=true;
    if(!moment&&moments.length)selected=0;
    at=(moments[selected]?.start??0)*100;
    play();
  }
  function full(){selected=-1;seek(0);}
  onMount(()=>{
    if(document.visibilityState!=='hidden')reviewHeading?.focus();
    const visibility=()=>{if(document.visibilityState==='hidden')pause();};
    document.addEventListener('visibilitychange',visibility);
    return()=>{pause();document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="review" data-testid="football-iq-review" aria-label="Ανάλυση προσπάθειας">
  <h3 tabindex="-1" bind:this={reviewHeading}>Δες τις αποφάσεις σου</h3>
  <p>Επανάληψη της άσκησης που μόλις ολοκλήρωσες. Οι γραμμές δείχνουν τις επιλογές τη στιγμή της πάσας, όχι εγγυημένα αποτελέσματα.</p>
  {#if summary}
    <dl class="review-stats" aria-label="Στοιχεία εικονικής προσπάθειας" data-testid="football-iq-review-summary">
      <div><dt>Πάσες που έφτασαν</dt><dd>{summary.received} / {summary.completed}</dd></div>
      <div><dt>Ανακοπές</dt><dd>{summary.intercepted}</dd></div>
      <div><dt>Ανοιχτές γραμμές</dt><dd>{summary.openLanes} / {summary.completed}</dd></div>
    </dl>
    <p class="note">Μόνο ολοκληρωμένες φάσεις της εικονικής προσπάθειας. Δεν είναι βαθμολογία ή μέτρηση πραγματικής τεχνικής.</p>
  {/if}
  <div class="analysis">
  <div class="playback">
  <div class="transport" role="group" aria-label="Προβολή επανάληψης">
    <button type="button" aria-pressed={view==='diagram'} onclick={()=>switchView('diagram')}>Τακτικό διάγραμμα</button>
    <button type="button" aria-pressed={view==='scene'} data-testid="football-iq-review-scene-open" onclick={()=>switchView('scene')}>Επανάληψη 3D</button>
    <button type="button" aria-pressed={autoCut} onclick={replayCut} disabled={!moments.length}>Αργή κίνηση στην πάσα</button>
  </div>
  {#if view==='scene'}
    <p>Δες την πάσα από άλλη γωνία. Οι κινήσεις αναπαριστούν τις θέσεις της εικονικής προσπάθειας.</p>
    <MobileFootballIqScene {scenario} {frame} film={image} cut={autoCut?highlight(at,contact,false).camera:null}
      onManualCamera={()=>autoCut=false} interactive={false} reviewMode={true} reviewFocus={focus}/>
  {:else}
  <div class="pitch">
    <svg class="replay-field" viewBox={`0 0 ${scenario.width} ${scenario.height}`} role="img" aria-label="Επανάληψη θέσεων και επιλογών πάσας">
      <rect width={scenario.width} height={scenario.height} fill="#155c3d"/>
      {#each [0,2,4,6] as stripe}
        <rect x={stripe*scenario.width/8} width={scenario.width/8} height={scenario.height} fill="#ffffff" opacity=".045"/>
      {/each}
      <g fill="none" stroke="#c7e4c9" stroke-width={Math.max(7,scenario.width/300)} opacity=".75">
        <rect x={scenario.width*.025} y={scenario.height*.035} width={scenario.width*.95} height={scenario.height*.93}/>
        <path d={`M ${scenario.width/2} ${scenario.height*.035} V ${scenario.height*.965}`}/>
        <circle cx={scenario.width/2} cy={scenario.height/2} r={scenario.height*.15}/>
      </g>
      {#if showLanes&&moment}
        <line x1={moment.selected.from.x} y1={moment.selected.from.y} x2={moment.selected.to.x} y2={moment.selected.to.y}
          stroke="#f8d76d" stroke-width={radius*.3} stroke-dasharray={`${radius*.6} ${radius*.3}`}/>
        {#each moment.alternatives as lane (lane.target)}
          <line x1={lane.from.x} y1={lane.from.y} x2={lane.to.x} y2={lane.to.y}
            stroke="#b8f5d0" stroke-width={radius*.3}/>
        {/each}
      {/if}
      {#each frame.actors as player (player.id)}
        {@const actor=scenario.actors.find(a=>a.id===player.id)}
        <g class="dot" style:transform={`translate(${player.position.x}px,${player.position.y}px)`}>
          {#if frame.carrier===player.id}<circle r={radius*1.35} fill="none" stroke="#f8d76d" stroke-width={radius*.15}/>{/if}
          <circle r={radius} fill={actor?.attacker?'#f4f4f1':'#d34c51'} stroke="#101c16" stroke-width={radius*.1}/>
          <text text-anchor="middle" dominant-baseline="central" fill={actor?.attacker?'#101c16':'#fff'} font-size={radius*1.05} font-weight="800">{player.id}</text>
        </g>
      {/each}
      {#if frame.carrier===null}<circle class="dot" r={radius*.43} fill="#f8d76d" stroke="#171717" stroke-width={radius*.11}
        style:transform={`translate(${frame.ball.x}px,${frame.ball.y}px)`}/>{/if}
    </svg>
  </div>
  {/if}
  <div class="transport">
    <label>Ταχύτητα <select value={autoCut?0:speed} onchange={changeSpeed} aria-label="Ταχύτητα επανάληψης" data-testid="football-iq-review-speed">{#if autoCut}<option value={0} disabled>Αυτόματη</option>{/if}<option value={0.25}>0.25×</option><option value={0.5}>0.5×</option><option value={1}>1×</option></select></label>
    <button type="button" onclick={play} disabled={last===0}>{playing?'Παύση':'Αναπαραγωγή'}</button>
    <button type="button" onclick={()=>seek(Math.ceil(at/100)-1)} disabled={at===0} aria-label="Προηγούμενο καρέ">←</button>
    <button type="button" onclick={()=>seek(tick+1)} disabled={tick===last} aria-label="Επόμενο καρέ">→</button>
    <span data-testid="football-iq-review-tick">{(at/1000).toFixed(2)} / {(last/10).toFixed(1)}″</span>
  </div>
  <label for="football-iq-timeline">Χρόνος επανάληψης</label>
  <input id="football-iq-timeline" type="range" min="0" max={last} step="0.1" value={at/100} aria-valuetext={reviewTimeText(tick,last)} oninput={event=>seek(Number(event.currentTarget.value))}/>
  </div>
  <div class="decisions">
  <h4>Επιλογή φάσης</h4>
  <div class="moments" role="group" aria-label="Επιλογή φάσης">
    <button type="button" aria-pressed={selected===-1} onclick={full}>Όλη η προσπάθεια</button>
    {#each moments as m,index (index)}
      <button type="button" aria-pressed={selected===index} data-testid={'football-iq-review-moment-'+index} onclick={()=>choose(index)}>
        Πάσα {index+1} · {m.outcome==='received'?'Ολοκληρωμένη':'Ανακοπή'}
      </button>
    {/each}
  </div>
  {#if moment}
    <article class="advice" data-testid="football-iq-review-advice">
      <h4>{moment.title}</h4>
      <p>Επιλογή: #{moment.selected.target}</p>
      {#if moment.alternatives.length}<p>Ελεύθερες γραμμές εκείνη τη στιγμή: {moment.alternatives.map(a=>'#'+a.target).join(', ')}</p>{:else}<p>Δεν εντοπίστηκε άλλη ελεύθερη γραμμή εκείνη τη στιγμή.</p>{/if}
      {#key selected}
        <details class="directions" data-testid="football-iq-review-directions">
          <summary>Κατευθύνσεις πάσας</summary>
          <p>Οι κατευθύνσεις περιγράφουν τη θέση των συμπαικτών στο γήπεδο τη στιγμή της απόφασης.</p>
          <ul>
            <li>Επιλεγμένη πάσα προς #{moment.selected.target}: {reviewLaneDirection(moment.selected) ?? 'χωρίς σαφή κατεύθυνση'}</li>
            {#each moment.alternatives as lane (lane.target)}
              <li>Εναλλακτική γραμμή προς #{lane.target}: {reviewLaneDirection(lane) ?? 'χωρίς σαφή κατεύθυνση'}</li>
            {/each}
          </ul>
        </details>
      {/key}
      <p>{moment.advice}</p>
      <p class="legend"><span>– – Επιλεγμένη πάσα</span><span>━━ Εναλλακτική γραμμή</span></p>
      <button type="button" onclick={()=>seek(moment.start)}>Δες ξανά την απόφαση</button>
    </article>
  {:else if !moments.length}
    <p>Δεν καταγράφηκε ολοκληρωμένη πάσα σε αυτή την προσπάθεια. Δοκίμασε να δημιουργήσεις γωνία και να επιλέξεις συμπαίκτη την επόμενη φορά.</p>
  {/if}
  </div>
  </div>
  <p class="note">Η επανάληψη είναι τοπική και προσωρινή. Δεν αποτελεί αξιολόγηση της πραγματικής ποδοσφαιρικής ικανότητας.</p>
  <button type="button" onclick={()=>{pause();onBack();}}>Πίσω στο αποτέλεσμα</button>
</section>
<style>
  .review{min-width:0;max-width:100%}
  .review-stats{display:grid;grid-template-columns:repeat(auto-fit,minmax(110px,1fr));gap:8px;margin:12px 0}.review-stats div{padding:10px;border:1px solid var(--lf-brand-edge);border-radius:8px;min-width:0}.review-stats dt{font-size:12px;color:var(--lf-muted)}.review-stats dd{margin:5px 0 0;font-size:20px;font-weight:700}select{font:inherit;min-height:44px;background:var(--lf-elevated);color:inherit;border:1px solid #768078;border-radius:8px;padding:6px}
  .review{min-width:0;padding:12px;overflow-wrap:anywhere;container-type:inline-size}
  h3,h4{margin:0;font:700 20px/1.2 var(--lf-heading)}
  p{font-size:15px;line-height:1.4;margin:8px 0}
  .analysis{display:grid;align-items:start;gap:12px}
  .playback,.decisions{min-width:0}
  .pitch{overflow:hidden;border:1px solid var(--lf-line);background:#155c3d}
  .replay-field{display:block;width:100%;height:auto;max-height:52vh}
  .dot{transition:transform 150ms linear}
  .transport,.moments{display:flex;flex-wrap:wrap;gap:6px;align-items:center;margin:10px 0}
  .transport button:first-child,.moments button{flex:auto}
  .transport span{font:700 16px/1.25 var(--lf-heading);font-variant-numeric:tabular-nums}
  button{font:700 16px/1.2 var(--lf-heading);min-height:44px;min-width:44px;max-width:100%;padding:8px;border:1px solid var(--lf-brand-edge);background:var(--lf-elevated);color:inherit;cursor:pointer;touch-action:manipulation}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  button[aria-pressed=true],.transport button:first-child{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  input{display:block;width:100%;max-width:100%;min-height:44px;accent-color:var(--lf-accent);cursor:pointer;margin:0}
  label,.note{font-size:14px;color:var(--lf-muted)}
  .directions{margin:8px 0;border-block:1px solid var(--lf-line)}
  .directions summary{display:list-item;cursor:pointer;min-height:44px;padding-block:12px;font:700 16px/1.25 var(--lf-heading);color:var(--lf-accent)}
  .directions ul{padding-inline-start:18px;font-size:15px;line-height:1.45}
  .advice{border-left:3px solid var(--lf-accent);background:var(--lf-surface);padding:12px}
  .legend{display:flex;flex-wrap:wrap;gap:8px;font-size:14px}
  .legend span:first-child{color:var(--lf-accent)}.legend span:last-child{color:#b8f5d0}
  .review>button,.advice button{width:100%}
  h3,button,input,summary{scroll-margin-block:96px}
  :is(h3,input,summary):focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  @container(min-width:640px){.analysis{grid-template-columns:1.4fr 1fr;gap:16px}}
  @media(prefers-reduced-motion:reduce){.dot{transition:none}}
</style>
