<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import {onMount} from 'svelte';
  import MatchPitchMapping from './MatchPitchMapping.svelte';
  import MatchEventOverview from './MatchEventOverview.svelte';
  import {annotationKeyframe,createTimedAnnotation,annotationWithinClip,activeTimedMarks,maximumTimedAnnotations,maximumTimedSpanMs,type AnnotationKeyframe,type TimedAnnotation} from './match-timed-annotations.ts';
  import type {PitchOrientation} from './match-event-overview.ts';
  import {emptyPitchMapping,applyPitchPick,mappedPitchEvent,pitchCornerNames,type PitchMappingDraft,type PitchPickMode} from './match-pitch-mapping.ts';
  import {eventKinds,eventLabels,markKinds,maximumEvents,maximumMarks,validVideoFile,durationMs,videoTimeMs,createEvent,
    eventClipRange,validateClipRange,maximumClipMs,playlistEvents,movePlaylistEntry,summarizeTags,clockText,normalizedPoint,createMark,filterEvents,type ClipRange,type EventKind,type Quality,type AnalysisEvent,type Point,type MarkKind} from './match-analysis.ts';
  let {onClose,trainingContext}:{onClose:()=>void;trainingContext?:{title:string;date:string}}=$props();
  let video:HTMLVideoElement|undefined=$state();
  let url=$state(''),approved=$state(false),duration=$state<number|null>(null),time=$state(0),aspect=$state(16/9);
  let paused=$state(true),error=$state(''),playbackError=$state(''),speed=$state(1),nextId=1,clipEnd:number|null=null;
  // Invalidate pending play promises on explicit user intent, not queued media events.
  let playbackEpoch=0;
  let events=$state<AnalysisEvent[]>([]),selectedId=$state<number|null>(null);
  let clipRanges=$state<Record<number,ClipRange>>({}),playlistIds=$state<number[]>([]);
  let clipStartSec=$state<number|undefined>(),clipEndSec=$state<number|undefined>(),clipError=$state('');
  let kindFilter=$state<EventKind|'all'>('all'),qualityFilter=$state<Quality|'all'>('all'),favorites=$state(false);
  let drawing=$state(false),markKind=$state<MarkKind>('arrow'),first=$state<Point|null>(null);
  let seeking=$state(false),mappingOpen=$state(false),pitchMode=$state<PitchPickMode|null>(null);
  let pitchDrafts=$state<Record<number,PitchMappingDraft>>({});
  let pitchOrientations=$state<Partial<Record<number,PitchOrientation>>>({}),overviewOpen=$state(false);
  let mappingError=$state('');
  type CaptureMode='start'|'end';
  let timedTracks=$state<Record<number,TimedAnnotation[]>>({}),timedOpen=$state(false),timedKind=$state<MarkKind>('arrow');
  let timedCapture=$state<{mode:CaptureMode;eventId:number;timeMs:number;kind:MarkKind}|null>(null);
  let timedStart=$state<{eventId:number;frame:AnnotationKeyframe}|null>(null),timedFirst=$state<Point|null>(null),timedError=$state('');
  let timedX1=$state<number|undefined>(25),timedY1=$state<number|undefined>(50),timedX2=$state<number|undefined>(65),timedY2=$state<number|undefined>(40);
  let startX=$state<number|undefined>(25),startY=$state<number|undefined>(50),endX=$state<number|undefined>(65),endY=$state<number|undefined>(40);
  const markLabels:Record<MarkKind,string>={arrow:'Βέλος',line:'Γραμμή',circle:'Κύκλος / έλλειψη',zone:'Ζώνη'};
  const selected=$derived(events.find(e=>e.id===selectedId));
  const visible=$derived(filterEvents(events,kindFilter,qualityFilter,favorites));
  const selectedClip=$derived(selected&&duration!==null?eventClipRange(selected,duration,clipRanges[selected.id]):null);
  const playlist=$derived(playlistEvents(events,playlistIds));
  const playlistIndex=$derived(playlist.findIndex(event=>event.id===selectedId));
  const summary=$derived(summarizeTags(events));
  $effect(()=>{clipStartSec=selectedClip?selectedClip.startMs/1000:undefined;clipEndSec=selectedClip?selectedClip.endMs/1000:undefined;clipError='';});
  const frameSelected=$derived(paused&&!!selected&&Math.abs(selected.timeMs-time)<=100);
  const mappingReady=$derived(paused&&!seeking&&!!selected&&Math.abs(selected.timeMs-time)<=2);
  const pitchDraft=$derived(selectedId===null?emptyPitchMapping():pitchDrafts[selectedId]??emptyPitchMapping());
  const selectedTracks=$derived(selectedId===null?[]:timedTracks[selectedId]??[]);
  const timedVisible=$derived(selectedClip&&!seeking?activeTimedMarks(selectedTracks,time,selectedClip):[]);
  const timedCaptureReady=$derived(paused&&!seeking&&selectedId!==null&&selectedClip!==null&&time>=selectedClip.startMs&&time<=selectedClip.endMs&&selectedTracks.length<maximumTimedAnnotations);
  const timedEndReady=$derived(timedCaptureReady&&timedStart!==null&&timedStart.eventId===selectedId&&time>timedStart.frame.timeMs&&time-timedStart.frame.timeMs<=maximumTimedSpanMs);
  const overlayMarks=$derived([...(frameSelected&&selected?selected.marks.map(mark=>({mark,timed:false})):[]),...timedVisible.map(mark=>({mark,timed:true}))]);
  // Use the existing media clock. Schedule visual updates only during playback
  // with authored annotations, and cancel when the player pauses or unmounts.
  $effect(()=>{
    if(paused||!video||!selectedTracks.length)return;
    let frame=0,live=true;
    const tick=()=>{if(!live||!video||video.paused)return;sync();if(live&&video&&!video.paused)frame=requestAnimationFrame(tick);};
    frame=requestAnimationFrame(tick);
    return()=>{live=false;cancelAnimationFrame(frame);};
  });
  function pausePlayback(){++playbackEpoch;playbackError='';video?.pause();}
  function reset(){
    pausePlayback();if(url)URL.revokeObjectURL(url);
    // Attestation is per file attempt, never a reusable session permission.
    approved=false;
    url='';duration=null;events=[];selectedId=null;nextId=1;time=0;paused=true;
    clipRanges={};playlistIds=[];clipStartSec=undefined;clipEndSec=undefined;clipError='';
    drawing=false;first=null;clipEnd=null;speed=1;aspect=16/9;error='';
    seeking=false;mappingOpen=false;pitchMode=null;pitchDrafts={};pitchOrientations={};overviewOpen=false;mappingError='';
    kindFilter='all';qualityFilter='all';favorites=false;markKind='arrow';
    timedTracks={};timedOpen=false;timedKind='arrow';clearTimedDraft();timedX1=25;timedY1=50;timedX2=65;timedY2=40;
    startX=25;startY=50;endX=65;endY=40;
  }
  function close(){reset();onClose();}
  onMount(()=>{
    const hidden=()=>{if(document.visibilityState==='hidden')close();};
    const leave=()=>close();
    document.addEventListener('visibilitychange',hidden);window.addEventListener('pagehide',leave);
    return()=>{document.removeEventListener('visibilitychange',hidden);window.removeEventListener('pagehide',leave);
      pausePlayback();if(url)URL.revokeObjectURL(url);};
  });
  function fileChosen(e:Event){
    const input=e.currentTarget as HTMLInputElement,file=input.files?.[0];input.value='';
    if(!approved||!file)return;
    reset();
    if(!validVideoFile(file)){error='Επίλεξε τοπικό MP4, WebM, MOV ή Ogg έως 2 GB.';return;}
    url=URL.createObjectURL(file);
  }
  function metadata(){
    if(!video||!url)return;
    const value=durationMs(video.duration);
    if(value===null||video.videoWidth<1||video.videoHeight<1){failed();return;}
    duration=value;aspect=video.videoWidth/video.videoHeight;video.playbackRate=speed;
  }
  function failed(){reset();error='Το βίντεο δεν υποστηρίζεται ή υπερβαίνει τη διάρκεια των 3 ωρών.';}
  function sync(){
    if(!video||duration===null)return;
    const ms=videoTimeMs(video.currentTime,duration);if(ms===null)return;
    time=ms;paused=video.paused;seeking=video.seeking;
    if(clipEnd!==null&&time>=clipEnd){const end=clipEnd;clipEnd=null;pausePlayback();paused=true;
      if(time>end){video.currentTime=end/1000;time=end;seeking=video.seeking;}}
    if(!paused||!selected||Math.abs(selected.timeMs-time)>100){drawing=false;first=null;}
    if(!paused||seeking||!selected||Math.abs(selected.timeMs-time)>2)pitchMode=null;
    if(timedCapture&&(!paused||seeking||timedCapture.eventId!==selectedId||Math.abs(timedCapture.timeMs-time)>2))cancelTimedCapture();
  }
  function seek(ms:number){
    if(!video||duration===null||!Number.isFinite(ms)||ms<0||ms>duration)return;
    pausePlayback();clipEnd=null;drawing=false;first=null;pitchMode=null;mappingError='';cancelTimedCapture();video.currentTime=ms/1000;seeking=video.seeking;time=ms;paused=true;
  }
  function selectEvent(id:number){if(selectedId!==id)clearTimedDraft();selectedId=id;}
  function jump(id:number){const event=events.find(row=>row.id===id);if(!event)return;selectEvent(id);seek(event.timeMs);}
  function tag(kind:EventKind){
    if(!video||duration===null||events.length>=maximumEvents)return;
    const ms=videoTimeMs(video.currentTime,duration);if(ms===null)return;
    const row=createEvent(nextId,ms,duration,kind);if(!row)return;
    nextId++;events=[...events,row];selectEvent(row.id);seek(ms);
  }
  function edit(patch:Partial<Pick<AnalysisEvent,'note'|'quality'|'favorite'|'marks'>>){
    if(!selected)return;events=events.map(row=>row.id===selectedId?{...row,...patch}:row);
  }
  function remove(){
    if(!selected||!window.confirm('Να διαγραφεί η φάση μαζί με τις σημειώσεις και τα σχέδιά της; Η διαγραφή δεν αναιρείται.'))return;
    const id=selected.id;pausePlayback();events=events.filter(row=>row.id!==id);
    const next={...pitchDrafts};delete next[id];pitchDrafts=next;clearOrientation(id);
    const ranges={...clipRanges};delete ranges[id];clipRanges=ranges;playlistIds=playlistIds.filter(value=>value!==id);
    const tracks={...timedTracks};delete tracks[id];timedTracks=tracks;clearTimedDraft();
    selectedId=null;drawing=false;first=null;clipEnd=null;pitchMode=null;mappingError='';}
  async function play(){
    const node=video,source=url;if(!node||!source||duration===null)return;
    const attempt=++playbackEpoch;playbackError='';
    try{await node.play();}catch{
      // Retain the requested clip boundary for an ordinary playback retry.
      // An obsolete request must never alter a newer intent or replacement file.
      if(attempt===playbackEpoch&&video===node&&url===source){
        playbackError='Η αναπαραγωγή δεν είναι διαθέσιμη.';
      }
    }
  }
  async function playEvent(id:number){
    const event=events.find(row=>row.id===id);
    if(!video||duration===null||!event)return;
    const clip=eventClipRange(event,duration,clipRanges[id]);if(!clip)return;
    selectEvent(id);seek(clip.startMs);clipEnd=clip.endMs;await play();
  }
  async function playClip(){if(selectedId!==null)await playEvent(selectedId);}
  function applyClipRange(){
    if(!selected||duration===null||!paused)return;
    const start=clipStartSec,end=clipEndSec;
    const range=typeof start==='number'&&typeof end==='number'&&Number.isFinite(start)&&Number.isFinite(end)&&start>=0&&end>=0
      ?validateClipRange(selected,duration,Math.round(start*1000),Math.round(end*1000)):null;
    if(!range){clipError='Το απόσπασμα πρέπει να περιλαμβάνει τη σήμανση, να βρίσκεται μέσα στο βίντεο και να έχει διάρκεια έως 120″.';return;}
    if(selectedTracks.some(track=>!annotationWithinClip(track,range))){clipError='Τα νέα όρια αποκλείουν κινούμενη σήμανση. Αφαίρεσέ την πρώτα ή κράτησε τα υπάρχοντα όρια.';return;}
    pausePlayback();clearTimedDraft();clipEnd=null;clipRanges={...clipRanges,[selected.id]:range};clipError='';
  }
  function defaultClip(){
    if(!selected||!paused||duration===null)return;
    const range=eventClipRange(selected,duration);
    if(!range||selectedTracks.some(track=>!annotationWithinClip(track,range))){clipError='Τα προεπιλεγμένα όρια αποκλείουν κινούμενη σήμανση. Αφαίρεσέ την πρώτα.';return;}
    pausePlayback();clearTimedDraft();clipEnd=null;const next={...clipRanges};delete next[selected.id];clipRanges=next;
    clipStartSec=range.startMs/1000;clipEndSec=range.endMs/1000;clipError='';
  }
  function togglePlaylist(id:number){
    if(!events.some(event=>event.id===id))return;
    playlistIds=playlistIds.includes(id)?playlistIds.filter(value=>value!==id):[...playlistIds,id];
  }
  function stepPlaylist(direction:-1|1){
    const index=playlistIndex<0?(direction===1?0:-1):playlistIndex+direction;
    const event=playlist[index];if(event)void playEvent(event.id);
  }
  function setSpeed(e:Event){const v=Number((e.currentTarget as HTMLSelectElement).value);if(v!==.25&&v!==.5&&v!==1&&v!==2)return;speed=v;if(video)video.playbackRate=v;}
  function addMark(from:Point,to:Point){
    if(!frameSelected||!selected||selected.marks.length>=maximumMarks)return;
    const mark=createMark(markKind,from,to);
    if(mark){edit({marks:[...selected.marks,mark]});first=null;drawing=false;error='';}
    else error='Επίλεξε δύο διαφορετικά σημεία με επαρκή απόσταση.';
  }
  function pick(e:MouseEvent){
    if(e.detail===0||(!timedCapture&&((!drawing&&!pitchMode)||!frameSelected)))return;
    const box=(e.currentTarget as HTMLElement).getBoundingClientRect();
    const p=normalizedPoint(e.clientX-box.left,e.clientY-box.top,box.width,box.height);if(!p)return;
    if(timedCapture){if(timedFirst)finishTimedCapture(timedFirst,p);else timedFirst=p;return;}
    if(pitchMode){pickPitch(p);return;}
    if(first)addMark(first,p);else first=p;
  }
  function cancelTimedCapture(){timedCapture=null;timedFirst=null;}
  function clearTimedDraft(){cancelTimedCapture();timedStart=null;timedError='';}
  function settledTimedTime(){
    if(!video||!video.paused||video.seeking||duration===null||!selectedClip||selectedId===null)return null;
    const current=videoTimeMs(video.currentTime,duration);
    return current!==null&&current>=selectedClip.startMs&&current<=selectedClip.endMs?current:null;
  }
  function beginTimedCapture(mode:CaptureMode){
    const current=settledTimedTime();
    if(current===null||selectedId===null||!timedCaptureReady)return;
    if(mode==='end'&&(!timedStart||timedStart.eventId!==selectedId||current<=timedStart.frame.timeMs||current-timedStart.frame.timeMs>maximumTimedSpanMs)){
      timedError='Επίλεξε μεταγενέστερο καρέ μέσα σε 10″ από το αρχικό.';return;
    }
    drawing=false;first=null;pitchMode=null;timedFirst=null;timedError='';
    timedCapture={mode,eventId:selectedId,timeMs:current,kind:mode==='end'&&timedStart?timedStart.frame.mark.kind:timedKind};
  }
  function finishTimedCapture(a:Point,b:Point){
    const capture=timedCapture,current=settledTimedTime();
    if(!capture||current===null||selectedId!==capture.eventId||Math.abs(current-capture.timeMs)>2||!selectedClip||selectedTracks.length>=maximumTimedAnnotations){
      cancelTimedCapture();timedError='Το καρέ άλλαξε. Επίλεξε ξανά το καρέ.';return;
    }
    const mark=createMark(capture.kind,a,b);
    const frame=mark?annotationKeyframe(capture.timeMs,mark,selectedClip):null;
    if(!frame){timedError='Μη έγκυρα σημεία. Επίλεξε δύο διαφορετικές θέσεις.';timedFirst=null;return;}
    if(capture.mode==='start'){
      timedStart={eventId:capture.eventId,frame};
    }else{
      const track=timedStart?.eventId===capture.eventId?createTimedAnnotation(timedStart.frame,frame,selectedClip):null;
      if(!track){timedError='Τα δύο καρέ πρέπει να έχουν ίδια μορφή και έγκυρο χρονικό διάστημα.';return;}
      timedTracks={...timedTracks,[capture.eventId]:[...selectedTracks,track]};timedStart=null;
    }
    cancelTimedCapture();timedError='';
  }
  function keyboardTimed(){
    if(timedX1===undefined||timedY1===undefined||timedX2===undefined||timedY2===undefined)return;
    const a=normalizedPoint(timedX1,timedY1,100,100),b=normalizedPoint(timedX2,timedY2,100,100);
    if(a&&b)finishTimedCapture(a,b);else timedError='Οι συντεταγμένες πρέπει να είναι μεταξύ 0 και 100.';
  }
  function removeTimed(index:number){
    if(selectedId===null||index<0||index>=selectedTracks.length)return;
    timedTracks={...timedTracks,[selectedId]:selectedTracks.filter((_,i)=>i!==index)};
  }
  function choosePitchMode(mode:PitchPickMode|null){
    if(mode&&!mappingReady)return;
    drawing=false;first=null;cancelTimedCapture();pitchMode=mode;mappingError='';
  }
  function pickPitch(point:Point){
    if(!pitchMode||!mappingReady||selectedId===null)return;
    const next=applyPitchPick(pitchDraft,pitchMode,point);
    if(!next){mappingError='Μη έγκυρο σημείο. Ελέγξτε τη σειρά γωνιών ή επιλέξτε σημείο μέσα στο γήπεδο.';return;}
    pitchDrafts={...pitchDrafts,[selectedId]:next};clearOrientation(selectedId);mappingError='';
    if(pitchMode!=='corner'||next.corners.length===4)pitchMode=null;
  }
  function resetPitch(){
    if(selectedId===null)return;
    const next={...pitchDrafts};delete next[selectedId];pitchDrafts=next;clearOrientation(selectedId);pitchMode=null;mappingError='';
  }
  function clearOrientation(id:number){const next={...pitchOrientations};delete next[id];pitchOrientations=next;}
  function confirmOrientation(value:PitchOrientation|null){
    if(selectedId===null||!mappingReady||!mappedPitchEvent(pitchDraft))return;
    if(value==='reference'||value==='rotated')pitchOrientations={...pitchOrientations,[selectedId]:value};
    else clearOrientation(selectedId);
  }
  function keyboardMark(){
    if(startX===undefined||startY===undefined||endX===undefined||endY===undefined)return;
    const a=normalizedPoint(startX,startY,100,100),b=normalizedPoint(endX,endY,100,100);if(a&&b)addMark(a,b);
  }
  function keys(e:KeyboardEvent){
    if(e.altKey||e.ctrlKey||e.metaKey||e.repeat)return;
    const index=Number(e.key)-1;
    if(/^[1-8]$/.test(e.key)&&eventKinds[index]){e.preventDefault();tag(eventKinds[index]);}
  }
