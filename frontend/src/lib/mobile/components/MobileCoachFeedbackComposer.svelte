<script lang="ts">
  import ChoiceSearch from '../../ui/ChoiceSearch.svelte';
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {CoachFeedbackTarget,CoachFeedbackDraft,CoachFeedbackApproved} from '../coach-feedback-composer.ts';
  import {coachFeedbackTargetKey as key,validCoachText} from '../coach-feedback-composer.ts';
  import MobileFamilyReportComposer from './MobileFamilyReportComposer.svelte';
  import './mobile-theme.css';

  let {controller,rosterRecipient=null}:{controller:MobileAuthController;rosterRecipient?:string|null}=$props();
  type Stage='edit'|'draft'|'approved'|'sent';
  let targets=$state<CoachFeedbackTarget[]>([]);
  let selectedKey=$state('');
  let observation=$state('');
  let focusPoint=$state('');
  let language=$state<'el'|'en'>('el');
  let finalText=$state('');
  let signedText=$state('');
  let stage=$state<Stage>('edit');
  let draft=$state<CoachFeedbackDraft|null>(null);
  let approved=$state<CoachFeedbackApproved|null>(null);
  let acknowledgeApproval=$state(false);
  let acknowledgeDelivery=$state(false);
  let busy=$state(false);
  let loading=$state(true);
  let error=$state<string|null>(null);
  let alive=false;
  let familyDirty=$state(false),familyPending=$state(false);
  let discard:HTMLDialogElement;
  let nextPlayer=$state<string|null>(null);

  function reportState(playerKey:string,dirty:boolean,pending:boolean){
    if(playerKey!==selectedKey||stage!=='edit')return;
    familyDirty=dirty;
    familyPending=pending;
  }

  function changePlayer(next:string,confirmed=false){
    if(busy||familyPending||stage!=='edit'||next===selectedKey)return;
    if(next&&!targets.some(item=>key(item)===next))return;
    if(selectedKey){
      if(!confirmed&&(familyDirty||observation.trim()||focusPoint.trim())){
        nextPlayer=next;
        discard.showModal();
        return;
      }
      observation='';
      focusPoint='';
      familyDirty=false;
    }
    selectedKey=next;
    error=null;
  }

  function confirmDiscard(){
    discard.close();
    if(nextPlayer===null)void createDraft(true);
    else changePlayer(nextPlayer,true);
  }
  const selected=$derived(targets.find(target=>key(target)===selectedKey));
  const steps=[['edit','Σύνταξη'],['draft','Έγκριση'],['approved','Αποστολή']] as const;
  const currentStep=$derived(stage==='sent'?steps.length:steps.findIndex(([value])=>value===stage));
  function focusReview(heading:HTMLHeadingElement){
    heading.focus({preventScroll:true});
    heading.scrollIntoView({block:'start'});
  }

  onMount(()=>{
    alive=true;
    void loadTargets(rosterRecipient);
    return()=>{alive=false;targets=[];draft=null;approved=null;signedText='';};
  });
  async function loadTargets(requestedRecipient:string|null=null){
    loading=true;error=null;
    try{
      const result=await controller.getCoachFeedbackTargets();
      if(!alive)return;
      targets=result.items;
      const verified=requestedRecipient ? targets.find(target=>key(target)===requestedRecipient) : undefined;
      selectedKey=verified ? key(verified) : '';
      if(requestedRecipient && !verified)error='Δεν βρέθηκε επαληθευμένη ανάθεση για τον επιλεγμένο παίκτη.';
    }catch{
      if(alive)error='Δεν ήταν δυνατή η επαλήθευση των παικτών που προπονείς.';
    }finally{if(alive)loading=false;}
  }
  async function createDraft(confirmed=false){
    if(!selected||busy||familyPending||stage!=='edit'||
      !validCoachText(observation,5,500)||!validCoachText(focusPoint,5,500))return;
    if(familyDirty&&!confirmed){
      nextPlayer=null;
      discard.showModal();
      return;
    }
    busy=true;error=null;
    try{
      const result=await controller.createCoachFeedbackDraft(selected,observation,focusPoint,language);
      if(!alive)return;
      draft=result;
      signedText='';
      finalText=language==='el'
        ? `Γεια σου ${selected.name}! Παρατήρησα την πρόοδό σου: ${observation}. Ένα σημείο που θα ήθελα να δουλέψεις είναι: ${focusPoint}. Συνέχισε με προσπάθεια και χαρά!`
        : `Hello ${selected.name}! I have noticed your progress: ${observation}. One thing I'd like you to focus on is ${focusPoint}. Keep learning and enjoying football!`;
      familyDirty=false;
      stage='draft';acknowledgeApproval=false;
    }catch{
      if(alive)error='Δεν αποθηκεύτηκε το προσχέδιο. Έλεγξε ότι είσαι ακόμη προπονητής του παίκτη.';
    }finally{if(alive)busy=false;}
  }
  async function approveDraft(){
    if(!draft||stage!=='draft'||busy||!acknowledgeApproval||
      !validCoachText(finalText,30,1600))return;
    busy=true;error=null;
    // Display exactly the final text that was submitted for coach signoff.
    // The editor is locked during the request; never display a later edit as approved.
    const submittedText=finalText;
    try{
      const result=await controller.approveCoachFeedbackDraft(draft,submittedText);
      if(!alive)return;
      signedText=submittedText;
      approved=result;stage='approved';acknowledgeDelivery=false;
    }catch{
      if(alive)error='Η έγκριση απέτυχε. Το μήνυμα δεν αποστάλθηκε.';
    }finally{if(alive)busy=false;}
  }
  async function sendApproved(){
    if(!approved||stage!=='approved'||busy||!acknowledgeDelivery)return;
    busy=true;error=null;
    try{
      await controller.sendCoachFeedback(approved);
      if(alive)stage='sent';
    }catch{
      if(alive)error='Δεν επιβεβαιώθηκε αποστολή. Έλεγξε την ανάθεση και τη σύνδεση πριν δοκιμάσεις ξανά.';
    }finally{if(alive)busy=false;}
  }
