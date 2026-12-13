<script lang="ts">
  import { untrack, type Snippet } from 'svelte';
  import PublicIcon from './PublicIcon.svelte';
  import { safeContactEmail, contactEmailDraftHref } from './contact-email';
  import type { PublicOrganization } from './types';

  let { organization, email, initialSubject = '', academyTrial = false, privacyLink }: {
    organization: PublicOrganization;
    email?: string | null;
    initialSubject?: string;
    academyTrial?: boolean;
    privacyLink?: Snippet;
  } = $props();
  const validEmail = $derived(safeContactEmail(email));
  const owner = $derived(organization === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC');
  let senderName = $state('');
  let senderEmail = $state('');
  let subject = $state(untrack(()=>initialSubject));
  let previousInitialSubject=$state(untrack(()=>initialSubject));
  let message = $state('');
  let mailClientOpened = $state(false);
  let privacyAcknowledged=$state(false),sending=$state(false),received=$state(false),submissionError=$state('');
  const subjectCodes:Record<string,string>={'Γενική Ερώτηση':'general','Εγγραφή Ακαδημίας':'academy','Πληροφορίες Εισιτηρίων':'tickets','Συνεργασία/Χορηγία':'partnership','Άλλο':'other'};
  $effect(()=>{
    if(initialSubject!==previousInitialSubject){
      previousInitialSubject=initialSubject;
      subject=initialSubject;
      editDraft();
    }
  });

  // Email fallback is a distinct, explicit action. Never claim a received
  // enquiry unless the server confirms the committed private intake.
  async function submitContact(event:SubmitEvent){
    event.preventDefault();
    if(sending||!privacyAcknowledged||!subjectCodes[subject])return;
    const ownerAtSubmit=organization;
    sending=true;received=false;submissionError='';mailClientOpened=false;
    try{
      const response=await fetch('/api/public/contact',{method:'POST',credentials:'omit',cache:'no-store',
        headers:{'Content-Type':'application/json','Accept':'application/json'},
        body:JSON.stringify({organization_id:ownerAtSubmit,sender_name:senderName.trim(),sender_email:senderEmail.trim(),
          subject:subjectCodes[subject],message:message.trim(),privacy_acknowledged:true})});
      if(organization!==ownerAtSubmit)return;
      if(response.status!==202){submissionError=response.status===429?'Προσπαθήστε ξανά αργότερα.':'Η ηλεκτρονική υποβολή δεν επιβεβαιώθηκε. Μπορείτε να χρησιμοποιήσετε το email.';return;}
      const result:unknown=await response.json();
      if(!result||typeof result!=='object'||(result as {code?:unknown}).code!=='received'){
        submissionError='Η παραλαβή δεν επιβεβαιώθηκε.';return;
      }
      if(organization!==ownerAtSubmit)return;
      received=true;senderName='';senderEmail='';subject=academyTrial?initialSubject:'';message='';privacyAcknowledged=false;
    }catch{if(organization===ownerAtSubmit)submissionError='Η παραλαβή δεν επιβεβαιώθηκε. Δοκιμάστε αργότερα.';}
    finally{sending=false;}
  }
  function revealFeedback(node: HTMLElement) {
    node.focus({preventScroll:true});
    node.scrollIntoView({block:'nearest'});
  }
  function editDraft() {
    received = false;
    submissionError = '';
    mailClientOpened = false;
  }
  function openEmailDraft(event: Event) {
    event.preventDefault();
    mailClientOpened = false;
    const href = contactEmailDraftHref(validEmail,{
      name:senderName,replyEmail:senderEmail,
      organizationLabel:owner,subject,message
    });
    if (!href) return;
    window.location.href = href;
    mailClientOpened = true;
  }
</script>

<form class="contact-message-form" oninput={editDraft} onsubmit={submitContact} data-testid="contact-form">
  <div class="contact-direct-fields">
    <label for="contact-name">Ονοματεπώνυμο
      <input id="contact-name" data-testid="contact-name" type="text" required minlength="2" maxlength="120"
        readonly={sending} autocomplete="name" placeholder="Εισάγετε το όνομά σας" bind:value={senderName} />
    </label>
    <label for="contact-email">Email
      <input id="contact-email" data-testid="contact-email" type="email" required maxlength="254"
        readonly={sending} autocomplete="email" placeholder="Εισάγετε το email σας" bind:value={senderEmail} />
    </label>
  </div>
  {#if !academyTrial}
  <label for="contact-subject">ΘΕΜΑ</label>
  <select id="contact-subject" data-testid="contact-subject" bind:value={subject} disabled={sending} required>
    <option value="" disabled>Επιλέξτε θέμα</option>
    <option value="Γενική Ερώτηση">Γενική Ερώτηση</option>
    <option value="Εγγραφή Ακαδημίας">Εγγραφή Ακαδημίας</option>
    <option value="Πληροφορίες Εισιτηρίων">Πληροφορίες Εισιτηρίων</option>
    <option value="Συνεργασία/Χορηγία">Συνεργασία/Χορηγία</option>
    <option value="Άλλο">Άλλο</option>
  </select>
  {/if}
  <label for="contact-message">ΜΗΝΥΜΑ</label>
  <textarea id="contact-message" data-testid="contact-message" required maxlength="2000" readonly={sending} aria-describedby="contact-guidance"
    bind:value={message} placeholder="Γράψτε το μήνυμά σας" rows="5"></textarea>
  <div class="contact-guidance">
    <p id="contact-guidance" class="contact-form-note">Μην συμπεριλαμβάνετε ιατρικά ή άλλα ευαίσθητα δεδομένα παιδιών στο μήνυμα.</p>
    <span aria-hidden="true">{message.length} / 2000</span>
  </div>
  <label class="contact-privacy"><input type="checkbox" disabled={sending} required bind:checked={privacyAcknowledged}/> <span>Έχω διαβάσει την {#if privacyLink}{@render privacyLink()}{:else}<a href="/privacy">πολιτική απορρήτου</a>{/if} και κατανοώ ότι τα στοιχεία θα χρησιμοποιηθούν για απάντηση στο αίτημά μου.</span></label>
  <button class="public-button contact-send-button" type="submit" disabled={sending||!privacyAcknowledged} data-testid="contact-submit">
    {sending ? 'ΥΠΟΒΟΛΗ…' : academyTrial ? 'ΑΠΟΣΤΟΛΗ ΕΝΔΙΑΦΕΡΟΝΤΟΣ' : 'ΑΠΟΣΤΟΛΗ ΜΗΝΥΜΑΤΟΣ'} <PublicIcon name="arrow" size={18} />
  </button>
  {#if received}<p use:revealFeedback tabindex="-1" class="contact-compose-status" role="status" data-testid="contact-received">Το μήνυμά σας καταχωρίστηκε στον σύλλογο.</p>{/if}
  {#if submissionError}<p use:revealFeedback tabindex="-1" class="contact-unavailable" role="alert">{submissionError}</p>{/if}
  {#if validEmail}
    <button type="button" class="public-button public-button-outline" disabled={sending||!senderName.trim()||!senderEmail.trim()||!subject||!message.trim()} onclick={openEmailDraft}>ΕΝΑΛΛΑΚΤΙΚΑ: ΑΝΟΙΓΜΑ EMAIL</button>
    {#if mailClientOpened}<p role="status" class="contact-compose-status" data-testid="contact-email-compose-status">Το πρόχειρο άνοιξε στην εφαρμογή email σας. Πατήστε Αποστολή εκεί. Δεν έχει επιβεβαιωθεί παραλαβή.</p>{/if}
  {/if}
</form>

<style>
  .contact-message-form { display:grid;gap:12px;padding-block-start:24px; }
  .contact-direct-fields { display:grid;gap:14px; }
  .contact-direct-fields label { display:grid;gap:8px; }
  .contact-message-form label { margin-top:5px;font-weight:700;font-size:.88rem;color:var(--lf-color-text); }
  .contact-message-form :is(input:not([type="checkbox"]),select,textarea) {
    display:block;width:100%;min-height:48px;
    background:var(--lf-color-surface);border:1px solid var(--lf-color-border);
    border-radius:var(--lf-layout-button-radius,0);color:var(--lf-color-text);
    padding:11px 13px;font:inherit;font-size:1rem;
  }
  .contact-message-form textarea { min-height:122px;resize:vertical; }
  .contact-message-form :is(input,select,textarea):focus-visible {
    outline:2px solid var(--lf-color-accent);outline-offset:3px;
  }
  .contact-privacy { display:flex;gap:9px;align-items:flex-start;line-height:1.55; }
  .contact-privacy input { width:16px;height:16px;flex:none;margin-top:3px;accent-color:var(--lf-color-accent); }
  .contact-privacy a { color:var(--lf-color-link);text-decoration:underline; }
  .contact-send-button { margin-top:12px;width:100%; }
  .contact-send-button:disabled { opacity:.55;cursor:not-allowed; }
  .contact-compose-status,.contact-unavailable { padding:12px 14px;border-inline-start:2px solid var(--lf-color-accent);background:var(--lf-color-surface); }
  .contact-guidance {
    display:flex;align-items:baseline;gap:12px;justify-content:space-between;color:var(--lf-color-muted);
    font-size:14px;line-height:1.45
  }
  .contact-guidance span {white-space:nowrap;font-variant-numeric:tabular-nums}
  .contact-guidance .contact-form-note {font-size:14px;margin:0;color:inherit}
  .contact-direct-fields,.contact-message-form label,.contact-message-form :is(input,textarea,select){min-width:0}
  .contact-message-form {grid-template-columns:minmax(0,1fr)}
  .contact-message-form :is(.contact-compose-status,.contact-unavailable) {scroll-margin-block:calc(var(--public-header,64px) + 12px) 24px;line-height:1.55}
  :global(.contact-original-layout) .contact-message-form {border:none;border-radius:0}
  .contact-message-form .contact-privacy {padding-block:8px;cursor:pointer}
  .contact-privacy input {width:20px;height:20px}
  @media(min-width:1200px) { .contact-direct-fields {grid-template-columns:repeat(2,minmax(0,1fr))} }
  @media(max-width:440px) { .contact-direct-fields { grid-template-columns:minmax(0,1fr);gap:8px; } }
</style>
