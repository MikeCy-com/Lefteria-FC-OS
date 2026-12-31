<script lang="ts">
  import {onMount,type Snippet} from 'svelte';
  import {loadSceneModules} from '../football-iq-venue-loader.ts';
  import {diagramHit,type PracticeHit} from '../football-iq-gesture.ts';
  import type {FilmFrame} from '../football-iq-film.ts';
  import type {PassingScenario,PassingFrame} from '../football-iq-engine.ts';
  import type {FootballCamera,FootballScene,FootballPick,FootballViewBasis} from '../football-iq-scene-types.ts';
  import {parseFootballGraphicsQuality,readFootballGraphicsQuality,saveFootballGraphicsQuality,type FootballGraphicsQuality} from '../../football/graphics-quality.ts';

  let {scenario,frame,film=null,practiceCamera,practiceZoom=1,practiceQuality,cut=null,onManualCamera=()=>{},paused=false,interactive=false,reviewMode=false,reviewFocus=null,selectedTarget=null,controls,
    onPick=()=>{},onFallback=()=>{},onKeyDown=()=>{},onKeyUp=()=>{},onFocusLeave=()=>{},
    onCameraChange=()=>{},onViewBasis=()=>{}}:{
    scenario:PassingScenario;frame:PassingFrame;practiceCamera?:FootballCamera;practiceZoom?:number;practiceQuality?:FootballGraphicsQuality;film?:FilmFrame|null;cut?:FootballCamera|null;onManualCamera?:()=>void;paused?:boolean;interactive?:boolean;reviewMode?:boolean;reviewFocus?:number|null;
    selectedTarget?:number|null;controls?:Snippet;
    onPick?:(pick:FootballPick)=>void;onFallback?:()=>void;onKeyDown?:(event:KeyboardEvent)=>void;
    onKeyUp?:(event:KeyboardEvent)=>void;onFocusLeave?:()=>void;onCameraChange?:()=>void;
    onViewBasis?:(basis:FootballViewBasis)=>void;
  }=$props();
  let canvas=$state<HTMLCanvasElement>();
  let scene:FootballScene|null=null;
  let renderState=$state<'loading'|'ready'|'fallback'>('loading');
  let camera=$state<FootballCamera>('broadcast');
  let software=$state(false);
  let graphicsQuality=$state<FootballGraphicsQuality>('auto');
  let alive=false;
  let fallbackGesture:{svg:SVGSVGElement;id:number;x:number;y:number;dragged:boolean}|null=null;
  const cameraChoices:{id:FootballCamera;label:string;short:string}[]=[
    {id:'broadcast',label:'Τηλεοπτική κάμερα',short:'TV'},
    {id:'tactical',label:'Τακτική κάμερα',short:'Γήπεδο'},
    {id:'follow',label:'Κάμερα πίσω από τον παίκτη',short:'Παίκτης'},
    {id:'touchline',label:'Κοντινή κάμερα από την πλάγια γραμμή',short:'Κοντά'},
    {id:'goal',label:'Κάμερα πίσω από την εστία',short:'Εστία'},
    {id:'player',label:'Κάμερα από τα μάτια του παίκτη',short:'Μάτια'}
  ];
  const markerSize=$derived(Math.max(66,Math.min(scenario.width,scenario.height)*.045));
  export function turnPractice(angle:number,absolute=false){
    if(film?.controlled!=null&&renderState==='ready')scene?.turnPractice?.(angle,absolute);
  }
  export function practiceHit(x:number,y:number):PracticeHit|null{
    if(film?.controlled==null)return null;
    if(renderState==='ready')return scene?.practiceHit?.(x,y)??null;
    const point=diagram&&fallbackPoint(diagram,x,y);
    if(!point)return null;
    return diagramHit(point,frame.actors,scenario.width,scenario.height,Math.max(markerSize*1.35,18*scenario.width/(diagram?.clientWidth||1)));
  }
  let diagram=$state<SVGSVGElement>();
  function unavailable(){
    if(!alive||renderState==='fallback')return;
    const previous=scene;scene=null;camera='tactical';renderState='fallback';previous?.dispose();
    onCameraChange();onViewBasis({right:{x:1,y:0},forward:{x:0,y:-1}});onFallback();
  }
  function chooseCamera(mode:FootballCamera){onManualCamera();if(camera!==mode){camera=mode;onCameraChange();}}
  function chooseQuality(event:Event){
    graphicsQuality=parseFootballGraphicsQuality((event.currentTarget as HTMLSelectElement).value);
    saveFootballGraphicsQuality(graphicsQuality);
  }
  function fieldKey(event:KeyboardEvent){if(renderState!=='loading')onKeyDown(event);}
  function focusMouseField(event:PointerEvent){
    // Do not steal a touch controller's focus or change pointer capture.
    if(event.pointerType==='mouse'&&event.button===0&&
      (event.target===canvas||event.target instanceof SVGElement&&event.target.closest('.fallback-pitch'))){
      (event.currentTarget as HTMLElement).focus({preventScroll:true});
    }
  }
  function leaveField(event:FocusEvent){
    const target=event.relatedTarget;
    if(target===event.currentTarget||target instanceof HTMLElement&&target.dataset.testid==='football-iq-stick'&&
      event.currentTarget instanceof HTMLElement&&event.currentTarget.contains(target))return;
    onFocusLeave();
  }
  function pick(value:FootballPick){if(alive&&interactive&&!reviewMode&&!paused)onPick(value);}
  function fallbackPoint(svg:SVGSVGElement,x:number,y:number){
    const matrix=svg.getScreenCTM();
    if(!matrix)return null;
    const point=new DOMPoint(x,y).matrixTransform(matrix.inverse());
    if(!Number.isFinite(point.x)||!Number.isFinite(point.y)||
      point.x<0||point.y<0||point.x>scenario.width||point.y>scenario.height)return null;
    return {x:point.x,y:point.y};
  }
  function clearFallbackGesture(){
    const active=fallbackGesture;
    if(!active)return;
    fallbackGesture=null;
    if(active.svg.hasPointerCapture(active.id))active.svg.releasePointerCapture(active.id);
  }
  function beginFallbackGesture(event:PointerEvent){
    if(!alive||!interactive||paused||!event.isPrimary||event.button!==0||fallbackGesture)return;
    const svg=event.currentTarget as SVGSVGElement;
    if(!fallbackPoint(svg,event.clientX,event.clientY))return;
    try{svg.setPointerCapture(event.pointerId);}catch{return;}
    fallbackGesture={svg,id:event.pointerId,x:event.clientX,y:event.clientY,dragged:false};
  }
  function trackFallbackGesture(event:PointerEvent){
    const active=fallbackGesture;
    if(active?.id===event.pointerId&&Math.hypot(event.clientX-active.x,event.clientY-active.y)>8)active.dragged=true;
  }
  function cancelFallbackGesture(event:PointerEvent){
    if(fallbackGesture?.id===event.pointerId)clearFallbackGesture();
  }
  function fallbackPick(event:PointerEvent){
    const active=fallbackGesture;
    if(!active||active.id!==event.pointerId)return;
    const dragged=active.dragged||Math.hypot(event.clientX-active.x,event.clientY-active.y)>8;
    clearFallbackGesture();
    if(dragged||!event.isPrimary||event.button!==0||!interactive||paused)return;
    const point=fallbackPoint(active.svg,event.clientX,event.clientY);
    if(!point)return;
    // Like 3D, a defender is a player hit, not a click on the grass.
    // The existing controller decides which player hits can become passes.
    const nearby=frame.actors.filter(a=>a.id!==frame.carrier)
      .map(a=>({id:a.id,distance:Math.hypot(a.position.x-point.x,a.position.y-point.y)}))
      .sort((a,b)=>a.distance-b.distance)[0];
    if(nearby&&nearby.distance<markerSize*1.35)pick({kind:'player',id:nearby.id});
    else pick({kind:'ground',point});
  }
  $effect(()=>{
    if(renderState!=='fallback'||paused||!interactive)clearFallbackGesture();
  });
  $effect(()=>{
    const current=frame,held=paused,enabled=interactive,mode=practiceCamera??camera,quality=practiceQuality??graphicsQuality,ready=renderState,target=selectedTarget,focus=reviewMode?reviewFocus:undefined;
    if(ready!=='ready'||!scene)return;
    if(film)scene.showFilm(film);else scene.updateFrame(current,focus??undefined);
    scene.setPaused(held);scene.setInteractive(enabled&&!reviewMode);scene.setCamera(cut??mode);
    if(practiceCamera&&film?.controlled!=null)scene.setPracticeZoom?.(practiceZoom);
    scene.setSelectedTarget(target);scene.setQuality(quality);
  });
  onMount(()=>{
    alive=true;
    graphicsQuality=readFootballGraphicsQuality();
    const motion=window.matchMedia('(prefers-reduced-motion: reduce)');
    async function open(){
      const target=canvas;
      if(!target){unavailable();return;}
      const options={
        onPick:pick,onFailure:unavailable,onViewBasis:(basis:FootballViewBasis)=>{if(alive)onViewBasis(basis);},
        reducedMotion:motion.matches,quality:practiceQuality??graphicsQuality
      };
      // Only a local practice film can be rendered by the CPU player. The
      // tactical SVG still works when neither canvas context is available.
      if(practiceCamera&&film?.controlled!=null&&!target.getContext('webgl2',{
        antialias:true,alpha:false,powerPreference:options.quality==='high'?'high-performance':'low-power'
      })){
        const {softwarePractice}=await import('../football-iq-software.ts');
        if(!alive)return;
        scene=softwarePractice(target,scenario,options);
        software=true;renderState='ready';return;
      }
      // The stadium is an optional enhancement, not a condition for play.
      const [module,venue]=await loadSceneModules(!!practiceCamera,
        ()=>import('../football-iq-scene.ts'),
        ()=>import('../../playerx/stadium.ts'));
      if(!alive)return;
      try{
        const view=module.createFootballScene(target,scenario,options,venue?.playerXVenue);
        if(!alive||renderState==='fallback'){view.dispose();return;}
        scene=view;renderState='ready';
      }catch{unavailable();}
    }
    void open().catch(unavailable);
    return()=>{alive=false;clearFallbackGesture();scene?.dispose();scene=null;};
  });
