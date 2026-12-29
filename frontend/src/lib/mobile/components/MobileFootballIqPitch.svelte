<script lang="ts">
  import {onMount,tick,untrack} from 'svelte';
  import MobileFootballIqReview from './MobileFootballIqReview.svelte';
  import MobileFootballIqScene from './MobileFootballIqScene.svelte';
  import {replayPassing,type PassingCommand,type PassingReplay,type Point} from '../football-iq-engine.ts';
  import {clampPitchPoint,nextCardinalStep} from '../football-iq-input.ts';
  import {footballStickVector,footballMovementKey,footballKeyboardVector,newHeldControlState,nextHeldControl,
    footballPassTargets,footballPassTarget,cycleFootballPassTarget} from '../football-iq-controls.ts';
  import type {FootballPick,FootballViewBasis} from '../football-iq-scene-types.ts';
  import {validPassingReceipt,type PassingRun,type PassingReceipt,type PassingSubmission} from '../football-iq.ts';
  import {footballCoaching,footballCoachingHints} from '../football-iq-coaching.ts';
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
  let assisted=$state(false),immersive=$state(false);
  let hintLevel=$state(0),dismissedFeedback=$state('');
  let hintButton:HTMLButtonElement|undefined=$state();
  // Use input capability, never screen width: a landscape tablet still needs touch controls.
  let touchControls=$state(false);
  let arena:HTMLElement;
  let fullscreenButton:HTMLButtonElement;
  let pauseButton:HTMLButtonElement|undefined=$state();
  let isolatedSiblings:{element:HTMLElement;wasInert:boolean}[]=[];
  let destination=$state<Point|null>(null);
  let destinationCarrier:number|null=null;
  let queuedPass:{id:number;carrier:number}|null=null;
  let stickElement:HTMLButtonElement|undefined=$state();
  let stickPointer=$state<number|null>(null);
  let stickInput=$state<Point>({x:0,y:0});
  let heldKeys=$state<string[]>([]);
  const heldPhysicalKeys=new Map<string,string>();
  let heldSource=$state<'stick'|'keyboard'|null>(null);
  let heldEpoch:number|null=null,heldRun:PassingRun|null=null;
  let heldState=newHeldControlState();
  let viewBasis:FootballViewBasis={right:{x:1,y:0},forward:{x:0,y:-1}};
  let selectedPreference=$state<number|null>(null);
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
  const canHold=$derived(!busy&&!paused&&!expired&&!failed&&!receipt&&!frame.finished);
  const passTargets=$derived(footballPassTargets(scenario,frame));
  const selectedTarget=$derived(footballPassTarget(scenario,frame,selectedPreference));
  const inputVector=$derived(heldSource==='keyboard'?footballKeyboardVector(heldKeys):stickInput);
  const elapsed=$derived(frame.tick/10);
  const coaching=$derived(footballCoaching(scenario,replay));
  const coachFeedback=$derived(coaching.feedback?.key!==dismissedFeedback?coaching.feedback:null);
  const learningStage=$derived(coaching.stage==='reflect'&&!coachFeedback?'choose':coaching.stage);
  const currentHint=$derived(hintLevel>0?footballCoachingHints[hintLevel-1]:null);
  const feedbackEvidence=$derived(coachFeedback?replay.evidence.at(-1):undefined);
  const decisionFrame=$derived(feedbackEvidence?replay.frames[feedbackEvidence.started_tick-1]:undefined);
  const diagramRadius=$derived(Math.min(scenario.width,scenario.height)*.038);
  const learningSteps=[{id:'observe',label:'Παρατήρησε'},{id:'choose',label:'Επίλεξε'},{id:'reflect',label:'Κατανόησε'}];
  function showHint(){hintLevel=hintLevel%footballCoachingHints.length+1;}
  function closeHint(){hintLevel=0;hintButton?.focus({preventScroll:true});}
  async function returnToPitch(){
    if(coaching.feedback)dismissedFeedback=coaching.feedback.key;
    if(paused)togglePause();
    await tick();
    if(!alive||expired||frame.finished||pageIsHidden())return;
    const field=arena.querySelector<HTMLElement>('[data-testid="football-iq-field"]');
    field?.scrollIntoView({block:'center',behavior:'instant'});
    field?.focus({preventScroll:true});
  }
  function pageIsHidden():boolean{return document.visibilityState==='hidden';}
  function isExpired(){return Date.now()>=Date.parse(run.expires_at);}
  function stopTimer(){if(timer!==undefined){clearTimeout(timer);timer=undefined;}}
  function stopDestination(){destination=null;destinationCarrier=null;}
  function clearStick(){
    const pointer=stickPointer;stickPointer=null;stickInput={x:0,y:0};
    if(pointer!==null&&stickElement?.hasPointerCapture(pointer))stickElement.releasePointerCapture(pointer);
  }
  function clearHeld(){clearStick();heldPhysicalKeys.clear();heldKeys=[];heldSource=null;heldEpoch=null;heldRun=null;heldState=newHeldControlState();}
  function stopMovement(){stopDestination();queuedPass=null;clearHeld();}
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
      else if(heldSource)driveHeld();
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
      if(nextReplay.finished&&focused instanceof HTMLButtonElement&&focused.isConnected&&
        (controls?.contains(focused)||focused===pauseButton)){
        void focusCompletion(focused,epoch,run);
      }
      replay=nextReplay;commands=next;
      const after=nextReplay.frames[nextReplay.frames.length-1];
      const position=after.actors.find(a=>a.id===destinationCarrier)?.position;
      if(after.finished)stopMovement();
      else if(destination&&(after.carrier!==destinationCarrier||
        (before&&position&&before.x===position.x&&before.y===position.y)))stopDestination();
      cooldown=true;scheduleTick();
    }catch{stopMovement();failed=true;}
  }
  function driveMovement(){
    if(!destination||!canAct||pageIsHidden()||destinationCarrier!==frame.carrier){stopDestination();return;}
    const position=frame.actors.find(a=>a.id===destinationCarrier)?.position;
    const step=position?nextCardinalStep(position,destination,scenario):null;
    if(!step){stopDestination();return;}
    apply('move',step.x,step.y);
  }
  function chooseDestination(point:Point){
    if(!alive||!canQueue||pageIsHidden())return;
    if(isExpired()){checkTime();return;}
    const target=clampPitchPoint(point,scenario);
    if(!target)return;
    clearHeld();queuedPass=null;destination=target;destinationCarrier=frame.carrier;
    if(!cooldown)driveMovement();
  }
  function pick(picked:FootballPick){
    if(!canQueue)return;
    if(picked.kind==='ground')chooseDestination(picked.point);
    else if(attackers.some(a=>a.id===picked.id))pass(picked.id);
  }
  function move(x:number,y:number){stopMovement();if(canAct)apply('move',x,y);}
  function pass(id:number){
    if(!alive||!canQueue||frame.carrier===null||!passTargets.includes(id)||pageIsHidden())return;
    if(isExpired()){checkTime();return;}
    // A held physical stick/key follows the new receiver; a tapped destination
    // never does. Flight itself is still advanced only by canonical wait ticks.
    stopDestination();queuedPass=null;selectedPreference=id;
    if(cooldown)queuedPass={id,carrier:frame.carrier};
    else apply('pass',0,0,id);
  }
  function passSelected(){if(selectedTarget!==null)pass(selectedTarget);}
  function cycleTarget(direction:1|-1=1){
    if(canQueue)selectedPreference=cycleFootballPassTarget(passTargets,selectedTarget,direction);
  }
  function beginHeld(source:'stick'|'keyboard'){
    if(heldSource!==source){clearHeld();heldSource=source;heldState=newHeldControlState();}
    stopDestination();queuedPass=null;heldEpoch=epoch;heldRun=run;
  }
  function driveHeld(){
    const focused=document.activeElement;
    const gameFocused=focused===stickElement||focused instanceof HTMLElement&&focused.dataset.testid==='football-iq-field'&&arena.contains(focused);
    if(!alive||!canHold||pageIsHidden()||heldEpoch!==epoch||heldRun!==run||!gameFocused){
      clearHeld();return;
    }
    if(!canAct)return;
    const next=nextHeldControl(inputVector,viewBasis,heldState);
    if(!next)return;
    heldState=next.state;
    apply(next.command.action,next.command.x,next.command.y,next.command.target);
  }
  function setStick(event:PointerEvent){
    if(event.pointerId!==stickPointer||!stickElement)return;
    const vector=footballStickVector(event.clientX,event.clientY,stickElement.getBoundingClientRect());
    if(!vector){stopMovement();return;}
    stickInput=vector;
    if(!cooldown&&frame.carrier!==null)driveHeld();
  }
  function stickDown(event:PointerEvent){
    if(event.button!==0||stickPointer!==null||!alive||!canHold||pageIsHidden())return;
    if(isExpired()){checkTime();return;}
    event.preventDefault();event.stopPropagation();
    beginHeld('stick');stickPointer=event.pointerId;
    stickElement?.focus({preventScroll:true});
    stickElement?.setPointerCapture(event.pointerId);setStick(event);
  }
  function stickMove(event:PointerEvent){
    if(event.pointerId!==stickPointer)return;
    event.preventDefault();event.stopPropagation();setStick(event);
  }
  function stickUp(event:PointerEvent){
    if(event.pointerId!==stickPointer)return;
    event.preventDefault();event.stopPropagation();clearHeld();
  }
  function stickCancel(event:PointerEvent){if(event.pointerId===stickPointer)stopMovement();}
  function actionPointer(event:PointerEvent,action:()=>void){
    if(event.button!==0)return;
    // A second finger can pass while the first continues holding the stick.
    // Preventing focus/default click here avoids both lost intent and a repeat.
    event.preventDefault();event.stopPropagation();action();
  }
  function actionClick(event:MouseEvent,action:()=>void){if(event.detail===0)action();}
  function gameKey(event:KeyboardEvent){
    if(event.altKey||event.ctrlKey||event.metaKey||event.shiftKey)return;
    const target=event.target;
    if(target!==event.currentTarget&&target!==stickElement)return;
    const direction=footballMovementKey(event);
    if(direction){
      event.preventDefault();
      if(event.repeat||!alive||!canHold||pageIsHidden())return;
      if(isExpired()){checkTime();return;}
      if(heldSource!=='keyboard')beginHeld('keyboard');
      heldPhysicalKeys.set(event.code||event.key,direction);heldKeys=[...heldPhysicalKeys.values()];
      if(!cooldown&&frame.carrier!==null)driveHeld();
      return;
    }
    if(event.code==='Space'||event.key===' '){event.preventDefault();if(!event.repeat)passSelected();}
    else if(event.code==='KeyQ'||event.key.toLowerCase()==='q'){event.preventDefault();if(!event.repeat)cycleTarget(-1);}
    else if(event.code==='KeyE'||event.key.toLowerCase()==='e'){event.preventDefault();if(!event.repeat)cycleTarget(1);}
  }
  function releaseKey(event:KeyboardEvent){
    if(heldSource!=='keyboard')return;
    if(!heldPhysicalKeys.delete(event.code||event.key))return;
    heldKeys=[...heldPhysicalKeys.values()];
    if(heldKeys.length===0)clearHeld();
    else if(!cooldown&&frame.carrier!==null)driveHeld();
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
  // In portrait, camera buttons and the drill objective can wrap. Reserve their
  // actual height so both hands can reach the pitch without scrolling it first.
  $effect(()=>{
    if(!immersive||!controls)return;
    const host=arena;
    const field=controls.querySelector<HTMLElement>('.surface');
    if(!field)return;
    const fitPitch=()=>{
      const top=field.getBoundingClientRect().top-host.getBoundingClientRect().top+host.scrollTop;
      host.style.setProperty('--pitch-top',Math.ceil(top)+'px');
    };
    fitPitch();
    const observer=new ResizeObserver(fitPitch);
    observer.observe(host);
    host.querySelectorAll('.heading,.objective,.learning-steps,.game-meta,.view-bar')
      .forEach(element=>observer.observe(element));
    return ()=>{observer.disconnect();host.style.removeProperty('--pitch-top');};
  });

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
    const pointer=window.matchMedia('(pointer: coarse)');
    function syncInputMode(){
      if(touchControls===pointer.matches)return;
      stopMovement();touchControls=pointer.matches;
    }
    syncInputMode();pointer.addEventListener('change',syncInputMode);
    void tick().then(()=>{if(alive)arena?.scrollIntoView({block:'start',behavior:'instant'});});
    document.addEventListener('visibilitychange',visibility);
    document.addEventListener('fullscreenchange',fullscreenChanged);
    document.addEventListener('keydown',immersiveKeys,true);
    document.addEventListener('focusin',immersiveFocus);
    window.addEventListener('keyup',releaseKey);
    window.addEventListener('blur',stopMovement);
    window.addEventListener('resize',stopMovement);
    window.addEventListener('orientationchange',stopMovement);
    const interval=setInterval(checkTime,1000);
    return()=>{alive=false;pointer.removeEventListener('change',syncInputMode);restoreSiblings();invalidate();document.removeEventListener('visibilitychange',visibility);document.removeEventListener('fullscreenchange',fullscreenChanged);document.removeEventListener('keydown',immersiveKeys,true);document.removeEventListener('focusin',immersiveFocus);window.removeEventListener('keyup',releaseKey);window.removeEventListener('blur',stopMovement);window.removeEventListener('resize',stopMovement);window.removeEventListener('orientationchange',stopMovement);clearInterval(interval);};
  });
