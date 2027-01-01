<script lang="ts">
  import {onMount} from 'svelte';
  import ZevBrain from './ZevBrain.svelte';
  import {androidVoiceHost} from './zev-android.ts';
  import {browserVoiceHost,LocalVoiceSession,type VoiceHost,type VoiceLanguage,type VoicePack,
    type VoiceReplyKind,type VoiceState} from './zev-voice.ts';

  import {createApiClient} from '../api/client.ts';
  import {canResumeVoice,preferenceKey,rememberedLanguage,rememberVoice,validVoiceSession} from './zev-auto-voice.ts';
  import {forgetNativeVoice,privateVoiceHost} from './zev-private-voice.ts';
  import {createWakeDetector,forgetWake} from './zev-wake.ts';
  import {privateTurn} from './zev-private-api.ts';
  import {AccessChanged} from './assistant-knowledge.ts';

  let {blocked,onCommand,onDenied,userId,expiresAt,greetingName=''}:{userId:string;expiresAt?:string;greetingName?:string;blocked:boolean;onDenied:()=>void;onCommand:(text:string)=>void}=$props();
  let lang=$state<VoiceLanguage>('el-GR'),pack=$state<VoicePack>('unavailable'),supported=$state(false),
      checking=$state(false),installing=$state(false),hasLocalVoice=$state(false),readAnswer=$state(false);
  let voiceState=$state<VoiceState>({active:false,phase:'idle',detail:''});
  let host:(VoiceHost & {dispose?:()=>void})|null=null,session:LocalVoiceSession|null=null;
  let serverSession:LocalVoiceSession|null=null;
  let usingServer=$state(false);
  let privateError=$state(''),wakeHint=$state('');
  function current(){return usingServer?serverSession:session;}
  let automatic=$state(false),restoring=$state(false);
  let restore:AbortController|undefined;
  function live(){return alive&&!document.hidden&&!!userId&&Date.parse(expiresAt??'')>Date.now();}
  function cancelRestore(){restore?.abort();restore=undefined;restoring=false;}
  function forget(){
    cancelRestore();
    automatic=false;
    privateError='';wakeHint='';
    const cleared=rememberVoice(window,userId,null);
    if(!forgetWake(window,userId)||!cleared)privateError='Η διαγραφή δεν επιβεβαιώθηκε. Καθάρισε τα δεδομένα του ιστοτόπου και ανάκλησε την άδεια μικροφώνου.';
    forgetNativeVoice(window,userId);
  }
  function stopAndForget(){current()?.stop('Η φωνητική συνεδρία σταμάτησε.');forget();}
  function toggleAuto(enabled:boolean){
    if(!enabled){stopAndForget();return;}
    if(!live()||blocked||voiceState.active)return;
    automatic=true;
    startPrivate(false,true);
  }
  async function resume(){
    if(!live()||blocked||voiceState.active||restore)return;
    const saved=rememberedLanguage(window,userId);
    automatic=!!saved;
    if(!saved)return;
    lang=saved;
    const controller=new AbortController();
    restore=controller;restoring=true;
    try{
      const {data}=await createApiClient({baseUrl:location.origin}).GET('/api/admin/auth/me',{
        credentials:'same-origin',cache:'no-store',redirect:'error',
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(10000)])});
      if(controller.signal.aborted)return;
      if(!validVoiceSession(userId,data))throw Error('Session changed');
      if(!await canResumeVoice(window))throw Error('No current microphone grant');
      if(!controller.signal.aborted&&live()&&automatic&&saved===rememberedLanguage(window,userId))startPrivate(true);
    }catch{
      if(!controller.signal.aborted)privateError='Δεν ξεκίνησε η αυτόματη ακρόαση. Έλεγξε τη σύνδεση και την άδεια μικροφώνου ή πάτησε «Μίλησε στον ZEV».';
    }finally{if(restore===controller)cancelRestore();}
  }
  function startPrivate(returning=false,enroll=false){
    if(!live()||blocked||voiceState.active)return;
    cancelRestore();
    privateError='';wakeHint='';
    const detector=automatic?createWakeDetector(window,userId,returning||!enroll||!!rememberedLanguage(window,userId),
      message=>{wakeHint=message;}):undefined;
    if(detector===null){
      wakeHint='';
      privateError='Δεν βρέθηκε έγκυρο μοτίβο για το «Zev». Κλείσε την αυτόματη ακρόαση και ενεργοποίησέ την ξανά για νέο δείγμα.';
      return;
    }
    let confirmed=false;
    const auto=automatic?{userId,restoring:returning,ready:()=>{
      if(confirmed||!automatic||!live())return;
      confirmed=true;
      if(!returning&&!rememberVoice(window,userId,lang)){
        stopAndForget();
        if(!privateError)privateError='Δεν αποθηκεύτηκε η αυτόματη ακρόαση σε αυτή τη συσκευή.';
      }
    }}:undefined;
    const device=privateVoiceHost(window,async(op,body,signal)=>{
      try{return await privateTurn(op,body,signal);}
      catch(error){
        if(error instanceof AccessChanged){stop();onDenied();}
        throw error;
      }
    },auto,detector);
    if(!device){
      wakeHint='';
      automatic=!!rememberedLanguage(window,userId);
      privateError='Χρειάζεται ασφαλής σύνδεση και υποστήριξη μικροφώνου. Άνοιξε τον πίνακα στο Chrome ή στην ενημερωμένη εφαρμογή.';
      return;
    }
    const previous=current();
    serverSession=null;
    previous?.stop();
    usingServer=true;
    readAnswer=true;
    const next:LocalVoiceSession=new LocalVoiceSession(device,value=>{
      if(serverSession!==next)return;
      voiceState=value;
      if(!value.active&&value.phase!=='error')wakeHint='';
      if(auto&&!confirmed&&!value.active){
        wakeHint='';
        automatic=!!rememberedLanguage(window,userId);
        if(!document.hidden)privateError='Η αυτόματη ακρόαση διακόπηκε. Έλεγξε την άδεια μικροφώνου και πάτησε «Μίλησε στον ZEV» για ενεργοποίηση ήχου.';
      }
    },text=>onCommand(text),forget);
    serverSession=next;
    next.start(lang,true,{greetingName});
  }
  let generation=0,alive=false;
  let initialized=$state(false);
  let synthesis:SpeechSynthesis|undefined;
  function voices(){if(host)hasLocalVoice=host.hasVoice(lang)&&host.hasVoice('en-US');}
  function connect(device:typeof host){
    initialized=true;
    host=device;
    supported=!!host;
    if(!host)return;
    session=new LocalVoiceSession(host,value=>voiceState=value,text=>onCommand(text),forget);
    session.setBlocked(blocked);
    void check();
  }
  function enableBrowser(){
    // Some browsers expose speech APIs without a working OS speech service.
    // Never initialize browser recognition on an ordinary dashboard visit.
    if(!alive||initialized||document.hidden)return;
    const browser=browserVoiceHost(window);
    if(browser){
      synthesis=window.speechSynthesis;
      synthesis.addEventListener('voiceschanged',voices);
    }
    connect(browser);
  }
  const labels:Record<VoiceState['phase'],string>={
    idle:'Ανενεργή',listening:'Ακούω…',processing:'Επεξεργάζομαι…',
    speaking:'Μιλάω…',review:'Αναμονή ελέγχου στην οθόνη',error:'Η συνεδρία σταμάτησε'
  };
  const packs:Record<VoicePack,string>={
    available:'Τοπική αναγνώριση διαθέσιμη',downloadable:'Απαιτείται πακέτο γλώσσας',
    downloading:'Το πακέτο εγκαθίσταται',unavailable:'Τοπική αναγνώριση μη διαθέσιμη'
  };
  const canStart=$derived(supported&&pack==='available'&&hasLocalVoice&&!checking&&!installing&&!blocked&&!voiceState.active);

  async function check(){
    const current=++generation,language=lang;
    if(!host)return;
    checking=true;pack='unavailable';hasLocalVoice=false;
    try{
      const result=await host.available(language);
      if(alive&&current===generation&&language!=='en-US')await host.available('en-US');
      if(alive&&current===generation){
        pack=result;voices();
      }
    }finally{if(alive&&current===generation)checking=false;}
  }
  async function install(){
    if(!host||installing||checking||voiceState.active||pack!=='downloadable')return;
    installing=true;const current=generation,language=lang;
    try{
      // Direct button gesture; the browser handles permission and download.
      const ok=await host.install(language);
      if(alive&&current===generation){
        if(!ok)voiceState={active:false,phase:'error',detail:'Το πακέτο δεν εγκαταστάθηκε. Η γραπτή συνομιλία παραμένει διαθέσιμη.'};
        await check();
      }
    }finally{if(alive)installing=false;}
  }
  function changeLanguage(value:string){
    lang=value==='en-US'?'en-US':'el-GR';
    cancelRestore();
    current()?.stop();
    if(automatic&&!rememberVoice(window,userId,lang))forget();
    void check();
  }
  function start(handsFree=false){
    if(!canStart||!live())return;
    if(automatic)forget();
    current()?.stop();usingServer=false;privateError='';
    session?.setBlocked(blocked);
    readAnswer=handsFree;
    session?.start(lang,handsFree,{greetingName});
  }
  export function beginTurn(){current()?.beginTurn();}
  export function reply(text:string,kind:VoiceReplyKind='result'){current()?.reply(text,kind,readAnswer);}
  export function stop(){cancelRestore();current()?.stop();wakeHint='';}
  $effect(()=>{const value=blocked;current()?.setBlocked(value);});
  $effect(()=>{
    const expiry=Date.parse(expiresAt??'');
    let timer:ReturnType<typeof setTimeout>;
    function checkExpiry(){
      const delay=expiry-Date.now();
      if(!Number.isFinite(delay)||delay<=0){stop();return;}
      timer=setTimeout(checkExpiry,Math.min(delay,2_000_000_000));
    }
    checkExpiry();
    return ()=>clearTimeout(timer);
  });
  onMount(()=>{
    alive=true;
    const native=androidVoiceHost(window);
    if(native)connect(native);
    const hide=()=>{if(document.hidden)stop();else void resume();};
    const show=(event:PageTransitionEvent)=>{if(event.persisted)void resume();};
    const changed=(event:StorageEvent)=>{
      if(event.key===null||event.key===preferenceKey(userId)||event.key==='zev.wake.v1.'+userId){
        stop();
        automatic=!!rememberedLanguage(window,userId);
      }
    };
    document.addEventListener('visibilitychange',hide);
    window.addEventListener('pagehide',stop);
    window.addEventListener('pageshow',show);
    window.addEventListener('storage',changed);
    void resume();
    return()=>{
      alive=false;++generation;stop();serverSession=null;session=null;host?.dispose?.();host=null;
      document.removeEventListener('visibilitychange',hide);
      window.removeEventListener('pagehide',stop);
      window.removeEventListener('pageshow',show);
      window.removeEventListener('storage',changed);
      synthesis?.removeEventListener('voiceschanged',voices);
    };
  });
