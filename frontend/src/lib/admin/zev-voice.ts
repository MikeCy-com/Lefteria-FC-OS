/** The browser host is local-only. A separately selected private server
 * host can use the same turn lifecycle. Neither host confirms writes. */
import {privateInputLimit} from './zev-chat-input.ts';
export type VoiceLanguage='el-GR'|'en-US';
export type VoicePack='available'|'downloadable'|'downloading'|'unavailable';
export type VoicePhase='idle'|'listening'|'processing'|'speaking'|'review'|'error';
export type VoiceReplyKind='result'|'review'|'progress'|'error';
export type VoiceState={active:boolean;phase:VoicePhase;detail:string;followUps?:boolean;following?:boolean};
type Handle={cancel:()=>void};
type CaptureCallbacks={result:(text:string)=>void;end:()=>void;error:()=>void;processing?:()=>void};
type SpeechCallbacks={start?:()=>void;end:()=>void;error:()=>void};
export interface VoiceHost {
  privateServer?:boolean;
  localWake?:boolean;
  interrupted?:()=>void;
  available:(lang:VoiceLanguage)=>Promise<VoicePack>;
  install:(lang:VoiceLanguage)=>Promise<boolean>;
  hasVoice:(lang:VoiceLanguage)=>boolean;
  listen:(lang:VoiceLanguage,callbacks:CaptureCallbacks,continuous?:boolean,wakeOnly?:boolean)=>Handle;
  stop?:()=>void;
  speak:(lang:VoiceLanguage,text:string,callbacks:SpeechCallbacks)=>Handle;
}
type LocalOptions={langs:VoiceLanguage[];processLocally:true;quality:'dictation'};
type LocalRecognition={
  processLocally:boolean;lang:string;continuous:boolean;interimResults:boolean;maxAlternatives:number;
  onresult:((event:{resultIndex:number;results:ArrayLike<{isFinal:boolean;[index:number]:{transcript:string}}>} )=>void)|null;
  onend:(()=>void)|null;onerror:((event:{error:string})=>void)|null;start:()=>void;abort:()=>void;
};
type RecognitionConstructor={
  new():LocalRecognition;
  available?:(options:LocalOptions)=>Promise<string>;
  install?:(options:LocalOptions)=>Promise<boolean>;
};
type VoiceWindow=Window&{SpeechRecognition?:RecognitionConstructor;webkitSpeechRecognition?:RecognitionConstructor;
  SpeechSynthesisUtterance?:typeof SpeechSynthesisUtterance};
const options=(lang:VoiceLanguage):LocalOptions=>({langs:[lang],processLocally:true,quality:'dictation'});
const localVoice=(w:VoiceWindow,lang:VoiceLanguage)=>{
  const candidates=w.speechSynthesis?.getVoices().filter(v=>v.localService===true&&
    v.lang.toLowerCase().split('-')[0]===lang.toLowerCase().split('-')[0])??[];
  return candidates.find(v=>v.lang.toLowerCase()===lang.toLowerCase())??candidates[0];
};

export function browserVoiceHost(w:VoiceWindow):VoiceHost|null{
  const Recognition=w.SpeechRecognition??w.webkitSpeechRecognition;
  if(!w.isSecureContext||!Recognition?.available||!Recognition.install||
    !w.speechSynthesis||!w.SpeechSynthesisUtterance)return null;
  try{
    // Do not assign a new property to an older cloud-only implementation.
    if(!('processLocally' in new Recognition()))return null;
  }catch{return null;}
  const Utterance=w.SpeechSynthesisUtterance;
  return {
    async available(lang){
      try{
        const result=await Recognition.available!(options(lang));
        return result==='available'||result==='downloadable'||result==='downloading'?result:'unavailable';
      }catch{return 'unavailable';}
    },
    async install(lang){
      try{return await Recognition.install!(options(lang))===true;}catch{return false;}
    },
    hasVoice:lang=>!!localVoice(w,lang),
    listen(lang,callbacks){
      const recognition=new Recognition();
      if(!('processLocally' in recognition))throw Error('Local recognition unavailable');
      recognition.processLocally=true;
      if(recognition.processLocally!==true)throw Error('Local recognition required');
      recognition.lang=lang;recognition.continuous=false;
      recognition.interimResults=false;recognition.maxAlternatives=1;
      recognition.onresult=event=>{
        const result=event.results[event.resultIndex];
        if(result?.isFinal&&typeof result[0]?.transcript==='string')callbacks.result(result[0].transcript);
      };
      recognition.onend=()=>callbacks.end();
      recognition.onerror=event=>{if(event.error!=='no-speech')callbacks.error();};
      recognition.start();
      return {cancel:()=>recognition.abort()};
    },
    speak(lang,text,callbacks){
      const voice=localVoice(w,lang);
      if(!voice||voice.localService!==true)throw Error('Local voice unavailable');
      const utterance=new Utterance(text);
      utterance.voice=voice;utterance.lang=voice.lang;
      utterance.onstart=()=>callbacks.start?.();
      utterance.onend=()=>callbacks.end();utterance.onerror=()=>callbacks.error();
      w.speechSynthesis.speak(utterance);
      return {cancel:()=>w.speechSynthesis.cancel()};
    }
  };
}

