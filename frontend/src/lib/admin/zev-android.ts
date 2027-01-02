import {nativeVoiceRoute} from './zev-native-route.ts';
import type {VoiceHost,VoiceLanguage,VoicePack} from './zev-voice.ts';

type Bridge={
  postMessage:(message:string)=>void;
  onmessage:((event:MessageEvent)=>void)|null;
};
type Reply={id:string;type:string;text?:string;error?:string;listen?:boolean;speak?:boolean};
type Pending={probe?:boolean;receive:(reply:Reply)=>void;close:()=>void};

/** The test APK injects this WebMessageListener only on its pinned HTTPS origin.
 * The native side separately validates the frame, URL and microphone consent. */
export function androidVoiceHost(w:Window):(VoiceHost & {dispose:()=>void})|null{
  const bridge=(w as Window & {LefteriaZev?:Bridge}).LefteriaZev;
  const overview=()=>nativeVoiceRoute(w);
  if(!bridge||typeof bridge.postMessage!=='function'||!overview())return null;

  const pending=new Map<string,Pending>();
  const voices=new Set<VoiceLanguage>();
  const capturePacks=new Set<VoiceLanguage>();
  const probes=new Map<VoiceLanguage,string>();
  let disposed=false;
  function receive(event:MessageEvent){
    if(typeof event.data!=='string'||event.data.length>8192)return;
    let reply:Reply;
    try{reply=JSON.parse(event.data);}catch{return;}
    if(typeof reply?.id==='string'&&typeof reply.type==='string')pending.get(reply.id)?.receive(reply);
  }
  bridge.onmessage=receive;
  const send=(id:string,action:'available'|'cancel'|'listen'|'speak'|'stop',lang?:VoiceLanguage,text?:string,continuous?:boolean)=>
    bridge.postMessage(JSON.stringify({id,action,lang,text,continuous}));
  function stop(){
    if(disposed)return;
    for(const request of pending.values()){
      if(request.probe)continue;
      try{request.close();}catch{/* The page may be leaving the WebView. */}
    }
    // End native consent even between turns, when there is no mic handle.
    try{send(w.crypto.randomUUID(),'stop');}catch{/* Native teardown also ends consent. */}
  }
  function turn(lang:VoiceLanguage,callbacks:{start?:()=>void;end:()=>void;error:()=>void;result?:(value:string)=>void},
    text?:string,continuous?:boolean){
    if(disposed||!overview()||w.document.hidden||!voices.has(lang)||
      (text===undefined&&!capturePacks.has(lang)))throw Error('Local voice unavailable');
    const id=w.crypto.randomUUID(),capture=text===undefined;
    let cancelled=false;
    const close=()=>{clearTimeout(timer);pending.delete(id);};
    const cancel=()=>{
      if(cancelled||!pending.has(id))return;
      cancelled=true;
      // LocalVoiceSession requires a native terminal event before switching
      // from capture to speech. Cancelling alone is not that acknowledgement.
      if(!capture)close();
      send(id,'cancel');
    };
    const timer=setTimeout(()=>{
      try{cancel();}finally{close();callbacks.error();}
    },60000);
    pending.set(id,{
      close:()=>{try{cancel();}finally{close();}},
      receive(reply){
        if(reply.type===(capture?'listening':'speaking')){
          if(!capture&&!cancelled&&overview()&&!w.document.hidden)callbacks.start?.();
          return;
        }
        close();
        if(!overview()||w.document.hidden){callbacks.error();return;}
        if(reply.type==='result'&&capture&&typeof reply.text==='string'){
          // A final result means Android has already disconnected the mic.
          if(!cancelled)callbacks.result?.(reply.text);
          callbacks.end();
        }else if(reply.type==='done'||(capture&&reply.type==='error'&&reply.error==='no-speech')){
          callbacks.end();
        }else callbacks.error();
      }
    });
    try{send(id,capture?'listen':'speak',lang,text,continuous);}catch(error){close();throw error;}
    return {cancel};
  }
  return {
    available(lang){
      const previous=probes.get(lang);
      if(previous)pending.get(previous)?.close();
      voices.delete(lang);
      capturePacks.delete(lang);
      if(disposed||!overview())return Promise.resolve('unavailable');
      return new Promise<VoicePack>(resolve=>{
        const id=w.crypto.randomUUID();
        probes.set(lang,id);
        function finish(pack:VoicePack){
          clearTimeout(timer);pending.delete(id);probes.delete(lang);resolve(pack);
        }
        const timer=setTimeout(()=>finish('unavailable'),10000);
        pending.set(id,{
          probe:true,
          close:()=>finish('unavailable'),
          receive(reply){
            if(reply.type!=='available'||!overview()){finish('unavailable');return;}
            if(reply.speak===true)voices.add(lang);
            if(reply.listen===true)capturePacks.add(lang);
            finish(reply.listen===true?'available':'unavailable');
          }
        });
        try{send(id,'available',lang);}catch{finish('unavailable');}
      });
    },
    install:async()=>false,
    hasVoice:lang=>voices.has(lang),
    listen:(lang,callbacks,continuous=false)=>turn(lang,callbacks,undefined,continuous),
    speak:(lang,text,callbacks)=>turn(lang,callbacks,text),
    stop,
    dispose(){
      stop();
      disposed=true;voices.clear();capturePacks.clear();
      if(bridge.onmessage===receive)bridge.onmessage=null;
      for(const request of pending.values()){
        try{request.close();}catch{/* The WebView may already be detached. */}
      }
    }
  };
}
