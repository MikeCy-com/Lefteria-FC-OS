<script lang="ts">
  import {onMount} from 'svelte';
  import {browserVoiceHost,LocalVoiceSession,type VoiceHost,type VoiceLanguage,type VoicePack,
    type VoiceReplyKind,type VoiceState} from './zev-voice.ts';

  let {blocked,onCommand}:{blocked:boolean;onCommand:(text:string)=>void}=$props();
  let lang=$state<VoiceLanguage>('el-GR'),pack=$state<VoicePack>('unavailable'),supported=$state(false),
      checking=$state(false),installing=$state(false),hasLocalVoice=$state(false),readAnswer=$state(false);
  let voiceState=$state<VoiceState>({active:false,phase:'idle',detail:''});
  let host:VoiceHost|null=null,session:LocalVoiceSession|null=null;
  let generation=0,alive=false;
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
  function changeLanguage(){session?.stop();void check();}
  function start(){if(canStart&&!document.hidden){session?.setBlocked(blocked);session?.start(lang);}}
  export function beginTurn(){session?.beginTurn();}
  export function reply(text:string,kind:VoiceReplyKind='result'){session?.reply(text,kind,readAnswer);}
  export function stop(){session?.stop();}
  $effect(()=>{const value=blocked;session?.setBlocked(value);});
  onMount(()=>{
    alive=true;host=browserVoiceHost(window);supported=!!host;
    if(host){
      session=new LocalVoiceSession(host,value=>voiceState=value,text=>onCommand(text));
      session.setBlocked(blocked);void check();
    }
    const hide=()=>{if(document.hidden)session?.stop('Η φωνή σταμάτησε επειδή άλλαξες καρτέλα.');};
    const leave=()=>session?.stop();
    const voices=()=>{if(host)hasLocalVoice=host.hasVoice(lang);};
    document.addEventListener('visibilitychange',hide);
    window.addEventListener('pagehide',leave);
    if('speechSynthesis' in window)window.speechSynthesis.addEventListener('voiceschanged',voices);
    return()=>{
      alive=false;++generation;session?.stop();session=null;host=null;
      document.removeEventListener('visibilitychange',hide);window.removeEventListener('pagehide',leave);
      if('speechSynthesis' in window)window.speechSynthesis.removeEventListener('voiceschanged',voices);
    };
  });
</script>

<section class="voice" aria-label="Φωνητική συνομιλία ZEV" data-testid="zev-voice-panel">
  <header>
    <div><strong>Φωνή ZEV</strong><small>Τοπική συνομιλία · προαιρετική</small></div>
    <span class="status" class:live={voiceState.active} role="status">{voiceState.active?labels[voiceState.phase]:'Φωνή ανενεργή'}</span>
  </header>
  {#if !supported}
    <p>Η συσκευή ή ο browser δεν υποστηρίζει επιβεβαιωμένη τοπική αναγνώριση. Συνέχισε γραπτώς. Δεν χρησιμοποιείται απομακρυσμένη αναγνώριση ως εναλλακτική.</p>
  {:else}
    <div class="controls">
      <label>Γλώσσα ακρόασης<select bind:value={lang} onchange={changeLanguage} disabled={voiceState.active||installing}>
        <option value="el-GR">Ελληνικά</option><option value="en-US">English</option>
      </select></label>
      {#if voiceState.active}
        <button class="admin-secondary" type="button" onclick={()=>session?.stop('Η φωνητική συνεδρία σταμάτησε.')}>Διακοπή φωνής</button>
      {:else}
        <button class="admin-primary" type="button" disabled={!canStart} onclick={start}>Έναρξη φωνής</button>
        {#if pack==='downloadable'}
          <button class="admin-secondary" type="button" disabled={checking||installing} onclick={()=>void install()}>Εγκατάσταση γλώσσας</button>
        {/if}
        <button class="admin-secondary" type="button" disabled={checking||installing} onclick={()=>void check()}>Έλεγχος συσκευής</button>
      {/if}
    </div>
    <label class="read"><input type="checkbox" bind:checked={readAnswer} disabled={voiceState.active}/>
      Εκφώνηση των απαντήσεων (αντί για σύντομη φωνητική ενημέρωση)</label>
    <p>{checking?'Ελέγχω τη διαθεσιμότητα…':installing?'Εγκατάσταση πακέτου από τον browser…':packs[pack]}{hasLocalVoice?' · Τοπική φωνή διαθέσιμη':' · Δεν βρέθηκε τοπική φωνή στην επιλεγμένη γλώσσα'}</p>
    {#if blocked&&!voiceState.active}<p>Ολοκλήρωσε πρώτα την ανοιχτή εργασία.</p>{/if}
    {#if voiceState.detail}<p role="status">{voiceState.detail}</p>{/if}
    <p>Ξεκίνα μία συνεδρία έως 5 λεπτά και μίλα χωρίς κουμπί για κάθε μήνυμα. Το μικρόφωνο κλείνει όταν ο ZEV μιλά ή περιμένει έλεγχο. Πες «σταμάτα» ή «stop» για διακοπή. Η αλλαγή καρτέλας ή η αποσύνδεση σταματά τη συνεδρία. Οι αλλαγές επιβεβαιώνονται στην οθόνη.</p>
    <p>Η φωνή επεξεργάζεται στη συσκευή. Το αναγνωρισμένο κείμενο χρησιμοποιεί την υπάρχουσα συνομιλία και τους δικούς της κανόνες επεξεργασίας. Αν επιλέξεις πλήρη εκφώνηση, τα στοιχεία μπορεί να ακουστούν από παρευρισκόμενους.</p>
  {/if}
</section>
<style>
  .voice{display:grid;gap:8px;padding:12px 0;border-block-end:1px solid var(--admin-line);min-width:0}
  header,.controls{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap}
  header div,label{display:grid;gap:4px}small,p,label{font-size:.8125rem;line-height:1.5;color:var(--admin-muted)}
  p{margin:0}.status{font-size:.8125rem;font-weight:600;color:var(--admin-muted)}.status.live{color:var(--admin-gold)}
  .controls{justify-content:flex-start;align-items:end}select{min-height:44px}
  .read{display:flex;align-items:center;gap:8px;min-height:38px}.read input{width:20px;height:20px;flex:none;accent-color:var(--admin-gold)}
</style>
