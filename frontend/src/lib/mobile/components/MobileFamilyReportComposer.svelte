<script lang="ts">
  import type {MobileAuthController} from '../controller.ts';
  import type {CoachFeedbackTarget} from '../coach-feedback-composer.ts';

  let {controller,target}:{controller:MobileAuthController;target:CoachFeedbackTarget}=$props();
  let report=$state(''),pending=$state(false),published=$state(false),error=$state('');
  let lastText='',requestId='';
  async function publish(){
    const text=report.trim();
    if(pending||published||!text)return;
    if(text!==lastText){lastText=text;requestId=crypto.randomUUID();}
    pending=true;error='';
    try{
      await controller.publishFamilyCoachReport(target,requestId,text);
      published=true;
    }catch{error='Η κοινοποίηση δεν επιβεβαιώθηκε. Μπορείς να δοκιμάσεις ξανά.';}
    finally{pending=false;}
  }
</script>

<details class="family-report app-surface">
  <summary>Αναφορά προς την οικογένεια</summary>
  {#if published}
    <p role="status">Η αναφορά κοινοποιήθηκε στους κηδεμόνες του παίκτη {target.name}.</p>
  {:else}
    <form onsubmit={event=>{event.preventDefault();void publish();}}>
      <label>Αναφορά για τον παίκτη {target.name}
        <textarea bind:value={report} maxlength="1600" rows="4" required disabled={pending}></textarea>
      </label>
      <p>Οι συνδεδεμένοι κηδεμόνες του παίκτη θα δουν το κείμενο στο προφίλ του.</p>
      <button type="submit" disabled={pending||!report.trim()}>{pending?'Κοινοποίηση…':'Κοινοποίηση στους κηδεμόνες'}</button>
      {#if error}<p role="alert">{error}</p>{/if}
    </form>
  {/if}
</details>

<style>
  .family-report { margin-top:12px; padding:12px 14px; }
  summary { cursor:pointer; font:600 16px var(--lf-heading); line-height:1.5; }
  form,label { display:grid; gap:8px; }
  form { margin-top:12px; }
  label,p { font:400 14px/1.4 var(--lf-body); }
  p { margin:4px 0; }
  textarea { width:100%; box-sizing:border-box; border:1px solid var(--lf-line); border-radius:4px; background:var(--lf-surface); color:var(--lf-text); padding:8px; font:inherit; }
  button { justify-self:start; min-height:44px; padding:8px 12px; border:1px solid var(--lf-accent); border-radius:4px; color:var(--lf-accent); background:transparent; cursor:pointer; }
  button:disabled { opacity:.55; cursor:default; }
</style>
