import {hasNativeVoiceBridge,nativeVoiceRoute} from './zev-native-route.ts';
import type {VoiceHost,VoiceLanguage} from './zev-voice.ts';
import {PcmCapture,speechChunks,speechRate as rate} from './zev-audio.ts';
import {playbackJaw,sampleVisemeTimeline,validateVisemeTimeline,type CatreenPlayback} from './catreen-speech.ts';

type VoiceCall=(operation:'transcribe'|'speak',payload:{language:VoiceLanguage;text?:string;audio?:string},
  signal:AbortSignal)=>Promise<{text?:string|null;audio?:string|null;visemes?:unknown}>;
type PrivateBridge={postMessage:(data:string)=>void;onmessage:((event:MessageEvent)=>void)|null};
type NativeWindow=Window & {LefteriaZev?:unknown;LefteriaZevPrivate?:PrivateBridge;LefteriaZevAuto?:PrivateBridge};
type AutoVoice={userId:string;restoring:boolean;ready:()=>void};
export function forgetNativeVoice(w:Window,userId:string){
  try{(w as NativeWindow).LefteriaZevAuto?.postMessage('forget:'+userId);}catch{/* Detached WebView. */}
}
/** Select explicitly before starting a session. Only the injected, authenticated
 * club API receives a spoken turn. No audio is stored between turns. */
