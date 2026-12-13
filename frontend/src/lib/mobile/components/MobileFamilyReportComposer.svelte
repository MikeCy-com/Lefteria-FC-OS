<script lang="ts">
  import MobileIcon from './MobileIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {coachFeedbackTargetKey,type CoachFeedbackTarget} from '../coach-feedback-composer.ts';

  let {controller,target,locked,onState}:{
    controller:MobileAuthController;
    target:CoachFeedbackTarget;
    locked:boolean;
    onState:(playerKey:string,dirty:boolean,pending:boolean)=>void;
  }=$props();
  let report=$state(''),pending=$state(false),published=$state(false),error=$state('');
  let lastText='',requestId='';
  const id=$props.id();
  const owner=$derived(target.organization_id==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα');
  let preview:HTMLDialogElement;
  let previewOpen=$state(false);
  let previewButton=$state<HTMLButtonElement>();
  $effect(()=>onState(coachFeedbackTargetKey(target),!!report.trim(),pending));
  async function publish(){
    const text=report.trim();
    if(pending||locked||published||!text)return;
    if(text!==lastText){lastText=text;requestId=crypto.randomUUID();}
    pending=true;error='';
    try{
      await controller.publishFamilyCoachReport(target,requestId,text);
      published=true;
      report='';lastText='';requestId='';
    }catch{error='Η κοινοποίηση δεν επιβεβαιώθηκε. Μπορείς να δοκιμάσεις ξανά.';}
    finally{pending=false;}
  }
</script>

<details class="family-report app-surface">
  <summary>
    <span class="title"><MobileIcon name="users" size={20}/>Αναφορά προς την οικογένεια</span>
    <span class="flag" aria-hidden="true">{published?'Κοινοποιήθηκε':pending?'Κοινοποίηση…':report.trim()?'Πρόχειρο':'Σύνταξη'}</span>
    <MobileIcon name="chevron" size={16}/>
  </summary>
  {#if published}
    <p class="sent" role="status"><MobileIcon name="check" size={20}/>Η αναφορά κοινοποιήθηκε στους κηδεμόνες του παίκτη {target.name}.</p>
  {:else}
    <form onsubmit={event=>{event.preventDefault();void publish();}}>
      <div class="recipient">
        <p class="owner">{owner}</p>
        <strong>{target.name}</strong>
        <p id={id+'-audience'}>Οι συνδεδεμένοι κηδεμόνες θα δουν την αναφορά στο προφίλ του παίκτη.</p>
        <p class="notice"><MobileIcon name="shield" size={18}/>Το πρόχειρο παραμένει εδώ μέχρι να φύγεις από τη σελίδα ή να αλλάξεις παίκτη.</p>
      </div>
      <div class="draft">
        <div class="line">
          <label for={id+'-body'}>Κείμενο αναφοράς</label>
          <span id={id+'-count'}>{report.length} / 1600</span>
        </div>
        <textarea id={id+'-body'} bind:value={report} maxlength="1600" rows="5" required disabled={pending||locked}
          autocomplete="off" aria-describedby={id+'-audience '+id+'-count'}
          placeholder="Περιέγραψε την πρόοδο του παίκτη και ένα σημείο για εξάσκηση."></textarea>
        {#if error}<p role="alert">{error}</p>{/if}
        <div class="actions">
          <button type="button" bind:this={previewButton} disabled={pending||locked||!report.trim()} onclick={()=>{previewOpen=true;preview.showModal();}}>Προεπισκόπηση</button>
          <button type="submit" class="primary" disabled={pending||locked||!report.trim()}>{pending?'Κοινοποίηση…':'Κοινοποίηση στους κηδεμόνες'}</button>
        </div>
      </div>
    </form>
  {/if}
  <dialog bind:this={preview} aria-labelledby={id+'-title'} onclose={()=>{previewOpen=false;previewButton?.focus();}}>
    <h2 id={id+'-title'}>Προεπισκόπηση αναφοράς</h2>
    <p class="owner">{owner} · {target.name}</p>
    {#if previewOpen}<p class="body">{report.trim()}</p>{/if}
    <p>Η προεπισκόπηση δεν κοινοποιεί την αναφορά στους κηδεμόνες.</p>
    <button type="button" class="primary" onclick={()=>preview.close()}>Επιστροφή στην επεξεργασία</button>
  </dialog>
</details>

<style>
  .family-report { min-width:0; margin-top:12px; padding:0; border-top:3px solid var(--lf-accent); overflow-wrap:anywhere; }
  summary,.title,.line,.actions,.notice,.sent { display:flex; align-items:center; gap:8px; }
  summary { min-height:56px; padding:12px 16px; list-style:none; cursor:pointer; }
  summary::-webkit-details-marker { display:none; }
  summary :global(svg),.notice :global(svg),.sent :global(svg) { flex:none; color:var(--lf-accent); }
  details[open] summary > :global(svg) { transform:rotate(180deg); }
  .title { flex:1; font:700 19px/1.2 var(--lf-heading); }
  .flag,.owner { color:var(--lf-accent); font:700 16px/1.25 var(--lf-heading); }
  form { display:grid; grid-template-columns:minmax(0,1fr); gap:18px; border-top:1px solid var(--lf-line); padding:16px; }
  .recipient { padding:14px; border-inline-start:3px solid var(--lf-accent); background:var(--lf-bg); }
  strong,h2 { display:block; font:700 22px/1.2 var(--lf-heading); margin:4px 0 10px; }
  p,.line span { margin:0; font:400 15px/1.45 var(--lf-body); color:var(--lf-muted); }
  .notice { margin-top:12px; font-size:14px; }
  .sent { color:var(--lf-text); padding:16px; }
  .line { justify-content:space-between; flex-wrap:wrap; }
  .line span { font-variant-numeric:tabular-nums; }
  label { font:700 18px var(--lf-heading); }
  textarea { display:block; width:100%; min-width:0; box-sizing:border-box; margin:8px 0 14px; border:1px solid var(--lf-line); background:var(--lf-bg); color:var(--lf-text); padding:12px; font:400 16px/1.45 var(--lf-body); resize:vertical; }
  .actions { flex-wrap:wrap; }
  button { flex:auto; min-height:44px; padding:8px 12px; border:1px solid var(--lf-line); color:var(--lf-text); background:var(--lf-bg); cursor:pointer; font:700 16px/1.25 var(--lf-heading); }
  .primary { color:var(--lf-on-accent); background:var(--lf-accent); }
  button:not(:disabled):hover { border-color:var(--lf-accent); }
  button:disabled { opacity:.55; cursor:default; }
  [role="alert"] { margin-bottom:12px; color:var(--lf-text); border-left:3px solid var(--lf-accent); padding-left:10px; }
  dialog { box-sizing:border-box; width:min(92%,35rem); max-height:88dvh; padding:22px; background:var(--lf-surface); color:var(--lf-text); border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); }
  dialog::backdrop { background:var(--lf-bg); opacity:.8; }
  .body { white-space:pre-wrap; margin:16px 0; padding-block:16px; border-block:1px solid var(--lf-line); font-size:17px; color:var(--lf-text); }
  dialog button { width:100%; margin-top:16px; }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  summary,button,textarea { scroll-margin-block:100px; }
  @media(min-width:768px){
    form { grid-template-columns:minmax(0,1fr) minmax(0,1.65fr); padding:20px; }
    .recipient { padding:20px; }
    .actions { justify-content:flex-end; }
    .actions button { flex:1 1 max-content; }
  }
  @media(max-width:359px){
    summary,form { padding:12px; }
    .title { font-size:17px; }
    .flag { font-size:14px; }
  }
</style>
