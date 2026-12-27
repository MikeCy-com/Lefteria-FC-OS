<script lang="ts">
  import { onDestroy } from 'svelte';
  import type { Snippet } from 'svelte';
  import PublicIcon from './PublicIcon.svelte';
  import { safeContactEmail, contactEmailDraftHref } from './contact-email';
  import { groupLabel, type GroupRequest } from './academy-enquiries';
  import { enquiryMessage, enquirySubjects } from './enquiry';
  import type { PublicOrganization } from './types';

  let { organization, email, initialSubject = '', academyTrial = false, privacyLink,
    changeRecipient, confirmReference, group=null, missingGroup=false, available = true, reference = null, referenceUnavailable = false }: {
    organization: PublicOrganization;
    email?: string | null;
    initialSubject?: string;
    academyTrial?: boolean;
    privacyLink?: Snippet;
    changeRecipient?: (owner: PublicOrganization, topic: string) => Promise<void>;
    available?: boolean;
    group?: GroupRequest|null;
    missingGroup?: boolean;
    reference?: string | null;
    referenceUnavailable?: boolean;
    confirmReference?: () => Promise<boolean>;
  } = $props();
  // A fixed catalogue enquiry goes through the existing club inbox only.
  const validEmail = $derived(confirmReference || group || missingGroup ? null : safeContactEmail(email));
  let disposed=false;
  onDestroy(()=>{disposed=true;});
  const owner = $derived(organization === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC');
  let senderName = $state('');
  let senderEmail = $state('');
  let subject = $derived(initialSubject);
  let message = $state('');
  let mailClientOpened = $state(false);
  let privacyAcknowledged=$state(false),sending=$state(false),received=$state(false),submissionError=$state('');
  let changingRecipient = $state(false);
  const busy = $derived(sending || changingRecipient);
  const subjectCode = $derived(group?'academy':enquirySubjects.find(item => item.label === subject)?.code);
  let infoOnly=$state(false);
  let trialClosed=$state(false);
  let withdrawn=$state(false);
  const intent=$derived(infoOnly?'information':group?.intent);
  const stoppedTrial=$derived(intent==='trial' && (!!group?.closed || trialClosed));
  const blocked=$derived(!available || missingGroup || withdrawn || stoppedTrial);
  const label=$derived(group && intent ? groupLabel(group.details,group.slug,intent) : reference);
  const draft = $derived(enquiryMessage(label, message));
  const destination = $derived({ organization, reference, initialSubject, referenceUnavailable, available, group, missingGroup });
  $effect(() => {
    // Sender fields stay in this component across recipient changes. Consent
    // and delivery feedback belong only to the current addressee and item.
    void destination;
    infoOnly=false;trialClosed=false;withdrawn=false;
    privacyAcknowledged = false;
    editDraft();
  });

  function requestInformation(){
    if(!group || busy || withdrawn)return;
    infoOnly=true;
    privacyAcknowledged=false;
    editDraft();
  }

  async function switchRecipient(next: string) {
    if (busy || !changeRecipient || (next !== 'lefteria_fc' && next !== 'lefteria_fc_academy')) return;
    changingRecipient = true;
    privacyAcknowledged = false;
    editDraft();
    try {
      await changeRecipient(next, subjectCode ?? '');
    } catch {
      submissionError = 'Δεν ήταν δυνατή η αλλαγή παραλήπτη. Δοκιμάστε ξανά.';
    } finally {
      changingRecipient = false;
    }
  }

  // Email fallback is a distinct, explicit action. Never claim a received
  // enquiry unless the server confirms the committed private intake.
  async function submitContact(event:SubmitEvent){
    event.preventDefault();
    if(busy||blocked||!privacyAcknowledged||!subjectCode)return;
    if(senderName.trim().length<2||!message.trim()||draft.body.length>2000){
      submissionError='Ελέγξτε το όνομα και το μήκος του μηνύματός σας.';return;
    }
    const destinationAtSubmit=destination;
    const ownerAtSubmit=organization;
    sending=true;received=false;submissionError='';mailClientOpened=false;
    try{
      if(confirmReference){
        const valid=!!reference && await confirmReference();
        if(disposed || destination!==destinationAtSubmit)return;
        if(!valid){
          submissionError='Δεν επιβεβαιώθηκε το είδος του καταλόγου. Το μήνυμα δεν στάλθηκε. Δοκιμάστε ξανά ή επιστρέψτε στον κατάλογο.';
          return;
        }
      }
      const response=await fetch('/api/public/contact',{method:'POST',credentials:'omit',cache:'no-store',
        signal:AbortSignal.timeout(15000),
        headers:{'Content-Type':'application/json','Accept':'application/json'},
        body:JSON.stringify({organization_id:ownerAtSubmit,sender_name:senderName.trim(),sender_email:senderEmail.trim(),
          subject:subjectCode,message:group?message.trim():draft.body,privacy_acknowledged:true,
          ...(group?{group_slug:group.slug,group_intent:intent}:{})})});
      if(destination!==destinationAtSubmit)return;
      if(response.status===409 && group){
        const result=await response.json();
        if(disposed || destination!==destinationAtSubmit)return;
        privacyAcknowledged=false;
        if(result?.code==='academy_trial_closed')trialClosed=true;
        else withdrawn=true;
        submissionError='Το μήνυμα δεν στάλθηκε. Τα στοιχεία που συμπληρώσατε παραμένουν στη φόρμα.';
        return;
      }
      if(response.status!==202){
        submissionError=response.status===429 ? 'Προσπαθήστε ξανά αργότερα.' :
          response.status===422 ? 'Ελέγξτε τα στοιχεία και το μήνυμά σας πριν δοκιμάσετε ξανά.' :
          validEmail ? 'Η υποβολή δεν επιβεβαιώθηκε. Δοκιμάστε ξανά ή χρησιμοποιήστε το email.' :
          'Η υποβολή δεν επιβεβαιώθηκε. Δοκιμάστε ξανά αργότερα.';
        return;
      }
      const result:unknown=await response.json();
      if(destination!==destinationAtSubmit)return;
      if(!result||typeof result!=='object'||(result as {code?:unknown}).code!=='received'){
        submissionError='Η παραλαβή δεν επιβεβαιώθηκε.';return;
      }
      received=true;senderName='';senderEmail='';subject=academyTrial||confirmReference||group?initialSubject:'';message='';privacyAcknowledged=false;
    }catch{if(destination===destinationAtSubmit)submissionError='Η παραλαβή δεν επιβεβαιώθηκε. Δοκιμάστε αργότερα.';}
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
    if (busy || !available || !privacyAcknowledged || !message.trim() || draft.body.length > 2000) return;
    mailClientOpened = false;
    const href = contactEmailDraftHref(validEmail,{
      name:senderName,replyEmail:senderEmail,
      organizationLabel:owner,subject,message:draft.body
    });
    if (!href) return;
    window.location.href = href;
    mailClientOpened = true;
  }
</script>

<form class="contact-message-form"
  data-pause-refresh={busy || (!received && !!(senderName || senderEmail || message || privacyAcknowledged || subject!==initialSubject)) ? 'true' : undefined}
  oninput={editDraft} onsubmit={submitContact} data-testid="contact-form">
  {#if !academyTrial}
    <div class="contact-direct-fields">
      {#if changeRecipient}
        <label for="contact-recipient">Παραλήπτης
          <select id="contact-recipient" data-testid="contact-recipient" value={organization} disabled={busy}
            onchange={event => {
              const next = event.currentTarget.value;
              event.currentTarget.value = organization;
              void switchRecipient(next);
            }}>
            <option value="lefteria_fc">ΛΕΥΤΕΡΙΑ FC</option>
            <option value="lefteria_fc_academy">Ακαδημία</option>
          </select>
        </label>
      {/if}
      {#if !group}
      <label for="contact-subject">Θέμα
        <select id="contact-subject" data-testid="contact-subject" bind:value={subject} disabled={busy || !!confirmReference} required>
          <option value="" disabled>Επιλέξτε θέμα</option>
          {#each enquirySubjects as item (item.code)}
            <option value={item.label}>{item.label}</option>
          {/each}
        </select>
      </label>
      {/if}
    </div>
    {#if changingRecipient}
      <p class="contact-compose-status" role="status">Ανανέωση στοιχείων επικοινωνίας…</p>
    {:else if !available}
      <p class="contact-unavailable" role="alert">Ο παραλήπτης δεν είναι διαθέσιμος. Το μήνυμά σας παραμένει εδώ.</p>
      <button type="button" class="public-button public-button-outline" onclick={() => switchRecipient(organization)}>Δοκιμάστε ξανά</button>
    {:else if missingGroup || withdrawn}
      <div class="contact-reference">
        <p role="alert">Δεν μπορέσαμε να επιβεβαιώσουμε το τμήμα. Επιλέξτε ξανά από τον κατάλογο.</p>
        {#if changeRecipient}
          <a href="/academy/groups#groups-heading">Επιστροφή στα τμήματα</a>
          <button type="button" disabled={busy} onclick={() => switchRecipient(organization)}>Συνέχεια χωρίς τμήμα</button>
        {/if}
      </div>
    {:else if group}
      <div class="contact-reference" data-testid="group-reference">
        <p>Προς την Ακαδημία · {intent==='trial'?'Αίτημα για δοκιμαστικό':'Πληροφορίες τμήματος'}</p>
        <strong>{group.details}</strong>
        {#if stoppedTrial}
          <p role="alert">Δεν υπάρχει επιβεβαιωμένη ανοικτή περίοδος για δοκιμαστικά.</p>
          <button type="button" disabled={busy} onclick={requestInformation}>Θέλω να ζητήσω μόνο πληροφορίες</button>
        {:else if intent==='trial'}
          <p>Το αίτημα δεν αποτελεί εγγραφή και δεν δεσμεύει θέση.</p>
        {/if}
        {#if changeRecipient}
          <button type="button" disabled={busy} onclick={() => switchRecipient(organization)}>Αφαίρεση τμήματος</button>
        {/if}
      </div>
    {:else if reference}
      <div class="contact-reference" data-testid="contact-reference">
        {#if !changeRecipient}<p>Παραλήπτης · {owner}</p>{/if}
        <p>Θα συμπεριληφθεί στο μήνυμά σας</p>
        <strong>{reference}</strong>
        {#if changeRecipient}
          <button type="button" disabled={busy} onclick={() => switchRecipient(organization)}>Αφαίρεση αναφοράς</button>
        {/if}
      </div>
    {:else if referenceUnavailable}
      <p class="contact-unavailable" role="status">Η επιλογή δεν είναι διαθέσιμη. Μπορείτε να στείλετε μήνυμα χωρίς αναφορά.</p>
    {/if}
  {/if}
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
  <label for="contact-message">ΜΗΝΥΜΑ</label>
  <textarea id="contact-message" data-testid="contact-message" required maxlength={draft.limit} readonly={sending} aria-describedby="contact-guidance"
    bind:value={message} placeholder="Γράψτε το μήνυμά σας" rows="5"></textarea>
  <div class="contact-guidance">
    <p id="contact-guidance" class="contact-form-note">Μην συμπεριλαμβάνετε ιατρικά ή άλλα ευαίσθητα δεδομένα παιδιών στο μήνυμα.</p>
    <span aria-hidden="true">{message.length} / {draft.limit}</span>
  </div>
  <label class="contact-privacy"><input type="checkbox" disabled={busy || blocked} required bind:checked={privacyAcknowledged}/> <span>Έχω διαβάσει την {#if privacyLink}{@render privacyLink()}{:else}<a href="/privacy">πολιτική απορρήτου</a>{/if} και κατανοώ ότι τα στοιχεία θα χρησιμοποιηθούν για απάντηση στο αίτημά μου.</span></label>
  <button class="public-button contact-send-button" type="submit" disabled={busy||blocked||!privacyAcknowledged||draft.body.length>2000} data-testid="contact-submit">
    {sending ? 'ΥΠΟΒΟΛΗ…' : intent==='trial' ? 'ΑΠΟΣΤΟΛΗ ΑΙΤΗΜΑΤΟΣ' : academyTrial ? 'ΑΠΟΣΤΟΛΗ ΕΝΔΙΑΦΕΡΟΝΤΟΣ' : 'ΑΠΟΣΤΟΛΗ ΜΗΝΥΜΑΤΟΣ'} <PublicIcon name="arrow" size={18} />
  </button>
  {#if received}<p use:revealFeedback tabindex="-1" class="contact-compose-status" role="status" data-testid="contact-received">Το μήνυμά σας καταχωρίστηκε. Παραλήπτης — {owner}.</p>{/if}
  {#if submissionError}<p use:revealFeedback tabindex="-1" class="contact-unavailable" role="alert">{submissionError}</p>{/if}
  {#if validEmail}
    <button type="button" class="public-button public-button-outline" disabled={busy||!available||!privacyAcknowledged||draft.body.length>2000||!senderName.trim()||!senderEmail.trim()||!subject||!message.trim()} onclick={openEmailDraft}>ΕΝΑΛΛΑΚΤΙΚΑ: ΑΝΟΙΓΜΑ EMAIL</button>
    {#if mailClientOpened}<p role="status" class="contact-compose-status" data-testid="contact-email-compose-status">Το πρόχειρο άνοιξε στην εφαρμογή email σας. Πατήστε Αποστολή εκεί. Δεν έχει επιβεβαιωθεί παραλαβή.</p>{/if}
  {/if}
</form>

<style>
  .contact-message-form { display:grid;gap:10px;padding-block-start:12px; }
  .contact-direct-fields { display:grid;gap:10px; }
  .contact-direct-fields label { display:grid;gap:8px; }
  .contact-message-form label { margin:0;font-weight:700;font-size:.88rem;color:var(--lf-color-text); }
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
  .contact-reference {padding:12px 14px;background:var(--lf-color-surface);border-inline-start:3px solid var(--lf-color-accent);overflow-wrap:anywhere}
  .contact-reference p {margin:0 0 6px;color:var(--lf-color-muted)}
  .contact-reference button {display:block;min-height:44px;background:transparent;color:var(--lf-color-link);border:0;padding:0;text-decoration:underline;cursor:pointer}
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
