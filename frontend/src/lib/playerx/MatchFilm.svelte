<script lang="ts">
  import {onMount} from 'svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import type {Step} from './guided.ts';
  import {allowedClip,clamp,clock,locate,phases,playable,setFreeze,type Freeze,type Point} from './film.ts';

  let {file,guide,choose,close}:{
    file:File|null; guide:Step; choose:()=>void; close:()=>void;
  }=$props();
  let video=$state.raw<HTMLVideoElement>()!;
  let error=$state(''),status=$state(''),duration=$state(0),time=$state(0),rate=$state(1);
  let ready=$state(false),playing=$state(false),index=$state(0);
  let cursor=$state<Point>({x:50,y:50}),frames=$state<Freeze[]>([]);
  let destination=-1,ticker=0,source='',disposed=false,timeout:number|undefined;
  const cue=$derived([guide.video_prompt,guide.question,guide.challenge][index]);
  const help=$props.id();
  const tip='Επίλεξε τοπικό βίντεο MP4 έως 3 λεπτά και 100 MB που έχεις άδεια να χρησιμοποιήσεις.';
  const privacy='Το βίντεο και τα σημεία μένουν στη συσκευή σου. Κλείνουν όταν φύγεις από την ανάλυση ή αλλάξεις εφαρμογή.';
  function stop(){
    cancelAnimationFrame(ticker);destination=-1;
    video?.pause();playing=false;
  }
  function release(){
    window.clearTimeout(timeout);stop();
    if(source){
      video?.removeAttribute('src');video?.load();
      URL.revokeObjectURL(source);source='';
    }
  }
  function fail(message:string){
    if(disposed||error)return;
    error=message;ready=false;release();
  }
  function metadata(){
    if(!source||disposed||error)return;
    const {duration:seconds,videoWidth,videoHeight}=video;
    if(!playable(seconds,videoWidth,videoHeight)){
      fail('Διάλεξε ένα βίντεο MP4 με εικόνα και διάρκεια έως 3 λεπτά.');return;
    }
    window.clearTimeout(timeout);
    duration=seconds;ready=true;
  }
  function seek(t:number){
    stop();
    time=clamp(t,duration);video.currentTime=time;status='';
  }
  function select(i:number){
    const frame=frames[i];stop();index=i;
    if(frame){seek(frame.time);cursor={x:frame.x,y:frame.y};}
    else status='';
  }
  function mark(){
    stop();
    const update=setFreeze(frames,index,{time:video.currentTime,...cursor},duration);
    if(!update){status='Κράτησε τα σημεία με χρονική σειρά, με απόσταση τουλάχιστον 0,1 δευτ.';return;}
    frames=update;time=video.currentTime;
    status='Σημείο «'+phases[index]+'» στα '+clock(time)+'.';
    if(index===frames.length-1&&frames.length<3){
      index++;cursor={x:50,y:50};status+=' Προχώρησε στο επόμενο σημείο.';
    }
  }
  function aim(event:MouseEvent){
    stop();
    const box=(event.currentTarget as HTMLElement).getBoundingClientRect();
    if(event.detail&&box.width&&box.height)
      cursor=locate((event.clientX-box.left)*100/box.width,(event.clientY-box.top)*100/box.height);
  }
  function move(event:KeyboardEvent){
    if(!['ArrowUp','ArrowDown','ArrowLeft','ArrowRight'].includes(event.key))return;
    event.preventDefault();stop();
    const dx=event.key==='ArrowRight'?2:event.key==='ArrowLeft'?-2:0;
    const dy=event.key==='ArrowDown'?2:event.key==='ArrowUp'?-2:0;
    cursor=locate(cursor.x+dx,cursor.y+dy);
  }
  function advance(){
    if(disposed||!source||document.hidden){stop();return;}
    time=video.currentTime;
    if(destination>=0&&time>=frames[destination].time-.01){
      select(destination);status='Παύση στο σημείο «'+phases[index]+'».';return;
    }
    if(!video.paused)ticker=requestAnimationFrame(advance);
  }
  async function play(until=-1){
    if(!ready||document.hidden)return;
    stop();status='';
    if(until>0){select(until-1);destination=until;}
    else if(time>=duration)seek(0);
    video.playbackRate=rate;
    try{await video.play();}
    catch{if(!disposed&&!error)status='Δεν ξεκίνησε η αναπαραγωγή. Δοκίμασε ξανά.';}
  }
  function running(){
    if(disposed||document.hidden||!ready){stop();return;}
    playing=true;cancelAnimationFrame(ticker);advance();
  }
  function speed(){
    rate=rate===1 ? .5 : 1;
    video.playbackRate=rate;
  }
  function pause(){
    if(video&&!video.paused)return;
    cancelAnimationFrame(ticker);playing=false;
    if(ready&&video)time=video.currentTime;
  }
  function finish(){
    if(destination>=0)select(destination);else pause();
  }
  onMount(()=>{
    const selected=file;
    if(!selected)return;
    const hide=()=>{if(document.hidden)stop();};
    document.addEventListener('visibilitychange',hide);
    void (async()=>{
      try{
        const valid=await allowedClip(selected);
        if(disposed||document.hidden)return;
        if(!valid){fail(tip);return;}
        source=URL.createObjectURL(selected);
        timeout=window.setTimeout(()=>fail('Η φόρτωση άργησε. Δοκίμασε πιο μικρό βίντεο.'),15000);
        video.src=source;video.load();
      }catch{fail('Το αρχείο δεν ανοίγει. Δοκίμασε άλλο βίντεο MP4.');}
    })();
    return ()=>{disposed=true;document.removeEventListener('visibilitychange',hide);release();};
  });
