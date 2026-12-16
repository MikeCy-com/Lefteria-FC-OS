<script lang="ts">
  import {onMount,tick,untrack} from 'svelte';
  import MobileFootballIqReview from './MobileFootballIqReview.svelte';
  import MobileFootballIqScene from './MobileFootballIqScene.svelte';
  import {replayPassing,type PassingCommand,type PassingReplay,type Point} from '../football-iq-engine.ts';
  import {clampPitchPoint,nextCardinalStep} from '../football-iq-input.ts';
  import type {FootballPick} from '../football-iq-scene-types.ts';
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
  let busy=$state(false),cooldown=$state(false),failed=$state(false),expired=$state(false);
  let paused=$state(false);
  let assisted=$state(false),immersive=$state(false);
  let arena:HTMLElement;
  let fullscreenButton:HTMLButtonElement;
  let isolatedSiblings:{element:HTMLElement;wasInert:boolean}[]=[];
  let destination=$state<Point|null>(null);
  let destinationCarrier:number|null=null;
  let queuedPass:{id:number;carrier:number}|null=null;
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
  const canQueue=$derived(!busy&&!paused&&!expired&&!failed&&!receipt&&!frame.finished&&frame.carrier!==null);
  const canAct=$derived(canQueue&&!cooldown);
  const elapsed=$derived(frame.tick/10);
  function pageIsHidden():boolean{return document.visibilityState==='hidden';}
  function isExpired(){return Date.now()>=Date.parse(run.expires_at);}
  function stopTimer(){if(timer!==undefined){clearTimeout(timer);timer=undefined;}}
  function stopMovement(){destination=null;destinationCarrier=null;queuedPass=null;}
  function invalidate(){epoch++;stopTimer();stopMovement();paused=false;pausedRun=null;describing=false;commands=[];replay=replayPassing(run.definition,[]);receipt=null;reviewing=false;busy=false;cooldown=false;failed=false;}
  function close(){restoreSiblings();immersive=false;invalidate();onClose();}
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
      else if(queuedPass){
        const selected=queuedPass;queuedPass=null;
        if(canAct&&frame.carrier===selected.carrier)apply('pass',0,0,selected.id);
      }
      else if(destination)driveMovement();
    },100);
  }
  function togglePause(){
    if(!alive||pageIsHidden()||expired||busy||failed||receipt||frame.finished)return;
    if(isExpired()){checkTime();return;}
    stopMovement();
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
      const before=destination?frame.actors.find(a=>a.id===destinationCarrier)?.position:null;
      const nextReplay=replayPassing(scenario,next);
      const focused=document.activeElement;
      if(nextReplay.finished&&focused instanceof HTMLButtonElement&&focused.isConnected&&controls?.contains(focused)){
        void focusCompletion(focused,epoch,run);
      }
      replay=nextReplay;commands=next;
      const after=nextReplay.frames[nextReplay.frames.length-1];
      const position=after.actors.find(a=>a.id===destinationCarrier)?.position;
      if(after.finished||after.carrier!==destinationCarrier||
        (before&&position&&before.x===position.x&&before.y===position.y))stopMovement();
      cooldown=true;scheduleTick();
    }catch{stopMovement();failed=true;}
  }
  function driveMovement(){
    if(!destination||!canAct||pageIsHidden()||destinationCarrier!==frame.carrier){stopMovement();return;}
    const position=frame.actors.find(a=>a.id===destinationCarrier)?.position;
    const step=position?nextCardinalStep(position,destination,scenario):null;
    if(!step){stopMovement();return;}
    apply('move',step.x,step.y);
  }
  function chooseDestination(point:Point){
    if(!alive||!canQueue||pageIsHidden())return;
    if(isExpired()){checkTime();return;}
    const target=clampPitchPoint(point,scenario);
    if(!target)return;
    queuedPass=null;destination=target;destinationCarrier=frame.carrier;
    if(!cooldown)driveMovement();
  }
  function pick(picked:FootballPick){
    if(picked.kind==='ground')chooseDestination(picked.point);
    else if(attackers.some(a=>a.id===picked.id))pass(picked.id);
  }
  function move(x:number,y:number){stopMovement();if(canAct)apply('move',x,y);}
  function pass(id:number){
    stopMovement();
    if(!canQueue||frame.carrier===null||id===frame.carrier)return;
    if(cooldown)queuedPass={id,carrier:frame.carrier};
    else apply('pass',0,0,id);
  }
  function wait(){stopMovement();if(canAct)apply('wait');}
  function key(event:KeyboardEvent){
    if(event.altKey||event.ctrlKey||event.metaKey||event.shiftKey)return;
    const direction:[number,number]|null=event.key==='ArrowUp'||event.key.toLowerCase()==='w'?[0,-1]:
      event.key==='ArrowDown'||event.key.toLowerCase()==='s'?[0,1]:event.key==='ArrowLeft'||event.key.toLowerCase()==='a'?[-1,0]:event.key==='ArrowRight'||event.key.toLowerCase()==='d'?[1,0]:null;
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
  function restoreSiblings(){
    for(const {element,wasInert} of isolatedSiblings)element.inert=wasInert;
    isolatedSiblings=[];
  }
  function isolateArena(){
    restoreSiblings();
    // Hide only the surrounding app while the game is a full-screen dialog.
    // Preserve each prior inert value, including any independently open modal.
    for(let branch:HTMLElement=arena;branch.parentElement;branch=branch.parentElement){
      const parent=branch.parentElement;
      for(const sibling of parent.children){
        if(sibling!==branch&&sibling instanceof HTMLElement){
          isolatedSiblings.push({element:sibling,wasInert:sibling.inert});sibling.inert=true;
        }
      }
      if(parent===document.body)break;
    }
  }
  function immersiveTargets(){
    return [...arena.querySelectorAll<HTMLElement>('button:not([disabled]),a[href],input:not([disabled]),select:not([disabled]),textarea:not([disabled]),summary,[tabindex]:not([tabindex="-1"])')]
      .filter(node=>{
        if(node.closest('[hidden],[inert]')||!node.getClientRects().length)return false;
        // Closed details retain layout boxes for some descendants. Only their
        // first summary belongs to the actual browser tab order.
        for(let parent=node.parentElement;parent&&parent!==arena;parent=parent.parentElement){
          if(parent instanceof HTMLDetailsElement&&!parent.open){
            const summary=parent.querySelector(':scope > summary');
            if(!summary?.contains(node))return false;
          }
        }
        return typeof node.checkVisibility!=='function'||node.checkVisibility({checkVisibilityCSS:true});
      });
  }
  async function leaveImmersive(){
    immersive=false;restoreSiblings();
    if(document.fullscreenElement===arena)await document.exitFullscreen().catch(()=>{});
    await tick();
    if(alive&&fullscreenButton?.isConnected)fullscreenButton.focus();
  }
  function immersiveKeys(event:KeyboardEvent){
    if(!immersive)return;
    if(event.key==='Escape'){
      event.preventDefault();event.stopPropagation();void leaveImmersive();return;
    }
    if(event.key!=='Tab')return;
    const targets=immersiveTargets(),first=targets[0],last=targets[targets.length-1];
    if(!first){event.preventDefault();arena.focus();return;}
    const active=document.activeElement;
    if(event.shiftKey&&(active===first||!arena.contains(active))){event.preventDefault();last.focus();}
    else if(!event.shiftKey&&(active===last||!arena.contains(active))){event.preventDefault();first.focus();}
  }
  function immersiveFocus(event:FocusEvent){
    if(immersive&&event.target instanceof Node&&!arena.contains(event.target)){
      (immersiveTargets()[0]??arena).focus();
    }
  }
  async function toggleImmersive(){
    if(immersive){await leaveImmersive();return;}
    immersive=true;isolateArena();
    // Request within the explicit user gesture; unsupported phones retain the
    // same contained, Escape-dismissable CSS dialog without another permission.
    try{void arena.requestFullscreen?.().catch(()=>{});}catch{/* CSS mode remains available. */}
    await tick();
    if(alive&&immersive)fullscreenButton?.focus();
  }
  function fullscreenChanged(){if(!document.fullscreenElement&&immersive)void leaveImmersive();}
  onMount(()=>{
    alive=true;checkTime();
    void tick().then(()=>{if(alive)arena?.scrollIntoView({block:'start',behavior:'instant'});});
    document.addEventListener('visibilitychange',visibility);
    document.addEventListener('fullscreenchange',fullscreenChanged);
    document.addEventListener('keydown',immersiveKeys,true);
    document.addEventListener('focusin',immersiveFocus);
    const interval=setInterval(checkTime,1000);
    return()=>{alive=false;restoreSiblings();invalidate();document.removeEventListener('visibilitychange',visibility);document.removeEventListener('fullscreenchange',fullscreenChanged);document.removeEventListener('keydown',immersiveKeys,true);document.removeEventListener('focusin',immersiveFocus);clearInterval(interval);};
  });
</script>

<section bind:this={arena} class="game" class:immersive role={immersive?'dialog':undefined} aria-modal={immersive?true:undefined} tabindex="-1" aria-label="Football IQ" data-testid="football-iq-pitch" data-tick={frame.tick} data-paused={paused} data-moving={destination!==null}>
  <header class="heading">
    <div><p class="eyebrow">LEFTERIA FC · ΣΧΟΛΗ ΠΟΔΟΣΦΑΙΡΟΥ</p><h2>{run.title}</h2></div>
    <div class="heading-actions">
      <button bind:this={fullscreenButton} class="icon-action" type="button" onclick={()=>void toggleImmersive()} aria-label={immersive?'Έξοδος από πλήρη οθόνη':'Πλήρης οθόνη'} aria-pressed={immersive} data-testid="football-iq-fullscreen">
        <svg viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="M8 3H3v5m13-5h5v5M3 16v5h5m8 0h5v-5"/></svg>
      </button>
      <button class="icon-action close" type="button" onclick={close} aria-label="Κλείσιμο άσκησης">✕</button>
    </div>
  </header>
  {#if expired}
    <div class="result"><h3>Η προσπάθεια έληξε</h3><p role="status">Ο χρόνος της άσκησης έληξε. Άνοιξε νέα διαθέσιμη προσπάθεια.</p><button type="button" class="primary" onclick={close}>Επιστροφή στο μάθημα</button></div>
  {:else if reviewing&&receipt}
    <MobileFootballIqReview {scenario} {replay} onBack={()=>{reviewing=false;}}/>
  {:else}
    <p class="objective">{run.objective}</p>
    <div class="game-meta">
      <span class="kit-key"><i class="home-kit" aria-hidden="true"></i>Ομάδα σου <i class="away-kit" aria-hidden="true"></i>Αντίπαλοι</span>
      <div class="live-metrics"><span>Χρόνος <strong>{elapsed.toFixed(1)} / {(scenario.tick_limit/10).toFixed(1)}″</strong></span>
      <span>Πάσες <strong>{replay.evidence.filter(e=>e.outcome==='received').length}</strong></span></div>
    </div>
    <MobileFootballIqScene {scenario} {frame} {paused} interactive={canQueue} onPick={pick} onFallback={()=>{assisted=true;}} onKeyDown={key}/>
    {#if !frame.finished&&!failed}
      <div class="game-actions" bind:this={controls}>
      <div class="play-toolbar">
        <div class="play-hint"><strong>{paused?'Πάρε τον χρόνο σου':frame.carrier===null?'Η πάσα ταξιδεύει':destination?'Κινείσαι στον χώρο':'Δες. Σκέψου. Παίξε.'}</strong><span>{paused?'Πάτησε συνέχεια όταν είσαι έτοιμος.':'Πάτησε στο χορτάρι για κίνηση. Πάτησε συμπαίκτη για πάσα.'}</span></div>
        <button type="button" class="pause-button" onclick={togglePause} data-testid="football-iq-toggle-pause">
          <span aria-hidden="true">{paused?'▶':'Ⅱ'}</span>{paused?'Συνέχεια άσκησης':'Παύση άσκησης'}
        </button>
      </div>
      <details class="assist" bind:open={assisted} data-testid="football-iq-assisted-controls">
        <summary>Χειριστήρια &amp; βοήθεια <span>Πληκτρολόγιο · Πάσες · Περιγραφή</span></summary>
        <div class="controls">
          <div class="movement" role="group" aria-label="Κίνηση παίκτη">
            <button type="button" class="up" aria-disabled={!canAct} onclick={()=>move(0,-1)} onkeydown={key} aria-label="Πάνω">↑</button>
            <button type="button" class="left" aria-disabled={!canAct} onclick={()=>move(-1,0)} onkeydown={key} aria-label="Αριστερά">←</button>
            <button type="button" class="wait" aria-disabled={!canAct} onclick={wait} onkeydown={key} aria-label="Αναμονή">•</button>
            <button type="button" class="right" aria-disabled={!canAct} onclick={()=>move(1,0)} onkeydown={key} aria-label="Δεξιά">→</button>
            <button type="button" class="down" aria-disabled={!canAct} onclick={()=>move(0,1)} onkeydown={key} aria-label="Κάτω">↓</button>
          </div>
          <div class="targets" role="group" aria-label="Επιλογή πάσας">
            <span>ΠΑΣΑ ΠΡΟΣ</span>
            {#each attackers as actor (actor.id)}
              <button type="button" class="pass" aria-disabled={!canQueue||frame.carrier===actor.id}
                onclick={()=>pass(actor.id)} aria-label={'Πάσα στον παίκτη '+actor.id}>#{actor.id}</button>
            {/each}
            <small>Κίνηση με βέλη ή W A S D όταν το γήπεδο έχει εστίαση.</small>
          </div>
          <div class="field-description">
            <button type="button" aria-expanded={describing} aria-controls={descriptionId}
              onclick={()=>{describing=!describing;}}>Περιγραφή γηπέδου</button>
            <div id={descriptionId} hidden={!describing} data-testid="football-iq-field-description">
              {#if describing}
                <p>Οι θέσεις είναι κατά προσέγγιση, όπως φαίνονται στο γήπεδο.</p>
                <p><strong>Μπάλα:</strong> {frame.carrier===null?'Σε κίνηση, '+fieldZone(frame.ball):playerLabel(frame.carrier)}</p>
                <ul>{#each describedPlayers as player (player.id)}<li>{playerLabel(player.id)}: {fieldZone(player.position)}</li>{/each}</ul>
              {/if}
            </div>
          </div>
        </div>
      </details>
      </div>
    {:else if receipt}
      <div class="result" role="status">
        <span class="eyebrow">ΕΠΙΒΕΒΑΙΩΜΕΝΗ ΠΡΟΣΠΑΘΕΙΑ</span>
        <h3>Μπράβο για την προσπάθειά σου!</h3>
        <p>Επιτυχημένες πάσες: <strong>{receipt.received}/{receipt.opportunities}</strong></p>
        <p>Πόντοι απόφασης: {receipt.decision_points} · Πόντοι εκτέλεσης: {receipt.execution_points}</p>
        <div class="result-actions"><button type="button" class="primary" data-testid="football-iq-review-open" onclick={()=>{reviewing=true;}}>Ανάλυση προσπάθειας</button>
        <button type="button" onclick={close}>Επιστροφή στο μάθημα</button></div>
      </div>
    {:else if frame.finished}
      <div class="result">
        <h3 tabindex="-1" bind:this={completionHeading}>Η άσκηση ολοκληρώθηκε</h3>
        <p>{failed?'Το αποτέλεσμα δεν επιβεβαιώθηκε. Μπορείς να δοκιμάσεις ξανά την ίδια υποβολή.':'Υπόβαλε την προσπάθειά σου για επιβεβαίωση.'}</p>
        <button type="button" class="primary" disabled={busy||cooldown||paused} onclick={()=>void save()}>{busy?'Επαλήθευση…':failed?'Νέα προσπάθεια υποβολής':'Επιβεβαίωση αποτελέσματος'}</button>
      </div>
    {:else}
      <div class="result"><p role="alert">Η άσκηση δεν μπορεί να συνεχιστεί. Επίστρεψε στο μάθημα.</p><button type="button" onclick={close}>Επιστροφή στο μάθημα</button></div>
    {/if}
    <p class="note">Προπόνηση αποφάσεων. Η επίδοση στην άσκηση δεν αποτελεί αξιολόγηση της πραγματικής ποδοσφαιρικής σου ικανότητας.</p>
  {/if}
</section>
<style>
  .game{min-width:0;max-width:100%;padding:clamp(12px,2vw,24px);background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:20px;scroll-margin-top:88px}
  .heading{display:flex;justify-content:space-between;align-items:flex-start;gap:12px}.heading>div:first-child{min-width:0}
  .heading-actions{display:flex;gap:6px;flex-shrink:0}
  h2{margin:8px 0 0;font-size:clamp(23px,3vw,34px);line-height:1.08;overflow-wrap:anywhere}h3{font-size:23px;margin:6px 0}
  .eyebrow{font:700 10px/1.5 var(--lf-body);letter-spacing:.11em;color:var(--lf-accent);margin:0}
  p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}.objective{margin:12px 0 18px;max-width:68ch;color:var(--lf-muted)}
  .game-meta{display:flex;justify-content:space-between;gap:12px;align-items:center;flex-wrap:wrap;font-size:11px;color:var(--lf-muted);margin-bottom:12px}
  .kit-key{display:flex;align-items:center;gap:7px;flex-wrap:wrap}.kit-key i{width:9px;height:12px;display:inline-block;border-radius:2px}.home-kit{background:linear-gradient(90deg,#f3f1e8 0 33%,#131714 33% 66%,#f3f1e8 66%)}.away-kit{background:#cb4552;margin-left:8px}
  .live-metrics{display:flex;align-items:center;gap:18px}.live-metrics>span{display:flex;gap:6px;align-items:center}.game-meta strong{color:var(--lf-text);font-variant-numeric:tabular-nums;font-size:13px}
  .play-toolbar{display:flex;align-items:center;justify-content:space-between;gap:14px;padding-block:16px}
  .play-hint{min-width:0;display:grid;gap:4px}.play-hint strong{font:800 21px/1.1 var(--lf-heading)}.play-hint span{font-size:12px;line-height:1.5;color:var(--lf-muted)}
  button{font:inherit;min-height:44px;min-width:44px;max-width:100%;border:1px solid var(--lf-line);border-radius:8px;background:var(--lf-elevated);color:inherit;padding:9px 13px;cursor:pointer;touch-action:manipulation}
  button:focus-visible,summary:focus-visible{outline:2px solid var(--lf-accent-bright);outline-offset:3px}
  button:disabled,.controls button[aria-disabled="true"]{opacity:.42;cursor:default}
  .icon-action{display:grid;place-items:center;padding:9px;background:var(--lf-surface)}
  .pause-button{display:flex;align-items:center;gap:8px;flex-shrink:0;font-size:12px;background:var(--lf-surface)}.pause-button span{color:var(--lf-accent)}
  .assist{border-top:1px solid var(--lf-line);border-bottom:1px solid var(--lf-line)}
  summary{min-height:48px;display:flex;align-items:center;justify-content:space-between;gap:12px;font-size:12px;font-weight:600;cursor:pointer;padding:10px 0}
  summary::after{content:'+';font-size:22px;color:var(--lf-accent);font-weight:400}.assist[open] summary::after{content:'−'}summary span{font-size:10px;font-weight:400;color:var(--lf-muted);margin-left:auto}
  .controls{display:flex;flex-wrap:wrap;align-items:center;gap:20px;padding:12px 0 18px}
  .movement{display:grid;grid-template-columns:repeat(3,44px);grid-template-rows:repeat(3,44px);gap:4px;flex:0 0 140px}
  .movement button{padding:0;font-size:23px;font-weight:700}.up{grid-column:2;grid-row:1}.down{grid-column:2;grid-row:3}.left{grid-column:1;grid-row:2}.wait{grid-column:2;grid-row:2}.right{grid-column:3;grid-row:2}
  .targets{display:flex;flex-wrap:wrap;gap:6px;min-width:0;flex:1 1 125px}.targets>span{flex-basis:100%;font-size:10px;letter-spacing:.08em;font-weight:700;color:var(--lf-muted);margin-bottom:4px}.targets small{font-size:11px;line-height:1.5;color:var(--lf-muted);flex-basis:100%;margin-top:5px}
  .pass,.primary{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent);font-weight:800}
  .field-description{flex-basis:100%;min-width:0}.field-description p,.field-description ul{font-size:13px;margin:6px 0}.field-description ul{padding-inline-start:20px;line-height:1.55}
  .result{border:1px solid var(--lf-brand-edge);border-radius:14px;background:var(--lf-surface);margin-top:16px;padding:20px}.result-actions{display:flex;flex-wrap:wrap;gap:8px}
  .note{font-size:10px;color:var(--lf-muted);margin:12px 0 0;max-width:85ch}
  .immersive{position:fixed;inset:0;z-index:1000;width:100%;height:100dvh;border:0;border-radius:0;overflow-y:auto;overscroll-behavior:contain;box-sizing:border-box;padding:max(14px,env(safe-area-inset-top)) max(16px,env(safe-area-inset-right)) max(16px,env(safe-area-inset-bottom)) max(16px,env(safe-area-inset-left));scroll-margin-top:0}
  .immersive:fullscreen{background:var(--lf-bg)}
  :global(body:has(.game.immersive)){overflow:hidden}
  @media(max-width:600px){.game{padding:10px;border-radius:16px}.heading{gap:8px;align-items:center}.heading-actions{gap:4px}.heading .eyebrow{display:none}.eyebrow{font-size:8px;letter-spacing:.07em}h2{font-size:22px;margin:0}.objective{font-size:11px;margin:8px 0 10px}.game-meta{gap:7px;font-size:9px;margin-bottom:10px}.kit-key{gap:5px}.away-kit{margin-left:3px}.live-metrics{gap:10px}.live-metrics>span{gap:4px}.game-meta strong{font-size:10px}.play-toolbar{align-items:center;padding-block:12px}.play-hint strong{font-size:17px}.play-hint span{font-size:10px}.pause-button{font-size:0;padding:8px 12px}.pause-button span{font-size:18px}summary span{display:none}.immersive{border-radius:0;padding:max(12px,env(safe-area-inset-top)) max(12px,env(safe-area-inset-right)) max(12px,env(safe-area-inset-bottom)) max(12px,env(safe-area-inset-left))}.immersive :global(.surface){height:clamp(280px,calc(100svh - 240px),800px)}}
  @media(prefers-reduced-motion:reduce){.game *{scroll-behavior:auto}}
</style>
