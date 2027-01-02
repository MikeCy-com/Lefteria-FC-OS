<script lang="ts">
  import {flushSync,onMount,untrack} from 'svelte';
  import {page} from '$app/state';
  import {lockPageScroll} from '../public/dialog-scroll.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import ZevActivity from './ZevActivity.svelte';
  import type {AdminAuthController} from './controller.ts';
  import {useZevDock} from './ZevMini.svelte';
  import {brainScene,type Activity} from './zev-neural.ts';
  import {androidVoiceHost} from './zev-android.ts';
  import {hasNativeVoiceBridge,nativeVoiceRoute} from './zev-native-route.ts';
  import {browserVoiceHost,LocalVoiceSession,type VoiceHost,type VoiceLanguage,type VoicePack,
    type VoiceReplyKind,type VoiceState} from './zev-voice.ts';

  import {createApiClient} from '../api/client.ts';
  import {canResumeVoice,preferenceKey,rememberedLanguage,rememberVoice,validVoiceSession} from './zev-auto-voice.ts';
  import {forgetNativeVoice,privateVoiceHost} from './zev-private-voice.ts';
  import {createWakeDetector,forgetWake} from './zev-wake.ts';
  import {privateTurn,VoiceBusy} from './zev-private-api.ts';
  import {AccessChanged} from './assistant-knowledge.ts';

  let {blocked,onCommand,onDenied,userId,expiresAt,greetingName='',activity='idle',compact=false,immersive=false,auth}:{
    userId:string;expiresAt?:string;greetingName?:string;activity?:Activity;compact?:boolean;immersive?:boolean;
    auth?:AdminAuthController;
    blocked:boolean;onDenied:()=>void;onCommand:(text:string)=>void
  }=$props();
  let lang=$state<VoiceLanguage>('el-GR'),pack=$state<VoicePack>('unavailable'),supported=$state(false),
      checking=$state(false),installing=$state(false),hasLocalVoice=$state(false),readAnswer=$state(false);
  let voiceState=$state<VoiceState>({active:false,phase:'idle',detail:''});
  const dock=useZevDock();
  let nativeBlocked=$state(false);
  $effect(()=>{if(dock){dock.phase=voiceState.phase;dock.voiceActive=voiceState.active;}});
  let host:(VoiceHost & {dispose?:()=>void})|null=null,session:LocalVoiceSession|null=null;
  let serverSession:LocalVoiceSession|null=null;
  let usingServer=$state(false);
  let privateError=$state(''),wakeHint=$state('');
  function current(){return usingServer?serverSession:session;}
  let automatic=$state(false),restoring=$state(false);
  let dialog:HTMLDialogElement,releaseScroll:(()=>void)|undefined;
  let setup=$state(false);
  function showVoice(enroll=false){
    if(dialog.open)return;
    releaseScroll?.();
    flushSync(()=>{setup=enroll;});
    dialog.showModal();
    releaseScroll=lockPageScroll(document);
  }
  function releaseDialog(){
    releaseScroll?.();releaseScroll=undefined;setup=false;
  }
  let restore:AbortController|undefined,pendingResume=false;
  function live(){
    return alive&&!nativeBlocked&&!document.hidden&&(!compact||immersive||dock?.open===true)&&!!userId&&Date.parse(expiresAt??'')>Date.now();
  }
  function cancelRestore(){restore?.abort();restore=undefined;restoring=false;pendingResume=false;}
  function forget(){
    cancelRestore();
    automatic=false;
    privateError='';wakeHint='';
    const cleared=rememberVoice(window,userId,null);
    if(!forgetWake(window,userId)||!cleared)privateError='Η διαγραφή απέτυχε. Ανάκαλε την άδεια και καθάρισε τα δεδομένα του ιστοτόπου.';
    forgetNativeVoice(window,userId);
  }
  function stopAndForget(){current()?.stop('Η φωνητική συνεδρία σταμάτησε.');forget();}
  function toggleVoice(){
    if(voiceState.active)stopAndForget();
    else if(automatic)startPrivate();
    else showVoice(!compact||immersive);
  }
  function toggleAuto(enabled:boolean){
    dialog.close();
    if(!enabled){stopAndForget();return;}
    if(compact&&!immersive||!live()||blocked||voiceState.active)return;
    automatic=true;
    startPrivate(false,true);
  }
  async function resume(){
    if(!live()||voiceState.active||restore)return;
    const saved=rememberedLanguage(window,userId);
    automatic=!!saved;
    if(!saved)return;
    lang=saved;
    privateError='';
    if(blocked){pendingResume=true;return;}
    const controller=new AbortController();
    restore=controller;restoring=true;
    try{
      const {data,response}=await createApiClient({baseUrl:location.origin}).GET('/api/admin/auth/me',{
        credentials:'same-origin',cache:'no-store',redirect:'error',
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(10000)])});
      if(controller.signal.aborted||!live())return;
      if(!validVoiceSession(userId,data)){
        privateError='Δεν επιβεβαιώθηκε η πρόσβαση. Έλεγξε τη σύνδεσή σου.';
        if(data||response.status===401||response.status===403)onDenied();
        return;
      }
      const granted=await canResumeVoice(window);
      if(controller.signal.aborted||!live()||!automatic||saved!==rememberedLanguage(window,userId))return;
      if(!granted){
        privateError='Δεν επιβεβαιώθηκε η άδεια μικροφώνου. Πάτησε το μικρόφωνο.';
        return;
      }
      if(blocked){pendingResume=true;return;}
      startPrivate(true);
    }catch{
      if(!controller.signal.aborted&&live())privateError='Έλεγξε τη σύνδεση στον διακομιστή.';
    }finally{if(restore===controller){restore=undefined;restoring=false;}}
  }
  function startPrivate(returning=false,enroll=false){
    if(!live()||blocked||voiceState.active)return;
    cancelRestore();
    privateError='';wakeHint='';
    const detector=automatic?createWakeDetector(window,userId,returning||!enroll||!!rememberedLanguage(window,userId),
      message=>{wakeHint=message.replaceAll('«Zev»','το όνομα ενεργοποίησης');}):undefined;
    if(detector===null){
      wakeHint='';
      privateError='Χρειάζεται νέο δείγμα. Απενεργοποίησε την ακρόαση στις ρυθμίσεις και ξεκίνα ξανά.';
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
      if(!live())throw Error('Voice session ended');
      try{return await privateTurn(op,body,signal);}
      catch(error){
        if(!signal.aborted&&live()){
          if(error instanceof AccessChanged){stop();onDenied();}
          if(error instanceof VoiceBusy){
            stop();
            const delay=error.retryAfter?`σε ${error.retryAfter}″`:'σε λίγο';
            privateError=`Η φωνή είναι απασχολημένη. Δοκίμασε ξανά ${delay}.`;
          }
        }
        throw error;
      }
    },auto,detector,()=>live()&&!blocked,live,value=>{if(dock)dock.playback=value;});
    if(!device){
      wakeHint='';
      automatic=!!rememberedLanguage(window,userId);
      privateError='Χρειάζεται ασφαλής σύνδεση και υποστήριξη μικροφώνου.';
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
        if(!document.hidden)privateError='Η ακρόαση διακόπηκε. Έλεγξε την άδεια μικροφώνου.';
      }
    },text=>onCommand(text),forget);
    serverSession=next;
    next.start(lang,true,{greetingName,assistantName:'Catreen'});
  }
  let generation=0,alive=false;
  let nativeAllowed:boolean|undefined;
  let initialized=$state(false);
  let synthesis:SpeechSynthesis|undefined;
  function voices(){if(host)hasLocalVoice=host.hasVoice(lang)&&host.hasVoice('en-US');}
  function connect(device:typeof host){
    initialized=true;
    host=device;
    supported=!!host;
    if(!host)return;
    session=new LocalVoiceSession(host,value=>voiceState=value,text=>onCommand(text),forget,
      speaking=>{if(dock)dock.playback={speaking,jaw:0};});
    session.setBlocked(blocked);
    void check();
  }
  function enableBrowser(){
    // Some browsers expose speech APIs without a working OS speech service.
    // Never initialize browser recognition on an ordinary dashboard visit.
    if(!alive||initialized||document.hidden||hasNativeVoiceBridge(window))return;
    const browser=browserVoiceHost(window);
    if(browser){
      synthesis=window.speechSynthesis;
      synthesis.addEventListener('voiceschanged',voices);
    }
    connect(browser);
  }
  function syncNativeRoute(){
    if(!alive||!hasNativeVoiceBridge(window))return;
    const allowed=nativeVoiceRoute(window),previous=nativeAllowed;
    nativeBlocked=!allowed;
    // Both approved routes share this owner. An allowed route change must
    // not reprobe, restart a microphone or replay a greeting.
    if(previous===allowed)return;
    nativeAllowed=allowed;
    if(!allowed){
      dialog.close();stop();++generation;
      serverSession=null;session=null;host?.dispose?.();host=null;
      usingServer=false;initialized=true;supported=false;checking=false;installing=false;
      pack='unavailable';hasLocalVoice=false;
      voiceState={active:false,phase:'idle',detail:''};
      if(dock)dock.playback={speaking:false,jaw:0};
      return;
    }
    connect(androidVoiceHost(window));
    if(previous===false)void resume();
  }
  $effect(()=>{
    page.url.pathname;
    untrack(syncNativeRoute);
  });
  const listening=$derived(voiceState.active&&voiceState.phase==='listening');
  const status=$derived.by(()=>{
    switch(brainScene(voiceState.phase,activity)){
      case 'speaking':return 'Μιλάω…';
      case 'web':return 'Ψάχνω στο διαδίκτυο…';
      case 'task':return 'Επεξεργάζομαι την εργασία…';
      case 'thinking':case 'processing':return 'Σκέφτομαι…';
      case 'review':return 'Περιμένω τον έλεγχό σου';
    }
    if(blocked)return 'Ολοκλήρωσε πρώτα την εργασία.';
    if(restoring)return 'Έλεγχος πρόσβασης…';
    if(privateError)return privateError;
    if(voiceState.detail)return voiceState.detail;
    if(listening)return 'Ακούω…';
    return automatic?'Ακρόαση σε παύση':'Μίλησε στην Catreen';
  });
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
    dialog.close();
    if(automatic)forget();
    current()?.stop();usingServer=false;privateError='';
    session?.setBlocked(blocked);
    readAnswer=handsFree;
    session?.start(lang,handsFree,{greetingName,assistantName:'Catreen'});
  }
  export function beginTurn(){current()?.beginTurn();}
  export function reply(text:string,kind:VoiceReplyKind='result'){current()?.reply(text,kind,readAnswer);}
  export function stop(){cancelRestore();current()?.stop();wakeHint='';}
  $effect(()=>{
    const value=blocked;
    untrack(()=>{
      current()?.setBlocked(value);
      // Only a deferred return may resume here. A denial, Stop or failure
      // must never start another capture when an unrelated task completes.
      if(value&&restore){cancelRestore();pendingResume=true;}
      if(!value&&pendingResume){pendingResume=false;void resume();}
    });
  });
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
    syncNativeRoute();
    const hide=()=>{if(document.hidden){dialog.close();stop();}else if(!compact||immersive)void resume();};
    const show=(event:PageTransitionEvent)=>{if(event.persisted&&(!compact||immersive))void resume();};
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
      alive=false;++generation;releaseDialog();stop();serverSession=null;session=null;host?.dispose?.();host=null;
      if(dock){dock.phase='idle';dock.voiceActive=false;dock.playback={speaking:false,jaw:0};}
      document.removeEventListener('visibilitychange',hide);
      window.removeEventListener('pagehide',stop);
      window.removeEventListener('pageshow',show);
      window.removeEventListener('storage',changed);
      synthesis?.removeEventListener('voiceschanged',voices);
    };
  });
