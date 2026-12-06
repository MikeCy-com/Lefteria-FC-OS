<script lang="ts">
  import {onMount} from 'svelte';
  import {prepareEducationalShare,type ShareCapability,type ShareResult} from '../training-achievement-browser-share.ts';
  import type {ShareCardFormat} from '../training-achievement-share-card.ts';
  import type {EducationCode} from '../training-achievements.ts';
  let {capability,code,onClose}:{capability:ShareCapability;code:EducationCode;onClose:()=>void}=$props();
  let format=$state<ShareCardFormat>('story');
  let preview=$state<Awaited<ReturnType<typeof prepareEducationalShare>>>(null);
  let busy=$state(false),notice=$state('');
  let alive=false,epoch=0;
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
    alive=true;void prepare('story');
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="share-panel" aria-label="Κοινοποίηση εκπαιδευτικού επιτεύγματος" aria-busy={busy} data-testid="educational-share-panel">
  <header><h3>Μοιράσου το επίτευγμά σου</h3><button type="button" onclick={onClose} aria-label="Κλείσιμο κοινοποίησης">✕</button></header>
  <p>Μόνο το εκπαιδευτικό επίτευγμα, χωρίς όνομα, φωτογραφία ή βαθμολογία. Η δημοσίευση είναι δική σου επιλογή.</p>
  <div class="formats" aria-label="Μορφή εικόνας">
    <button type="button" aria-pressed={format==='story'} onclick={()=>void prepare('story')} disabled={busy}>Story · 9:16</button>
    <button type="button" aria-pressed={format==='square'} onclick={()=>void prepare('square')} disabled={busy}>Post · 1:1</button>
  </div>
  {#if preview}
    <img src={preview.previewUrl} alt="Προεπισκόπηση εκπαιδευτικού επιτεύγματος" class:portrait={format==='story'}/>
    <div class="actions">
      <button class="primary" type="button" disabled={busy} onclick={()=>void perform('share')}>Κοινοποίηση</button>
      <button type="button" disabled={busy} onclick={()=>void perform('download')}>Αποθήκευση εικόνας</button>
      <button type="button" disabled={busy} onclick={()=>void perform('copy')}>Αντιγραφή κειμένου</button>
    </div>
    <p class="caption">{preview.caption}</p>
  {:else if busy}<p role="status">Επαλήθευση άδειας και προετοιμασία εικόνας…</p>
  {:else}<button type="button" onclick={()=>void prepare(format)}>Νέα προσπάθεια</button>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  <p class="caption">Η διαθέσιμη λίστα εφαρμογών εξαρτάται από τη συσκευή. Η ανάκληση της άδειας δεν διαγράφει εικόνες που έχουν ήδη δημοσιευτεί.</p>
</section>
<style>
  .share-panel{min-width:0;margin:12px 0;padding:14px;border:1px solid var(--lf-brand-edge);border-radius:12px;background:var(--lf-surface)}
  header{display:flex;align-items:center;justify-content:space-between;gap:8px}h3{margin:0;font-size:17px}
  p{font-size:13px;line-height:1.55;overflow-wrap:anywhere}
  button{font:inherit;color:inherit;min-height:44px;background:var(--lf-line);border:1px solid #777;border-radius:8px;padding:8px 12px;cursor:pointer}
  button:disabled{opacity:.5}button[aria-pressed=true]{border-color:var(--lf-accent);color:var(--lf-accent)}
  .formats,.actions{display:flex;gap:8px;flex-wrap:wrap;margin:10px 0}.primary{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent);font-weight:700}
  img{display:block;width:min(100%,320px);height:auto;margin:12px auto;border-radius:8px;border:1px solid #777}.portrait{width:min(100%,240px)}
  .caption{color:var(--lf-muted);font-size:12px}
</style>