</script>

<section class="film" aria-label="Ανάλυση βίντεο">
  <div class="top">
    <strong><PublicIcon name="play" size={18}/> Ανάλυση βίντεο</strong>
    <button onclick={close}><PublicIcon name="back" size={16}/> Πίσω στη φάση</button>
  </div>
  {#if !file||error}
    <div class="intro">
      <div class="keyframes" aria-hidden="true">
        {#each phases as phase,i}
          <div class:middle={i===1}>
            <svg viewBox="0 0 124 76" fill="none">
              <g stroke="currentColor"><path d="M4 5H120V71H4Z M68 5V71 M120 19H99V58H120"/><circle cx="68" cy="38" r="13"/></g>
              <path d={'M20 50L'+(46+22*i)+' '+(50-14*i)} stroke="var(--lf-accent)" stroke-width="2" stroke-dasharray="3 3"/>
              <circle cx={46+22*i} cy={50-14*i} r="5" fill="var(--lf-accent)"/>
              <circle cx={62+i*6} cy="26" r="4" fill="var(--lf-text)"/>
            </svg>
            <span>{phase}</span>
          </div>
        {/each}
      </div>
      <h3>{guide.video_prompt}</h3>
      <p>Βρες μια φάση από δικό σου αγώνα. Σταμάτησε σε τρεις στιγμές και σύγκρινε τι έβλεπες με αυτό που έγινε.</p>
      {#if error}<p role="alert">{error}</p>{/if}
      <button class="main" onclick={choose}><PublicIcon name="file" size={19}/> Επίλεξε βίντεο</button>
      <p>{tip}</p>
    </div>
  {:else}
    <div class="stage">
      <!-- svelte-ignore a11y_media_has_caption (Local film with no transcript. All prompts and the full lesson are available in text.) -->
      <video bind:this={video} playsinline preload="metadata" disablepictureinpicture disableremoteplayback
        aria-label="Δικό σου βίντεο αγώνα" onloadedmetadata={metadata}
        ondurationchange={()=>{if(ready)metadata();}} onplaying={running} onpause={pause} onended={finish}
        onerror={()=>{if(source)fail('Η συσκευή δεν διαβάζει αυτό το βίντεο. Δοκίμασε άλλο MP4.');}}></video>
      {#if ready}
        <button class="reticle" aria-label="Σταμάτησε και δείξε ένα σημείο στο βίντεο" aria-describedby={help}
          onclick={aim} onkeydown={move}>
          {#if !playing}<i style:left={cursor.x+'%'} style:top={cursor.y+'%'}></i>{/if}
        </button>
      {/if}
    </div>
    {#if !ready}<p role="status">Άνοιγμα βίντεο στη συσκευή…</p>
    {:else}
      <div class="timeline">
        <time>{clock(time)}</time>
        <input aria-label="Χρόνος βίντεο" type="range" min="0" max={duration} step="0.01"
          value={time} aria-valuetext={clock(time)} oninput={e=>seek(e.currentTarget.valueAsNumber)}/>
        <time>{clock(duration)}</time>
      </div>
      <div class="row">
        <button class="main" onclick={()=>playing?stop():play()} aria-label={playing?'Παύση':'Αναπαραγωγή'}>
          <PublicIcon name={playing?'pause':'play'} size={18}/></button>
        <button onclick={()=>seek(time-.1)} aria-label="Πίσω ένα δέκατο">−0,1″</button>
        <button onclick={()=>seek(time+.1)} aria-label="Μπροστά ένα δέκατο">+0,1″</button>
        <button aria-pressed={rate===.5} onclick={speed}>Αργά ×0,5</button>
      </div>
      <p id={help}>Πάτησε πάνω στον παίκτη ή στον χώρο που παρατηρείς. Μπορείς να μετακινήσεις τον στόχο με τα βέλη.</p>
      <div class="points" role="group" aria-label="Τρεις στιγμές της φάσης">
        {#each phases as phase,i}
          <button class:chosen={index===i} aria-pressed={index===i} disabled={i>frames.length} onclick={()=>select(i)}>
            <b>{phase}</b><span>{frames[i]?clock(frames[i].time):'—'}</span>
          </button>
        {/each}
      </div>
      <h3>{cue}</h3>
      <div class="row">
        <button class="main" onclick={mark}>{frames[index]?'Άλλαξε':'Κράτησε'} · {phases[index]}</button>
        {#if frames.length>=2}<button onclick={()=>play(1)}>Μέχρι την απόφαση</button>{/if}
        {#if frames.length===3}<button onclick={()=>play(2)}>Δες το αποτέλεσμα</button>{/if}
      </div>
      <p role="status">{status}</p>
    {/if}
  {/if}
  <p class="private"><PublicIcon name="lock" size={18}/>{privacy}</p>
</section>
<style>
  .film{min-width:0;line-height:1.48}
  .top,.row,.top strong,.private,.timeline{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
  .top{justify-content:space-between;margin-block:8px 16px}
  .top strong{color:var(--lf-accent)}
  button{display:inline-flex;align-items:center;justify-content:center;gap:8px;cursor:pointer;background:var(--lf-surface);
    border:1px solid var(--lf-line);color:var(--lf-text);font:650 .94rem var(--lf-body);min-height:44px;min-width:44px;padding:10px 12px}
  button:focus-visible,input:focus-visible{outline:2px solid var(--lf-text);outline-offset:3px}
  button.main,button[aria-pressed=true]:not(.chosen){color:var(--lf-on-accent);background:var(--lf-accent);border-color:var(--lf-accent)}
  button:is(:hover,.chosen):not(:disabled){border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  h3{margin:16px 0;font:750 clamp(1.1rem,2vw,1.45rem)/1.25 var(--lf-heading)}
  p{color:var(--lf-muted);font-size:.94rem;margin:14px 0}
  .private{align-items:flex-start;flex-wrap:nowrap;border-top:1px solid var(--lf-line);padding-top:12px}
  .private :global(svg){flex:none}
  .keyframes,.points{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:6px}
  .keyframes div,.points button{display:grid;gap:4px;padding:10px 4px;place-items:center;min-width:0;background:var(--lf-bg);
    color:var(--lf-muted);font-size:.875rem;line-height:1.3;border:1px solid var(--lf-line);font-variant-numeric:tabular-nums}
  .keyframes .middle,.points button.chosen{color:var(--lf-accent);border-color:var(--lf-accent);background:var(--lf-accent-wash)}
  .keyframes svg{width:100%;opacity:.9}.keyframes svg g{color:var(--lf-muted)}
  .stage{margin-inline:auto;max-width:100%;width:fit-content;position:relative;background:var(--lf-bg)}
  video{display:block;width:auto;max-width:100%;height:auto;max-height:54svh}
  .stage .reticle{position:absolute;inset:0;width:100%;height:100%;padding:0;cursor:crosshair;border:0;background:transparent}
  .reticle i{position:absolute;transform:translate(-50%,-50%);border:3px solid var(--lf-accent);
    width:clamp(22px,6%,42px);aspect-ratio:1;border-radius:50%;box-shadow:0 0 0 2px var(--lf-bg),inset 0 0 0 1px var(--lf-bg)}
  .timeline{flex-wrap:nowrap;font-variant-numeric:tabular-nums;font-size:.875rem}
  input{height:44px;accent-color:var(--lf-accent);flex:1;min-width:36px}
  .row button{flex:auto}
</style>