</script>
<section class="analysis-studio" aria-label={trainingContext?'Ανάλυση βίντεο προπόνησης':'Ανάλυση βίντεο αγώνα'} data-testid="match-analysis-studio" data-context-kind={trainingContext?'training':'match'}>
  <header><div><p class="eyebrow">ΛΕΥΤΕΡΙΑ · {trainingContext?'TRAINING ANALYSIS':'MATCH ANALYSIS'}</p><h2>{trainingContext?'Ανάλυση βίντεο προπόνησης':'Ανάλυση βίντεο'}</h2></div><button type="button" onclick={close}>Κλείσιμο &amp; εκκαθάριση</button></header>
  {#if trainingContext}<p class="hint" data-testid="analysis-training-context"><strong>{trainingContext.title}</strong> · <time datetime={trainingContext.date}>{trainingContext.date}</time> · Πλαίσιο προβολής μόνο, χωρίς αποθήκευση ή σύνδεση του αρχείου με την προπόνηση.</p>{/if}
  <p class="notice">Δοκιμαστική τοπική ανάλυση για προσωπικό. Μόνο συνθετικό ή εγκεκριμένο υλικό ενηλίκων. Δεν αποστέλλεται, αποθηκεύεται ή συνδέεται με επίσημα στατιστικά. Το κλείσιμο ή η αποχώρηση από τη σελίδα διαγράφει την προσωρινή ανάλυση.</p>
  {#if !url}
    <label class="confirm"><input type="checkbox" bind:checked={approved}/> Επιβεβαιώνω ότι το υλικό είναι συνθετικό ή εγκεκριμένο υλικό ενηλίκων, χωρίς ανηλίκους.</label>
    {#if approved}<label>Τοπικό βίντεο <input type="file" accept="video/mp4,video/webm,video/quicktime,video/ogg" onchange={fileChosen} data-testid="analysis-video-input"/></label>{/if}
  {:else}
    <div class="video-frame" style:aspect-ratio={aspect}>
      <!-- svelte-ignore a11y_media_has_caption (Local analyst-selected media; no captions are generated.) -->
      <video bind:this={video} src={url} playsinline preload="metadata" onloadedmetadata={metadata}
        ontimeupdate={sync} onseeking={sync} onseeked={sync} onplay={sync} onpause={sync} onended={sync} onerror={failed} data-testid="analysis-video"></video>
      {#if frameSelected||timedVisible.length||timedCapture}
        <svg class="marks" viewBox="0 0 1000 1000" preserveAspectRatio="none" aria-hidden="true">
          {#each overlayMarks as row}
            {@const mark=row.mark}{@const color=row.timed?'#65e7db':'#f6c231'}
            {@const x=mark.from.x*1000}{@const y=mark.from.y*1000}{@const x2=mark.to.x*1000}{@const y2=mark.to.y*1000}
            <g data-testid={row.timed?'analysis-timed-mark':undefined}>
            {#if mark.kind==='zone'}<rect x={Math.min(x,x2)} y={Math.min(y,y2)} width={Math.abs(x2-x)} height={Math.abs(y2-y)} fill={color+'33'} stroke={color} stroke-width="3" vector-effect="non-scaling-stroke"/>
            {:else if mark.kind==='circle'}<ellipse cx={(x+x2)/2} cy={(y+y2)/2} rx={Math.abs(x2-x)/2} ry={Math.abs(y2-y)/2} fill="none" stroke={color} stroke-width="3" vector-effect="non-scaling-stroke"/>
            {:else}
              <line x1={x} y1={y} x2={x2} y2={y2} stroke={color} stroke-width="4" vector-effect="non-scaling-stroke"/>
              {#if mark.kind==='arrow'}<path d={`M${x2-24*Math.cos(Math.atan2(y2-y,x2-x)-.55)} ${y2-24*Math.sin(Math.atan2(y2-y,x2-x)-.55)} L${x2} ${y2} L${x2-24*Math.cos(Math.atan2(y2-y,x2-x)+.55)} ${y2-24*Math.sin(Math.atan2(y2-y,x2-x)+.55)}`} fill="none" stroke={color} stroke-width="4" vector-effect="non-scaling-stroke"/>{/if}
            {/if}
            </g>
          {/each}
          {#if timedCapture&&timedFirst}<circle cx={timedFirst.x*1000} cy={timedFirst.y*1000} r="9" fill="#65e7db"/>{/if}
          {#if drawing&&first}<circle cx={first.x*1000} cy={first.y*1000} r="9" fill="#fff"/>{/if}
          {#if mappingOpen&&mappingReady}
            {#if pitchDraft.corners.length>1}<polyline points={[...pitchDraft.corners,...(pitchDraft.corners.length===4?[pitchDraft.corners[0]]:[])].map(p=>p.x*1000+','+p.y*1000).join(' ')} fill="none" stroke="#65e7db" stroke-width="3" stroke-dasharray="6 4" vector-effect="non-scaling-stroke"/>{/if}
            {#each pitchDraft.corners as corner,i}<circle cx={corner.x*1000} cy={corner.y*1000} r="9" fill="#65e7db"/><text x={corner.x*1000+13} y={corner.y*1000-13} fill="#fff" font-size="25">{i+1}</text>{/each}
            {#if pitchDraft.origin}<circle cx={pitchDraft.origin.x*1000} cy={pitchDraft.origin.y*1000} r="10" fill="#fff"/>{/if}
            {#if pitchDraft.origin&&pitchDraft.target}<line x1={pitchDraft.origin.x*1000} y1={pitchDraft.origin.y*1000} x2={pitchDraft.target.x*1000} y2={pitchDraft.target.y*1000} stroke="#65e7db" stroke-width="3" vector-effect="non-scaling-stroke"/><circle cx={pitchDraft.target.x*1000} cy={pitchDraft.target.y*1000} r="9" fill="#65e7db"/>{/if}
          {/if}
        </svg>
        {#if (drawing&&frameSelected)||(pitchMode&&mappingReady)||(timedCapture&&timedCaptureReady)}<button type="button" class="draw-target" aria-label="Επιλογή σημείων στο βίντεο. Για πληκτρολόγιο χρησιμοποιήστε τα πεδία συντεταγμένων." onclick={pick}></button>{/if}
      {/if}
    </div>
    {#if pitchMode&&mappingReady}<p role="status" class="hint">{pitchMode==='corner'?'Γωνία '+(pitchDraft.corners.length+1)+': '+pitchCornerNames[pitchDraft.corners.length]:pitchMode==='origin'?'Επίλεξε το αρχικό σημείο στο έδαφος.':'Επίλεξε το τελικό σημείο στο έδαφος.'}</p>{/if}
    <div class="tools">
      <button type="button" disabled={duration===null} onclick={()=>paused?void play():pausePlayback()}>{paused?'Αναπαραγωγή':'Παύση'}</button>
      <span data-testid="analysis-time">{clockText(time)} / {duration===null?'—':clockText(duration)}</span>
      <label>Ταχύτητα <select aria-label="Ταχύτητα" value={speed} onchange={setSpeed}><option value={.25}>0.25×</option><option value={.5}>0.5×</option><option value={1}>1×</option><option value={2}>2×</option></select></label>
      <button type="button" onclick={reset}>Αφαίρεση βίντεο</button>
    </div>
    {#if duration!==null}
      <label>Χρόνος βίντεο <input type="range" aria-label="Χρόνος βίντεο" min="0" max={duration} step="1" value={time} oninput={e=>seek(Number(e.currentTarget.value))}/></label>
      <fieldset><legend>Σήμανση φάσεων · 1–8
        <ContextHint label="Συντομεύσεις σήμανσης φάσεων" text="Τα πλήκτρα 1–8 λειτουργούν όταν είναι επιλεγμένο ένα κουμπί σήμανσης. Οι χρόνοι αναφέρονται στο αρχείο, όχι στο επίσημο χρονόμετρο αγώνα."/>
      </legend>
        <div class="tags">{#each eventKinds as item,i}<button type="button" disabled={events.length>=maximumEvents} onclick={()=>tag(item)} onkeydown={keys}><small>{i+1}</small> {eventLabels[item]}</button>{/each}</div>
      </fieldset>
      <div class="tools">
        <label>Φάση <select aria-label="Φάση" bind:value={kindFilter}><option value="all">Όλες</option>{#each eventKinds as item}<option value={item}>{eventLabels[item]}</option>{/each}</select></label>
        <label>Αξιολόγηση <select aria-label="Αξιολόγηση" bind:value={qualityFilter}><option value="all">Όλες</option><option value="neutral">Ουδέτερο</option><option value="positive">Θετικό</option><option value="review">Για συζήτηση</option></select></label>
        <label class="confirm"><input type="checkbox" bind:checked={favorites}/> Αγαπημένες</label>
      </div>
      <p class="hint">{visible.length} / {events.length} σημάνσεις · Προσωρινές καταγραφές αναλυτή</p>
      <div class="event-list" data-testid="analysis-event-list">
        {#each visible as event (event.id)}<button type="button" aria-pressed={selectedId===event.id} onclick={()=>jump(event.id)}>{clockText(event.timeMs)} · {eventLabels[event.kind]}{event.favorite?' ★':''}</button>
        {:else}<p>Δεν υπάρχουν σημάνσεις για τα φίλτρα.</p>{/each}
      </div>
      {#if events.length}
        <details class="review-summary"><summary>Σύνοψη σημάνσεων</summary>
          <p class="hint">Μετρήσεις χειροκίνητων σημάνσεων, όχι επίσημα στατιστικά αγώνα ή αξιολόγηση παικτών.</p>
          <p data-testid="analysis-tag-summary">Σύνολο {summary.total} · Θετικές {summary.positive} · Για συζήτηση {summary.review} · Αγαπημένες {summary.favorites}</p>
          <div class="summary-grid">{#each eventKinds as kind}<span>{eventLabels[kind]} <strong>{summary.byKind[kind]}</strong></span>{/each}</div>
        </details>
      {/if}
      {#if events.length}
        <button type="button" aria-expanded={overviewOpen} data-testid="analysis-event-map-open" onclick={()=>overviewOpen=!overviewOpen}>Χάρτης σημάνσεων</button>
        {#if overviewOpen}<MatchEventOverview events={visible} drafts={pitchDrafts} orientations={pitchOrientations} onJump={jump}/>{/if}
      {/if}
      <section class="presentation" aria-label="Λίστα παρουσίασης" data-testid="analysis-playlist">
        <div class="analysis-heading">
          <h3>Λίστα παρουσίασης · {playlist.length}</h3>
          <ContextHint label="Λίστα παρουσίασης" text="Επίλεξε και ταξινόμησε φάσεις για παρουσίαση στο ίδιο βίντεο. Δεν εξάγονται αρχεία."/>
        </div>
        {#if playlist.length}
          <div class="tools">
            <button type="button" disabled={playlistIndex<=0} onclick={()=>stepPlaylist(-1)}>Προηγούμενο απόσπασμα</button>
            <button type="button" disabled={playlistIndex>=playlist.length-1} onclick={()=>stepPlaylist(1)}>Επόμενο απόσπασμα</button>
          </div>
          <ol class="playlist-list">{#each playlist as event,i (event.id)}
            <li data-testid="analysis-playlist-row" data-event-id={event.id}>
              <button type="button" class="playlist-play" aria-pressed={selectedId===event.id} onclick={()=>void playEvent(event.id)}>{i+1}. {clockText(event.timeMs)} · {eventLabels[event.kind]}</button>
              <button type="button" aria-label={'Μετακίνηση πάνω '+(i+1)} disabled={i===0} onclick={()=>playlistIds=movePlaylistEntry(playlistIds,event.id,-1)}>↑</button>
              <button type="button" aria-label={'Μετακίνηση κάτω '+(i+1)} disabled={i===playlist.length-1} onclick={()=>playlistIds=movePlaylistEntry(playlistIds,event.id,1)}>↓</button>
              <button type="button" aria-label={'Αφαίρεση από τη λίστα '+(i+1)} onclick={()=>togglePlaylist(event.id)}>×</button>
            </li>
          {/each}</ol>
        {:else}<p>Πρόσθεσε επιλεγμένες φάσεις από τις σημάνσεις.</p>{/if}
      </section>
      {#if selected}
        <article class="event-detail">
          <h3>{eventLabels[selected.kind]} · {clockText(selected.timeMs)}</h3>
          <div class="tools"><button type="button" onclick={()=>jump(selected!.id)}>Πάγωμα φάσης</button><button type="button" disabled={!selectedClip} onclick={()=>void playClip()}>{clipRanges[selected.id]?'Προβολή αποσπάσματος':'Προβολή ±5″'}</button>
            <button type="button" aria-pressed={playlistIds.includes(selected.id)} onclick={()=>togglePlaylist(selected!.id)}>{playlistIds.includes(selected.id)?'Αφαίρεση από παρουσίαση':'Προσθήκη στην παρουσίαση'}</button>
            <button type="button" aria-pressed={selected.favorite} onclick={()=>edit({favorite:!selected?.favorite})}>★ Αγαπημένη</button><button type="button" data-danger onclick={remove}>Διαγραφή</button></div>
          <label>Σημείωση (χωρίς προσωπικά στοιχεία)<textarea maxlength="300" rows="2" value={selected.note} oninput={e=>edit({note:e.currentTarget.value})}></textarea></label>
          <label>Χαρακτηρισμός <select aria-label="Χαρακτηρισμός" value={selected.quality} onchange={e=>edit({quality:e.currentTarget.value as Quality})}><option value="neutral">Ουδέτερο</option><option value="positive">Θετικό</option><option value="review">Για συζήτηση</option></select></label>
          {#if selectedClip}
            <details class="clip-controls"><summary>Προσαρμογή αποσπάσματος</summary>
              <p class="hint">Χρόνος στο αρχικό αρχείο. Η περιοχή πρέπει να περιλαμβάνει τη σήμανση. Μέγιστη διάρκεια {maximumClipMs/1000}″.</p>
              <p data-testid="analysis-clip-range">{clockText(selectedClip.startMs)} – {clockText(selectedClip.endMs)}</p>
              <div class="coords">
                <label>Αρχή (δευτ.)<input aria-label="Αρχή αποσπάσματος (δευτ.)" type="number" min="0" max={duration/1000} step=".001" bind:value={clipStartSec} disabled={!paused}/></label>
                <label>Τέλος (δευτ.)<input aria-label="Τέλος αποσπάσματος (δευτ.)" type="number" min="0" max={duration/1000} step=".001" bind:value={clipEndSec} disabled={!paused}/></label>
                <button type="button" disabled={!paused} onclick={()=>clipStartSec=time/1000}>Τρέχων χρόνος ως αρχή</button>
                <button type="button" disabled={!paused} onclick={()=>clipEndSec=time/1000}>Τρέχων χρόνος ως τέλος</button>
                <button type="button" disabled={!paused} onclick={applyClipRange}>Εφαρμογή ορίων</button>
                <button type="button" disabled={!paused} onclick={defaultClip}>Επαναφορά ±5″</button>
              </div>
              {#if clipError}<p role="alert">{clipError}</p>{/if}
            </details>
          {/if}
          <h3>Σχεδίαση στο παγωμένο καρέ</h3>
          <div class="tools"><label>Στοιχείο <select aria-label="Στοιχείο" bind:value={markKind}>{#each markKinds as k}<option value={k}>{markLabels[k]}</option>{/each}</select></label>
            <button type="button" disabled={!frameSelected||selected.marks.length>=maximumMarks} aria-pressed={drawing} onclick={()=>{pitchMode=null;cancelTimedCapture();drawing=!drawing;first=null;}}>{drawing?'Ακύρωση σχεδίασης':'Σχεδίασε δύο σημεία'}</button>
            <button type="button" disabled={!selected.marks.length} onclick={()=>edit({marks:selected?.marks.slice(0,-1)??[]})}>Αναίρεση σχεδίου</button></div>
          {#if drawing}<p class="hint">{first?'Επίλεξε το δεύτερο σημείο.':'Επίλεξε το πρώτο σημείο στο βίντεο.'}</p>{/if}
          <details><summary>Συντεταγμένες για πληκτρολόγιο (%)</summary><div class="coords">
            <label>X1<input type="number" min="0" max="100" bind:value={startX}/></label><label>Y1<input type="number" min="0" max="100" bind:value={startY}/></label>
            <label>X2<input type="number" min="0" max="100" bind:value={endX}/></label><label>Y2<input type="number" min="0" max="100" bind:value={endY}/></label>
            <button type="button" disabled={!frameSelected||selected.marks.length>=maximumMarks} onclick={keyboardMark}>Προσθήκη σχεδίου</button></div></details>
          <p data-testid="analysis-mark-count">{selected.marks.length} / {maximumMarks} στοιχεία · Στατικό καρέ, όχι παρακολούθηση παίκτη.</p>
          <button type="button" aria-expanded={timedOpen} data-testid="analysis-timed-open" onclick={()=>{timedOpen=!timedOpen;if(!timedOpen)clearTimedDraft();}}>Κινούμενες σημάνσεις</button>
          {#if timedOpen}
            <section class="timed-panel" aria-label="Χειροκίνητες κινούμενες σημάνσεις" data-testid="analysis-timed-editor">
              <h3>Κινούμενες σημάνσεις · 2 καρέ</h3>
              <p class="hint">Σχεδίασε ένα στοιχείο στο αρχικό και στο τελικό καρέ του ίδιου πλάνου. Η κίνηση μεταξύ των δύο θέσεων είναι ενδεικτική, όχι αυτόματη παρακολούθηση παίκτη. Μόνο έως 10″ μέσα στο επιλεγμένο απόσπασμα.</p>
              <label>Τύπος κινούμενης σήμανσης <select aria-label="Τύπος κινούμενης σήμανσης" bind:value={timedKind} disabled={!!timedStart||!!timedCapture}>{#each markKinds as kind}<option value={kind}>{markLabels[kind]}</option>{/each}</select></label>
              <p class="hint">Τρέχων χρόνος: {clockText(time)} · {selectedTracks.length} / {maximumTimedAnnotations} κινούμενες σημάνσεις</p>
              <div class="tools">
                <button type="button" disabled={!timedCaptureReady||!!timedCapture} onclick={()=>beginTimedCapture('start')}>Ορισμός αρχικού καρέ</button>
                <button type="button" disabled={!timedEndReady||!!timedCapture} onclick={()=>beginTimedCapture('end')}>Ορισμός τελικού καρέ</button>
                <button type="button" disabled={!timedStart&&!timedCapture} onclick={clearTimedDraft}>Εκκαθάριση πρόχειρου</button>
              </div>
              {#if timedStart}<p data-testid="analysis-timed-start">Αρχικό καρέ: {clockText(timedStart.frame.timeMs)} · {markLabels[timedStart.frame.mark.kind]}. Μετακινήσου σε επόμενο καρέ με τη γραμμή χρόνου.</p>{/if}
              {#if timedCapture}
                <p class="hint" role="status">{timedCapture.mode==='start'?'Αρχικό':'Τελικό'} καρέ · {timedFirst?'Επίλεξε το δεύτερο σημείο.':'Επίλεξε δύο σημεία επάνω στο βίντεο ή συμπλήρωσε τις συντεταγμένες.'}</p>
                <div class="coords">
                  <label>X1 (%)<input type="number" aria-label="Κίνηση X1 (%)" min="0" max="100" step="any" bind:value={timedX1}/></label>
                  <label>Y1 (%)<input type="number" aria-label="Κίνηση Y1 (%)" min="0" max="100" step="any" bind:value={timedY1}/></label>
                  <label>X2 (%)<input type="number" aria-label="Κίνηση X2 (%)" min="0" max="100" step="any" bind:value={timedX2}/></label>
                  <label>Y2 (%)<input type="number" aria-label="Κίνηση Y2 (%)" min="0" max="100" step="any" bind:value={timedY2}/></label>
                  <button type="button" disabled={!timedCaptureReady} onclick={keyboardTimed}>Καταχώριση κινούμενου καρέ</button>
                  <button type="button" onclick={cancelTimedCapture}>Ακύρωση επιλογής καρέ</button>
                </div>
              {/if}
              {#if timedError}<p role="alert">{timedError}</p>{/if}
              <ol class="timed-list">{#each selectedTracks as track,i}
                <li data-testid="analysis-timed-row">
                  <strong>{markLabels[track.start.mark.kind]} · {clockText(track.start.timeMs)} – {clockText(track.end.timeMs)}</strong>
                  <div class="tools"><button type="button" onclick={()=>seek(track.start.timeMs)}>Αρχικό καρέ {i+1}</button><button type="button" onclick={()=>seek(track.end.timeMs)}>Τελικό καρέ {i+1}</button><button type="button" onclick={()=>removeTimed(i)}>Αφαίρεση κίνησης {i+1}</button></div>
                </li>
              {/each}</ol>
              <p class="hint">Η αλλαγή ορίων αποσπάσματος δεν επιτρέπεται να κόψει υπάρχουσα κινούμενη σήμανση. Η προβολή κίνησης χρησιμοποιεί τον χρόνο του αρχικού βίντεο.</p>
            </section>
          {/if}
          <button type="button" aria-expanded={mappingOpen} data-testid="analysis-pitch-mapping-open" onclick={()=>{mappingOpen=!mappingOpen;choosePitchMode(null);}}>Χαρτογράφηση γηπέδου</button>
          {#if mappingOpen}{#key selected.id}<MatchPitchMapping draft={pitchDraft} orientation={pitchOrientations[selected.id]} enabled={mappingReady} mode={pitchMode} error={mappingError} onMode={choosePitchMode} onPick={pickPitch} onReset={resetPitch} onOrientation={confirmOrientation}/>{/key}{/if}
        </article>
      {/if}
    {/if}
  {/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if playbackError}<p role="alert">{playbackError}</p>{/if}
</section>
<style>
  button[data-danger]{color:var(--admin-error-ink,#ffb7b2);background:var(--admin-error-fill,#331e1e)}
  .analysis-heading{display:flex;align-items:center;gap:6px;min-width:0}
  .analysis-studio{display:grid;gap:12px;min-width:0;padding:14px;border:1px solid #8e793d;border-radius:12px;background:var(--lf-surface,var(--admin-soft,#171d21));color:var(--lf-text,var(--admin-text,#fff))}
  header,.tools{display:flex;flex-wrap:wrap;gap:9px;align-items:center;justify-content:space-between}h2,h3,p{margin:0}.eyebrow,.hint,.notice{font-size:.8rem;line-height:1.55}.eyebrow{font-weight:800;letter-spacing:.08em;color:var(--lf-accent,var(--admin-gold,#f6c231))}
  label{display:grid;gap:5px;min-width:0;font-size:.85rem}.confirm{display:flex;align-items:center;gap:8px}.confirm input{width:20px;min-height:20px}
  button,input,select,textarea{font:inherit;min-height:44px;min-width:0;max-width:100%;box-sizing:border-box;border:1px solid #86764b;border-radius:7px;background:var(--lf-elevated,var(--admin-soft,#20272c));color:inherit;padding:8px}
  button{cursor:pointer}button:disabled{opacity:.5;cursor:default}button[aria-pressed=true]{background:var(--lf-accent,var(--admin-gold,#f6c231));color:#171717;font-weight:700}button:focus-visible,input:focus-visible,select:focus-visible,textarea:focus-visible{outline:2px solid #f6c231;outline-offset:2px}
  .video-frame{position:relative;width:100%;max-width:100%;overflow:hidden;background:#101414}.video-frame video{display:block;width:100%;height:100%;object-fit:contain}
  .marks,.draw-target{position:absolute;inset:0;width:100%;height:100%}.marks{pointer-events:none}.draw-target{border:0;background:transparent;cursor:crosshair}
  fieldset{margin:0;padding:10px;min-width:0;border:1px solid #86764b;border-radius:8px}legend{font-weight:700}.tags{display:grid;grid-template-columns:repeat(auto-fit,minmax(110px,1fr));gap:7px;margin-bottom:8px}
  .event-list{display:flex;gap:7px;flex-wrap:wrap;max-height:240px;overflow:auto}.event-detail{display:grid;gap:10px;padding:12px;border:1px solid #86764b;border-radius:8px}.coords{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;margin-top:8px}.coords button{grid-column:1/-1}textarea{width:100%}summary{cursor:pointer;padding:9px 0}
  .presentation,.review-summary,.clip-controls,.timed-panel{display:grid;gap:8px;min-width:0;padding:10px;border:1px solid #86764b;border-radius:8px}
  .playlist-list{display:grid;gap:6px;list-style:none;padding:0;margin:0}.playlist-list li{display:flex;flex-wrap:wrap;gap:5px}.playlist-play{flex:1;min-width:120px;text-align:left}.summary-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(110px,1fr));gap:5px}.summary-grid span{display:flex;justify-content:space-between;padding:6px;border:1px solid #86764b;border-radius:6px;font-size:.85rem}
  .timed-list{display:grid;gap:8px;list-style:none;padding:0;margin:0}.timed-list li{display:grid;gap:6px;padding:8px;border:1px solid #86764b;border-radius:6px}.timed-list strong{font-size:.85rem}
</style>
