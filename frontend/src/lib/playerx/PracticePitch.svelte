<script lang="ts">
  import {updateNotices,readNotices,type PracticeNotice} from './practice-notices.ts';
  import {onMount} from 'svelte';
  import PracticeRadar from './PracticeRadar.svelte';
  import {faceGoal,radarHit} from '../mobile/football-iq-practice-view.ts';
  import MobileFootballIqScene from '../mobile/components/MobileFootballIqScene.svelte';
  import {practiceScenario,PRACTICE_STEP_MS as step,type PracticeGait} from '../mobile/football-iq-practice.ts';
  import {sampleFilm,type FilmFrame} from '../mobile/football-iq-film.ts';
  import {createFootballPlayback} from '../mobile/football-iq-playback.ts';
  import {eventNames,momentsOf,practiceDemonstration} from '../mobile/football-iq-rehearsal.ts';
  import {createPracticeTake,decisionPoint,type PracticeTake} from '../mobile/football-iq-take.ts';
  import {directReplay,adjacentSample,contactWindow} from '../mobile/football-iq-director.ts';
  import {footballControlDirection,footballKeyboardVector,footballMovementKey} from '../mobile/football-iq-controls.ts';
  import {bindField,type FieldFeedback} from '../mobile/football-iq-direct-input.ts';
  import {tapCommand,approach,defaults,readTuning,saveTuning,travelOptions,holdOptions,holdTime,
    type FieldTuning,type FieldCommand,type FieldDrive} from '../mobile/football-iq-gesture.ts';
  import type {FootballCamera,FootballViewBasis} from '../mobile/football-iq-scene-types.ts';
  import {readFootballGraphicsQuality,saveFootballGraphicsQuality,type FootballGraphicsQuality} from '../football/graphics-quality.ts';
  import type {Point} from '../mobile/football-iq-engine.ts';

  let {standalone=false,onExit}:{standalone?:boolean;onExit?:()=>void}=$props();
  const scenario=practiceScenario();
  const team=scenario.actors.filter(a=>a.attacker).map(a=>a.id);
  const gaits:Record<PracticeGait,string>={walk:'Βάδισμα',jog:'Χαλαρό τρέξιμο',run:'Τρέξιμο',sprint:'Σπριντ'};
  const cameras:Record<FootballCamera,string>={broadcast:'Τηλεοπτική',tactical:'Τακτική',follow:'Πίσω από παίκτη',
    touchline:'Κοντινή',goal:'Πίσω από την εστία',player:'Πρώτο πρόσωπο'};
  let live=createPracticeTake(scenario),recording=live;
  let current=$state.raw(live.current);
  let image=$state.raw(live.frames[0]);
  let tuning=$state<FieldTuning>({...defaults}),temporary=$state(false);
  let inbox=$state.raw<PracticeNotice[]>([]);
  let momentOrigin=$state(0);
  const unread=$derived(inbox.filter(n=>!n.read).length);
  let original=$state.raw<{
    inbox:PracticeNotice[];
    run:PracticeTake;recording:PracticeTake;decision:number;at:number;isolate:number|null;
    showcase:boolean;rate:number;repeat:boolean;manual:boolean;camera:FootballCamera;zoom:number;
    lastAction:string;lastActionTime:number;
  }|null>(null);
  let view=$state<'ready'|'live'|'paused'|'over'|'replay'>('ready');
  let panel=$state<'help'|'actions'|'notices'|null>(null),large=$state(false),fallback=$state(false);
  let field=$state<MobileFootballIqScene>(),container=$state<HTMLElement>();
  let controller:ReturnType<typeof bindField>|undefined;
  let feedback=$state.raw<FieldFeedback|null>(null);
  let basis=$state.raw<FootballViewBasis>({right:{x:1,y:0},forward:{x:0,y:-1}});
  let showRadar=$state(true),looked=$state(false);
  let heading:FieldDrive|null=null,landing:Point|null=null,buffered:FieldDrive|null=null;
  let pending:FieldCommand|undefined,raf=0,from=0,debt=0,reviewTimer=0,coastUntil=0;
  let scrub:{id:number;x:number;at:number;width:number}|null=null;
  let lastAction=$state(''),lastActionTime=-Infinity;
  let camera=$state<FootballCamera>('broadcast'),zoom=$state(1);
  let chosen=$state(11),power=$state(65),aim=$state(0),pace=$state<PracticeGait>('jog'),close=$state(false);
  let autoReview=$state(true),autoPace=$state(true),quality=$state<FootballGraphicsQuality>('auto');
  const controlling=$derived(current.practice.controlled);
  const owns=$derived(controlling===current.carrier);
  const free=$derived(view==='ready'||view==='live');
  const targets=$derived(team.filter(id=>id!==controlling));
  const target=$derived(targets.includes(chosen)?chosen:targets[0]);
  const notice=$derived(view==='over'||current.tick*step-lastActionTime<820?lastAction:'');
  let tape=$state.raw<FilmFrame[]>([]),showcase=$state(false),rolling=$state(false);
  let at=$state(0),rate=$state(0),repeat=$state(false),manual=$state(false),reduced=$state(false);
  let isolate=$state<number|null>(null);
  const decision=$derived(view==='replay'&&!original?decisionPoint(tape,at,isolate):null);
  const started=$derived(current.tick*step>(original?.decision??0));
  const events=$derived(momentsOf(tape));
  const first=$derived(tape[0]?.at??0),end=$derived(tape.at(-1)?.at??0);
  const segment=$derived(isolate===null?{from:first,to:end}:contactWindow(isolate,first,end));
  const time=(ms:number)=>(Math.max(0,ms)/1000).toFixed(2).replace('.',',')+'″';
  const director=$derived(directReplay(events,at));
  const automatic=$derived(view==='replay'&&!manual&&!reduced&&!fallback);
  const lens=$derived(automatic?'auto':camera==='broadcast'&&zoom>1?'broadcast-'+zoom:camera);
  const cut=$derived<FootballCamera|null>(automatic?director.camera:null);
  const playback=createFootballPlayback(ms=>{at=ms;image=sampleFilm(tape,ms);},()=>rolling=false);
  const guiding=$derived(feedback?.drive);
  const hint=$derived(view==='paused'?'Η φάση είναι σε παύση.':view==='over'?lastAction:
    current.carrier===null?current.practice.target?'Σύρε προς την κατεύθυνση της πρώτης επαφής.':'Σουτ':
    !owns?'Κινήσου στον χώρο. Πάτησε τον κάτοχο για να ζητήσεις πάσα.':
    guiding?guiding.direction?gaits[autoPace?guiding.gait:pace]+(guiding.close||close?' · Κλειστή ντρίμπλα':''):'Σταμάτημα':
    camera==='player'&&!fallback?'Σύρε αριστερά ή δεξιά για να κοιτάξεις γύρω σου. Σύρε προς τα πάνω για να προχωρήσεις.':
    'Σύρε παίκτη για κίνηση. Πάτησε συμπαίκτη για πάσα ή κράτησε για σέντρα.');
  const actionText=$derived(feedback?.preview?.action==='cross'?'Σέντρα':feedback?.preview?.action==='pass'?'Πάσα':
    feedback?.preview?.action==='shoot'?'Σουτ':feedback?.preview?.action==='call'?'Ζήτα πάσα':
    feedback?.preview?.action==='switch'?'Αλλαγή':null);

  const heldKeys=new Map<string,string>();
  function clearKeys(){heldKeys.clear();}
  function fieldDown(e:KeyboardEvent){
    if(!free||panel||feedback||e.target!==e.currentTarget||e.defaultPrevented||
      e.isComposing||e.ctrlKey||e.altKey||e.metaKey||e.shiftKey)return;
    const move=footballMovementKey(e),id=e.code||e.key;
    if(!move&&e.code!=='Space'&&e.key!==' ')return;
    if(e.repeat){
      if(heldKeys.has(id))e.preventDefault();
      return;
    }
    e.preventDefault();
    if(move){
      go(null);heldKeys.set(id,move);play();
    }else play({action:owns?'pass':'call',target});
  }
  function fieldUp(e:KeyboardEvent){heldKeys.delete(e.code||e.key);}
  function release(){
    clearKeys();
    controller?.clear();heading=buffered=null;landing=null;pending=undefined;feedback=null;coastUntil=0;scrub=null;
  }
  function stop(){
    cancelAnimationFrame(raf);clearTimeout(reviewTimer);raf=0;debt=0;release();
    playback.stop();rolling=false;
  }
  function pause(){stop();if(view==='live')view='paused';}
  function reset(){
    stop();field?.turnPractice(0,true);original=null;inbox=[];recording=live=createPracticeTake(scenario);
    current=live.current;image=live.frames[0];
    view='ready';tape=[];chosen=11;lastAction='';lastActionTime=-Infinity;
    at=0;panel=null;showcase=false;isolate=null;
  }
  function tune(next:FieldTuning){
    release();tuning=next;temporary=!saveTuning(next);
  }
  function takeOver(){
    const point=original?.decision??decision;
    if(point===null)return;
    const branch=(original?.recording??recording).fork(point);
    if(!branch)return;
    stop();
    // Only one alternate run is retained. The source stays frozen even
    // when the learner watches the new run or retries the same touch.
    original??={inbox,run:live,recording,decision:point,at,isolate,showcase,rate,repeat,manual,camera,zoom,lastAction,lastActionTime};
    inbox=[];recording=live=branch;current=branch.current;image=branch.frames[0];
    tape=[];view='ready';panel=null;isolate=null;showcase=false;repeat=false;at=0;
    lastAction='';lastActionTime=-Infinity;
  }
  function returnOriginal(){
    if(!original)return;
    stop();
    const saved=original;original=null;
    inbox=saved.inbox;live=saved.run;current=live.current;recording=saved.recording;
    tape=recording.frames.slice();panel=null;view='replay';
    ({showcase,rate,repeat,manual,camera,zoom,isolate,lastAction,lastActionTime}=saved);
    seek(saved.at);
  }
  function direction(){
    if(heldKeys.size){
      const vector=footballKeyboardVector([...heldKeys.values()]);
      return {direction:footballControlDirection(vector,basis),gait:pace,close};
    }
    if(landing){
      const p=current.actors.find(a=>a.id===controlling)!.position;
      const v={x:landing.x-p.x,y:landing.y-p.y},gap=Math.hypot(v.x,v.y);
      if(gap>31)return {direction:v,...approach(gap)};
      landing=null;
    }
    if(coastUntil&&current.tick>=coastUntil){coastUntil=0;heading=null;}
    if(camera==='player'&&heading&&!coastUntil)return controller?.heldDrive(basis)??heading;
    return heading??buffered;
  }
  function stepOnce(){
    const moving=direction(),cmd=pending;pending=undefined;
    current=live.advance({move:moving?.direction??undefined,action:cmd?.action,
      gait:autoPace?moving?.gait??pace:pace,close:close||!!moving?.close,target:cmd?.target,
      power:cmd?.power??power/100,aim:{x:scenario.width,y:cmd?.aim??scenario.height/2+aim}});
    const fresh=live.frames.at(-1)!;
    inbox=updateNotices(inbox,live.frames[0].at,fresh.at,current.practice.event);
    if(current.practice.event){
      lastAction=eventNames[current.practice.event];lastActionTime=fresh.at;
      if(current.carrier!==null)buffered=null;
    }
    if(current.finished){
      image=fresh;view='over';stop();
      if(autoReview&&!reduced)reviewTimer=window.setTimeout(()=>{if(view==='over')review(false,true);},780);
    }
  }
  function loop(now:number){
    if(view!=='live')return;
    if(document.visibilityState==='hidden'){pause();return;}
    debt+=Math.min(150,Math.max(0,now-from));from=now;
    while(debt>=step&&view==='live'){debt-=step;stepOnce();}
    if(view!=='live')return;
    image=sampleFilm(live.frames,(current.tick-1)*step+debt);
    raf=requestAnimationFrame(loop);
  }
  function play(cmd?:FieldCommand){
    if(!free&&view!=='paused')return;
    if(cmd){
      if(current.carrier===null||pending)return;
      pending=cmd;coastUntil=0;landing=null;buffered=null;heading=null;
    }
    if(view==='live')return;
    view='live';from=performance.now();debt=0;
    raf=requestAnimationFrame(loop);
  }
  function go(point:Point|null){coastUntil=0;landing=point;heading=buffered=null;if(point)play();}
  function turn(angle:number,absolute=false){
    field?.turnPractice(angle,absolute);
    looked=true;
  }
  function faceAttack(){
    if(camera!=='player'||!free||panel)return;
    const actor=image.frame.actors.find(a=>a.id===controlling);
    if(actor){release();turn(faceGoal(actor.position,scenario),true);}
  }
  function mapKey(key:string){
    if(!free||panel)return;
    const hit=radarHit(key,.5,{top:0,height:1},scenario);
    const cmd=hit&&tapCommand(hit,0,controlling,current.carrier,team);
    if(cmd){release();play(cmd);}
  }
  function gestures(node:HTMLElement){
    const instance=bindField(node,{team,
      read:()=>({controlled:controlling,carrier:current.carrier,camera:fallback?'tactical':camera,basis,enabled:free&&!panel,tuning}),
      hit:(x,y)=>field?.practiceHit(x,y)??null,turn,
      radarHit:(button,y)=>radarHit(button.dataset.radarTarget??'',y,button.getBoundingClientRect(),scenario),
      move:(drive,keep,impulse)=>{
        // Keep a very short flick for the next few simulation ticks even
        // when down/move/up all arrived between two rendered frames.
        coastUntil=0;
        if(!keep&&impulse&&heading?.direction&&current.carrier!==null){
          coastUntil=current.tick+Math.round(2+heading.amount*4);return;
        }
        buffered=keep&&heading?.direction&&current.practice.target!==null?heading:null;
        heading=drive;landing=null;
        if(drive?.direction)play();
      },
      pass:cmd=>{clearKeys();play(cmd);},go,
      cancelSwitch:cmd=>{if(pending===cmd)pending=undefined;},
      feedback:value=>{if(value&&(camera!=='player'||value.drive))clearKeys();feedback=value;}
    });
    controller=instance;
    function start(e:PointerEvent){
      if(view!=='replay'||!e.isPrimary||e.button!==0||panel)return;
      if(!automatic&&!fallback&&['follow','touchline','player'].includes(camera))return;
      if(!(e.target instanceof Element)||!e.target.closest('canvas,.fallback-pitch'))return;
      try{node.setPointerCapture(e.pointerId);}catch{return;}
      e.preventDefault();e.stopPropagation();
      scrub={id:e.pointerId,x:e.clientX,at,width:Math.max(1,node.clientWidth)};
      seek(at);
    }
    function drag(e:PointerEvent){
      if(!scrub||e.pointerId!==scrub.id)return;
      const duration=Math.min(6000,end-first);
      seek(scrub.at+(e.clientX-scrub.x)*duration/scrub.width);
    }
    function finish(e:PointerEvent){if(scrub?.id===e.pointerId)scrub=null;}
    node.addEventListener('pointerdown',start,true);
    node.addEventListener('pointermove',drag,true);
    node.addEventListener('lostpointercapture',finish);
    return {destroy(){
      node.removeEventListener('pointerdown',start,true);
      node.removeEventListener('pointermove',drag,true);
      node.removeEventListener('lostpointercapture',finish);
      instance.destroy();controller=undefined;
    }};
  }
  function review(example=false,finish=false,focus?:number){
    stop();showcase=example;manual=false;isolate=null;repeat=false;
    recording=example?practiceDemonstration():live;
    tape=recording.frames.slice();
    if(tape.length<2){returnLive();return;}
    view='replay';rate=reduced?.5:0;at=finish?Math.max(first,end-4700):first;panel=null;
    if(focus===undefined)runFilm();else selectEvent(focus);
  }
  function focusNotice(ms:number){
    if(showcase||!inbox.some(n=>n.at===ms))return;
    inbox=readNotices(inbox,ms);
    review(false,false,ms);
  }
  function runFilm(){
    if(rolling){playback.stop();rolling=false;return;}
    if(at>=segment.to||at<segment.from)at=segment.from;
    rolling=true;
    playback.play(at,segment.to,ms=>rate||directReplay(events,ms).speed,()=>repeat,segment.from);
  }
  function seek(ms:number){
    playback.stop();rolling=false;at=Math.max(first,Math.min(end,ms));image=sampleFilm(tape,at);
    if(at<segment.from||at>segment.to){isolate=null;repeat=false;}
  }
  function selectEvent(ms:number|null){
    playback.stop();rolling=false;isolate=ms;repeat=ms!==null;
    seek(ms??first);
  }
  function returnLive(){
    stop();image=live.frames.at(-1)!;tape=[];showcase=false;panel=null;
    view=current.finished?'over':started?'paused':'ready';
  }
  function showPanel(next:'help'|'actions'|'notices'){
    if(panel===next){panel=null;return;}
    pause();
    if(next==='notices')momentOrigin=live.frames[0].at;
    panel=next;
  }
  function setCamera(id:string){
    release();manual=id!=='auto';
    if(!manual)return;
    const [mode,factor]=id.split('-');
    camera=mode as FootballCamera;
    zoom=factor==='1.5'?1.5:factor==='1.25'?1.25:1;
  }
  function toggleLarge(){
    release();panel=null;large=!large;
  }
  function keydown(e:KeyboardEvent){
    if(e.key!=='Escape'||e.defaultPrevented||!container)return;
    if(e.target!==document.body&&!container.contains(e.target as Node))return;
    if(panel)panel=null;
    else if(large)toggleLarge();
    else if(view==='replay')returnLive();
    else if(view==='live')pause();
    else onExit?.();
  }
  onMount(()=>{
    if(onExit)container?.focus({preventScroll:true});
    quality=readFootballGraphicsQuality();tuning=readTuning();
    const motion=window.matchMedia('(prefers-reduced-motion: reduce)');
    const update=()=>{reduced=motion.matches;if(reduced){autoReview=false;clearTimeout(reviewTimer);if(!rate)rate=.5;}};
    update();
    const hide=()=>{if(document.visibilityState==='hidden')pause();};
    motion.addEventListener('change',update);
    document.addEventListener('visibilitychange',hide);
    return()=>{stop();motion.removeEventListener('change',update);document.removeEventListener('visibilitychange',hide);};
  });
