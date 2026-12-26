<script lang="ts">
  import {onMount,tick} from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {prepareEducationalShare,type ShareCapability,type ShareResult} from '../training-achievement-browser-share.ts';
  import type {ShareCardFormat} from '../training-achievement-share-card.ts';
  import type {EducationCode} from '../training-achievements.ts';
  let {capability,code,onClose}:{capability:ShareCapability;code:EducationCode;onClose:()=>void}=$props();
  let format=$state<ShareCardFormat>('story');
  let preview=$state<Awaited<ReturnType<typeof prepareEducationalShare>>>(null);
  let busy=$state(false),notice=$state('');
  let alive=false,epoch=0;
  let heading:HTMLHeadingElement;
  let opener:HTMLElement|null=null;
  async function closePanel(){
    const trigger=opener;
    onClose();
    await tick();
    if(trigger?.isConnected)trigger.focus();
  }
  function clear(){epoch++;preview?.dispose();preview=null;busy=false;notice='';}
  async function prepare(next:ShareCardFormat){
    clear();format=next;const id=epoch;
    if(!alive||!capability.isCurrent()||document.hidden)return;
    busy=true;
    try{
      const data=await prepareEducationalShare(capability,code,next);
      if(!alive||epoch!==id||!capability.isCurrent()||document.hidden){data?.dispose();return;}
      preview=data;
      if(!data)notice='Η κοινοποίηση δεν είναι διαθέσιμη για αυτό το επίτευγμα.';
    }catch{if(alive&&epoch===id)notice='Δεν ήταν δυνατή η δημιουργία προεπισκόπησης.';}
    finally{if(alive&&epoch===id)busy=false;}
  }
  const messages:Record<ShareResult,string>={
    'share-sheet-completed':'Ολοκληρώθηκε η επιλογή κοινοποίησης στη συσκευή σου.',
    'download-requested':'Ζητήθηκε η αποθήκευση της εικόνας.',
    'caption-copied':'Το κείμενο αντιγράφηκε.',
    cancelled:'Η κοινοποίηση ακυρώθηκε.',
    unsupported:'Η συσκευή δεν υποστηρίζει αυτή την επιλογή. Μπορείς να αποθηκεύσεις την εικόνα.',
    'gesture-expired':'Η κοινοποίηση δεν πρόλαβε να ανοίξει. Πάτησε «Αποθήκευση εικόνας» για να κρατήσεις την εικόνα.',
    denied:'Η άδεια κοινοποίησης δεν είναι πλέον διαθέσιμη.',
    failed:'Η ενέργεια δεν ολοκληρώθηκε. Δοκίμασε ξανά ή αποθήκευσε την εικόνα.'
  };
  async function perform(action:'share'|'download'|'copy'){
    const current=preview,id=epoch;
    if(!current||busy||!capability.isCurrent())return;
    busy=true;notice='';
    const result=await current.perform(action);
    if(!alive||epoch!==id)return;
    if(result==='denied'){clear();notice=messages.denied;return;}
    notice=messages[result];busy=false;
  }
  function visibility(){if(document.hidden)clear();}
  onMount(()=>{
    opener=document.activeElement instanceof HTMLElement?document.activeElement:null;
    heading.focus({preventScroll:true});
    heading.scrollIntoView({block:'start'});
    alive=true;void prepare('story');
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="share-panel" aria-label="Κοινοποίηση εκπαιδευτικού επιτεύγματος" aria-busy={busy} data-testid="educational-share-panel">
  <header>
    <h3 bind:this={heading} tabindex="-1">Προεπισκόπηση επιτεύγματος</h3>
    <button class="close" type="button" onclick={closePanel} aria-label="Κλείσιμο κοινοποίησης"><MobileIcon name="close" size={18}/></button>
  </header>
  <p>Μόνο το εκπαιδευτικό επίτευγμα, χωρίς όνομα, φωτογραφία ή βαθμολογία. Η δημοσίευση είναι δική σου επιλογή.</p>
  <div class="formats" role="group" aria-label="Μορφή εικόνας">
    <button type="button" aria-pressed={format==='story'} onclick={()=>void prepare('story')} disabled={busy}>Story · 9:16</button>
    <button type="button" aria-pressed={format==='square'} onclick={()=>void prepare('square')} disabled={busy}>Post · 1:1</button>
  </div>
  {#if preview}
    <div class="review">
      <div class="image"><img src={preview.previewUrl} alt="Προεπισκόπηση εκπαιδευτικού επιτεύγματος" class:portrait={format==='story'}/></div>
      <div class="choices">
        <h4>Κείμενο κοινοποίησης</h4>
        <p class="caption">{preview.caption}</p>
        <div class="actions">
          <button class="primary" type="button" disabled={busy} onclick={()=>void perform('share')}>Κοινοποίηση</button>
          <button type="button" disabled={busy} onclick={()=>void perform('download')}>Αποθήκευση εικόνας</button>
          <button type="button" disabled={busy} onclick={()=>void perform('copy')}>Αντιγραφή κειμένου</button>
        </div>
      </div>
    </div>
  {:else if busy}<p role="status">Επαλήθευση άδειας και προετοιμασία εικόνας…</p>
  {:else}<button type="button" onclick={()=>void prepare(format)}>Νέα προσπάθεια</button>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  <p class="caption">Η διαθέσιμη λίστα εφαρμογών εξαρτάται από τη συσκευή. Η ανάκληση της άδειας δεν διαγράφει εικόνες που έχουν ήδη δημοσιευτεί.</p>
</section>
<style>
  .share-panel { min-width:0; margin-top:16px; padding:14px; border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); background:var(--lf-bg); color:var(--lf-text); overflow-wrap:anywhere; container-type:inline-size; }
  header,.formats,.actions,button { display:flex; align-items:center; gap:8px; }
  header { justify-content:space-between; margin-bottom:8px; }
  h3,h4 { margin:0; font:700 20px/1.2 var(--lf-heading); scroll-margin-block:120px; }
  h4 { font-size:17px; color:var(--lf-accent); }
  p { margin:0; font:400 15px/1.4 var(--lf-body); }
  .caption { color:var(--lf-muted); margin-top:10px; }
  [role="status"] { margin-top:10px; border-left:3px solid var(--lf-accent); padding:8px; background:var(--lf-surface); }
  button { justify-content:center; min-height:44px; min-width:0; padding:8px 10px; color:var(--lf-text); border:1px solid var(--lf-line); background:var(--lf-surface); font:700 16px/1.2 var(--lf-heading); cursor:pointer; }
  .close { flex:none; width:44px; }
  button:disabled { opacity:.55; cursor:default; }
  button:not(:disabled):hover { border-color:var(--lf-accent); }
  button[aria-pressed=true] { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-accent); }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  .formats,.actions { flex-wrap:wrap; margin-block:12px; }
  .formats button,.actions button { flex:1 1 auto; }
  .actions .primary { flex-basis:100%; background:var(--lf-accent); color:var(--lf-on-accent); }
  .review { display:grid; grid-template-columns:minmax(0,1fr); gap:16px; }
  .image { display:grid; place-items:center; min-width:0; padding:10px; border:1px solid var(--lf-line); background:repeating-linear-gradient(120deg,var(--lf-bg) 0 16px,var(--lf-surface) 16px 18px); }
  img { display:block; width:min(100%,254px); height:auto; }
  .portrait { width:min(100%,clamp(128px,20dvh,220px)); }
  @container (min-width:540px){
    .review { grid-template-columns:minmax(0,1fr) minmax(0,1.2fr); gap:22px; align-items:center; }
    .formats button { flex:0 1 152px; }
    .actions button { flex-basis:100%; }
    .portrait { width:min(100%,206px); }
  }
</style>
