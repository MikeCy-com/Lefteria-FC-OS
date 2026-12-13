<script lang="ts">
  import {onMount,tick,untrack} from 'svelte';
  import MobileFootballIqReview from './MobileFootballIqReview.svelte';
  import {replayPassing,type PassingCommand,type PassingReplay} from '../football-iq-engine.ts';
  import {validPassingReceipt,type PassingRun,type PassingReceipt,type PassingSubmission} from '../football-iq.ts';
  let {run,assignmentId,unitVersionId,submit,onClose}:{
    run:PassingRun;assignmentId:string;unitVersionId:string;
    submit:(request:PassingSubmission)=>Promise<unknown>;onClose:()=>void;
  }=$props();
  // Parent must key this component by the authorized run ID and unmount
  // on actor or assignment changes. Commands exist in memory only.
  const descriptionId=$props.id();
  let describing=$state(false);
  let commands=$state<PassingCommand[]>([]);
  let replay=$state<PassingReplay>(untrack(()=>replayPassing(run.definition,[])));
  let receipt=$state<PassingReceipt|null>(null);
  let reviewing=$state(false);
  let controls:HTMLDivElement|undefined=$state();
  let completionHeading:HTMLHeadingElement|undefined=$state();
  let reviewButton:HTMLButtonElement|undefined=$state();
  async function returnToResult(){
    reviewing=false;
    await tick();
    if(alive&&receipt&&!pageIsHidden()&&!isExpired())reviewButton?.focus();
  }
  let busy=$state(false),cooldown=$state(false),failed=$state(false),expired=$state(false);
  let paused=$state(false);
  let pausedRun:PassingRun|null=null;
  let alive=false,epoch=0,timer:ReturnType<typeof setTimeout>|undefined;
  const frame=$derived(replay.frames[replay.frames.length-1]);
  const scenario=$derived(run.definition);
  const attackers=$derived(scenario.actors.filter(a=>a.attacker));
  const describedPlayers=$derived(describing?[...frame.actors].sort((a,b)=>a.id-b.id):[]);
  function playerLabel(id:number){
    return (attackers.some(a=>a.id===id)?'Συμπαίκτης ':'Αντίπαλος ')+id;
  }
  function fieldZone({x,y}:{x:number;y:number}){
    const horizontal=x*3<scenario.width?'αριστερά':x*3>=scenario.width*2?'δεξιά':'στο κέντρο';
    const vertical=y*3<scenario.height?'ψηλά':y*3>=scenario.height*2?'χαμηλά':'στη μέση';
    return horizontal+', '+vertical;
  }
  const canAct=$derived(!busy&&!cooldown&&!paused&&!expired&&!failed&&!receipt&&!frame.finished&&frame.carrier!==null);
  const elapsed=$derived(frame.tick/10);
  const radius=$derived(Math.max(scenario.contact_radius,Math.min(scenario.width,scenario.height)*.034));
  function pageIsHidden():boolean{return document.visibilityState==='hidden';}
  function isExpired(){return Date.now()>=Date.parse(run.expires_at);}
  function stopTimer(){if(timer!==undefined){clearTimeout(timer);timer=undefined;}}
  function invalidate(){epoch++;stopTimer();paused=false;pausedRun=null;describing=false;commands=[];replay=replayPassing(run.definition,[]);receipt=null;reviewing=false;busy=false;cooldown=false;failed=false;}
  function close(){invalidate();onClose();}
  async function focusCompletion(previous:HTMLElement,curEpoch:number,curRun:PassingRun){
    await tick();
    // Only replace focus lost with the removed pad, not focus moved elsewhere.
    if(!alive||epoch!==curEpoch||run!==curRun||expired||isExpired()||pageIsHidden()||
      !frame.finished||previous.isConnected||!document.hasFocus()||
      document.activeElement!==document.body||!completionHeading?.isConnected)return;
    completionHeading.focus();
  }
  function checkTime(){
    if(!alive||expired)return;
    if(isExpired()){invalidate();expired=true;}
  }
  function scheduleTick(){
    stopTimer();
    const id=epoch,expectedRun=run;
    // At most one numbered 100ms tick at a time; resuming never catches up.
    timer=setTimeout(()=>{
      timer=undefined;
      if(!alive||id!==epoch||run!==expectedRun||paused||expired||pageIsHidden())return;
      if(isExpired()){checkTime();return;}
      cooldown=false;
      if(!frame.finished&&frame.carrier===null)apply('wait');
    },100);
  }
  function togglePause(){
    if(!alive||pageIsHidden()||expired||busy||failed||receipt||frame.finished)return;
    if(isExpired()){checkTime();return;}
    if(!paused){pausedRun=run;paused=true;stopTimer();return;}
    if(pausedRun!==run)return;
    pausedRun=null;paused=false;
    // Retain a pending cooldown even if the ball is already under control.
    if(frame.carrier===null||cooldown)scheduleTick();
  }
  function apply(action:PassingCommand['action'],x=0,y=0,target=0){
    if(!alive||busy||paused||expired||failed||receipt||frame.finished||pageIsHidden())return;
    if(isExpired()){checkTime();return;}
    const next=[...commands,{tick:commands.length+1,action,x,y,target}];
    try{
      const nextReplay=replayPassing(scenario,next);
      const focused=document.activeElement;
      if(nextReplay.finished&&focused instanceof HTMLButtonElement&&focused.isConnected&&controls?.contains(focused)){
        void focusCompletion(focused,epoch,run);
      }
      replay=nextReplay;commands=next;cooldown=true;scheduleTick();
    }catch{failed=true;}
  }
  function move(x:number,y:number){if(canAct)apply('move',x,y);}
  function pass(id:number){if(canAct&&id!==frame.carrier)apply('pass',0,0,id);}
  function wait(){if(canAct)apply('wait');}
  function key(event:KeyboardEvent){
    if(event.altKey||event.ctrlKey||event.metaKey||event.shiftKey)return;
    const direction:[number,number]|null=event.key==='ArrowUp'?[0,-1]:
      event.key==='ArrowDown'?[0,1]:event.key==='ArrowLeft'?[-1,0]:event.key==='ArrowRight'?[1,0]:null;
    if(!direction)return;
    // Focus stays on the movement pad between ticks. Consume focused arrows
    // even while commands are blocked so cooldown cannot scroll the page.
    event.preventDefault();
    if(!event.repeat)move(...direction);
  }
  async function save(){
    if(!alive||busy||cooldown||paused||expired||receipt||!frame.finished||pageIsHidden())return;
    if(isExpired()){checkTime();return;}
    const id=++epoch;
    busy=true;failed=false;
    try{
      // Send commands only. No local score, evidence, client time or scenario.
      const result=await submit({assignment_id:assignmentId,unit_version_id:unitVersionId,run_id:run.run_id,
        commands:commands.map(c=>({...c}))});
      if(!alive||id!==epoch||pageIsHidden())return;
      if(!validPassingReceipt(result,run,replay)){failed=true;return;}
      receipt=result;
    }catch{if(alive&&id===epoch)failed=true;}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function visibility(){if(document.visibilityState==='hidden')close();}
  onMount(()=>{
    alive=true;checkTime();
    document.addEventListener('visibilitychange',visibility);
    const interval=setInterval(checkTime,1000);
    return()=>{alive=false;invalidate();document.removeEventListener('visibilitychange',visibility);clearInterval(interval);};
  });
</script>

<section class="game" aria-label="Football IQ" data-testid="football-iq-pitch">
  <header class="heading">
    <div><p class="eyebrow">LEFTERIA FC · FOOTBALL IQ</p><h2>{run.title}</h2></div>
    <button class="close" type="button" onclick={close} aria-label="Κλείσιμο άσκησης">✕</button>
  </header>
  {#if expired}
    <p role="status">Ο χρόνος της άσκησης έληξε. Άνοιξε νέα διαθέσιμη προσπάθεια.</p>
  {:else if reviewing&&receipt}
    <MobileFootballIqReview {scenario} {replay} onBack={returnToResult}/>
  {:else}
    <p class="objective">{run.objective}</p>
    <div class="workspace">
    <div class="field">
    <div class="game-meta"><span>Χρόνος άσκησης <strong>{elapsed.toFixed(1)} / {(scenario.tick_limit/10).toFixed(1)}″</strong></span>
      <span>Με την μπάλα <strong>{frame.carrier===null?'—':'#'+frame.carrier}</strong></span>
      <span>Πάσες <strong>{replay.evidence.filter(e=>e.outcome==='received').length}</strong></span></div>
    <div class="pitch" class:paused>
      <svg viewBox={`0 0 ${scenario.width} ${scenario.height}`} role="img" aria-label="Θέσεις παικτών και μπάλας">
        <rect width={scenario.width} height={scenario.height} fill="#155c3d"/>
        {#each [0,2,4,6] as stripe}
          <rect x={stripe*scenario.width/8} y="0" width={scenario.width/8} height={scenario.height} fill="#ffffff" opacity=".045"/>
        {/each}
        <g fill="none" stroke="#c7e4c9" stroke-width={Math.max(7,scenario.width/300)} opacity=".75">
          <rect x={scenario.width*.025} y={scenario.height*.035} width={scenario.width*.95} height={scenario.height*.93}/>
          <path d={`M ${scenario.width/2} ${scenario.height*.035} V ${scenario.height*.965}`}/>
          <circle cx={scenario.width/2} cy={scenario.height/2} r={scenario.height*.15}/>
          <rect x={scenario.width*.025} y={scenario.height*.27} width={scenario.width*.16} height={scenario.height*.46}/>
          <rect x={scenario.width*.815} y={scenario.height*.27} width={scenario.width*.16} height={scenario.height*.46}/>
        </g>
        {#each frame.actors as player (player.id)}
          {@const actor=scenario.actors.find(a=>a.id===player.id)}
          <g class="player-dot" style:transform={`translate(${player.position.x}px,${player.position.y}px)`}>
            {#if frame.carrier===player.id}<circle r={radius*1.35} fill="none" stroke="#f8d76d" stroke-width={radius*.15}/>{/if}
            <circle r={radius} fill={actor?.attacker?'#f4f4f1':'#d34c51'} stroke="#101c16" stroke-width={radius*.1}/>
            <text text-anchor="middle" dominant-baseline="central" fill={actor?.attacker?'#101c16':'#fff'} font-size={radius*1.05} font-weight="800">{player.id}</text>
          </g>
        {/each}
        {#if frame.carrier===null}<circle class="ball" cx="0" cy="0" r={radius*.38} fill="#f8d76d" stroke="#171717" stroke-width={radius*.11}
          style:transform={`translate(${frame.ball.x}px,${frame.ball.y}px)`}/>{/if}
      </svg>
    </div>
    <div class="legend"><span>● Συμπαίκτες</span><span class="opponent">● Αντίπαλοι</span><span class="possession">● Μπάλα</span></div>
    </div>
    <div class="panel">
    {#if !frame.finished&&!failed}
      <p class="hint">{paused?'Συνέχισε όταν είσαι έτοιμος.':frame.carrier===null?'Η μπάλα ταξιδεύει…':'Κινήσου για να δημιουργήσεις χώρο και διάλεξε συμπαίκτη.'}</p>
      <div class="controls" bind:this={controls}>
        <div class="movement" role="group" aria-label="Κίνηση παίκτη">
          <button type="button" class="up" aria-disabled={!canAct} onclick={()=>move(0,-1)} onkeydown={key} aria-label="Πάνω">↑</button>
          <button type="button" aria-disabled={!canAct} onclick={()=>move(-1,0)} onkeydown={key} aria-label="Αριστερά">←</button>
          <button type="button" aria-disabled={!canAct} onclick={wait} onkeydown={key} aria-label="Αναμονή">•</button>
          <button type="button" aria-disabled={!canAct} onclick={()=>move(1,0)} onkeydown={key} aria-label="Δεξιά">→</button>
          <button type="button" class="down" aria-disabled={!canAct} onclick={()=>move(0,1)} onkeydown={key} aria-label="Κάτω">↓</button>
        </div>
        <div class="targets" role="group" aria-label="Επιλογή πάσας">
          <span>ΠΑΣΑ ΠΡΟΣ</span>
          {#each attackers as actor (actor.id)}
            <button type="button" class="pass" class:holder={frame.carrier===actor.id} aria-disabled={!canAct||frame.carrier===actor.id}
              onclick={()=>pass(actor.id)} aria-label={'Πάσα στον παίκτη '+actor.id}>#{actor.id}</button>
          {/each}
        </div>
        <div class="pause-controls" class:paused>
          <button type="button" onclick={togglePause} data-testid="football-iq-toggle-pause">
            {paused?'Συνέχεια άσκησης':'Παύση άσκησης'}
          </button>
          <span role="status">{paused?'Η άσκηση είναι σε παύση.':''}</span>
        </div>
        <div class="field-description">
          <button type="button" aria-expanded={describing} aria-controls={descriptionId}
            onclick={()=>{describing=!describing;}}>Περιγραφή γηπέδου</button>
          <div id={descriptionId} hidden={!describing} data-testid="football-iq-field-description">
            {#if describing}
              <p>Οι θέσεις είναι κατά προσέγγιση, όπως φαίνονται στο γήπεδο.</p>
              <p><strong>Μπάλα:</strong> {frame.carrier===null?'Σε κίνηση, '+fieldZone(frame.ball):playerLabel(frame.carrier)}</p>
              <ul>
                {#each describedPlayers as player (player.id)}
                  <li>{playerLabel(player.id)}: {fieldZone(player.position)}</li>
                {/each}
              </ul>
            {/if}
          </div>
        </div>
      </div>
    {:else if receipt}
      <div class="result" role="status">
        <span class="eyebrow">ΕΠΙΒΕΒΑΙΩΜΕΝΗ ΠΡΟΣΠΑΘΕΙΑ</span>
        <h3>Μπράβο για την προσπάθειά σου!</h3>
        <p>Επιτυχημένες πάσες: <strong>{receipt.received}/{receipt.opportunities}</strong></p>
        <p>Πόντοι απόφασης: {receipt.decision_points} · Πόντοι εκτέλεσης: {receipt.execution_points}</p>
        <button type="button" class="primary" bind:this={reviewButton} data-testid="football-iq-review-open" onclick={()=>{reviewing=true;}}>Ανάλυση προσπάθειας</button>
        <button type="button" onclick={close}>Επιστροφή στο μάθημα</button>
      </div>
    {:else if frame.finished}
      <div class="result">
        <h3 tabindex="-1" bind:this={completionHeading}>Η άσκηση ολοκληρώθηκε</h3>
        <p>{failed?'Το αποτέλεσμα δεν επιβεβαιώθηκε. Μπορείς να δοκιμάσεις ξανά την ίδια υποβολή.':'Υπόβαλε την προσπάθειά σου για επιβεβαίωση.'}</p>
        <button type="button" class="primary" disabled={busy||cooldown||paused} onclick={()=>void save()}>{busy?'Επαλήθευση…':failed?'Νέα προσπάθεια υποβολής':'Επιβεβαίωση αποτελέσματος'}</button>
      </div>
    {:else}
      <p role="alert">Η άσκηση δεν μπορεί να συνεχιστεί. Επίστρεψε στο μάθημα.</p>
    {/if}
    </div>
    </div>
    <p class="note">Προπόνηση αποφάσεων σε μικρό γήπεδο. Η τοπική προεπισκόπηση δεν είναι επίσημη βαθμολογία ή αξιολόγηση της πραγματικής ποδοσφαιρικής σου ικανότητας.</p>
  {/if}
</section>
<style>
  .game{min-width:0;max-width:100%;background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);overflow-wrap:anywhere;container-type:inline-size}
  .heading{display:flex;justify-content:space-between;align-items:center;gap:12px;padding:12px;background:var(--lf-surface);border-left:3px solid var(--lf-accent)}
  h2,h3{margin:0;font:700 clamp(21px,4vw,27px)/1.15 var(--lf-heading)}
  .eyebrow{font:700 13px/1.4 var(--lf-heading);letter-spacing:.06em;color:var(--lf-accent);margin:0}
  p{font:400 15px/1.4 var(--lf-body);margin:10px 12px}
  .workspace{display:grid;gap:12px;padding:0 10px}
  .field,.panel,.controls>*{min-width:0}
  .game-meta{display:flex;justify-content:space-between;gap:6px;flex-wrap:wrap;font-size:14px;color:var(--lf-muted);margin-bottom:8px}
  .game-meta strong{display:block;color:var(--lf-text);font:700 19px/1.3 var(--lf-heading);font-variant-numeric:tabular-nums}
  .game-meta span:nth-child(2) strong,.possession{color:var(--lf-accent)}
  .pitch{overflow:hidden;border:1px solid var(--lf-line);background:#155c3d}
  .pitch svg{display:block;width:100%;height:auto;max-height:52vh}
  .player-dot,.ball{transition:transform 100ms linear}.pitch.paused .player-dot,.pitch.paused .ball{transition:none}
  .legend{display:flex;justify-content:space-between;gap:6px;flex-wrap:wrap;margin-top:6px;font-size:14px}
  .opponent{color:#ffb5b5}
  .hint{min-height:2.8em;margin:0 0 8px}
  .controls{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));align-items:start;gap:10px}
  .pause-controls,.field-description{font-size:14px;line-height:1.45}
  .pause-controls button,.field-description button{width:100%}
  .field-description:has([aria-expanded=true]){grid-column:1/-1}
  .field-description:has([aria-expanded=false]),.pause-controls:not(.paused){align-self:stretch}
  .field-description button[aria-expanded=false],.pause-controls:not(.paused) button{height:100%}
  .field-description p,.field-description ul{margin:8px 0}.field-description ul{padding-inline-start:20px}
  .movement{display:grid;grid-template-columns:repeat(3,minmax(44px,1fr));gap:4px;max-width:180px}
  button{font:700 16px/1.2 var(--lf-heading);min-height:44px;min-width:44px;max-width:100%;padding:8px;border:1px solid var(--lf-brand-edge);background:var(--lf-elevated);color:inherit;cursor:pointer;touch-action:manipulation}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  .controls button[aria-disabled=true]{opacity:.55;cursor:default}
  .movement button{font:700 22px/1 var(--lf-body);padding:4px;grid-row:2}
  .movement .up,.movement .down{grid-column:2}.movement .up{grid-row:1}.movement .down{grid-row:3}
  .targets{display:flex;flex-wrap:wrap;gap:6px}
  .targets span{flex-basis:100%;font:700 14px/1.2 var(--lf-heading);color:var(--lf-muted)}
  .pass,.primary,.paused button{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  .controls .pass.holder{background:var(--lf-bg);color:var(--lf-accent);opacity:1;border-radius:50%}
  .result{display:grid;gap:10px;border-left:3px solid var(--lf-accent);padding:14px;background:var(--lf-surface)}
  .result p{margin:0}.note{font-size:14px;color:var(--lf-muted);border-top:1px solid var(--lf-line);padding-block:10px;margin-bottom:0}
  @container(max-width:300px){
    .controls{grid-template-columns:140px minmax(0,1fr);gap:8px}
    .targets{gap:4px}
    .game-meta{font-size:13px}.game-meta strong{font-size:17px}
  }
  @container(min-width:650px){
    .workspace{grid-template-columns:minmax(0,1fr) 278px;gap:18px;padding:0 16px}
    .controls{grid-template-columns:154px minmax(0,1fr)}
    .objective{margin:14px 16px}
  }
  @media(prefers-reduced-motion:reduce){.player-dot,.ball{transition:none}}
</style>