</script>

<section class="voice" aria-label="Φωνητική συνομιλία ZEV" data-testid="zev-voice-panel">
  <div class="stage">
    <ZevBrain phase={voiceState.phase}/>
    <div class="prompt">
      <strong role="status" class:live={voiceState.active}>{voiceState.active?labels[voiceState.phase]:checking?'Έλεγχος φωνής…':canStart?'Μίλησέ μου':'Μικρόφωνο κλειστό'}</strong>
      {#if voiceState.active}
        <button class="admin-secondary" type="button" onclick={stopAndForget}>Διακοπή φωνής</button>
      {:else}
        <button class="admin-primary" type="button" disabled={blocked||restoring} onclick={()=>startPrivate()}>{restoring?'Έλεγχος πρόσβασης…':'Μίλησε στον ZEV'}</button>
      {/if}
    </div>
  </div>
  {#if wakeHint}
    <strong class="live" role="status" data-testid="zev-wake-hint">{wakeHint}</strong>
  {/if}
  <label class="auto"><input type="checkbox" data-testid="zev-auto-voice" checked={automatic} aria-describedby="zev-wake-privacy"
    disabled={!automatic&&(blocked||voiceState.active)} onchange={event=>toggleAuto(event.currentTarget.checked)}/>
    Αυτόματη ακρόαση κάθε φορά που ανοίγω την Επισκόπηση σε αυτή τη συσκευή</label>
  <p id="zev-wake-privacy">Για αυτόματη ακρόαση πες «Zev» μία φορά σε ήσυχο χώρο. Η συσκευή αποθηκεύει μόνο το ηχητικό μοτίβο για τον λογαριασμό σου και αναγνωρίζει το «Zev» τοπικά.</p>
  {#if automatic}
    <p>Μετά τον χαιρετισμό έχεις 20″ για μία ερώτηση. Για διαγραφή του μοτίβου κλείσε την αυτόματη ακρόαση ή πες «Zev» και μετά τον χαιρετισμό «σταμάτα».</p>
  {:else}
    <p>Με το «Μίλησε στον ZEV» ο ιδιωτικός διακομιστής λαμβάνει και σύντομα αποσπάσματα ήχου για αναγνώριση του «Zev». Περίμενε τον χαιρετισμό και κάνε μία ερώτηση μέσα σε 20″.</p>
  {/if}
  <p>Η ακρόαση λειτουργεί μόνο στην ορατή καρτέλα. Ο ιδιωτικός διακομιστής επεξεργάζεται την ερώτηση και εκφωνεί ακόμη και ιδιωτικές απαντήσεις.</p>
  {#if privateError||(!wakeHint&&voiceState.detail)}<p role="status">{privateError||voiceState.detail}</p>{/if}
  {#if blocked&&!voiceState.active}<p>Ολοκλήρωσε πρώτα την ανοιχτή εργασία.</p>{/if}
  <details>
    <summary>Γλώσσα και φωνή συσκευής</summary>
    <div class="controls">
      <label>Γλώσσα ακρόασης<select value={lang} onchange={event=>changeLanguage(event.currentTarget.value)} disabled={voiceState.active||installing||restoring}>
        <option value="el-GR">Ελληνικά</option><option value="en-US">English</option>
      </select></label>
      {#if !initialized&&!voiceState.active}
        <button class="admin-secondary" type="button" onclick={enableBrowser}>Έλεγχος φωνής</button>
      {:else if initialized&&!supported}
        <p>Δεν υπάρχει τοπική αναγνώριση φωνής. Χρησιμοποίησε το «Μίλησε στον ZEV».</p>
      {:else if supported&&!voiceState.active}
        {#if pack==='downloadable'}
          <button class="admin-secondary" type="button" disabled={checking||installing} onclick={()=>void install()}>{installing?'Εγκατάσταση…':'Εγκατάσταση γλώσσας'}</button>
        {/if}
        <button class="admin-secondary" type="button" disabled={checking||installing} onclick={()=>void check()}>Έλεγχος συσκευής</button>
        <button class="admin-secondary" type="button" disabled={!canStart} onclick={()=>start(true)}>Συνεχής συνομιλία στη συσκευή</button>
        <button class="admin-secondary" type="button" disabled={!canStart} onclick={()=>start()}>5 λεπτά · σύντομες ειδοποιήσεις</button>
        {#if !checking && (pack!=='available'||!hasLocalVoice)}
          <p role="status">{packs[pack]}{hasLocalVoice?'':' · Χρειάζεται τοπική φωνή στα αγγλικά και στη γλώσσα σου.'}</p>
        {/if}
      {/if}
    </div>
    <p>Στη λειτουργία συσκευής μόνο το κείμενο στέλνεται στον βοηθό. Η σύντομη συνεδρία δεν εκφωνεί ιδιωτικά αποτελέσματα.</p>
  </details>
</section>
<style>
  .voice,.prompt,label{display:grid;gap:6px;min-width:0}
  .auto{display:flex;align-items:center;min-height:44px;cursor:pointer}
  .auto input{flex:none;height:20px;width:20px;accent-color:var(--admin-gold)}
  .voice{padding-block:6px 10px;border-block-end:1px solid var(--admin-line);margin-bottom:6px}
  .stage,.controls{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
  .stage{background:radial-gradient(ellipse at 18% 55%,var(--admin-tint),transparent 70%);padding:4px 0}
  .prompt{flex:1 1 132px;justify-items:start}
  strong{font:650 1rem/1.3 var(--admin-type)}
  p,label,summary{font-size:.8125rem;line-height:1.45;color:var(--admin-muted)}
  p{margin:0}.live,summary{color:var(--admin-gold)}
  summary{cursor:pointer;padding:8px 0}
  .controls{align-items:end;margin-bottom:8px}
  select,button{min-height:44px;max-width:100%;white-space:normal}
</style>
