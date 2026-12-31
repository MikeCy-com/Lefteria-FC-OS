<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {Action,Format,CameraMode} from './types.ts';
  import type {statistics} from './Match.js';
  import './style.css';
  import {formats,fieldFor} from './formats.ts';

  let {onExit}:{onExit:()=>void}=$props();
  const cameras:Record<CameraMode,string>={broadcast:'Τηλεοπτική',pro:'Πίσω από παίκτη',orbit:'Ελεύθερη 3D'};
  let field=$state<HTMLCanvasElement>()!,radar=$state<HTMLCanvasElement>()!,primary=$state<HTMLButtonElement>();
  let scene:Awaited<ReturnType<typeof import('./main.js').bootMatch>>|undefined;
  let controller:AbortController|undefined;
  let size=$state<Format>(7),camera=$state<CameraMode>('broadcast');
  const dimensions=$derived(fieldFor(size));
  let phase=$state<'loading'|'ready'|'playing'|'paused'|'over'|'error'>('loading');
  let stats=$state.raw<ReturnType<typeof statistics>>();
  let help=$state(false),stickX=$state(0),stickY=$state(0),joystick=-1;
  let helpHeading=$state<HTMLHeadingElement>(),helpTrigger=$state<HTMLButtonElement>();
  let joystickControl:HTMLElement|undefined;
  let revision=$state(0);
  const live=$derived(phase==='playing');
  const pending=$derived(phase==='loading'||phase==='error');

  function focusPrimary(){void tick().then(()=>primary?.focus({preventScroll:true}));}
  function releaseStick(){
    const id=joystick,control=joystickControl;
    joystick=-1;joystickControl=undefined;stickX=stickY=0;
    try{if(id>=0&&control?.hasPointerCapture(id))control.releasePointerCapture(id);}catch{/* Capture already ended. */}
    scene?.steer();
  }
  function release(){releaseStick();scene?.clear();}
  function showHelp(){
    help=true;
    void tick().then(()=>{if(help)helpHeading?.focus({preventScroll:true});});
  }
  function hideHelp(){
    help=false;
    void tick().then(()=>{if(!help)helpTrigger?.focus({preventScroll:true});});
  }
  function pause(){
    release();
    if(live){scene?.stop();phase='paused';focusPrimary();}
  }
  async function setup(next:Format){
    controller?.abort();scene=undefined;
    const run=controller=new AbortController();
    size=next;phase='loading';stats=undefined;help=false;revision++;
    release();
    const failed=()=>{
      if(run.signal.aborted)return;
      run.abort();scene=undefined;phase='error';focusPrimary();
    };
    try{
      const {bootMatch}=await import('./main.js');
      await tick();
      if(run.signal.aborted)return;
      const game=await bootMatch(field,radar,size,run.signal,s=>{
        if(run.signal.aborted)return;
        stats=s;
        if(s.finished&&phase!=='over'){phase='over';focusPrimary();}
      },failed);
      if(run.signal.aborted)return;
      scene=game;scene.camera(camera);phase='ready';focusPrimary();
    }catch{failed();}
  }
  function start(){
    if(!scene||help||(phase!=='ready'&&phase!=='paused'))return;
    release();phase='playing';scene.play();
  }
  function chooseCamera(value:CameraMode){
    release();camera=value;scene?.camera(value);
  }
  function key(e:KeyboardEvent){
    if(e.defaultPrevented||e.isComposing||e.altKey||e.ctrlKey||e.metaKey||e.repeat)return;
    if(help){
      if(e.code==='Escape'){e.preventDefault();hideHelp();}
      else if(e.code==='KeyP'||e.code==='KeyC')e.preventDefault();
      return;
    }
    if(e.code==='Escape'){
      e.preventDefault();
      if(live)pause();
      else onExit();
    }else if(e.code==='KeyP'&&(live||phase==='paused')){
      e.preventDefault();if(live)pause();else start();
    }else if(e.code==='KeyC'&&!pending){
      chooseCamera(camera==='broadcast'?'pro':camera==='pro'?'orbit':'broadcast');
    }
  }
  function move(e:PointerEvent){
    if(e.pointerId!==joystick||!live)return;
    const rect=(e.currentTarget as HTMLElement).getBoundingClientRect();
    const x=e.clientX-rect.x-rect.width/2,y=e.clientY-rect.y-rect.height/2;
    const radius=rect.width*.36,d=Math.hypot(x,y);
    const scale=d<radius*.1?0:1/Math.max(radius,d);
    stickX=x*scale;stickY=y*scale;scene?.steer(stickX,stickY,d>radius*.93);
  }
  function press(e:PointerEvent){
    if(!live||joystick>=0||e.button!==0)return;
    const control=e.currentTarget as HTMLElement;
    joystick=e.pointerId;joystickControl=control;
    try{control.setPointerCapture(joystick);}catch{releaseStick();return;}
    move(e);
  }
  function lift(e:PointerEvent){
    if(e.pointerId===joystick)releaseStick();
  }
  function action(kind:Action){scene?.command(kind);field.focus({preventScroll:true});}
  onMount(()=>{
    void setup(size);
    const hide=()=>{if(document.hidden)pause();};
    document.addEventListener('visibilitychange',hide);
    return()=>{controller?.abort();document.removeEventListener('visibilitychange',hide);};
  });
