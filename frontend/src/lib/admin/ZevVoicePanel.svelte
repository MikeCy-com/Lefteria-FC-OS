<script lang="ts">
  import {onMount} from 'svelte';
  import ZevBrain from './ZevBrain.svelte';
  import {androidVoiceHost} from './zev-android.ts';
  import {browserVoiceHost,LocalVoiceSession,type VoiceHost,type VoiceLanguage,type VoicePack,
    type VoiceReplyKind,type VoiceState} from './zev-voice.ts';

  import {privateVoiceHost} from './zev-private-voice.ts';
  import {privateTurn} from './zev-private-api.ts';
  import {AccessChanged} from './assistant-knowledge.ts';

  let {blocked,onCommand,onDenied}:{blocked:boolean;onDenied:()=>void;onCommand:(text:string)=>void}=$props();
  let lang=$state<VoiceLanguage>('el-GR'),pack=$state<VoicePack>('unavailable'),supported=$state(false),
      checking=$state(false),installing=$state(false),hasLocalVoice=$state(false),readAnswer=$state(false);
  let voiceState=$state<VoiceState>({active:false,phase:'idle',detail:''});
  let host:(VoiceHost & {dispose?:()=>void})|null=null,session:LocalVoiceSession|null=null;
  let serverSession:LocalVoiceSession|null=null;
  let usingServer=$state(false);
  let privateError=$state('');
  function current(){return usingServer?serverSession:session;}
  function startPrivate(){
    if(!alive||document.hidden||blocked||voiceState.active)return;
    privateError='';
    const device=privateVoiceHost(window,async(op,body,signal)=>{
      try{return await privateTurn(op,body,signal);}
      catch(error){
        if(error instanceof AccessChanged){stop();onDenied();}
        throw error;
      }
    });
    if(!device){
      privateError='Χρειάζεται ασφαλής σύνδεση και υποστήριξη μικροφώνου. Άνοιξε τον πίνακα στο Chrome ή στην ενημερωμένη εφαρμογή.';
      return;
    }
    current()?.stop();
    usingServer=true;
    readAnswer=true;
    serverSession=new LocalVoiceSession(device,value=>voiceState=value,text=>onCommand(text));
    serverSession.start(lang,true);
  }
  let generation=0,alive=false;
  let initialized=$state(false);
  let synthesis:SpeechSynthesis|undefined;
  function voices(){if(host)hasLocalVoice=host.hasVoice(lang);}
  function connect(device:typeof host){
    initialized=true;
    host=device;
    supported=!!host;
    if(!host)return;
    session=new LocalVoiceSession(host,value=>voiceState=value,text=>onCommand(text));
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
      if(alive&&current===generation){
        pack=result;hasLocalVoice=host.hasVoice(language);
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
  function changeLanguage(){current()?.stop();void check();}
  function start(handsFree=false){
    if(!canStart||document.hidden)return;
    current()?.stop();usingServer=false;privateError='';
    session?.setBlocked(blocked);
    readAnswer=handsFree;
    session?.start(lang,handsFree);
  }
  export function beginTurn(){current()?.beginTurn();}
  export function reply(text:string,kind:VoiceReplyKind='result'){current()?.reply(text,kind,readAnswer);}
  export function stop(){current()?.stop();}
  $effect(()=>{const value=blocked;current()?.setBlocked(value);});
  onMount(()=>{
    alive=true;
    const native=androidVoiceHost(window);
    if(native)connect(native);
    const hide=()=>{if(document.hidden)current()?.stop('Η φωνή σταμάτησε επειδή άλλαξες καρτέλα.');};
    const leave=()=>current()?.stop();
    document.addEventListener('visibilitychange',hide);
    window.addEventListener('pagehide',leave);
    return()=>{
      alive=false;++generation;current()?.stop();serverSession=null;session=null;host?.dispose?.();host=null;
      document.removeEventListener('visibilitychange',hide);window.removeEventListener('pagehide',leave);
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
        <button class="admin-secondary" type="button" onclick={()=>current()?.stop('Η φωνητική συνεδρία σταμάτησε.')}>Διακοπή φωνής</button>
      {:else}
        <button class="admin-primary" type="button" disabled={blocked} onclick={startPrivate}>Μίλησε στον ZEV</button>
      {/if}
    </div>
  </div>
  <p>Ο ήχος και οι απαντήσεις υποβάλλονται σε επεξεργασία στον ιδιωτικό διακομιστή του συλλόγου. Ακούω όσο μένεις εδώ και διαβάζω δυνατά ακόμη και ιδιωτικά στοιχεία. Πες «σταμάτα» για διακοπή.</p>
  {#if privateError||voiceState.detail}<p role="status">{privateError||voiceState.detail}</p>{/if}
  {#if blocked&&!voiceState.active}<p>Ολοκλήρωσε πρώτα την ανοιχτή εργασία.</p>{/if}
  <details>
    <summary>Γλώσσα και φωνή συσκευής</summary>
    <div class="controls">
      <label>Γλώσσα ακρόασης<select bind:value={lang} onchange={changeLanguage} disabled={voiceState.active||installing}>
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
          <p role="status">{packs[pack]}{hasLocalVoice?'':' · Χρειάζεται τοπική φωνή στη γλώσσα σου.'}</p>
        {/if}
      {/if}
    </div>
    <p>Στη λειτουργία συσκευής μόνο το κείμενο στέλνεται στον βοηθό. Η σύντομη συνεδρία δεν εκφωνεί ιδιωτικά αποτελέσματα.</p>
  </details>
</section>
<style>
  .voice,.prompt,label{display:grid;gap:6px;min-width:0}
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