export const stopVoicePhrase=(text:string)=>/^(?:stop|stop listening|stop voice|σταματα|σταματα να ακουσ|κλεισε τη φωνη|κλεισε το μικροφωνο)$/u
  .test(text.normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().replace(/ς/g,'σ').replace(/[^\p{L}\s]/gu,' ').replace(/\s+/g,' ').trim());

export const isWakeWord=(text:string)=>/^(?:zev|ζεβ|catreen|κατριν|κατρην)[.!?,;…·]*$/u
  .test(text.trim().toLowerCase().normalize('NFD').replace(/\p{M}/gu,''));

export function spokenResponse(text:string,kind:VoiceReplyKind,lang:VoiceLanguage,readAnswer:boolean,host:Pick<VoiceHost,'hasVoice'>):
  {lang:VoiceLanguage;text:string}{
  const language=/\p{Script=Greek}/u.test(text)?'el-GR':'en-US';
  const compact=text.replace(/\s+/g,' ').trim();
  if(readAnswer&&compact&&kind!=='error'&&host.hasVoice(language)){
    if(compact.length<=800)return {lang:language,text:compact};
    const continuation=language==='el-GR'?'Η συνέχεια βρίσκεται στην οθόνη.':'The rest is on the screen.';
    const prefix=compact.slice(0,798-continuation.length);
    const boundary=prefix.lastIndexOf(' ');
    return {lang:language,text:(boundary>0?prefix.slice(0,boundary):prefix.replace(/[\uD800-\uDBFF]$/u,''))+'… '+continuation};
  }
  const greek=lang==='el-GR';
  const messages:Record<VoiceReplyKind,string>={
    result:greek?'Η απάντηση είναι στην οθόνη.':'The answer is on the screen.',
    review:greek?'Έλεγξε τα στοιχεία στην οθόνη πριν επιβεβαιώσεις.':'Review the details on screen before confirming.',
    progress:greek?'Ελέγχω τα στοιχεία.':'I am checking the information.',
    error:greek?'Δεν επιβεβαιώθηκε το αποτέλεσμα. Έλεγξε την οθόνη.':'The result was not verified. Check the screen.'
  };
  return {lang,text:messages[kind]};
}

/** One final utterance per turn. Wait for recognition to disconnect before
 * speaking or dispatching. All asynchronous callbacks are generation-bound. */
export class LocalVoiceSession {
  private active=false;
  private blocked=false;
  private waiting=false;
  private lang:VoiceLanguage='el-GR';
  private capture:Handle|null=null;
  private speech:Handle|null=null;
  private closing=false;
  private captured:string|null=null;
  private queued:{lang:VoiceLanguage;text:string;spokenAnswer?:boolean}|null=null;
  private captureGeneration=0;
  private speechGeneration=0;
  private sessionGeneration=0;
  private emptyTurns=0;
  private continuous=false;
  private greeting='';
  private greetingLanguage:VoiceLanguage='en-US';
  private wake:'armed'|'greeting'|'command'|'follow-up'|'off'='off';
  private last:VoiceState={active:false,phase:'idle',detail:''};
  private dispatchingVoice=false;
  private spokenTurn=false;
  private followUntil=0;
  private followUps:ReturnType<typeof setTimeout>|undefined;
  private commandTimer:ReturnType<typeof setTimeout>|undefined;
  private restartTimer:ReturnType<typeof setTimeout>|undefined;
  private deadline:ReturnType<typeof setTimeout>|undefined;
  private closeTimer:ReturnType<typeof setTimeout>|undefined;
  private speakTimer:ReturnType<typeof setTimeout>|undefined;
  private readonly host:VoiceHost;
  private readonly notify:(state:VoiceState)=>void;
  private readonly submit:(text:string)=>void;
  private readonly onVoiceStop?:()=>void;
  private readonly onSpeech?:(speaking:boolean)=>void;
  constructor(host:VoiceHost,notify:(state:VoiceState)=>void,submit:(text:string)=>void,onVoiceStop?:()=>void,
    onSpeech?:(speaking:boolean)=>void){
    this.onSpeech=onSpeech;
    this.onVoiceStop=onVoiceStop;
    this.host=host;this.notify=notify;this.submit=submit;
    if(host.privateServer)host.interrupted=()=>this.stop('Η ιδιωτική φωνή διακόπηκε. Ξεκίνα ξανά αν θέλεις να συνεχίσεις.');
  }