</script>

<div class="scene-shell" class:practice={film?.controlled!=null} data-testid="football-iq-scene" data-renderer={renderState==='ready'&&software?'software':renderState} data-camera={renderState==='fallback'?'tactical':cut??practiceCamera??camera}>
  {#if !practiceCamera}
  <div class="view-bar">
    <span class="scene-label"><span class="live-dot" aria-hidden="true"></span>{reviewMode?'FOOTBALL IQ · ΕΠΑΝΑΛΗΨΗ':renderState==='fallback'?'ΤΑΚΤΙΚΗ ΠΡΟΒΟΛΗ':'FOOTBALL IQ · 3D'}</span>
    <div class="cameras" role="group" aria-label="Επιλογή κάμερας">
      {#each cameraChoices as choice}
        <button type="button" aria-label={choice.label} aria-pressed={(renderState==='fallback'?'tactical':cut??camera)===choice.id} disabled={renderState==='fallback'&&choice.id!=='tactical'}
          data-testid={'football-iq-camera-'+choice.id} onclick={()=>chooseCamera(choice.id)}>{choice.short}</button>
      {/each}
    </div>
    <label class="graphics-quality">
      <span>Γραφικά</span>
      <select aria-label="Ποιότητα γραφικών γηπέδου" value={graphicsQuality} onchange={chooseQuality} data-testid="football-iq-graphics-quality" disabled={renderState==='fallback'}>
        <option value="auto">Auto</option>
        <option value="economy">Eco</option>
        <option value="high">HD</option>
      </select>
    </label>
  </div>
  {/if}
  <!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions (The game is a keyboard-operated application region. Equivalent labelled movement/pass controls and a text description are provided outside the canvas.) -->
  <div class="surface" class:paused role="application" aria-label={reviewMode?'Τρισδιάστατη επανάληψη θέσεων Football IQ. Χρησιμοποίησε τα κουμπιά χρόνου για αλλαγή καρέ.':practiceCamera==='player'&&renderState==='ready'?'Σύρε οριζόντια για να κοιτάξεις γύρω σου. Σύρε προς τα πάνω για κίνηση. Πάτησε συμπαίκτη για πάσα ή την εστία για σουτ.':film?'Σύρε παίκτη για κίνηση. Πάτησε συμπαίκτη για πάσα, κράτησε για σέντρα ή πάτησε την εστία για σουτ.':'Διαδραστικό γήπεδο Football IQ. Κράτησε τα βέλη ή W A S D για κίνηση, Space για πάσα και Q ή E για επιλογή συμπαίκτη. Πάτησε χώρο ή συμπαίκτη για άμεση ενέργεια.'} aria-busy={renderState==='loading'} tabindex="0" onkeydown={fieldKey} onkeyup={onKeyUp} onfocusout={leaveField} onpointerdown={focusMouseField} data-testid="football-iq-field">
    {#if renderState==='fallback'}
      <svg bind:this={diagram} class="fallback-pitch" viewBox={`0 0 ${scenario.width} ${scenario.height}`} role="img" aria-label="Θέσεις παικτών και μπάλας" onpointerdown={beginFallbackGesture} onpointermove={trackFallbackGesture}
        onpointerup={fallbackPick} onpointercancel={cancelFallbackGesture} onlostpointercapture={cancelFallbackGesture}>
        <defs><pattern id="fallback-grass" width={scenario.width/8} height={scenario.height} patternUnits="userSpaceOnUse"><rect width={scenario.width/16} height={scenario.height} fill="white" opacity=".04"/></pattern></defs>
        <rect width={scenario.width} height={scenario.height} fill="#236542"/>
        <rect width={scenario.width} height={scenario.height} fill="url(#fallback-grass)"/>
        <g fill="none" stroke="#d7e8d8" stroke-width={scenario.width/300} opacity=".7">
          <rect x={scenario.width*.025} y={scenario.height*.035} width={scenario.width*.95} height={scenario.height*.93}/>
          <path d={`M ${scenario.width/2} ${scenario.height*.035} V ${scenario.height*.965}`}/>
          <circle cx={scenario.width/2} cy={scenario.height/2} r={scenario.height*.15}/>
          <rect x={scenario.width*.025} y={scenario.height*.27} width={scenario.width*.16} height={scenario.height*.46}/>
          <rect x={scenario.width*.815} y={scenario.height*.27} width={scenario.width*.16} height={scenario.height*.46}/>
        </g>
        {#if film?.controlled!=null}
          {#each [0,scenario.width-55] as line}
            <rect x={line} y={scenario.height/2-260} width="55" height="520" fill="#ffffff38" stroke="white" stroke-width="8"/>
          {/each}
        {/if}
        {#each frame.actors as player (player.id)}
          {@const attacker=scenario.actors.some(a=>a.id===player.id&&a.attacker)}
          <g transform={`translate(${player.position.x},${player.position.y}) scale(${markerSize/60})`}>
            {#if player.id===film?.controlled}<ellipse cy="28" rx="74" ry="58" fill="none" stroke="var(--lf-accent)" stroke-width="7"/>{/if}
            {#if player.id===selectedTarget}<ellipse cy="39" rx="54" ry="23" fill="none" stroke="#f6bb38" stroke-width="5" stroke-dasharray="12 7"/>{/if}
            <ellipse cy="42" rx="41" ry="13" fill="#071710" opacity=".3"/>
            <path d="M-23 23v24m46-24v24" fill="none" stroke={attacker?'#f0f0ee':'#182129'} stroke-width="15"/>
            <path d="M-23-20-42 6l13 10 10-13v27h38V3l10 13L42 6 23-20Z" fill={attacker?'#f1f1ed':'#cb4552'} stroke={player.id===frame.carrier?'#f6bb38':'#122419'} stroke-width="4"/>
            <circle cy="-31" r="14" fill="#c79b75"/>
            <text y="15" text-anchor="middle" fill={attacker?'#151515':'#fff'} font-size="25" font-weight="800">{player.id}</text>
          </g>
        {/each}
        {#if film&&film.height>.2}<ellipse cx={frame.ball.x} cy={frame.ball.y} rx={markerSize*.37} ry={markerSize*.22} fill="#07171077"/>{/if}
        <circle cx={frame.ball.x+(film?0:markerSize*.58)} cy={frame.ball.y+(film?-Math.min(190,film.height*46):markerSize*.48)} r={markerSize*(.25+Math.min(.2,(film?.height??0)*.05))} fill="#fff" stroke="#222" stroke-width={markerSize*.08}/>
      </svg>
    {:else}
      <canvas bind:this={canvas} aria-label="Τρισδιάστατο γήπεδο με ποδοσφαιριστές" data-testid="football-iq-canvas"></canvas>
    {/if}
    {#if renderState==='loading'}<div class="scene-loading" role="status"><span class="loading-mark" aria-hidden="true">{practiceCamera?'X':'LF'}</span><strong>Ετοιμάζουμε το γήπεδο…</strong><span>Μπες στην άσκηση. Δες τον χώρο.</span></div>{/if}
    {#if renderState!=='loading'&&controls}{@render controls()}{/if}
    {#if paused}<div class="pause-overlay" aria-hidden="true"><span>Ⅱ</span><strong>Σε παύση</strong></div>{/if}
    {#if renderState==='ready'&&!film&&!paused&&!reviewMode}<span class="pitch-hint" aria-hidden="true">{camera==='tactical'||camera==='broadcast'?'Πάτησε χώρο ή συμπαίκτη':'Σύρε το γήπεδο για να κοιτάξεις'}</span>{/if}
  </div>
  {#if renderState==='fallback'&&!practiceCamera}<p class="fallback-note" role="status">Η 3D προβολή δεν είναι διαθέσιμη σε αυτή τη συσκευή. {reviewMode?'Χρησιμοποίησε το τακτικό διάγραμμα.':'Συνέχισε την ίδια άσκηση στην τακτική προβολή.'}</p>{/if}
</div>

<style>
  .scene-shell{min-width:0;border:1px solid var(--lf-line);border-radius:16px;overflow:hidden;background:var(--lf-bg)}
  .view-bar{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:5px 12px;background:var(--lf-surface);flex-wrap:wrap}
  .scene-label{display:flex;align-items:center;gap:7px;font:700 10px/1.2 var(--lf-body);letter-spacing:.1em;color:var(--lf-accent)}
  .live-dot{width:5px;height:5px;border-radius:100%;background:var(--lf-accent);box-shadow:0 0 12px color-mix(in srgb,var(--lf-accent) 45%,transparent)}
  .cameras{display:flex;gap:4px;max-width:100%;min-width:0;flex-wrap:wrap}
  .cameras button{min-height:44px;min-width:44px;border:1px solid transparent;border-radius:7px;background:transparent;color:var(--lf-muted);font:600 12px/1.2 var(--lf-body);padding:9px 11px;cursor:pointer}
  .cameras button[aria-pressed='true']{background:var(--lf-accent-wash);border-color:var(--lf-brand-edge);color:var(--lf-accent-bright)}
  .cameras button:disabled{opacity:.35;cursor:default}
  .graphics-quality{display:flex;align-items:center;gap:6px;white-space:nowrap;color:var(--lf-muted);font:600 11px/1.3 var(--lf-body)}
  .graphics-quality select{min-height:44px;min-width:87px;padding:7px 9px;border-radius:7px;border:1px solid var(--lf-brand-edge);background:var(--lf-surface);color:var(--lf-accent-bright);font:700 12px/1.2 var(--lf-body);cursor:pointer}
  .graphics-quality select:disabled{opacity:.45;cursor:default}
  .graphics-quality select:focus-visible{outline:2px solid var(--lf-accent-bright);outline-offset:2px}
  .surface{position:relative;min-width:0;height:clamp(420px,65svh,760px);overflow:hidden;background:#14291f;isolation:isolate;touch-action:none}
  .surface:focus-visible{outline:2px solid var(--lf-accent-bright);outline-offset:-3px}
  canvas,.fallback-pitch{display:block;width:100%;height:100%;touch-action:none}
  .fallback-pitch{background:#236542}
  .practice .surface{height:clamp(345px,60svh,785px)}
  .practice .view-bar{background:var(--lf-bg)}
  .practice .scene-label{display:none}
  .practice .cameras{flex:1}
  .practice .cameras button{font-size:.875rem}
  @media(max-width:610px){
    .practice .surface{height:clamp(310px,49svh,520px)}
    .practice .cameras{flex:1 1 190px}
    .practice .cameras button{flex:1 0 29%;padding:5px 2px;min-height:44px}
  }
  @media(max-height:520px) and (orientation:landscape){.practice .surface{height:calc(100svh - 68px);min-height:238px}}
  .scene-loading,.pause-overlay{position:absolute;inset:0;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:14px;background:linear-gradient(150deg,#111e18,#080c0a);color:var(--lf-text);pointer-events:none}
  .scene-loading strong{font:800 21px/1.2 var(--lf-heading)}
  .scene-loading>span:last-child{font-size:12px;color:var(--lf-muted)}
  .loading-mark{border:1px solid var(--lf-brand-edge);color:var(--lf-accent);font:800 30px var(--lf-heading);width:64px;height:64px;display:grid;place-items:center;transform:rotate(-5deg);border-radius:16px}
  .pause-overlay{background:#08080888;backdrop-filter:blur(3px);z-index:3}
  .pause-overlay span{font-size:32px;color:var(--lf-accent)}
  .pause-overlay strong{font:700 24px/1 var(--lf-heading)}
  .pitch-hint{position:absolute;top:12px;left:50%;transform:translateX(-50%);white-space:nowrap;max-width:calc(100% - 24px);text-align:center;pointer-events:none;padding:6px 11px;border:1px solid #ffffff25;border-radius:20px;background:#08080891;color:#fff;font:500 10px/1.4 var(--lf-body)}
  .fallback-note{margin:0;padding:12px;font-size:12px;color:var(--lf-muted)}
  @media(max-width:600px){.view-bar{gap:7px;padding:3px 6px}.scene-label{display:none}.cameras{width:auto;flex:1}.cameras button{flex:1;min-width:44px;padding:8px 4px;font-size:11px}.graphics-quality span{display:none}.graphics-quality select{min-width:86px;padding:6px 5px}.surface{height:clamp(360px,calc(100svh - 330px),640px)}.pitch-hint{top:9px;font-size:9px;padding:5px 9px}}
  @media(max-width:400px){.cameras{flex-basis:100%}.graphics-quality{margin-inline-start:auto}}
  @media(orientation:landscape) and (max-height:600px){.view-bar{padding:2px 10px}.surface{height:clamp(250px,calc(100svh - 120px),560px)}.pitch-hint{top:8px}}
  @media(prefers-reduced-motion:reduce){.surface *{scroll-behavior:auto}}
</style>