</script>

<section class="coach-composer app-destination" data-testid="mobile-coach-feedback-composer" aria-labelledby="coach-feedback-title">
  <header class="app-workspace-heading">
    <h1 id="coach-feedback-title">Καθοδήγηση παικτών</h1>
    <p>Προσωπικά μηνύματα στους παίκτες που σου έχουν ανατεθεί.</p>
  </header>
  {#if loading}
    <p role="status">Επαλήθευση των παικτών της ομάδας σου…</p>
  {:else if targets.length===0&&!error}
    <p role="status">Δεν βρέθηκαν διαθέσιμοι παίκτες με ενεργή ανάθεση για τον λογαριασμό σου.</p>
  {/if}
  {#if targets.length>0}
    <ol class="progress" aria-label="Βήματα προσωπικού μηνύματος">
      {#each steps as [value,label],index}
        <li aria-current={stage===value?'step':undefined} class:done={currentStep>index}>
          <span>{index+1}</span> {label}
        </li>
      {/each}
    </ol>
    <div class="coach-feedback-workspace" class:reviewing={stage!=='edit'}>
    <div class="fields app-surface">
      <h2>Προσωπική ενθάρρυνση παίκτη</h2>
      <p class="explain">Γράψε τι παρατήρησες πραγματικά και ένα σημείο βελτίωσης. Το μήνυμα αποστέλλεται μόνο μετά τον έλεγχο και την έγκρισή σου.</p>
      <label for="coach-feedback-player">Παίκτης</label>
      <ChoiceSearch title="Παίκτης">
        <select id="coach-feedback-player" value={selectedKey} disabled={stage!=='edit'||busy||familyPending}
          onchange={event=>{
            const next=event.currentTarget.value;
            event.currentTarget.value=selectedKey;
            changePlayer(next);
          }}>
          <option value="">Επίλεξε παίκτη</option>
          {#each targets as item (key(item))}
            <option value={key(item)}>{item.name} · {item.organization_id==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα'}</option>
          {/each}
        </select>
      </ChoiceSearch>
      <label for="coach-feedback-language">Γλώσσα μηνύματος</label>
      <select id="coach-feedback-language" bind:value={language} disabled={stage!=='edit'||busy}>
        <option value="el">Ελληνικά</option>
        <option value="en">English</option>
      </select>
      <label for="coach-feedback-observation">Τι παρατήρησες στην προπόνηση;</label>
      <textarea id="coach-feedback-observation" bind:value={observation} rows="3" aria-describedby="observation-limit"
        minlength="5" maxlength="500" disabled={stage!=='edit'||busy}
        placeholder="Π.χ. Έχεις βελτιώσει τον έλεγχο της μπάλας."></textarea>
      {@render textLimit('observation-limit',observation,5,500)}
      <label for="coach-feedback-focus">Σε τι να επικεντρωθεί ο παίκτης;</label>
      <textarea id="coach-feedback-focus" bind:value={focusPoint} rows="3" aria-describedby="focus-limit"
        minlength="5" maxlength="500" disabled={stage!=='edit'||busy}
        placeholder="Π.χ. Να κοιτάζει γύρω πριν δεχτεί μια πάσα."></textarea>
      {@render textLimit('focus-limit',focusPoint,5,500)}
    {#if stage==='edit'}
      <button type="button" class="primary" disabled={busy||familyPending||!selected||
        !validCoachText(observation,5,500)||!validCoachText(focusPoint,5,500)}
        onclick={()=>void createDraft()}>Αποθήκευση προσχεδίου</button>
    {/if}
    </div>
    {#if stage!=='edit'}
      <section class="review app-surface" aria-labelledby="coach-feedback-review">
        {#key stage}
          <h2 id="coach-feedback-review" use:focusReview tabindex="-1">{stage==='sent'?'Αποσταλμένο μήνυμα':stage==='approved'?'Επιβεβαίωση αποστολής':'Έλεγχος μηνύματος'}</h2>
        {/key}
        {#if selected}<p class="recipient">Παραλήπτης: <strong>{selected.name}</strong> · {selected.organization_id==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα'}</p>{/if}
        {#if stage==='draft'}
          <label for="coach-feedback-final">Επεξεργάσου το τελικό κείμενο πριν το εγκρίνεις</label>
          <textarea id="coach-feedback-final" bind:value={finalText} rows="6" maxlength="1600" aria-describedby="final-limit" disabled={busy}></textarea>
          {@render textLimit('final-limit',finalText,30,1600)}
          <label class="confirmation">
            <input type="checkbox" bind:checked={acknowledgeApproval} disabled={busy}/>
            Βεβαιώνω ότι αυτή είναι δική μου παρατήρηση και εγκρίνω προσωπικά τις τελικές λέξεις.
          </label>
          <button type="button" class="primary"
            disabled={busy||!acknowledgeApproval||!validCoachText(finalText,30,1600)}
            onclick={()=>void approveDraft()}>Έγκριση τελικού κειμένου</button>
          <p class="explain">Η έγκριση δεν στέλνει το μήνυμα.</p>
        {:else}
          <p class="message">{signedText}</p>
          {#if stage==='approved'}
            <label class="confirmation">
              <input type="checkbox" bind:checked={acknowledgeDelivery} disabled={busy}/>
              Επιβεβαιώνω την ξεχωριστή αποστολή μόνο σε αυτόν τον παίκτη.
            </label>
            <button type="button" class="primary" disabled={busy||!acknowledgeDelivery}
              onclick={()=>void sendApproved()}>Αποστολή στον παίκτη</button>
          {:else}
            <p class="success" role="status">Το μήνυμα καταχωρίστηκε στα προσωπικά μηνύματα του παίκτη. Δεν σημαίνει ότι έχει διαβαστεί.</p>
            <button type="button" class="primary" disabled={busy} onclick={()=>{
              stage='edit';draft=null;approved=null;signedText='';finalText='';
              observation='';focusPoint='';acknowledgeApproval=false;acknowledgeDelivery=false;
              selectedKey='';error=null;void loadTargets();
            }}>Νέο μήνυμα σε επαληθευμένο παίκτη</button>
          {/if}
        {/if}
      </section>
    {/if}
    </div>
  {/if}
  {#if selected && stage==='edit'}
    {#key key(selected)}<MobileFamilyReportComposer {controller} target={selected} locked={busy} onState={reportState}/>{/key}
  {/if}
  <dialog bind:this={discard} aria-labelledby="coach-discard-title">
    <h2 id="coach-discard-title">{nextPlayer===null?'Συνέχεια με το προσωπικό μήνυμα;':'Αλλαγή παίκτη;'}</h2>
    <p>{nextPlayer===null
      ? 'Αν αποθηκεύσεις το προσχέδιο του μηνύματος, η αναφορά προς την οικογένεια θα χαθεί χωρίς να κοινοποιηθεί.'
      : 'Τα μη αποθηκευμένα κείμενα για τον τρέχοντα παίκτη θα χαθούν.'}</p>
    <div>
      <button type="button" class="primary" onclick={()=>discard.close()}>Συνέχεια επεξεργασίας</button>
      <button type="button" disabled={busy||familyPending} onclick={confirmDiscard}>
        {nextPlayer===null?'Αποθήκευση μηνύματος':'Απόρριψη και αλλαγή'}
      </button>
    </div>
  </dialog>
  {#if error}
    <p class="error" role="alert">{error}</p>
    {#if !targets.length && !loading}
      <button type="button" class="primary" onclick={()=>void loadTargets(rosterRecipient)}>Δοκιμή ξανά</button>
    {/if}
  {/if}
  <p class="explain">Μην καταγράφεις ιατρικές πληροφορίες, συγκρίσεις με συμπαίκτες ή παρατηρήσεις που δεν έχεις κάνει προσωπικά. Ο AI agent δεν μπορεί να εγκρίνει ή να στείλει μήνυμα αντί για εσένα.</p>
</section>

{#snippet textLimit(id:string,text:string,min:number,max:number)}
  <small {id} class="limit" class:issue={text.length>0&&!validCoachText(text,min,max)}>
    {#if text.trim()!==text}Αφαίρεσε τα κενά στην αρχή ή στο τέλος.
    {:else if text.length>=min&&!validCoachText(text,min,max)}Γράψε σε μία γραμμή χωρίς ειδικούς χαρακτήρες ελέγχου.
    {:else}Τουλάχιστον {min} χαρακτήρες{/if}
    <span>{text.length} / {max}</span>
  </small>
{/snippet}

<style>
  dialog{width:min(92%,30rem);box-sizing:border-box;padding:20px;background:var(--lf-surface);color:var(--lf-text);border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);overflow-wrap:anywhere}
  dialog::backdrop{background:var(--lf-bg);opacity:.8}
  dialog h2{margin:0;font-size:22px}
  dialog p{line-height:1.45}
  dialog div{display:flex;flex-wrap:wrap;gap:8px}
  dialog button{flex:auto;font:700 16px/1.2 var(--lf-heading);border-radius:0}
  dialog button:not(.primary){border:1px solid var(--lf-line);background:var(--lf-bg);color:var(--lf-text)}
  dialog button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  .progress{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:4px;padding:0;margin:0;list-style:none}
  .progress li{padding:10px 4px;border-top:2px solid var(--lf-line);background:var(--lf-surface);color:var(--lf-muted);font:600 15px var(--lf-heading);text-align:center;overflow-wrap:anywhere}
  .progress li.done{border-color:var(--lf-accent);color:var(--lf-accent)}
  .progress li[aria-current]{background:var(--lf-accent);border-color:var(--lf-accent);color:var(--lf-on-accent)}
  .progress li span{margin-inline-end:4px}
  .review h2{scroll-margin-block-start:calc(var(--app-bar,72px) + 20px)}
  .limit{display:flex;justify-content:space-between;gap:8px;margin-bottom:6px;font-size:13px;color:var(--lf-muted)}
  .limit span{white-space:nowrap;font-variant-numeric:tabular-nums}
  .limit.issue{color:var(--lf-accent)}
  .coach-composer{max-width:1180px;color:var(--lf-text);font-family:var(--lf-body)}
  .coach-feedback-workspace{display:grid;align-items:start;gap:14px;min-width:0}
  h2{font-family:var(--lf-heading);font-size:25px;line-height:1.16}
  .explain{font-size:13px;line-height:1.65;color:var(--lf-muted)}
  .fields{display:grid;gap:8px}
  .fields h2,.fields p{margin:0}
  .fields .primary{justify-self:start;margin-top:8px}
  label{font-weight:600;font-size:15px}
  select,textarea{width:100%;min-width:0;border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:12px;background:var(--lf-bg);color:var(--lf-text);font:inherit;font-size:16px;min-height:44px}
  textarea{resize:vertical;line-height:1.6}
  button{font:inherit;border-radius:9px;min-height:44px;padding:11px 16px;cursor:pointer}
  button:disabled{cursor:default;opacity:.55}
  .primary{border:1px solid var(--lf-gold);background:var(--lf-gold);color:#17130a;font-weight:800}
  .review{border-left:3px solid var(--lf-accent);display:grid;gap:12px}
  .review h2{margin:0}.review label{margin-top:4px}
  .confirmation{display:flex;gap:12px;align-items:start;font-weight:500;line-height:1.5}
  .confirmation input{width:20px;height:20px;flex-shrink:0;accent-color:var(--lf-gold)}
  .message{white-space:pre-wrap;font-size:14px;line-height:1.7}
  .recipient{font-size:13px;color:var(--lf-muted);margin:0}
  .success{color:#a8e7a8;font-weight:700}.error{color:#ffcdbe;font-size:13px}
  @media(min-width:780px) and (max-width:1023px), (min-width:1180px){.coach-feedback-workspace.reviewing{grid-template-columns:repeat(2,minmax(0,1fr))}}
</style>