  private phase(phase:VoicePhase,detail=''){
    this.last={active:this.active,phase,detail,followUps:this.followUps!==undefined,
      following:phase==='listening'&&this.wake==='follow-up'};
    this.notify(this.last);
  }

  // Temporary permission applies only to a foreground session with a local wake detector.
  // Ending it also cancels a follow-up that has not finished transcribing.
  setFollowUps(enabled:boolean){
    if(!this.active||!this.host.localWake||this.wake==='off')return;
    if(enabled){
      if(this.followUps!==undefined)return;
      this.followUntil=Date.now()+300000;
      this.followUps=setTimeout(()=>this.setFollowUps(false),300000);
    }else{
      clearTimeout(this.followUps);this.followUps=undefined;
      if(this.wake==='follow-up'){
        this.rearm();this.closeCapture();
        this.phase('listening','Πες μόνο το αποθηκευμένο όνομα και περίμενε τον χαιρετισμό.');
        return;
      }
    }
    this.phase(this.last.phase,this.last.detail);
  }

  start(lang:VoiceLanguage,continuous=false,wake?:{greetingName:string;assistantName?:'Catreen'}){
    if(this.active||this.blocked)return;
    if(!this.host.hasVoice(lang)){this.phase('error','Δεν υπάρχει τοπική φωνή για αυτή τη γλώσσα.');return;}
    this.greetingLanguage=wake?.assistantName?lang:'en-US';
    if(wake&&!this.host.hasVoice(this.greetingLanguage)){this.phase('error','Δεν υπάρχει φωνή για τον χαιρετισμό.');return;}
    const name=wake?.greetingName.replace(/\s+/gu,' ').trim().slice(0,60);
    this.greeting=wake?.assistantName?(lang==='el-GR'?
      `Γεια σου${name?' '+name:''}. Είμαι η Catreen. Πώς μπορώ να σε βοηθήσω;`:
      `Hello${name?' '+name:''}. I'm Catreen. How can I help?`):
      name?`Hey ${name}, tell me what you need?`:'Hey, tell me what you need?';
    this.wake=wake?'armed':'off';
    this.continuous=continuous;this.lang=lang;this.active=true;this.waiting=false;this.emptyTurns=0;
    const generation=++this.sessionGeneration;
    if(!continuous)this.deadline=setTimeout(()=>{if(generation===this.sessionGeneration)this.stop('Η συνεδρία φωνής ολοκληρώθηκε μετά από 5 λεπτά.');},300000);
    this.listen();
  }

  private rearm(){
    clearTimeout(this.commandTimer);this.commandTimer=undefined;
    if(this.wake!=='off')this.wake='armed';
  }

  setBlocked(blocked:boolean){
    this.blocked=blocked;
    if(!this.active)return;
    if(blocked){
      if(this.wake==='greeting'){this.queued=null;this.cancelSpeech();}
      this.rearm();
      clearTimeout(this.restartTimer);
      this.captured=null;
      this.closeCapture();
      if(!this.speech&&!this.waiting)this.phase('review');
    }else this.advance();
  }

  beginTurn(){
    if(!this.active)return;
    // The assistant calls beginTurn synchronously for both typed and spoken input.
    this.spokenTurn=this.dispatchingVoice;
    this.rearm();
    this.waiting=true;this.captured=null;this.queued=null;
    clearTimeout(this.restartTimer);
    this.cancelSpeech();this.closeCapture();this.phase('processing');
  }