</script>

<svelte:window onkeydown={key} onblur={pause} onpagehide={pause} onresize={release}/>
<section class="px-match" aria-label="Αγώνας προπόνησης" data-testid="playerx-match" data-mode={phase} data-size={size} data-camera={camera}>
  {#key revision}
    <canvas class="px-field" bind:this={field} tabindex={live?0:-1} aria-label="Γήπεδο 3D. Κίνηση με WASD ή βέλη. P για παύση."></canvas>
  {/key}
  <div class="px-top">
    <div class="px-score" aria-label="Σκορ και κατοχή μπάλας">
      <div class="px-teams">
        <span class="px-home" title="ΛΕΥΤΕΡΙΑ FC">ΛΕΥ</span>
        <strong>{stats?.home??0}<span>–</span>{stats?.away??0}</strong>
        <span class="px-away" title="Ακαδημία">ΑΚΑ</span>
        <time>{stats?.clock??'00:00'}</time>
      </div>
      <div class="px-share">
        <span>{stats?.percent==null?'—':stats.percent+'%'}</span>
        <span>Κατοχή</span>
        <span>{stats?.percent==null?'—':100-stats.percent+'%'}</span>
      </div>
      {#if stats?.percent!=null}<div class="px-bar"><i style:width={stats.percent+'%'}></i></div>{/if}
    </div>
    <div class="px-tools">
      <label class="px-camera" title="Κάμερα · C">
        <svg viewBox="0 0 24 24" aria-hidden="true"><rect x="2" y="6" width="13" height="12" rx="3"/><path d="m15 10 7-4v12l-7-4Z"/></svg>
        <select value={camera} aria-label="Κάμερα αγώνα" disabled={pending}
          onchange={e=>chooseCamera(e.currentTarget.value as CameraMode)}>
          {#each Object.entries(cameras) as [id,title]}<option value={id}>{title}</option>{/each}
        </select>
      </label>
      {#if live}
        <button aria-label="Παύση" title="Παύση · P" onclick={pause}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path stroke-width="4" d="M8 5v14m8-14v14"/></svg>
        </button>
      {:else}
        <button class="px-exit" aria-label="Επιστροφή στη σχολή" onclick={onExit}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg><span>Σχολή</span>
        </button>
      {/if}
    </div>
  </div>

  <div class="px-event" role="status">{live?stats?.event??'':''}</div>
  <canvas class="px-radar" width="380" height="232" hidden={!live} bind:this={radar} aria-label="Χάρτης γηπέδου. Πάτησε κόκκινο παίκτη για πάσα."></canvas>
  {#if live}
    <div class="px-hints">
      <strong>#{stats?.shirt}</strong>
      <span>WASD · Κίνηση</span><span>Shift · Σπριντ</span>
      <span>{stats?.attacking?'Space · Πάσα':'Q · Αλλαγή'}</span>
      <span>{stats?.attacking?'F · Σουτ':'X · Τάκλιν'}</span>
      {#if stats?.attacking}<span>E · Σέντρα</span>{/if}
    </div>
    <button class="px-stick" aria-label="Κίνηση παίκτη. Σύρε μέχρι το άκρο για σπριντ."
      onpointerdown={press} onpointermove={move} onpointerup={lift} onlostpointercapture={lift} onpointercancel={lift}>
      <i style:transform={'translate('+stickX*88+'%,'+stickY*88+'%)'}></i>
    </button>
    <div class="px-buttons">
      {#if stats?.attacking}
        <button onclick={()=>action('cross')}>Σέντρα</button>
        <button onclick={()=>action('pass')}>Πάσα</button>
        <button class="px-green" onclick={()=>action('shot')}>Σουτ</button>
      {:else}
        <button onclick={()=>action('switch')}>Αλλαγή</button>
        <button class="px-green" onclick={()=>action('tackle')}>Τάκλιν</button>
      {/if}
    </div>
  {:else}
    <div class="px-panel" class:px-help={help}>
      {#if phase==='loading'}
        <p role="status">Ετοιμάζεται το γήπεδο…</p>
      {:else if phase==='error'}
        <p role="alert">Δεν φορτώθηκε ο αγώνας 3D. Έλεγξε τη σύνδεσή σου και την υποστήριξη WebGL 2 ή επίλεξε «Ελεύθερο παιχνίδι» στη σχολή.</p>
        <button class="px-green" bind:this={primary} onclick={()=>setup(size)}>Δοκιμή ξανά</button>
        <button onclick={onExit}>Επιστροφή στη σχολή</button>
      {:else if help}
        <h2 bind:this={helpHeading} tabindex="-1">Χειρισμός</h2>
        <p>Παίζεις με τα κόκκινα προς τα δεξιά στον χάρτη. Σύρε τον μοχλό μέχρι το άκρο για σπριντ. Με πληκτρολόγιο χρησιμοποίησε WASD ή βέλη και Shift.</p>
        <p>Πάτησε συμπαίκτη στον χάρτη ή στο γήπεδο για πάσα. Space για πάσα προς την κατεύθυνσή σου, E για σέντρα και F για σουτ. Στόχευσε πάνω ή κάτω για τη γωνία.</p>
        <p>Στην άμυνα πάτησε Q για αλλαγή και X για τάκλιν. Με C αλλάζεις κάμερα. Σύρε στην ελεύθερη κάμερα για περιστροφή και κάνε ζουμ με δύο δάχτυλα. P για παύση.</p>
        <button class="px-green" onclick={hideHelp}>Πίσω</button>
      {:else}
        <div class="px-title">
          <h2>{phase==='paused'?'Παύση':phase==='over'?'Τελικό σκορ':'Αγώνας προπόνησης'}</h2>
          <span>{phase==='over'?(stats?.home+' – '+stats?.away):'3′'}</span>
        </div>
        {#if phase==='ready'}
          <div class="px-formats" role="group" aria-label="Παίκτες ανά ομάδα">
            {#each formats as n}
              <button aria-pressed={size===n} onclick={()=>{if(size!==n)void setup(n);}}>{n}v{n}</button>
            {/each}
          </div>
          <p class="px-pitch-size" aria-live="polite">Γήπεδο {dimensions.x*2} × {dimensions.z*2} μ. · Τέρματα {String(dimensions.goal*2).replace('.',',')} × {String(dimensions.bar).replace('.',',')} μ.</p>
        {/if}
        <div class="px-row">
          {#if phase==='paused'}
            <button onclick={()=>setup(size)}>Νέος αγώνας</button>
          {/if}
          <button class="px-green" bind:this={primary} onclick={()=>phase==='over'?setup(size):start()}>
            {phase==='over'?'Νέος αγώνας':phase==='paused'?'Συνέχεια':'Σέντρα'}
          </button>
          <button bind:this={helpTrigger} aria-label="Οδηγίες χειρισμού" onclick={showHelp}>?</button>
        </div>
      {/if}
    </div>
  {/if}
</section>