</script>

<section bind:this={arena} class="game" class:immersive role={immersive?'dialog':undefined} aria-modal={immersive?true:undefined} tabindex="-1" aria-label="Football IQ" data-testid="football-iq-pitch" data-input-mode={touchControls?'touch':'keyboard-mouse'} data-tick={frame.tick} data-paused={paused} data-moving={destination!==null} data-held={heldSource??'none'}>
  <header class="heading">
    <div><p class="eyebrow">ΛΕΥΤΕΡΙΑ FC <span aria-hidden="true">·</span> ΣΧΟΛΗ ΠΟΔΟΣΦΑΙΡΟΥ</p><h2>{run.title}</h2></div>
    <div class="heading-actions">
      {#if !expired&&!reviewing&&!receipt&&!frame.finished&&!failed}
        <button bind:this={pauseButton} class="icon-action pause-button" type="button" onclick={togglePause}
          aria-label={paused?'Συνέχεια άσκησης':'Παύση άσκησης'} title={paused?'Συνέχεια άσκησης':'Παύση άσκησης'}
          aria-pressed={paused} data-testid="football-iq-toggle-pause"><span aria-hidden="true">{paused?'▶':'Ⅱ'}</span></button>
      {/if}
      <button bind:this={fullscreenButton} class="icon-action" type="button" onclick={()=>void toggleImmersive()} aria-label={immersive?'Έξοδος από πλήρη οθόνη':'Πλήρης οθόνη'} aria-pressed={immersive} data-testid="football-iq-fullscreen">
        <svg viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="M8 3H3v5m13-5h5v5M3 16v5h5m8 0h5v-5"/></svg>
      </button>
      <button class="icon-action close" type="button" onclick={close} aria-label="Κλείσιμο άσκησης">✕</button>
    </div>
  </header>
  {#if expired}
    <div class="result"><h3>Η προσπάθεια έληξε</h3><p role="status">Ο χρόνος της άσκησης έληξε. Άνοιξε νέα διαθέσιμη προσπάθεια.</p><button type="button" class="primary" onclick={close}>Επιστροφή στο μάθημα</button></div>
  {:else if reviewing&&receipt}
    <MobileFootballIqReview {scenario} {replay} onBack={returnToResult}/>
  {:else}
    <p class="objective" title={run.objective}>{run.objective}</p>
    <div class="lesson-workspace">
    <div class="practice-stage">
    <ol class="learning-steps" aria-label="Ο κύκλος της απόφασης" data-testid="football-iq-learning-stage" data-stage={learningStage}>
      {#each learningSteps as step,index (step.id)}
        <li class:current={learningStage===step.id} aria-current={learningStage===step.id?'step':undefined}>
          <span class="step-number" aria-hidden="true">{index+1}</span><span>{step.label}</span>
        </li>
      {/each}
    </ol>
    <div class="game-meta">
      <span class="kit-key"><i class="home-kit" aria-hidden="true"></i>Ομάδα σου <i class="away-kit" aria-hidden="true"></i>Αντίπαλοι</span>
      <div class="live-metrics"><span>Χρόνος <strong>{elapsed.toFixed(1)} / {(scenario.tick_limit/10).toFixed(1)}″</strong></span>
      <span>Πάσες <strong>{replay.evidence.filter(e=>e.outcome==='received').length}</strong></span></div>
    </div>
    <div class="interactive-area" bind:this={controls}>
    <MobileFootballIqScene {scenario} {frame} {paused} {selectedTarget} interactive={canHold} onPick={pick}
      onFallback={()=>{if(touchControls)assisted=true;}} onKeyDown={gameKey} onKeyUp={releaseKey} onFocusLeave={stopMovement}
      onCameraChange={stopMovement} onViewBasis={basis=>{viewBasis=basis;}}>
      {#snippet controls()}
        {#if touchControls&&!frame.finished&&!failed&&!receipt}
          <div class="controller-hud" class:unavailable={!canHold}>
            <div class="stick-control">
              <button bind:this={stickElement} type="button" class="thumbstick" class:active={stickPointer!==null||heldSource==='keyboard'}
                aria-label="Κίνηση παίκτη με μοχλό. Σύρε και κράτησε, ή χρησιμοποίησε W A S D και βέλη." aria-disabled={!canHold}
                data-testid="football-iq-stick" data-active={stickPointer!==null}
                style={`--stick-x:${inputVector.x*32}px;--stick-y:${inputVector.y*32}px`}
                onpointerdown={stickDown} onpointermove={stickMove} onpointerup={stickUp}
                onpointercancel={stickCancel} onlostpointercapture={stickCancel}>
                <span class="stick-guides" aria-hidden="true"><i></i><i></i><i></i><i></i></span>
                <span class="stick-knob" aria-hidden="true"><svg viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" stroke-width="1.5"><path d="m9 6 3-3 3 3M6 9l-3 3 3 3m12-6 3 3-3 3m-9 3 3 3 3-3"/></svg></span>
              </button>
              <span class="control-caption" aria-hidden="true">ΚΙΝΗΣΗ</span>
            </div>
            <div class="pass-control">
              <span class="selected-target" data-testid="football-iq-selected-target" data-target={selectedTarget??''}>
                {frame.carrier===null?'ΠΑΣΑ ΣΕ ΕΞΕΛΙΞΗ':selectedTarget===null?'Επίλεξε συμπαίκτη':'ΣΥΜΠΑΙΚΤΗΣ #'+selectedTarget}
              </span>
              <button type="button" class="target-switch" aria-label="Επόμενος συμπαίκτης για πάσα" aria-disabled={!canQueue||passTargets.length<2}
                data-testid="football-iq-target-next" onpointerdown={event=>actionPointer(event,()=>cycleTarget())}
                onclick={event=>actionClick(event,()=>cycleTarget())}>
                <svg viewBox="0 0 24 24" width="21" height="21" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="M4 8h15m-4-4 4 4-4 4M20 16H5m4-4-4 4 4 4"/></svg>
              </button>
              <button type="button" class="pitch-pass" aria-label={'Πάσα στον επιλεγμένο συμπαίκτη '+(selectedTarget??'')}
                aria-disabled={!canQueue||selectedTarget===null} data-testid="football-iq-pass"
                onpointerdown={event=>actionPointer(event,passSelected)} onclick={event=>actionClick(event,passSelected)}>
                <svg viewBox="0 0 24 24" width="23" height="23" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><path d="M4 18 19 5m-8 0h8v8"/><circle cx="5" cy="18" r="2"/></svg>
                <span>ΠΑΣΑ</span>
              </button>
              <span class="control-caption receiver-caption" aria-hidden="true">ΕΠΙΛΟΓΗ</span>
            </div>
          </div>
        {/if}
      {/snippet}
    </MobileFootballIqScene>
    {#if !frame.finished&&!failed}
      <div class="game-actions">
      <div class="play-toolbar">
        <div class="play-hint"><strong>{paused?'Πάρε τον χρόνο σου':frame.carrier===null?'Η πάσα ταξιδεύει':destination||heldSource?'Κινείσαι στον χώρο':'Ποιος συμπαίκτης έχει χώρο;'}</strong><span>{paused?'Πάτησε συνέχεια όταν είσαι έτοιμος.':touchControls?'Κράτησε τον μοχλό για κίνηση · επίλεξε συμπαίκτη και δώσε πάσα.':'Κλικ στο γήπεδο ή W A S D / βέλη για κίνηση · Space για πάσα · Q / E για συμπαίκτη.'}</span></div>
        {#if !touchControls}
          <span class="desktop-target" data-testid="football-iq-selected-target" data-target={selectedTarget??''}>
            {frame.carrier===null?'ΠΑΣΑ ΣΕ ΕΞΕΛΙΞΗ':selectedTarget===null?'ΕΠΙΛΕΞΕ ΣΥΜΠΑΙΚΤΗ':'ΣΥΜΠΑΙΚΤΗΣ #'+selectedTarget}
          </span>
        {/if}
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
            <small>Στο γήπεδο: κράτησε βέλη ή W A S D, Space για πάσα, Q / E για συμπαίκτη. Εδώ, κάθε πάτημα κάνει ένα βήμα.</small>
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
        <div class="result-actions"><button type="button" class="primary" bind:this={reviewButton} data-testid="football-iq-review-open" onclick={()=>{reviewing=true;}}>Ανάλυση προσπάθειας</button>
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
    </div>
    </div>
    <aside class="coach-rail" aria-label="Η συμβουλή του προπονητή" data-testid="football-iq-coach-panel" data-hint-level={hintLevel}>
      <section class="coach-guidance">
        <p class="coach-label">
          <svg viewBox="0 0 24 24" width="23" height="23" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="m14 4 5 5m-6-4-7 7a5 5 0 0 0 7 7l7-7-7-7Z"/><circle cx="9.5" cy="14.5" r="1.7"/><path d="m17 3 1-2m4 6 2-1M3 19l-2 2"/></svg>
          Η ΣΥΜΒΟΥΛΗ ΤΟΥ ΠΡΟΠΟΝΗΤΗ
        </p>
        <h3>Πρώτα ο χώρος.<br/>Μετά η πάσα.</h3>
        <p class="coach-intro">Κοίτα γύρω σου. Βρες τον συμπαίκτη που μπορεί να δεχτεί την μπάλα.</p>
        <button bind:this={hintButton} type="button" class="hint-button" data-testid="football-iq-coach-hint" aria-expanded={hintLevel>0} aria-controls={descriptionId+'-coach-hint'} onclick={showHint}>
          <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path d="M9 18h6m-5 3h4M8 14a6 6 0 1 1 8 0c-1 1-1 2-1 2H9s0-1-1-2Z"/></svg>
          {hintLevel===0?'Θέλω μια υπόδειξη':hintLevel<footballCoachingHints.length?'Μία ακόμη υπόδειξη':'Οι υποδείξεις από την αρχή'}
          <span aria-hidden="true">+</span>
        </button>
        <div id={descriptionId+'-coach-hint'} class="hint-content" hidden={!currentHint}>
          {#if currentHint}
            <div class="hint-progress" data-testid="football-iq-coach-hint-level" data-level={hintLevel}>
              <span>ΥΠΟΔΕΙΞΗ {hintLevel} / {footballCoachingHints.length}</span>
              <div aria-hidden="true">{#each footballCoachingHints as _,index}<i class:revealed={index<hintLevel}></i>{/each}</div>
            </div>
            <h4>{currentHint.title}</h4>
            <p>{currentHint.text}</p>
            <button type="button" class="text-action" onclick={closeHint}>Κλείσιμο υπόδειξης</button>
          {/if}
        </div>
      </section>
      <div class="coach-response" aria-live="polite" aria-atomic="true">
        {#if coachFeedback}
          <section class="feedback-card" class:positive={coachFeedback.tone==='positive'} data-testid="football-iq-coach-feedback" data-outcome={coachFeedback.outcome} data-lane-clear={coachFeedback.laneClear}>
            <div class="feedback-heading">
              <span class="feedback-symbol" aria-hidden="true">{coachFeedback.tone==='positive'?'✓':'↗'}</span>
              <div><p class="feedback-kicker">Η ΤΕΛΕΥΤΑΙΑ ΠΑΣΑ · #{coachFeedback.from} → #{coachFeedback.receiver}</p><h3>{coachFeedback.title}</h3></div>
            </div>
            <p>{coachFeedback.explanation}</p>
            <p class="next-action">{coachFeedback.nextAction}</p>
            {#if feedbackEvidence&&decisionFrame}
              {#key coachFeedback.key}
                <details class="decision-diagram" data-testid="football-iq-coach-diagram">
                  <summary>Δες τη γραμμή της πάσας</summary>
                  <p class="diagram-label">ΣΤΙΓΜΗ ΤΗΣ ΕΠΙΛΟΓΗΣ · #{coachFeedback.from} → #{coachFeedback.receiver}</p>
                  <svg viewBox={`0 0 ${scenario.width} ${scenario.height}`} role="img" aria-label={'Θέσεις πριν από την πάσα από τον '+coachFeedback.from+' προς τον '+coachFeedback.receiver+'. Η διακεκομμένη γραμμή δείχνει την επιλεγμένη πάσα.'}>
                    <rect width={scenario.width} height={scenario.height} fill="var(--lf-bg)"/>
                    <g fill="none" stroke="var(--lf-line)" stroke-width={scenario.width*.004}>
                      <rect x={scenario.width*.025} y={scenario.height*.035} width={scenario.width*.95} height={scenario.height*.93}/>
                      <path d={`M ${scenario.width/2} ${scenario.height*.035} V ${scenario.height*.965}`}/>
                      <circle cx={scenario.width/2} cy={scenario.height/2} r={scenario.height*.16}/>
                    </g>
                    <line data-testid="football-iq-coach-pass-line" x1={feedbackEvidence.origin.x} y1={feedbackEvidence.origin.y} x2={feedbackEvidence.destination.x} y2={feedbackEvidence.destination.y}
                      stroke="var(--lf-accent-bright)" stroke-width={diagramRadius*.23} stroke-dasharray={`${diagramRadius*.65} ${diagramRadius*.4}`}/>
                    {#each decisionFrame.actors as player (player.id)}
                      {@const teammate=attackers.some(actor=>actor.id===player.id)}
                      <g transform={`translate(${player.position.x},${player.position.y})`}>
                        {#if player.id===coachFeedback.receiver}<circle r={diagramRadius*1.35} fill="none" stroke="var(--lf-accent-bright)" stroke-width={diagramRadius*.13}/>{/if}
                        <circle r={diagramRadius} fill={teammate?'var(--lf-text)':'#cb4552'} stroke="var(--lf-bg)" stroke-width={diagramRadius*.1}/>
                        <text text-anchor="middle" dominant-baseline="central" fill={teammate?'var(--lf-bg)':'var(--lf-text)'} font-size={diagramRadius*1.1} font-weight="800">{player.id}</text>
                      </g>
                    {/each}
                  </svg>
                  <p class="diagram-caption">Η γραμμή δείχνει την πάσα που επέλεξες, πριν κινηθεί η μπάλα.</p>
                </details>
              {/key}
            {/if}
          </section>
        {:else if coaching.inFlight&&!frame.finished&&!failed}
          <div class="coach-wait"><span class="ball-mark" aria-hidden="true">↗</span><strong>Παρακολούθησε την πάσα.</strong><p>Πώς αλλάζει ο χώρος καθώς κινείται η μπάλα;</p></div>
        {:else if frame.finished&&!receipt}
          <div class="coach-wait"><strong>Η προσπάθεια ολοκληρώθηκε.</strong><p>Επιβεβαίωσε το αποτέλεσμα για να δεις την ανάλυση των αποφάσεών σου.</p></div>
        {:else if !frame.finished&&!failed}
          <div class="coach-observe"><span class="observation-mark" aria-hidden="true"></span><p>Η επόμενη απόφαση είναι δική σου.</p><span>Δες. Σκέψου. Παίξε.</span></div>
        {/if}
      </div>
      {#if coachFeedback&&!frame.finished&&!failed&&!receipt}
        <button type="button" class="primary continue-play" onclick={returnToPitch}>Συνέχισε την άσκηση <span aria-hidden="true">→</span></button>
      {:else if receipt}
        <button type="button" class="primary continue-play" onclick={()=>{reviewing=true;}}>Δες τις αποφάσεις σου <span aria-hidden="true">→</span></button>
      {/if}
      <section class="field-transfer">
        <p class="coach-label"><svg viewBox="0 0 24 24" width="23" height="23" fill="none" stroke="currentColor" stroke-width="1.5" aria-hidden="true"><path d="M3 5h18v14H3zM12 5v14M3 9h3v6H3m18-6h-3v6h3"/><circle cx="12" cy="12" r="3"/></svg>ΣΤΟ ΔΙΚΟ ΣΟΥ ΓΗΠΕΔΟ</p>
        <p>{coachFeedback?.fieldTip??'Πριν πάρεις την μπάλα, κοίτα πού είναι οι συμπαίκτες και οι αντίπαλοί σου.'}</p>
      </section>
    </aside>
    </div>
    <p class="note">Προπόνηση αποφάσεων. Η επίδοση στην άσκηση δεν αποτελεί αξιολόγηση της πραγματικής ποδοσφαιρικής σου ικανότητας.</p>
  {/if}
</section>
<style>
  .game{min-width:0;max-width:100%;padding:clamp(12px,2vw,24px);background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:16px;scroll-margin-top:88px;container:football-learning / inline-size}
  .heading{display:flex;justify-content:space-between;align-items:flex-start;gap:12px}.heading>div:first-child{min-width:0}
  .heading-actions{display:flex;gap:6px;flex-shrink:0}
  h2{margin:8px 0 0;font:800 clamp(26px,3vw,42px)/1.12 var(--lf-heading);letter-spacing:-.025em;overflow-wrap:anywhere}h3{font-size:23px;margin:6px 0}
  .eyebrow{font:700 11px/1.5 var(--lf-body);letter-spacing:.08em;color:var(--lf-accent);margin:0}.eyebrow>span{padding-inline:6px}
  p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}.objective{margin:10px 0 20px;max-width:76ch;color:var(--lf-muted);font-size:16px}
  .lesson-workspace{display:grid;grid-template-columns:minmax(0,1fr);gap:24px;align-items:start}
  .practice-stage{min-width:0}
  .learning-steps{list-style:none;padding:0;margin:0 0 18px;display:flex;align-items:center;gap:12px;min-width:0}
  .learning-steps li{display:flex;align-items:center;gap:8px;color:var(--lf-muted);font:600 13px/1.3 var(--lf-body);min-width:0}
  .learning-steps li+li::before{content:'';display:block;width:clamp(12px,3vw,36px);height:1px;background:var(--lf-line);margin-inline-end:4px}
  .step-number{display:grid;place-items:center;flex-shrink:0;width:30px;height:30px;border:1px solid var(--lf-line);border-radius:50%;background:var(--lf-surface);font-variant-numeric:tabular-nums}
  .learning-steps .current{color:var(--lf-accent-bright)}.current .step-number{background:var(--lf-accent);border-color:var(--lf-accent);color:var(--lf-on-accent);font-weight:800}
  .coach-rail{min-width:0;display:grid;gap:20px;border-top:1px solid var(--lf-line);padding-top:24px;align-content:start}
  .coach-guidance{min-width:0}
  .coach-label{display:flex;align-items:center;gap:9px;color:var(--lf-accent-bright);font:700 11px/1.45 var(--lf-body);letter-spacing:.035em;margin:0 0 16px}.coach-label svg{flex-shrink:0}
  .coach-guidance h3{font:800 clamp(23px,2.1vw,30px)/1.22 var(--lf-heading);letter-spacing:-.02em;margin:0 0 12px}
  .coach-intro{font-size:14px;line-height:1.65;color:var(--lf-muted);margin:0 0 20px;max-width:50ch}
  .hint-button{display:flex;align-items:center;gap:9px;width:100%;font-size:13px;font-weight:650;text-align:left;background:var(--lf-surface);border-color:var(--lf-brand-edge);padding:12px;min-height:48px;color:var(--lf-accent-bright)}
  .hint-button>svg{flex-shrink:0}.hint-button>span{margin-left:auto;font-size:20px;font-weight:400}.hint-button:hover{background:var(--lf-accent-wash)}
  .hint-content{margin-top:12px;padding:16px;border-inline-start:2px solid var(--lf-accent);background:var(--lf-surface);border-radius:0 8px 8px 0}.hint-content[hidden]{display:none}
  .hint-progress{display:flex;align-items:center;justify-content:space-between;gap:12px;color:var(--lf-accent);font:700 10px/1.4 var(--lf-body);letter-spacing:.04em}.hint-progress>div{display:flex;gap:4px}.hint-progress i{width:7px;height:7px;border-radius:50%;background:var(--lf-line)}.hint-progress i.revealed{background:var(--lf-accent)}
  .hint-content h4{font:700 16px/1.4 var(--lf-heading);margin:12px 0 6px}.hint-content p{margin:0;color:var(--lf-muted);font-size:13px}.text-action{border:0;background:transparent;padding:10px 0 0;min-height:44px;font-size:12px;color:var(--lf-accent-bright);text-decoration:underline;text-underline-offset:3px}
  .coach-response:empty{display:none}
  .feedback-card{padding:18px;border:1px solid var(--lf-brand-edge);border-radius:12px;background:var(--lf-surface)}.feedback-card.positive{background:linear-gradient(135deg,var(--lf-accent-wash),var(--lf-surface))}
  .feedback-heading{display:flex;align-items:flex-start;gap:10px}.feedback-heading>div{min-width:0}.feedback-symbol{display:grid;place-items:center;flex:0 0 30px;height:30px;border:1px solid var(--lf-brand-edge);border-radius:50%;color:var(--lf-accent-bright);font-size:20px;font-weight:700}.positive .feedback-symbol{color:var(--lf-on-accent);background:var(--lf-accent)}
  .feedback-card .feedback-kicker{font:700 9px/1.5 var(--lf-body);letter-spacing:.045em;color:var(--lf-muted);margin:0 0 5px}.feedback-heading h3{font:750 20px/1.3 var(--lf-heading);letter-spacing:-.015em;margin:0;color:var(--lf-accent-bright)}
  .feedback-card>p{font-size:14px;line-height:1.6;margin:14px 0 0}.feedback-card .next-action{padding-top:12px;border-top:1px solid var(--lf-brand-edge);font-size:13px;color:var(--lf-muted)}
  .decision-diagram{margin-top:12px;border-top:1px solid var(--lf-brand-edge)}.decision-diagram summary{font-size:12px;line-height:1.4;color:var(--lf-accent-bright);min-height:44px;padding-block:10px}.decision-diagram[open] summary::after{content:'−'}
  .decision-diagram svg{display:block;width:100%;height:auto;border-radius:8px;overflow:hidden}.decision-diagram .diagram-label{font:700 9px/1.5 var(--lf-body);letter-spacing:.03em;color:var(--lf-muted);margin:2px 0 10px}.decision-diagram .diagram-caption{font-size:11px;line-height:1.5;color:var(--lf-muted);margin:8px 0 0}
  .continue-play{display:flex;align-items:center;justify-content:space-between;gap:12px;min-height:52px;font-weight:800;padding:12px 16px;width:100%}.continue-play>span{font-size:24px;font-weight:400}
  .coach-observe{border-block:1px solid var(--lf-line);padding:20px 0}.observation-mark{display:block;width:24px;height:3px;border-radius:2px;background:var(--lf-accent);margin-bottom:14px}.coach-observe p{margin:0 0 7px;font:700 17px/1.45 var(--lf-heading)}.coach-observe>span:last-child{font-size:13px;color:var(--lf-muted)}
  .coach-wait{border:1px solid var(--lf-line);border-radius:12px;padding:18px;background:var(--lf-surface)}.ball-mark{display:inline-grid;place-items:center;width:30px;height:30px;border:1px solid var(--lf-brand-edge);border-radius:50%;color:var(--lf-accent);margin:0 8px 12px 0}.coach-wait strong{font-size:15px}.coach-wait p{margin:0;color:var(--lf-muted);font-size:13px}
  .field-transfer{padding:18px;border:1px solid var(--lf-line);border-radius:12px;background:var(--lf-surface)}.field-transfer .coach-label{margin-bottom:10px}.field-transfer>p:last-child{font-size:14px;line-height:1.6;margin:0;color:var(--lf-muted)}
  @container football-learning (min-width:1060px){
    .lesson-workspace{grid-template-columns:minmax(720px,1fr) minmax(280px,320px);gap:24px}
    .coach-rail{border-top:0;border-left:1px solid var(--lf-line);padding:8px 0 0 24px;gap:20px}
    .practice-stage :global(.surface){height:clamp(440px,57svh,700px)}
  }
  @container football-learning (min-width:680px) and (max-width:1059px){
    .coach-rail{grid-template-columns:repeat(2,minmax(0,1fr));gap:20px 24px}
    .coach-guidance{grid-column:1;grid-row:1 / span 3}.coach-response,.continue-play,.field-transfer{grid-column:2}
  }
  .game-meta{display:flex;justify-content:space-between;gap:12px;align-items:center;flex-wrap:wrap;font-size:11px;color:var(--lf-muted);margin-bottom:9px}
  .kit-key{display:flex;align-items:center;gap:7px;flex-wrap:wrap}.kit-key i{width:9px;height:12px;display:inline-block;border-radius:2px}.home-kit{background:linear-gradient(90deg,#f3f1e8 0 33%,#131714 33% 66%,#f3f1e8 66%)}.away-kit{background:#cb4552;margin-left:8px}
  .live-metrics{display:flex;align-items:center;gap:18px}.live-metrics>span{display:flex;gap:6px;align-items:center}.game-meta strong{color:var(--lf-text);font-variant-numeric:tabular-nums;font-size:13px}
  .interactive-area{min-width:0}
  .play-toolbar{display:flex;align-items:center;justify-content:space-between;gap:14px;padding-block:10px}
  .play-hint{min-width:0;display:grid;gap:3px}.play-hint strong{font:800 17px/1.2 var(--lf-heading)}.play-hint span{font-size:11px;line-height:1.5;color:var(--lf-muted)}
  button{font:inherit;min-height:44px;min-width:44px;max-width:100%;border:1px solid var(--lf-line);border-radius:8px;background:var(--lf-elevated);color:inherit;padding:9px 13px;cursor:pointer;touch-action:manipulation}
  button:focus-visible,summary:focus-visible{outline:2px solid var(--lf-accent-bright);outline-offset:3px}
  button:disabled,.controls button[aria-disabled="true"]{opacity:.42;cursor:default}
  .icon-action{display:grid;place-items:center;padding:9px;background:var(--lf-surface)}
  .controller-hud{position:absolute;inset:auto 18px 17px;z-index:2;display:flex;align-items:flex-end;justify-content:space-between;gap:16px;pointer-events:none;user-select:none;-webkit-user-select:none}
  .controller-hud button{pointer-events:auto;touch-action:none;-webkit-tap-highlight-color:transparent}
  .controller-hud.unavailable{opacity:.45}
  .stick-control{display:flex;align-items:center;flex-direction:column;gap:6px;flex-shrink:0}
  .thumbstick{position:relative;width:116px;height:116px;border-radius:50%;padding:0;overflow:visible;background:radial-gradient(circle,#111a1ac9 0 40%,#0b15167d 41% 65%,#ffffff12 66%);border:1px solid #ffffff75;box-shadow:inset 0 0 0 10px #ffffff08,0 5px 22px #00000029;color:#f5f2e8}
  .thumbstick.active{border-color:var(--lf-accent-bright);box-shadow:inset 0 0 0 10px #ffffff0d,0 0 0 3px #f4c24418}
  .stick-knob{position:absolute;left:50%;top:50%;width:44px;height:44px;border-radius:50%;display:grid;place-items:center;transform:translate(calc(-50% + var(--stick-x,0px)),calc(-50% + var(--stick-y,0px)));background:linear-gradient(145deg,#f3f1e8dd,#a9b5b4b8);color:#142124;border:1px solid #ffffffc4;box-shadow:0 3px 12px #0006;pointer-events:none}
  .thumbstick.active .stick-knob{background:linear-gradient(145deg,#ffe5a7,var(--lf-accent));border-color:#ffe8b0;color:#231a08}
  .stick-guides{position:absolute;inset:0;pointer-events:none}.stick-guides i{position:absolute;width:3px;height:8px;background:#ffffff8c;border-radius:2px;left:calc(50% - 1.5px);top:9px;transform-origin:1.5px 49px}.stick-guides i:nth-child(2){transform:rotate(90deg)}.stick-guides i:nth-child(3){transform:rotate(180deg)}.stick-guides i:nth-child(4){transform:rotate(270deg)}
  .control-caption{font:700 9px/1.2 var(--lf-body);letter-spacing:.13em;color:#ffffffdb;text-shadow:0 1px 5px #000;white-space:nowrap}
  .pass-control{display:grid;grid-template-columns:46px 80px;grid-template-rows:auto 80px auto;align-items:center;gap:6px 9px;flex-shrink:0}
  .selected-target{grid-column:1/-1;text-align:right;font:700 9px/1.3 var(--lf-body);letter-spacing:.035em;color:#fff;text-shadow:0 1px 5px #000;white-space:nowrap;padding:5px 7px;border-radius:5px;background:#08141291;min-height:22px;box-sizing:border-box}
  .target-switch{grid-column:1;grid-row:2;align-self:end;width:46px;height:46px;min-width:44px;min-height:44px;display:grid;place-items:center;padding:0;border-radius:50%;background:#10201dd1;color:#f4f4ec;border:1px solid #ffffff8a;box-shadow:0 3px 16px #0002}
  .pitch-pass{grid-column:2;grid-row:2;width:80px;height:80px;min-width:80px;min-height:80px;border-radius:50%;padding:9px 5px;display:flex;flex-direction:column;justify-content:center;align-items:center;gap:3px;background:linear-gradient(145deg,#f4d893,var(--lf-accent));color:#231c0c;border:2px solid #fbe4ad;box-shadow:inset 0 0 0 4px #4f391518,0 5px 20px #0004}
  .pitch-pass span{font:800 11px/1.2 var(--lf-body);letter-spacing:.08em}.pitch-pass:active{filter:brightness(.91)}
  .controller-hud button[aria-disabled='true']{opacity:.4;cursor:default}
  .receiver-caption{grid-column:1;grid-row:3;text-align:center;font-size:7px;letter-spacing:.07em}
  .desktop-target{flex:0 0 auto;max-width:45%;overflow-wrap:anywhere;text-align:right;font:700 10px/1.4 var(--lf-body);letter-spacing:.035em;color:var(--lf-accent);padding:7px 9px;border:1px solid var(--lf-line);border-radius:7px;background:var(--lf-surface)}
  .pause-button{display:grid;place-items:center;flex-shrink:0;width:44px;padding:9px;background:var(--lf-surface)}.pause-button span{color:var(--lf-accent);font-size:18px}.pause-button[aria-pressed='true']{border-color:var(--lf-brand-edge);background:var(--lf-accent-wash)}
  .assist{border-top:1px solid var(--lf-line);border-bottom:1px solid var(--lf-line)}
  summary{min-height:48px;display:flex;align-items:center;justify-content:space-between;gap:12px;font-size:12px;font-weight:600;cursor:pointer;padding:10px 0}
  summary::after{content:'+';font-size:22px;color:var(--lf-accent);font-weight:400}.assist[open] summary::after{content:'−'}summary span{font-size:10px;font-weight:400;color:var(--lf-muted);margin-left:auto}
  .controls{display:flex;flex-wrap:wrap;align-items:center;gap:20px;padding:12px 0 18px}
  .movement{display:grid;grid-template-columns:repeat(3,44px);grid-template-rows:repeat(3,44px);gap:4px;flex:0 0 140px}
  .movement button{padding:0;font-size:23px;font-weight:700;grid-row:2}.movement .up,.movement .down,.movement .wait{grid-column:2}
  .movement .up{grid-row:1}.movement .down{grid-row:3}.movement .left{grid-column:1}.movement .right{grid-column:3}
  .targets{display:flex;flex-wrap:wrap;gap:6px;min-width:0;flex:1 1 125px}.targets>span{flex-basis:100%;font-size:10px;letter-spacing:.08em;font-weight:700;color:var(--lf-muted);margin-bottom:4px}.targets small{font-size:11px;line-height:1.5;color:var(--lf-muted);flex-basis:100%;margin-top:5px}
  .pass,.primary{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent);font-weight:800}
  .field-description{flex-basis:100%;min-width:0}.field-description p,.field-description ul{font-size:13px;margin:6px 0}.field-description ul{padding-inline-start:20px;line-height:1.55}
  .result{border:1px solid var(--lf-brand-edge);border-radius:14px;background:var(--lf-surface);margin-top:16px;padding:20px}.result-actions{display:flex;flex-wrap:wrap;gap:8px}
  .note{font-size:10px;color:var(--lf-muted);margin:12px 0 0;max-width:85ch}
  .immersive{position:fixed;inset:0;z-index:1000;width:100%;height:100dvh;border:0;border-radius:0;overflow-y:auto;overscroll-behavior:contain;box-sizing:border-box;padding:max(14px,env(safe-area-inset-top)) max(16px,env(safe-area-inset-right)) max(16px,env(safe-area-inset-bottom)) max(16px,env(safe-area-inset-left));scroll-margin-top:0}
  .immersive:fullscreen{background:var(--lf-bg)}
  :global(body:has(.game.immersive)){overflow:hidden}
  @media(max-width:600px){.game{padding:10px;border-radius:16px}.heading{gap:8px;align-items:center}.heading-actions{gap:4px}.heading .eyebrow{display:none}.eyebrow{font-size:8px;letter-spacing:.07em}h2{font-size:21px;margin:0}.objective{font-size:11px;margin:7px 0 8px}.game-meta{gap:7px;font-size:9px;margin-bottom:8px}.kit-key{gap:5px}.away-kit{margin-left:3px}.live-metrics{gap:10px}.live-metrics>span{gap:4px}.game-meta strong{font-size:10px}.play-toolbar{align-items:center;padding-block:9px}.play-hint strong{font-size:15px}.play-hint span{font-size:10px}.pause-button{font-size:0;padding:8px 12px}.pause-button span{font-size:18px}summary span{display:none}.controller-hud{inset:auto 11px 12px;gap:12px}.thumbstick{width:106px;height:106px}.stick-guides i{transform-origin:1.5px 44px}.pass-control{grid-template-columns:44px 74px;grid-template-rows:auto 74px auto;gap:5px 7px}.target-switch{width:44px;height:44px}.pitch-pass{width:74px;height:74px;min-width:74px;min-height:74px}.control-caption{font-size:8px}.receiver-caption{font-size:7px}.selected-target{font-size:8px}.immersive{border-radius:0;padding:max(12px,env(safe-area-inset-top)) max(12px,env(safe-area-inset-right)) max(12px,env(safe-area-inset-bottom)) max(12px,env(safe-area-inset-left))}.immersive :global(.surface){height:clamp(240px,calc(100dvh - var(--pitch-top,300px) - max(12px,env(safe-area-inset-bottom))),800px)}}
  @media(orientation:landscape) and (max-height:600px){.game{padding:8px}.heading{align-items:center;gap:8px}.heading .eyebrow{display:none}h2{font-size:18px;margin:0}.objective{font-size:10px;line-height:14px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;margin:2px 0 3px;max-width:100%}.game-meta{font-size:9px;margin-bottom:4px;gap:6px}.game-meta strong{font-size:10px}.controller-hud{inset:auto 16px 10px}.thumbstick{width:104px;height:104px}.stick-guides i{transform-origin:1.5px 43px}.pass-control{grid-template-columns:44px 72px;grid-template-rows:auto 72px auto;gap:4px 8px}.pitch-pass{width:72px;height:72px;min-width:72px;min-height:72px}.target-switch{width:44px;height:44px}.selected-target{font-size:8px;padding:4px 6px}.control-caption{font-size:8px}.receiver-caption{font-size:7px}.immersive{padding:max(7px,env(safe-area-inset-top)) max(10px,env(safe-area-inset-right)) max(8px,env(safe-area-inset-bottom)) max(10px,env(safe-area-inset-left));border-radius:0}.immersive :global(.scene-shell){position:relative}.immersive :global(.view-bar){position:absolute;right:8px;top:7px;z-index:4;padding:0 4px;background:#101818dc;border:1px solid #ffffff2b;border-radius:8px}.immersive :global(.scene-label){display:none}.immersive :global(.cameras button){font-size:10px;padding:6px 10px}.immersive :global(.surface){height:calc(100dvh - 98px);min-height:220px}.immersive :global(.pitch-hint){left:12px;top:12px;transform:none;font-size:9px;max-width:calc(100% - 280px)}.immersive .play-toolbar{padding-block:7px}.immersive .note{margin-top:7px}}
  @media(prefers-reduced-motion:reduce){.game *{scroll-behavior:auto}}
  @media(max-width:600px){
    .heading{align-items:flex-start}h2{font-size:23px;line-height:1.18}.objective{font-size:13px;line-height:1.5;margin:10px 0 16px}
    .learning-steps{gap:7px;margin-bottom:12px}.learning-steps li{gap:5px;font-size:11px;flex:1}.learning-steps li+li::before{display:none}.step-number{width:25px;height:25px;font-size:11px}
    .lesson-workspace{gap:18px}.coach-rail{gap:16px;padding-top:20px}.coach-guidance h3{font-size:26px}.coach-label{font-size:10px;margin-bottom:12px}.coach-intro{font-size:14px;margin-bottom:16px}
    .coach-observe{padding:16px 0}.feedback-card,.field-transfer{padding:16px}.feedback-heading h3{font-size:21px}
  }
  @media(orientation:landscape) and (max-height:600px){
    .learning-steps{margin:7px 0;gap:12px}.learning-steps li{font-size:10px}.step-number{width:22px;height:22px;font-size:10px}.learning-steps li+li::before{width:24px}
    .lesson-workspace{gap:16px}.coach-rail{padding-top:16px}.coach-guidance h3{font-size:23px}
    .immersive .learning-steps{display:none}
  }
</style>