  reply(text:string,kind:VoiceReplyKind,readAnswer:boolean){
    if(!this.active)return;
    this.rearm();
    // A pending review cannot be accepted by voice. A progress reply keeps
    // the mic closed until the authoritative result or review is returned.
    this.waiting=kind==='progress';
    if(kind==='review')this.blocked=true;
    this.captured=null;clearTimeout(this.restartTimer);
    this.cancelSpeech();
    this.queued={...spokenResponse(text,kind,this.lang,readAnswer,this.host),
      spokenAnswer:this.spokenTurn&&readAnswer&&kind==='result'&&!!text.trim()};
    this.spokenTurn=false;
    this.closeCapture();this.advance();
  }

  stop(detail='',error=false){
    this.rearm();
    clearTimeout(this.followUps);this.followUps=undefined;this.spokenTurn=false;
    this.active=false;this.waiting=false;this.captured=null;this.queued=null;this.closing=false;
    ++this.sessionGeneration;++this.captureGeneration;
    clearTimeout(this.deadline);clearTimeout(this.restartTimer);clearTimeout(this.closeTimer);
    const capture=this.capture;this.capture=null;
    try{capture?.cancel();}catch{/* Already disconnected. */}
    this.cancelSpeech();
    try{this.host.stop?.();}catch{/* Already detached. */}
    this.phase(error?'error':'idle',detail);
  }

  private cancelSpeech(){
    ++this.speechGeneration;clearTimeout(this.speakTimer);
    const speech=this.speech;this.speech=null;
    this.onSpeech?.(false);
    try{speech?.cancel();}catch{/* Already disconnected. */}
  }

  private closeCapture(){
    if(!this.capture||this.closing)return;
    this.closing=true;
    const generation=this.captureGeneration;
    this.closeTimer=setTimeout(()=>{
      if(generation===this.captureGeneration&&this.capture)
        this.stop('Το μικρόφωνο δεν επιβεβαίωσε παύση. Η φωνητική συνεδρία έκλεισε.',true);
    },2000);
    try{this.capture.cancel();}catch{this.stop('Δεν επιβεβαιώθηκε η παύση του μικροφώνου.',true);}
  }

  private advance(){
    if(!this.active||this.capture||this.speech)return;
    if(this.queued){
      const reply=this.queued;this.queued=null;
      const generation=++this.speechGeneration;
      if(!this.host.hasVoice(reply.lang)){this.stop('Δεν βρέθηκε τοπική φωνή. Συνέχισε γραπτώς.',true);return;}
      this.phase('speaking');
      this.speakTimer=setTimeout(()=>{
        if(generation===this.speechGeneration)this.stop('Δεν επιβεβαιώθηκε η εκφώνηση. Συνέχισε γραπτώς.',true);
      },this.host.privateServer?120000:45000);
      try{
        this.speech=this.host.speak(reply.lang,reply.text,{
          start:()=>{
            if(generation===this.speechGeneration&&this.active)this.onSpeech?.(true);
          },
          end:()=>{
            if(generation!==this.speechGeneration||!this.active)return;
            ++this.speechGeneration;clearTimeout(this.speakTimer);this.speech=null;this.onSpeech?.(false);
            if(this.wake==='greeting')this.wake='command';
            else if(reply.spokenAnswer&&this.followUps!==undefined&&!this.blocked)this.wake='follow-up';
            this.advance();
          },
          error:()=>{if(generation===this.speechGeneration)this.stop(this.host.privateServer?
            'Η εκφώνηση δεν ολοκληρώθηκε. Έλεγξε τον ήχο και τη σύνδεση στον διακομιστή.':'Η τοπική εκφώνηση δεν ολοκληρώθηκε.',true);}
        });
      }catch{this.stop('Η τοπική εκφώνηση δεν είναι διαθέσιμη.',true);}
      return;
    }
    if(this.waiting){this.phase('processing');return;}
    if(this.blocked){this.phase('review');return;}
    clearTimeout(this.restartTimer);
    const generation=this.sessionGeneration;
    this.restartTimer=setTimeout(()=>{if(generation===this.sessionGeneration)this.listen();},300);
  }