</script>

<section class="voice" aria-label="Φωνητική συνομιλία Catreen" data-testid="zev-voice-panel" data-phase={voiceState.phase}>
  {#if !compact&&!immersive&&auth}
    <ZevActivity {auth} phase={voiceState.phase} {activity} showBrain={false}/>
  {/if}
  <div class="controls">
    {#if nativeBlocked}
      <a href="/admin/zev">Άνοιξε την Catreen για φωνητική συνομιλία</a>
    {:else}
    <button type="button" class="icon" class:mic={!voiceState.active} class:stop={voiceState.active}
      data-testid={voiceState.active?'zev-voice-stop':'zev-voice-start'} disabled={!voiceState.active&&(blocked||restoring||installing)}
      aria-label={voiceState.active?'Διακοπή φωνής':'Φωνητική ενεργοποίηση'} aria-haspopup={!voiceState.active&&!automatic?'dialog':undefined}
      title={!voiceState.active?'Φωνητική ενεργοποίηση':automatic?'Διακοπή φωνής και διαγραφή μοτίβου':'Διακοπή φωνής'} onclick={toggleVoice}>
      {#if voiceState.active}
        <svg width="20" height="20" viewBox="0 0 20 20" fill="currentColor" aria-hidden="true"><rect x="3" y="3" width="14" height="14" rx="3"/></svg>
      {:else}
        <svg width="23" height="23" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true">
          <rect x="9" y="2" width="6" height="13" rx="3"/><path d="M5 11a7 7 0 0 0 14 0M12 18v4M9 22h6"/>
        </svg>
      {/if}
    </button>
    <div role="status" data-testid="zev-voice-status" class:live={listening} class="status">
      {#if wakeHint}<span data-testid="zev-wake-hint">{wakeHint}</span>
      {:else if voiceState.following}<span data-testid="zev-follow-up-active">Μίλησε χωρίς όνομα · 10″</span>
      {:else}<span>{status}</span>{/if}
    </div>
    <button type="button" class="icon" data-testid="zev-voice-settings" aria-label="Ρυθμίσεις φωνής"
      title="Ρυθμίσεις φωνής" aria-haspopup="dialog" onclick={()=>showVoice()}>
      <svg width="21" height="21" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" aria-hidden="true">
        <path d="M3 7h3m6 0h9M3 17h9m6 0h3"/><circle cx="9" cy="7" r="3"/><circle cx="15" cy="17" r="3"/>
      </svg>
    </button>
    {/if}
  </div>

  <dialog bind:this={dialog} data-testid="zev-voice-dialog" aria-labelledby="zev-voice-title"
    onclose={()=>{if(!dialog?.open)releaseDialog();}}>
    <header>
      <h2 id="zev-voice-title">{setup?'Φωνητική ενεργοποίηση':'Ρυθμίσεις φωνής'}</h2>
      <button type="button" class="icon" data-testid="zev-voice-close" aria-label="Κλείσιμο" title="Κλείσιμο" onclick={()=>dialog.close()}>
        <PublicIcon name="close" size={20}/>
      </button>
    </header>
    <div class="options">
      {#if setup}
        <p>Δώσε άδεια στο μικρόφωνο και πες «Catreen» μία φορά. Μετά τον χαιρετισμό, κάνε την ερώτησή σου.</p>
      {:else}
        {#if voiceState.active}
          <div class="session">
            <span class="status" class:live={listening} role="status">{voiceState.following?'Μίλησε χωρίς «Zev» · 10″':wakeHint||status}</span>
            <button type="button" onclick={()=>{dialog.close();stopAndForget();}}>Διακοπή</button>
          </div>
        {/if}
        {#if compact&&!immersive&&!automatic}
          <a href="/admin/zev">Ενεργοποίησε την αυτόματη ακρόαση στην Catreen</a>
        {:else}
          <label><input type="checkbox" data-testid="zev-auto-voice" checked={automatic} aria-describedby="zev-wake-privacy"
            disabled={!automatic&&(blocked||voiceState.active||installing)} onchange={event=>toggleAuto(event.currentTarget.checked)}/>
            Αυτόματη ακρόαση με το αποθηκευμένο όνομα</label>
        {/if}
      {/if}
      <p id="zev-wake-privacy">Η συσκευή αποθηκεύει το μοτίβο του ονόματος που θα πεις και το αναγνωρίζει τοπικά. Αν είχες ήδη εκπαιδεύσει το «Zev», συνέχισε με αυτό ή πάτησε «Διακοπή» και εκπαίδευσε το «Catreen». {immersive?'Το κλείσιμο του πεδίου κειμένου διατηρεί την ενεργή ακρόαση.':'Το κλείσιμο της συνομιλίας σταματά την ακρόαση.'} Η «Διακοπή» διαγράφει το μοτίβο.</p>
      <p id="zev-server-privacy">Ακρόαση μόνο στην ορατή καρτέλα. Ο ιδιωτικός διακομιστής λαμβάνει την ερώτηση και εκφωνεί ακόμη και ιδιωτικές απαντήσεις.</p>
      {#if setup}
        <button class="admin-primary" type="button" data-testid="zev-enroll" disabled={blocked||restoring||voiceState.active}
          aria-describedby="zev-wake-privacy zev-server-privacy" onclick={()=>toggleAuto(true)}>Ενεργοποίηση Catreen</button>
      {:else}
        {#if automatic&&usingServer&&voiceState.active}
          <label><input type="checkbox" data-testid="zev-follow-ups" checked={!!voiceState.followUps}
            aria-describedby="zev-follow-privacy" onchange={event=>{current()?.setFollowUps(event.currentTarget.checked);dialog.close();}}/>
            Συνέχεια χωρίς «Zev» για έως 5 λεπτά</label>
          <p id="zev-follow-privacy">Για 10″ μετά από κάθε φωνητική απάντηση ο ιδιωτικός διακομιστής μπορεί να λάβει και κοντινή ομιλία. Η σιωπή ή η αλλαγή καρτέλας τερματίζει τη συνέχεια.</p>
        {:else if !automatic&&!voiceState.active}
          <button type="button" disabled={blocked||installing} aria-describedby="zev-manual-privacy"
            onclick={()=>{dialog.close();startPrivate();}}>Μόνο για αυτή τη συνεδρία</button>
          <p id="zev-manual-privacy">Χωρίς αποθήκευση μοτίβου, ο ιδιωτικός διακομιστής λαμβάνει και σύντομα αποσπάσματα ήχου για αναγνώριση του «Zev».</p>
        {/if}
        {#if !compact||!automatic}
        <details>
          <summary>Γλώσσα και φωνή συσκευής</summary>
          <div class="device">
            <label>Γλώσσα ακρόασης<select value={lang} onchange={event=>changeLanguage(event.currentTarget.value)} disabled={voiceState.active||installing||restoring}>
              <option value="el-GR">Ελληνικά</option><option value="en-US">English</option>
            </select></label>
            {#if voiceState.active}
              <p>Διέκοψε τη φωνή για να αλλάξεις γλώσσα ή συσκευή.</p>
            {:else if !initialized}
              <button type="button" onclick={enableBrowser}>Έλεγχος φωνής</button>
            {:else if !supported}
              <p role="status">Δεν υπάρχει τοπική αναγνώριση φωνής. Χρησιμοποίησε το μικρόφωνο του ZEV.</p>
            {:else}
              {#if pack==='downloadable'}
                <button type="button" disabled={checking||installing} onclick={()=>void install()}>{installing?'Εγκατάσταση…':'Εγκατάσταση γλώσσας'}</button>
              {/if}
              <button type="button" disabled={checking||installing} onclick={()=>void check()}>{checking?'Έλεγχος…':'Έλεγχος συσκευής'}</button>
              <button type="button" disabled={!canStart} onclick={()=>start(true)}>Συνεχής συνομιλία στη συσκευή</button>
              <button type="button" disabled={!canStart} onclick={()=>start()}>5 λεπτά · σύντομες ειδοποιήσεις</button>
              {#if !checking && (pack!=='available'||!hasLocalVoice)}
                <p role="status">{packs[pack]}{hasLocalVoice?'':' · Χρειάζεται τοπική φωνή στα αγγλικά και στη γλώσσα σου.'}</p>
              {/if}
            {/if}
            <p>Στη λειτουργία συσκευής μόνο το κείμενο στέλνεται στον βοηθό. Η σύντομη συνεδρία δεν εκφωνεί ιδιωτικά αποτελέσματα.</p>
          </div>
        </details>
        {/if}
      {/if}
    </div>
  </dialog>
</section>
<style>
  .voice{--ink:var(--admin-surface);--muted:var(--admin-muted);
    width:100%;min-width:0;color:var(--admin-text)}
  .controls,.session,header,label{display:flex;align-items:center;gap:12px}
  .controls{justify-content:center;gap:clamp(8px,2vw,20px)}
  .status{min-width:0;max-width:28ch;text-align:center;overflow-wrap:anywhere;color:var(--muted);font:550 .875rem/1.4 var(--admin-type)}
  .live{color:var(--admin-gold)}
  .live::before{content:'';display:inline-block;width:6px;height:6px;border-radius:50%;background:currentColor;
    box-shadow:0 0 8px currentColor;vertical-align:middle;margin-inline-end:7px}
  .voice button.icon{display:inline-grid;place-items:center;flex:0 0 44px;width:44px;height:44px;padding:0;
    border-radius:50%;background:none;color:var(--muted);border:1px solid transparent}
  .voice button.icon:hover:not(:disabled),.voice button.stop{color:var(--admin-gold);border-color:currentColor}
  .voice button.mic{background:var(--admin-gold);color:var(--ink)}
  .voice button.mic:hover:not(:disabled){background:var(--admin-text);color:var(--ink);border-color:transparent}
  dialog{width:min(25rem,calc(100vw - 24px));max-height:calc(100dvh - 24px);box-sizing:border-box;overflow:auto;
    overscroll-behavior:contain;margin:auto;padding:0 20px 20px;border:1px solid color-mix(in srgb,var(--admin-gold) 22%,transparent);
    border-radius:16px;background:var(--ink);color:var(--admin-text);font-size:.875rem}
  dialog::backdrop{background:color-mix(in srgb,var(--ink) 76%,transparent)}
  header,.session{justify-content:space-between}
  header{position:sticky;top:0;padding:8px 0;background:var(--ink)}
  dialog h2{margin:0;font:650 1.125rem/1.3 var(--admin-type)}
  .options,.device{display:grid;grid-template-columns:minmax(0,1fr);gap:10px}
  p{margin:0;color:var(--muted);line-height:1.45}
  .options>p:first-child{color:var(--admin-text)}
  label,summary{min-height:44px;cursor:pointer;font-weight:600}
  input[type=checkbox]{flex:none;width:20px;height:20px;accent-color:var(--admin-gold)}
  summary{color:var(--admin-gold);line-height:1.4;padding-block:12px}
  label:has(select){flex-wrap:wrap;justify-content:space-between}
  select,button{min-height:44px;max-width:100%;white-space:normal}
</style>