export function privateVoiceHost(w:Window,call:VoiceCall,auto?:AutoVoice,
    detector?:((samples:Float32Array,hz:number)=>boolean)|null,canListen:()=>boolean=()=>true,
    canPlay:()=>boolean=()=>true,onPlayback?:(value:CatreenPlayback)=>void):VoiceHost|null{
  const Audio=(w as Window & typeof globalThis).AudioContext;
  const media=w.navigator.mediaDevices;
  if(!w.isSecureContext||!media?.getUserMedia||!Audio||w.top!==w)return null;
  const native=w as NativeWindow;
  const bridge=auto?native.LefteriaZevAuto:native.LefteriaZevPrivate;
  // An injected native surface must never fall back to unmediated web capture.
  const nativeAllowed=()=>!hasNativeVoiceBridge(w)||nativeVoiceRoute(w)&&typeof bridge?.postMessage==='function';
  if(!nativeAllowed())return null;
  let permission:Promise<void>|null=null;
  let deny:(()=>void)|undefined;
  function authorize(channel:PrivateBridge){
    if(permission)return permission;
    const id=w.crypto.randomUUID();
    permission=new Promise<void>((resolve,reject)=>{
      deny=()=>reject(Error('Private microphone denied'));
      channel.onmessage=event=>{
        if(event.data===id){deny=undefined;resolve();}
        if(event.data==='stop:'+id)interrupt();
      };
      channel.postMessage(auto?(auto.restoring?'resume:':'remember:')+auto.userId+':'+id:id);
    });
    return permission;
  }
  let context:AudioContext|null=null;
  let cancelCurrent:(()=>void)|undefined;
  function stop(){
    cancelCurrent?.();
    if(bridge&&permission){
      deny?.();deny=undefined;permission=null;bridge.onmessage=null;
      try{bridge.postMessage('stop');}catch{/* WebView detached. */}
    }
    const previous=context;context=null;
    if(previous)void previous.close().catch(()=>{});
    w.document.removeEventListener('visibilitychange',hide);
    w.removeEventListener('pagehide',interrupt);
  }
  function interrupt(){if(host.interrupted)host.interrupted();else stop();}
  function hide(){if(w.document.hidden)interrupt();}
  function open(){
    if(w.document.hidden||!nativeAllowed()||cancelCurrent)throw Error('Voice unavailable');
    if(!context){
      context=new Audio();
      w.document.addEventListener('visibilitychange',hide);
      w.addEventListener('pagehide',interrupt);
    }
    return context;
  }
  const host:VoiceHost={
    privateServer:true,localWake:!!detector,stop,
    available:async()=>'available',hasVoice:()=>true,install:async()=>false,
    listen(language,callbacks,_continuous,wakeOnly=false){
      const allowed=()=>!w.document.hidden&&nativeAllowed()&&canListen();
      if(!allowed())throw Error('Voice unavailable');
      const ctx=open(),controller=new AbortController(),signal=controller.signal;
      let stream:MediaStream|null=null,source:MediaStreamAudioSourceNode|null=null;
      let processor:ScriptProcessorNode|null=null,capture:PcmCapture|null=null;
      let timer=setTimeout(fail,30000);
      function disconnect(){
        clearTimeout(timer);
        if(processor){processor.onaudioprocess=null;processor.disconnect();processor=null;}
        source?.disconnect();source=null;
        stream?.getTracks().forEach(track=>{track.onended=null;track.stop();});stream=null;
      }
      function finish(error=false){
        if(signal.aborted)return;
        controller.abort();disconnect();capture?.clear();capture=null;cancelCurrent=undefined;
        if(error)callbacks.error();else callbacks.end();
      }
      function fail(){finish(true);}
      const cancel=()=>finish();
      cancelCurrent=cancel;
      async function record(){
        // Request playback immediately on a gesture. A restored AudioContext
        // may remain suspended until capture starts, so never wait for it
        // before opening a microphone that has already been authorized.
        const resumed=ctx.resume().catch(()=>{fail();});
        if(bridge){
          await authorize(bridge);
          if(signal.aborted||!allowed())return fail();
        }
        const mic=media.getUserMedia({video:false,audio:{channelCount:1,echoCancellation:true,
          noiseSuppression:true,autoGainControl:true}}).then(value=>{
          if(signal.aborted)value.getTracks().forEach(track=>track.stop());
          else stream=value;
          return value;
        });
        const device=await mic;
        if(signal.aborted)return;
        clearTimeout(timer);
        timer=setTimeout(fail,2500);
        if(ctx.state==='suspended')void ctx.resume().catch(fail);
        await resumed;
        if(signal.aborted)return;
        const hz=ctx.sampleRate;
        if(!allowed()||hz<rate||hz>192000||!device.getAudioTracks().length)return fail();
        device.getAudioTracks().forEach(track=>track.onended=fail);
        const data=capture=new PcmCapture(hz);
        let start=-1,voiced=0,silence=0;
        // A zero-output monitor avoids relaying the microphone to speakers.
        // ScriptProcessor keeps capture in this bundle without blob worklets.
        source=ctx.createMediaStreamSource(device);
        processor=ctx.createScriptProcessor(2048,1,1);
        async function transcribe(){
          disconnect();
          if(wakeOnly&&detector){
            if(signal.aborted||!allowed())return fail();
            const match=detector(data.floats(start),rate);
            data.clear();
            if(match){
              // A new preference is only valid once a usable pattern exists.
              if(auto&&!auto.restoring)auto.ready();
              if(!signal.aborted&&allowed())callbacks.result('Zev');
            }
            return finish();
          }
          callbacks.processing?.();
          if(signal.aborted||!allowed())return fail();
          timer=setTimeout(fail,60000);
          const audio=data.base64(start);
          data.clear();
          const {text}=await call('transcribe',{language,audio},signal);
          if(signal.aborted)return;
          if(!allowed()||typeof text!=='string')return fail();
          if(text.trim())callbacks.result(text.replace(/\s+/gu,' ').trim());
          finish();
        }
        processor.onaudioprocess=event=>{
          if(signal.aborted||!processor)return;
          if(!allowed())return fail();
          const block=event.inputBuffer.getChannelData(0);
          if(!data.append(block))return finish(!wakeOnly&&start>=0);
          const length=data.sourceLength;
          let power=0;
          for(const sample of block)power+=sample*sample;
          if(power/block.length>0.012**2){
            voiced+=block.length;silence=0;
            if(start<0&&voiced>=hz*0.08)start=Math.max(0,length-voiced-Math.round(hz*0.3));
          }else{
            voiced=0;silence+=block.length;
            if(start>=0&&silence>=hz*(wakeOnly&&detector?0.48:0.85)){
              // Reject longer conversations on the device while waiting for
              // the wake word. Include up to 300 ms of lead-in in this bound.
              if(wakeOnly&&length-start-silence>hz*2.3)return finish();
              void transcribe().catch(fail);
            }
          }
          // Only the last 300 ms precedes the existing speech gate in the
          // submitted clip. Keep 500 ms plus the oldest partial page while
          // waiting; once speech starts, retain the complete utterance.
          if(start<0)data.retainFrom(Math.max(0,length-hz*.5));
        };
        source.connect(processor);processor.connect(ctx.destination);
        if(!detector||auto?.restoring)auto?.ready();
        if(signal.aborted)return;
        clearTimeout(timer);
        // Never submit an incomplete command cut off at the capture limit.
        timer=setTimeout(()=>finish(!wakeOnly&&start>=0),20000);
      }
      void record().catch(fail);
      return {cancel};
    },
    speak(language,text,callbacks){
      const ctx=open(),controller=new AbortController(),signal=controller.signal;
      const chunks=speechChunks(text);
      let source:AudioBufferSourceNode|null=null,releasePlayback:(()=>void)|undefined;
      let envelope:ReturnType<typeof setInterval>|undefined;
      const allowed=()=>!w.document.hidden&&nativeAllowed()&&canPlay();
      function stopEnvelope(){
        clearInterval(envelope);envelope=undefined;
        onPlayback?.({speaking:false,jaw:0});
      }
      function cancel(){
        if(signal.aborted)return;
        controller.abort();cancelCurrent=undefined;
        stopEnvelope();
        if(source){
          source.onended=null;
          try{source.stop();}catch{/* Playback did not start. */}
          source.disconnect();source=null;
        }
        releasePlayback?.();releasePlayback=undefined;
      }
      cancelCurrent=cancel;
      // A fulfilled result wrapper prevents an unhandled rejection when a
      // lookahead fails while the current buffer is still playing.
      async function prepare(chunk:string):Promise<{buffer:AudioBuffer;visemes:ReturnType<typeof validateVisemeTimeline>}|{error:unknown}>{
        try{
          if(signal.aborted||!allowed())throw Error('Playback unavailable');
          const {audio,visemes:argumentsVisemes}=await call('speak',{language,text:chunk},signal);
          if(signal.aborted||!allowed())throw Error('Playback unavailable');
          if(!audio||audio.length>4*Math.ceil(4000000/3))throw Error('Invalid speech');
          const binary=atob(audio);
          if(!binary.startsWith('RIFF')||binary.slice(8,12)!=='WAVE')throw Error('Invalid WAV');
          const bytes=Uint8Array.from(binary,ch=>ch.charCodeAt(0));
          const buffer=await ctx.decodeAudioData(bytes.buffer);
          if(signal.aborted||!allowed()||buffer.duration>100)throw Error('Playback unavailable');
          return {buffer,visemes:validateVisemeTimeline(argumentsVisemes,buffer.duration)};
        }catch(error){return {error};}
      }
      async function play(){
        let prepared=prepare(chunks[0]);
        for(let index=0;index<chunks.length;index++){
          const result=await prepared;
          if(signal.aborted)return;
          if('error' in result)throw result.error;
          if(!allowed())throw Error('Playback unavailable');
          const ended=new Promise<void>(resolve=>{releasePlayback=resolve;});
          source=ctx.createBufferSource();source.buffer=result.buffer;
          source.onended=()=>{
            stopEnvelope();
            if(index===chunks.length-1&&!signal.aborted){cancel();callbacks.end();return;}
            source?.disconnect();source=null;
            releasePlayback?.();releasePlayback=undefined;
          };
          source.connect(ctx.destination);source.start();
          if(onPlayback){
            const started=ctx.currentTime;
            onPlayback({speaking:true,jaw:0});
            envelope=setInterval(()=>{
              if(signal.aborted||!allowed()){stopEnvelope();return;}
              onPlayback({speaking:true,jaw:playbackJaw(result.buffer,ctx.currentTime-started),\n                ...sampleVisemeTimeline(result.visemes,ctx.currentTime-started)});
            },80);
          }
          // Exactly one next request/buffer, only after playback has started.
          if(index+1<chunks.length)prepared=prepare(chunks[index+1]);
          await ended;
          if(signal.aborted)return;
        }
      }
      void play().catch(()=>{if(!signal.aborted){cancel();callbacks.error();}});
      return {cancel};
    }
  };
  return host;
}