  private listen(){
    if(!this.active||this.blocked||this.waiting||this.capture||this.speech||this.queued)return;
    if(this.followUps!==undefined&&Date.now()>=this.followUntil)this.setFollowUps(false);
    const generation=++this.captureGeneration;
    const replyBy=this.wake==='follow-up'?Math.min(this.followUntil,Date.now()+10000):0;
    let transcribing=false;
    this.closing=false;this.captured=null;
    this.phase('listening',this.wake==='armed'?'Πες μόνο το αποθηκευμένο όνομα και περίμενε τον χαιρετισμό.':
      this.wake==='command'?'Πες μου τι χρειάζεσαι.':'');
    if(this.wake==='follow-up'){
      this.commandTimer=setTimeout(()=>this.setFollowUps(false),10000);
    }
    if(this.wake==='command'&&this.commandTimer===undefined){
      this.commandTimer=setTimeout(()=>{this.rearm();this.closeCapture();},20000);
    }
    try{
      this.capture=this.host.listen(this.lang,{
        processing:()=>{
          if(!this.active||generation!==this.captureGeneration||this.closing)return;
          // A suspended tab or busy main thread can deliver audio before its overdue timeout.
          if(replyBy&&Date.now()>=replyBy){this.setFollowUps(false);return;}
          // A complete clip met the deadline. Allow private transcription to finish.
          transcribing=true;
          clearTimeout(this.commandTimer);
          this.phase('processing',this.wake==='armed'?'Ελέγχω το όνομα ενεργοποίησης.':'');
        },
        result:raw=>{
          if(!this.active||generation!==this.captureGeneration||this.closing||this.captured!==null||this.blocked||this.waiting)return;
          const text=raw.trim();
          if(stopVoicePhrase(text)){this.stop('Η φωνητική συνεδρία σταμάτησε.');this.onVoiceStop?.();return;}
          if(this.wake==='armed'||((this.wake==='command'||this.wake==='follow-up')&&isWakeWord(text))){
            if(isWakeWord(text)){
              this.rearm();this.wake='greeting';this.emptyTurns=0;
              this.queued={lang:this.greetingLanguage,text:this.greeting};
            }
            this.closeCapture();return;
          }
          this.rearm();
          if(!text||text.length>privateInputLimit||/[\x00-\x1f\x7f]/.test(text)){
            this.stop('Η εντολή δεν αναγνωρίστηκε καθαρά. Συνέχισε γραπτώς ή ξεκίνα νέα συνεδρία.',true);return;
          }
          this.captured=text;this.waiting=true;this.emptyTurns=0;
          this.phase('processing');this.closeCapture();
        },
        end:()=>{
          if(generation!==this.captureGeneration||!this.active)return;
          ++this.captureGeneration;clearTimeout(this.closeTimer);this.capture=null;this.closing=false;
          if(transcribing&&this.wake==='command')this.rearm();
          if(this.wake==='follow-up')this.setFollowUps(false);
          const text=this.captured;this.captured=null;
          if(text!==null){
            if(this.blocked){this.waiting=false;this.advance();return;}
            this.spokenTurn=true;this.dispatchingVoice=true;
            try{this.submit(text);}catch{this.stop('Η εντολή δεν υποβλήθηκε.',true);}
            finally{this.dispatchingVoice=false;}
            return;
          }
          if(!this.blocked&&!this.waiting&&!this.queued&&!this.continuous&&++this.emptyTurns>=3){
            this.stop('Δεν εντοπίστηκε φωνή. Ξεκίνα νέα συνεδρία όταν είσαι έτοιμος.');return;
          }
          this.advance();
        },
        error:()=>{
          // abort() may emit "aborted" before end. Never dispatch or restart
          // from an error; a requested close still needs the end event.
          if(generation===this.captureGeneration&&this.active&&!this.closing)
            this.stop(this.host.privateServer?
              'Έλεγξε την άδεια μικροφώνου και τη σύνδεση στον διακομιστή. Μίλησε για λιγότερο από 20 δευτερόλεπτα και δοκίμασε ξανά.':
              'Η τοπική αναγνώριση σταμάτησε. Έλεγξε την άδεια μικροφώνου και τη γλώσσα.',true);
        }
      },this.continuous,this.wake==='armed');
    }catch{this.stop('Δεν ξεκίνησε η τοπική αναγνώριση φωνής.',true);}
  }
}
