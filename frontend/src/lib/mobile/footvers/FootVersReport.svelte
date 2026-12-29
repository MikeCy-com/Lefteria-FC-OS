<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller';
  import type {FanSocialPost} from '../fan-social';

  let {controller,post,valid,onClose,onUnavailable}:{
    controller:MobileAuthController;post:FanSocialPost;valid:()=>boolean;
    onClose:()=>void;onUnavailable:()=>void
  }=$props();
  const reasons={
    child_safety:'Κίνδυνος για παιδί', violence:'Βία ή απειλές', harassment:'Παρενόχληση ή εκφοβισμός',
    hate:'Ρητορική μίσους', sexual:'Σεξουαλικό περιεχόμενο', spam:'Ανεπιθύμητο ή παραπλανητικό περιεχόμενο'
  };
  const request=new AbortController();
  let dialog:HTMLDialogElement;
  let reason=$state(''),error=$state(''),busy=$state(false),sent=$state(false);

  onMount(()=>{
    dialog.showModal();
    return ()=>{request.abort();dialog.close();};
  });

  async function submit(event:SubmitEvent){
    event.preventDefault();
    if(busy || sent || !valid() || !Object.hasOwn(reasons,reason))return;
    busy=true;error='';
    try{
      await controller.reportFootVersPost(post.id,post.revision,reason,request.signal);
      if(!request.signal.aborted && valid())sent=true;
    }catch(cause){
      if(request.signal.aborted || !valid())return;
      const status=cause && typeof cause==='object' && 'status' in cause?cause.status:null;
      if(status===404 || status===409){onUnavailable();return;}
      error=status===429?'Έφτασες το όριο αναφορών. Δοκίμασε αργότερα.':
        status===403?'Δεν έχεις πρόσβαση σε αυτή την ενέργεια.':'Η αποστολή δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
    }finally{if(!request.signal.aborted)busy=false;}
  }
</script>

<dialog bind:this={dialog} aria-labelledby="report-title" oncancel={onClose}>
  <h2 id="report-title">Αναφορά ανάρτησης</h2>
  {#if sent}
    <p role="status">Λάβαμε την αναφορά σου. Ευχαριστούμε που βοηθάς την κοινότητα.</p>
    <button class="primary" type="button" onclick={onClose}>Κλείσιμο</button>
  {:else}
    <p>Η ομάδα ελέγχου του FootVers θα δει την ανάρτηση και τον λόγο της αναφοράς. Το όνομά σου δεν εμφανίζεται στην αναφορά.</p>
    <form onsubmit={submit} aria-busy={busy}>
      <fieldset disabled={busy}>
        <legend>Τι σε ανησυχεί στην ανάρτηση του χρήστη {post.author.display_name};</legend>
        {#each Object.entries(reasons) as [key,label]}
          <label><input type="radio" name="reason" value={key} bind:group={reason} required/>{label}</label>
        {/each}
      </fieldset>
      {#if error}<p role="alert">{error}</p>{/if}
      <footer>
        <button type="button" onclick={onClose}>{busy?'Κλείσιμο':'Ακύρωση'}</button>
        <button class="primary" type="submit" disabled={!reason||busy}>{busy?'Αποστολή…':'Αποστολή αναφοράς'}</button>
      </footer>
    </form>
  {/if}
</dialog>

<style>
  dialog{width:min(92vw,28rem);max-height:90dvh;overflow:auto;overflow-wrap:anywhere;padding:20px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text)}
  dialog::backdrop{background:var(--lf-bg);opacity:.8}
  h2{margin:0;font:700 1.4rem/1.2 var(--lf-heading)}
  p{line-height:1.5;color:var(--lf-muted)}
  fieldset{margin:0;padding:0;min-width:0;border:0}
  legend{font-weight:700;margin-bottom:8px}
  label,footer{display:flex;align-items:center;gap:12px;min-height:44px}
  input{flex:none;accent-color:var(--lf-accent);width:1.25rem;height:1.25rem}
  footer{flex-wrap:wrap;justify-content:flex-end;margin-top:16px}
  button{font:inherit;font-weight:700;min-height:44px;padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);color:var(--lf-text);background:var(--lf-bg);cursor:pointer}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent)}
  button:disabled{opacity:.55;cursor:default}
  :focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
</style>