</script>

<svelte:window onkeydown={keydown} onblur={pause} onpagehide={pause} onresize={release}/>
<section bind:this={container} tabindex="-1" aria-label="Ελεύθερο παιχνίδι" class="practice" class:large data-testid="practice-pitch" data-mode={view}>
  <header>
    {#if onExit}
      <button class="leave" aria-label="Επιστροφή στη σχολή" title="Επιστροφή στη σχολή" onclick={onExit}>
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg>
        <span>Σχολή</span>
      </button>
    {/if}
    <div class="identity">
      {#if standalone}<img src="/playerx/wordmark.webp" width="118" height="58" alt="PlayerX"/>{/if}
      <h2>{view==='replay'?showcase?'Παράδειγμα':'Επανάληψη':'Ελεύθερο παιχνίδι'}</h2>
    </div>
    {#if original}
      <button class="branch" onclick={returnOriginal} title="Επιστροφή στην αρχική επανάληψη" aria-label="Αρχική φάση">Αρχική<span>φάση</span></button>
    {:else if view==='replay'}
      <button class="branch accent" disabled={decision===null} onclick={takeOver}
        title={decision===null?'Η αρχή της ενέργειας δεν είναι στην επανάληψη':'Πάρε τον έλεγχο πριν από την επαφή'} aria-label="Παίξε από εδώ">Παίξε<span>από εδώ</span></button>
    {/if}
    <div class="tools">
      {#if fallback}<span class="reduced">Τακτική</span>{:else}
        <label class="camera">
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><rect x="2" y="6" width="13" height="12" rx="3"/><path d="m15 10 6-3v10l-6-3z"/></svg>
          <select aria-label="Κάμερα" value={lens} onchange={e=>setCamera(e.currentTarget.value)}>
            {#if view==='replay'&&!reduced}<option value="auto">Αυτόματη</option>{/if}
            {#each Object.entries(cameras) as [id,name]}
              <option value={id}>{name}</option>
              {#if id==='broadcast'}
                <option value="broadcast-1.25">Κοντά · 1,25×</option>
                <option value="broadcast-1.5">Κοντά · 1,5×</option>
              {/if}
            {/each}
          </select>
        </label>
      {/if}
      {#if !showcase&&inbox.length}
        <button class="bell" onclick={()=>showPanel('notices')} aria-expanded={panel==='notices'}
          aria-label={'Στιγμές προπόνησης · '+unread+(unread===1?' νέα':' νέες')} title="Στιγμές προπόνησης">
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true">
            <path d="M5 10a7 7 0 0 1 14 0v4l2 3H3l2-3zM10 20a2 2 0 0 0 4 0"/>
          </svg>
          {#if unread}<b>{unread}</b>{/if}
        </button>
      {/if}
      <button onclick={()=>showPanel('help')} aria-expanded={panel==='help'} aria-label="Οδηγίες χειρισμού" title="Οδηγίες χειρισμού">?</button>
      <button aria-pressed={large} aria-label={large?'Έξοδος από μεγάλη προβολή':'Μεγάλη προβολή'} title="Μεγάλη προβολή" onclick={toggleLarge}>
        <svg width="19" height="19" fill="none" stroke="currentColor" stroke-width="2" viewBox="0 0 24 24" aria-hidden="true"><path d={large?'M9 3v6H3m12-6v6h6M3 15h6v6m6 0v-6h6':'M9 3H3v6m12-6h6v6M3 15v6h6m12-6v6h-6'}/></svg>
      </button>
    </div>
  </header>
  <div class="field" use:gestures>
    <MobileFootballIqScene bind:this={field} {scenario} frame={image.frame} film={image} {cut} practiceCamera={camera} practiceZoom={automatic?1:zoom} practiceQuality={quality}
      onKeyDown={fieldDown} onKeyUp={fieldUp} onFocusLeave={clearKeys}
      interactive={free&&!panel} selectedTarget={free?feedback?.target??(panel==='actions'?target:null):null}
      reviewMode={view==='replay'} onPick={p=>{if(p.kind==='ground'&&free&&!panel)go(p.point);}}
      onFallback={()=>{release();fallback=true;}} onCameraChange={release} onViewBasis={v=>basis=v}>
      {#snippet controls()}
        <div class="hud" aria-hidden="true">
          <span><b>#{image.controlled}</b> {view==='replay'?time(at-first):time(current.tick*step-(original?.decision??0))}</span>
          {#if view==='replay'}<span><b>{(rate||director.speed).toFixed(2)}×</b> {director.label}</span>
          {:else if actionText}
            <span class="charge">{actionText} <b>{feedback?.preview?.power?Math.round(feedback.preview.power*100)+'%':''}</b>
              {#if feedback?.hold!==undefined}<i style:width={feedback.hold*100+'%'}></i>{/if}
            </span>
          {:else if original&&!started}<span>{current.carrier===null?'Κατεύθυνε την υποδοχή':'Σειρά σου'}</span>
          {:else if guiding?.direction}<span>{gaits[autoPace?guiding.gait:pace]}</span>
          {:else if camera==='player'&&!fallback&&view==='ready'}<span>{looked?'↑ Προχώρα':'↔ Κοίτα γύρω σου'}</span>
          {:else if notice}<span>{notice}</span>
          {:else if !owns&&current.carrier!==null}<span>Χωρίς μπάλα</span>{/if}
        </div>
        {#if showRadar&&!panel&&!fallback&&(cut??camera)!=='tactical'}
          <PracticeRadar {image} {scenario} {team} {basis} camera={cut??camera} {large} replay={view==='replay'}
            live={free} active={free&&current.carrier!==null&&current.carrier===image.frame.carrier&&controlling===image.controlled}
            target={feedback?.target} shot={feedback?.preview?.action==='shoot'} onAction={mapKey} onFace={faceAttack}/>
        {/if}
        {#if feedback?.drive}
          {@const dx=feedback.end.x-feedback.start.x}
          {@const dy=feedback.end.y-feedback.start.y}
          <div class="gesture" aria-hidden="true" style:left={feedback.start.x+'px'} style:top={feedback.start.y+'px'}>
            <div style:width={Math.hypot(dx,dy)+'px'} style:transform={'rotate('+Math.atan2(dy,dx)+'rad)'}></div>
          </div>
        {/if}
        {#if view==='over'||view==='paused'}
          <div class="result"><strong>{view==='over'?lastAction:'Παύση'}</strong>
            <button class="accent" onclick={()=>{panel=null;if(view==='over')review();else play();}}>{view==='over'?'Δες τη φάση':'Συνέχεια'}</button>
          </div>
        {/if}
      {/snippet}
    </MobileFootballIqScene>
    {#if panel}
      <article>
        <div class="title"><h3>{panel==='help'?'Χειρισμός':panel==='notices'?'Στιγμές προπόνησης':'Επιλογές παιχνιδιού'}</h3>
          <button onclick={()=>panel=null} aria-label="Κλείσιμο">×</button></div>
        {#if panel==='notices'}
          <p>Πάτησε μια ενέργεια για να δεις τη στιγμή της επαφής στην επανάληψη.</p>
          <div class="moments">
            {#each inbox as item (item.at)}
              <button class:new={!item.read} onclick={()=>focusNotice(item.at)}>
                {item.label} <time>{time(item.at-momentOrigin)}</time>
              </button>
            {/each}
            {#if unread}<button onclick={()=>inbox=readNotices(inbox)}>Όλες αναγνωσμένες</button>{/if}
          </div>
        {:else if panel==='help'}
          <p>Χρησιμοποίησε το δάχτυλο ή το ποντίκι.</p>
          <dl>
            <dt>Πρώτο πρόσωπο</dt><dd>Σύρε αριστερά ή δεξιά για να κοιτάξεις γύρω σου. Σήκωσε το δάχτυλο και σύρε προς τα πάνω για να κινηθείς προς τα εκεί. Όταν τρέχεις, σύρε με δεύτερο δάχτυλο για να στρίψεις. Πάτησε τον πράσινο αριθμό σου στον χάρτη για να κοιτάξεις την εστία.</dd>
            <dt>Χάρτης γηπέδου</dt><dd>Οι κίτρινοι είναι συμπαίκτες, οι κόκκινοι αντίπαλοι. Η λευκή μπάλα δείχνει την κατοχή. Πάτησε κίτρινο αριθμό για πάσα ή κράτησέ τον για σέντρα. Στόχευσε στην πράσινη εστία δεξιά για σουτ.</dd>
            <dt>Κίνηση</dt><dd>Σύρε τον παίκτη με τον πράσινο κύκλο. Μικρή κίνηση για κοντρόλ, μεγαλύτερη για τρέξιμο ή σπριντ. Άλλαξε κατεύθυνση χωρίς να αφήσεις τον παίκτη.</dd>
            <dt>Πληκτρολόγιο</dt><dd>Επίλεξε το γήπεδο με Tab ή με κλικ. Κινήσου με τα βέλη ή τα W, A, S, D. Πάτησε Space για να δώσεις ή να ζητήσεις πάσα.</dd>
            <dt>Πάσα και σέντρα</dt><dd>Πάτησε συμπαίκτη για πάσα. Κράτησε μέχρι να γεμίσει η πράσινη γραμμή και άφησε για σέντρα. Με δεύτερο δάχτυλο μπορείς να πασάρεις ενώ τρέχεις.</dd>
            <dt>Πρώτη επαφή</dt><dd>Όσο ταξιδεύει η μπάλα, σύρε προς τον χώρο που θέλεις να την οδηγήσεις.</dd>
            <dt>Σουτ</dt><dd>Πάτησε στην αντίπαλη εστία εκεί που στοχεύεις. Κράτησε για περισσότερη δύναμη.</dd>
            <dt>Χωρίς μπάλα</dt><dd>Σύρε άλλον συμπαίκτη στον χώρο. Πάτησε τον κάτοχο της μπάλας για να ζητήσεις πάσα.</dd>
            <dt>Επανάληψη</dt><dd>Σύρε οριζόντια πάνω στο βίντεο ή στη γραμμή χρόνου. Επίλεξε μια επαφή για να την ξαναδείς σε βρόχο. Στην κοντινή προβολή σύρε το φόντο για αλλαγή γωνίας.</dd>
            <dt>Παίξε από εδώ</dt><dd>Διάλεξε μια στιγμή στην επανάληψη. Πάρε τον έλεγχο πριν από την επαφή και δοκίμασε άλλη επιλογή. Η «Αρχική φάση» σε επιστρέφει στο ίδιο καρέ.</dd>
          </dl>
        {:else}
          <label>Συμπαίκτης <select bind:value={chosen}>{#each targets as id}<option value={id}>#{id}</option>{/each}</select></label>
          <div class="row">
            <button disabled={current.carrier===null} onclick={()=>{panel=null;play({action:owns?'pass':'call',target});}}>{owns?'Πάσα':'Ζήτα πάσα'}</button>
            <button disabled={!owns} onclick={()=>{panel=null;play({action:'cross',target});}}>Σέντρα</button>
            <button disabled={current.carrier===null} onclick={()=>{panel=null;play({action:'switch',target});}}>Αλλαγή</button>
            <button class="accent" disabled={!owns} onclick={()=>{panel=null;play({action:'shoot'});}}>Σουτ</button>
          </div>
          <fieldset>
            <legend>Αφή και ποντίκι</legend>
            <label>Διαδρομή για σπριντ
              <select value={tuning.travel} onchange={e=>tune({...tuning,travel:e.currentTarget.value as FieldTuning['travel']})}>
                {#each Object.entries(travelOptions) as [id,label]}<option value={id}>{label}</option>{/each}
              </select>
            </label>
            <label>Κράτημα για σέντρα
              <select value={tuning.hold} onchange={e=>tune({...tuning,hold:e.currentTarget.value as FieldTuning['hold']})}>
                {#each Object.entries(holdOptions) as [id,label]}<option value={id}>{label}</option>{/each}
              </select>
            </label>
            <div class="tune-info">
              <small>{(holdTime(tuning.hold)/1000).toFixed(2).replace('.',',')}″ για σέντρα</small>
              <button onclick={()=>tune({...defaults})} disabled={tuning.travel==='normal'&&tuning.hold==='normal'}>Επαναφορά</button>
            </div>
            {#if temporary}<small role="status">Οι αλλαγές ισχύουν μόνο μέχρι να κλείσεις το παιχνίδι.</small>{/if}
          </fieldset>
          <label>Δύναμη {power}% <input type="range" min="0" max="100" step="5" bind:value={power}/></label>
          <label>Στόχος <input aria-label="Στόχος σουτ" type="range" min="-300" max="300" step="5" bind:value={aim}/></label>
          <label>Αυτόματος ρυθμός <input type="checkbox" bind:checked={autoPace}/></label>
          <label>Ρυθμός <select disabled={autoPace} bind:value={pace}>{#each Object.entries(gaits) as [id,label]}<option value={id}>{label}</option>{/each}</select></label>
          <label>Κλειστό κοντρόλ <input type="checkbox" bind:checked={close}/></label>
          <label>Αυτόματη επανάληψη <input type="checkbox" bind:checked={autoReview} disabled={reduced}/></label>
          {#if !fallback}
            <label>Χάρτης γηπέδου <input type="checkbox" bind:checked={showRadar}/></label>
            <label>Γραφικά <select bind:value={quality} onchange={e=>saveFootballGraphicsQuality(e.currentTarget.value as FootballGraphicsQuality)}>
              <option value="auto">Αυτόματα</option><option value="economy">Οικονομία</option><option value="high">HD</option>
            </select></label>
          {/if}
          <p>Η επανάληψη κρατά τα τελευταία 24 δευτερόλεπτα. Η νέα φάση σβήνει την προηγούμενη.</p>
        {/if}
      </article>
    {/if}
  </div>
  {#if view==='replay'}
    <div class="review">
      <div class="track">
        <time>{time(at-first)}</time><div class="scrub">
          {#each events as event}<i style:left={100*(event.at-first)/(end-first||1)+'%'}></i>{/each}
          <input type="range" min={first} max={end} step="1" value={at} aria-label="Χρόνος φάσης" oninput={e=>seek(+e.currentTarget.value)}/>
        </div><time>{time(end-first)}</time>
      </div>
      <div class="transport">
        <button onclick={returnLive}>Πίσω</button>
        <button onclick={()=>seek(adjacentSample(at,first,end,step,-1))} disabled={at<=first} aria-label="Προηγούμενο καρέ">−1</button>
        <button class="accent play-film" aria-label={rolling?'Παύση':'Προβολή'} onclick={runFilm}>
          <svg width="18" height="18" viewBox="0 0 20 20" fill="currentColor" aria-hidden="true"><path d={rolling?'M4 3h4v14H4zm8 0h4v14h-4z':'M4 2v16l13-8Z'}/></svg>
          <span>{rolling?'Παύση':'Προβολή'}</span>
        </button>
        <button onclick={()=>seek(adjacentSample(at,first,end,step,1))} disabled={at>=end} aria-label="Επόμενο καρέ">+1</button>
        <button aria-label="Βρόχος" title="Βρόχος" aria-pressed={repeat} onclick={()=>repeat=!repeat}>
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><path d="M4 10V8a3 3 0 013-3h12l-3-3m3 3-3 3m4 6v2a3 3 0 01-3 3H5l3 3m-3-3 3-3"/></svg>
        </button>
        <select aria-label="Ταχύτητα επανάληψης" bind:value={rate}>
          {#each [0,.125,.25,.5,1] as speed}<option value={speed}>{speed?speed+'×':'Αυτόματη'}</option>{/each}
        </select>
      </div>
      <div class="events" role="group" aria-label="Στιγμές της φάσης">
        <button aria-pressed={isolate===null} onclick={()=>selectEvent(null)}>Όλη η φάση</button>
        {#each events as event}
          <button onclick={()=>selectEvent(event.at)} aria-pressed={isolate===event.at}>{event.label} <time>{time(event.at-first)}</time></button>
        {/each}
      </div>
    </div>
  {:else}
    <footer>
      <div class="row">
        {#if view!=='over'}
          <button class="accent" onclick={()=>{panel=null;if(view==='live')pause();else play();}}>{view==='live'?'Παύση':view==='paused'?'Συνέχεια':'Έναρξη'}</button>
          <button aria-expanded={panel==='actions'} aria-label="Επιλογές παιχνιδιού" title="Επιλογές παιχνιδιού" onclick={()=>showPanel('actions')}>
            <svg width="21" height="21" viewBox="0 0 24 24" stroke="currentColor" stroke-width="1.8" fill="none" aria-hidden="true"><path d="M3 7h3m5 0h10M3 17h10m5 0h3"/><circle cx="8.5" cy="7" r="2.5"/><circle cx="15.5" cy="17" r="2.5"/></svg>
          </button>
        {/if}
      </div>
      <p role="status">{hint}</p>
      <div class="row">
        {#if original&&!started}
          <button onclick={reset}>Νέα φάση</button>
        {:else if started||view==='over'}
          {#if original}<button onclick={takeOver}>Ξανά</button>
          {:else}<button onclick={reset}>Νέα φάση</button>{/if}
          <button class:accent={view==='over'} onclick={()=>review()}>Επανάληψη</button>
        {:else}
          <button class="demo" onclick={()=>review(true)}>
            <svg width="17" height="17" viewBox="0 0 20 20" fill="currentColor" aria-hidden="true"><path d="M5 2 17 10 5 18Z"/></svg>Δες παράδειγμα
          </button>
        {/if}
      </div>
    </footer>
  {/if}
</section>
<style>
  /* The pitch owns the viewport. Only real, measured controls reserve space. */
  .practice{
    position:fixed;inset:0;z-index:1000;isolation:isolate;
    display:grid;grid-template-columns:minmax(0,1fr);grid-template-rows:auto minmax(0,1fr) auto;
    height:100vh;height:100dvh;max-width:2100px;margin:0 auto;
    min-width:0;overflow:hidden;overscroll-behavior:contain;container-type:inline-size;
    color:var(--lf-text);background:var(--lf-bg);font:500 1rem/1.35 var(--lf-body);
    box-sizing:border-box;outline:none;
    --gutter:clamp(10px,2.1vw,32px);
    padding:env(safe-area-inset-top) max(var(--gutter),env(safe-area-inset-right)) env(safe-area-inset-bottom) max(var(--gutter),env(safe-area-inset-left));
  }
  .practice :where(*,button,select){box-sizing:border-box}
  header,.field,footer,.review{grid-column:1;min-width:0}
  header{grid-row:1}footer,.review{grid-row:3}
  .field{grid-row:2;min-height:0;position:relative;isolation:isolate}
  .field :global(.scene-shell.practice){height:100%;min-height:0;border:1px solid #ffffff20;border-radius:15px;box-sizing:border-box}
  .field :global(.scene-shell.practice .surface){height:100%;min-height:0;user-select:none;-webkit-touch-callout:none}
  .leave+.identity{margin-right:auto}
  .leave,.tools{flex-shrink:0}
  .tools{margin-left:auto}
  .play-film svg{display:none}
  header,.tools,.camera,.identity,.row,footer,.transport,.events,.track,.hud,.title,label{display:flex;align-items:center;gap:8px}
  header,footer,.hud,.track,.title,label{justify-content:space-between}
  header{min-height:70px;gap:12px;padding:4px 0}
  .identity{gap:20px;min-width:0}
  img{object-fit:contain;display:block}
  h2,h3,p,dl,dd{margin:0}
  h2{font-size:clamp(1.05rem,1.7vw,1.32rem);font-weight:700;line-height:1.15;letter-spacing:-.025em}
  img+h2{border-left:1px solid var(--lf-line);padding:4px 0 4px 20px}
  h3{font-size:1.18rem}
  button,select,.camera{color:inherit;border:1px solid var(--lf-line);border-radius:11px;background:var(--lf-surface);min-height:44px;min-width:44px;cursor:pointer;font:700 .94rem var(--lf-body);padding:9px 14px;touch-action:manipulation;user-select:none;transition:background .12s}
  select{appearance:none;padding-right:30px;background-image:url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='8' viewBox='0 0 12 8'%3E%3Cpath d='m1 1 5 5 5-5' fill='none' stroke='white' stroke-width='1.7'/%3E%3C/svg%3E");background-position:right 10px center;background-repeat:no-repeat}
  button{display:inline-flex;align-items:center;justify-content:center;gap:7px;white-space:nowrap}
  .tools button,button:has(>svg:only-child):not(.demo){padding:8px}
  .tools button{font-size:1.15rem}
  .bell{position:relative}
  .bell b{position:absolute;top:-3px;right:-3px;background:var(--lf-accent);color:var(--lf-on-accent);border-radius:1rem;font-size:.75rem;min-width:18px;line-height:18px}
  .moments{display:grid;gap:6px}
  .moments button{justify-content:space-between}
  .moments .new{color:var(--lf-accent);border-color:var(--lf-brand-edge)}
  .camera{padding:0 0 0 12px;gap:4px}
  .camera select{max-width:157px;min-height:42px;border:0;padding-left:4px}
  button:hover:not(:disabled),button:focus-visible,input:focus-visible,select:focus-visible{outline:2px solid var(--lf-accent);outline-offset:1px}
  button:disabled{opacity:.42;cursor:default}
  button[aria-pressed=true],button[aria-expanded=true]{background:var(--lf-accent-wash);color:var(--lf-accent-bright);border-color:var(--lf-brand-edge)}
  button.accent{background:var(--lf-accent);color:var(--lf-on-accent);border-color:transparent;padding-inline:21px}
  .demo svg,.hud b{color:var(--lf-accent)}
  article{position:absolute;inset:8px 8px auto auto;z-index:4;display:grid;gap:13px;width:min(410px,calc(100% - 16px));max-height:calc(100% - 16px);overflow:auto;overscroll-behavior:contain;background:#0a0c0af7;border:1px solid var(--lf-line);padding:16px;border-radius:14px;box-shadow:0 10px 24px #0004}
  .title button{font-size:1.5rem;line-height:1}
  article .row{flex-wrap:wrap}
  .branch{margin-left:auto}
  .identity:has(+.branch) img+h2{display:none}
  .charge{position:relative;overflow:hidden}
  .charge i{display:block;position:absolute;inset:auto auto 0 0;height:4px;background:var(--lf-accent)}
  fieldset{margin:0;min-width:0;display:grid;gap:8px;border:1px solid var(--lf-line);border-radius:11px;padding:12px}
  legend{padding-inline:6px;color:var(--lf-accent-bright);font-weight:700}
  .tune-info{display:flex;align-items:center;justify-content:space-between;gap:4px;flex-wrap:wrap}
  fieldset small{font-size:.875rem;color:var(--lf-muted)}
  fieldset select{min-width:0;max-width:52%;padding-right:25px}
  dt{font-weight:700;color:var(--lf-accent-bright);margin-bottom:3px}
  dd{margin-bottom:14px}
  dd,article p,footer p{color:#d8dbd8}
  .field :global(.scene-shell.practice .surface canvas){cursor:grab!important}
  .field :global(.scene-shell.practice .surface canvas:active){cursor:grabbing!important}
  .hud{position:absolute;inset:14px 14px auto;pointer-events:none;color:white;font-size:1rem;font-weight:700;font-variant-numeric:tabular-nums}
  .hud span{background:#050805eb;padding:8px 13px;border-radius:9px}
  .hud b{margin-right:5px}
  .result{position:absolute;bottom:15px;left:50%;transform:translateX(-50%);background:#040605ee;padding:10px 12px 10px 18px;display:flex;gap:18px;align-items:center;border-radius:12px;white-space:nowrap;font-size:1.2rem}
  .gesture{position:absolute;pointer-events:none;width:32px;height:32px;border:2px solid #fff9;border-radius:50%;background:#0004;transform:translate(-50%,-50%)}
  .gesture div{position:absolute;top:calc(50% - 2px);left:50%;transform-origin:0 50%;height:4px;background:linear-gradient(90deg,#ffffff8a,var(--lf-accent));border-radius:4px;box-shadow:0 1px 5px #0008}
  .gesture div:after{content:'';position:absolute;right:-7px;top:-5px;width:11px;height:11px;background:var(--lf-accent);border:2px solid #0008;border-radius:50%}
  footer{min-height:80px;padding:10px 0;gap:20px}
  footer p{font-size:1rem;text-align:center;line-height:1.35;text-wrap:pretty}
  .review{display:grid;grid-template-columns:minmax(0,1fr);gap:6px;padding:3px 0 9px}
  .track{gap:14px}.scrub{flex:1;position:relative;display:grid;align-items:center}
  time{font-size:.875rem;letter-spacing:.015em;font-variant-numeric:tabular-nums}
  input{min-height:38px;accent-color:var(--lf-accent);cursor:pointer}
  .scrub i{position:absolute;top:2px;width:2px;height:7px;background:var(--lf-accent);pointer-events:none}
  .scrub input{width:100%;margin:0;touch-action:none}
  input[type=checkbox]{width:22px}
  .transport,.events{justify-content:safe center}
  .transport{flex-wrap:wrap}
  .events{min-width:0;overflow-x:auto;overscroll-behavior-x:contain;padding:3px;scrollbar-width:thin}
  .events button{flex:0 0 auto;background:transparent;border-color:transparent;gap:9px}
  .events button[aria-pressed=true]{border-color:var(--lf-brand-edge);background:var(--lf-accent-wash)}
  .events time,.reduced{color:var(--lf-muted)}
  @container(max-width:850px){
    .identity h2,.leave span{display:none}
    .play-film span{display:none}
    .play-film svg{display:block}
    .transport button.play-film{padding:7px;min-width:44px}
  }
  @container(max-width:740px){
    .leave+.identity,.identity:has(+.branch){display:none}
    .tools,.row{gap:5px}
    .camera{padding:0;border:none;position:relative;justify-content:center}
    .camera select{position:absolute;inset:0;width:44px;opacity:0}
    .camera:focus-within{outline:2px solid var(--lf-accent)}
    .row button,.row button.accent,.branch,.branch.accent{font-size:.875rem;padding:8px}
    .hud{font-size:.9rem;inset:8px 8px auto}.hud span{padding:6px 9px}
    button,select{font-size:.875rem}
    fieldset label{display:grid;gap:4px;justify-content:stretch}
    fieldset select{max-width:none;width:100%}
    header{min-height:52px;padding:2px 6px}
    .identity img{width:96px;height:44px}
    footer{min-height:52px;padding:4px 6px}
    .review{padding:2px 6px 4px;gap:2px}
    /* Keep live directions available to readers without moving the pitch between touches. */
    footer p{position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%)}
    .field :global(.scene-shell.practice){border:0;border-radius:0}
    .transport{gap:3px}
    .transport button{padding-inline:6px}
    .transport select{max-width:90px;padding-inline:5px 18px;background-position:right 4px center}
    .track{gap:7px}.scrub{min-width:0}
  }
  @container(max-width:380px){
    header:has(.branch),footer{gap:4px}
    .branch span{display:none}
    footer .row button,footer .row button.accent{padding-inline:6px}
    .tools{gap:3px}
    header:has(.bell) .identity{display:none}
    .review{padding-inline:3px}
    .transport select{max-width:76px;font-size:.81rem}
  }
  @container(max-width:335px){
    .transport{gap:2px}
    .transport button,.transport button.play-film{min-width:40px;padding-inline:4px}
    .transport select{max-width:72px}
    .row{gap:3px}
    footer .row button,footer .row button.accent{padding-inline:5px}
    header,footer{padding-inline:3px}
  }
  @media(max-width:760px),(max-height:520px){.practice{--gutter:0px}}
  /* In landscape, paint the stand behind the top row and the near touchline
     behind the bottom row. Only the controls themselves intercept a touch. */
  @media(max-height:520px) and (orientation:landscape){
    .field{grid-row:1/4}
    .practice[data-mode=replay] .field{grid-row:1/3}
    .field :global(.scene-shell.practice){border:0;border-radius:0}
    header,footer{position:relative;z-index:2;pointer-events:none;min-height:49px;padding:2px 9px}
    header{background:linear-gradient(#000c,transparent)}
    footer{background:linear-gradient(transparent,#000b)}
    header button,.tools label,footer button{pointer-events:auto}
    .hud{inset:51px 9px auto;font-size:.81rem}
    .hud span{padding:4px 7px}
    .result{bottom:51px}
    article{inset:51px 6px auto auto;max-height:calc(100% - 104px)}
    .identity img{width:84px;height:44px}
    .identity h2,footer p{display:none}
    .review{gap:1px;padding:0 7px}
    .events{gap:4px}
    .events button{padding-inline:8px;gap:5px;font-size:.875rem}
    .events time{font-size:.8125rem}
    @container(min-width:620px){
      /* Put scrubbing and playback side by side to keep a full row for moments. */
      .review{grid-template-columns:minmax(0,1fr) auto;align-items:center;column-gap:12px}
      .track{gap:6px}
      .scrub{min-width:0}
      .events{grid-column:1/-1}
    }
  }
  .large{--gutter:0px;max-width:none}
  .practice.large .field{grid-row:1/4}
  .large .field :global(.scene-shell.practice){border:0;border-radius:0}
  .large header,.large footer,.large .review{position:relative;z-index:2;pointer-events:none;background:none;min-height:0;padding:7px}
  .large button,.large select{pointer-events:auto}
  .large header>:not(.tools),.large .tools>:not(:last-child),.large .row:last-child,.large footer p,
  .large .row button+button,.large .events,.large .track,.large .transport>:not(.play-film){display:none}
  .large .review{grid-template-columns:1fr}
  .large .hud{inset:10px 68px auto 10px}
  .large .result{bottom:61px}
</style>
