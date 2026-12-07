<script lang="ts">
  import { untrack } from 'svelte';
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import type { PublicPageData } from '../../lib/public/types';
  import { safeContactEmail, contactEmailDraftHref } from '../../lib/public/contact-email';

  let { data }: { data: PublicPageData & {contactLead:string|null;initialSubject:string} } = $props();
  const club = $derived(data.site?.club);
  const owner = $derived(data.organization === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC');
  const validEmail = $derived(safeContactEmail(club?.email));
  let senderName = $state('');
  let senderEmail = $state('');
  let subject = $state(untrack(()=>data.initialSubject));
  let previousInitialSubject=$state(untrack(()=>data.initialSubject));
  let message = $state('');
  let mailClientOpened = $state(false);
  let privacyAcknowledged=$state(false),sending=$state(false),received=$state(false),submissionError=$state('');
  const subjectCodes:Record<string,string>={'Γενική Ερώτηση':'general','Εγγραφή Ακαδημίας':'academy','Πληροφορίες Εισιτηρίων':'tickets','Συνεργασία/Χορηγία':'partnership','Άλλο':'other'};
  $effect(()=>{
    if(data.initialSubject!==previousInitialSubject){
      previousInitialSubject=data.initialSubject;
      subject=data.initialSubject;
    }
  });

  // Email fallback is a distinct, explicit action. Never claim a received
  // enquiry unless the server confirms the committed private intake.
  async function submitContact(event:SubmitEvent){
    event.preventDefault();
    if(sending||!privacyAcknowledged||!subjectCodes[subject])return;
    const organization=data.organization;
    sending=true;received=false;submissionError='';mailClientOpened=false;
    try{
      const response=await fetch('/api/public/contact',{method:'POST',credentials:'omit',cache:'no-store',
        headers:{'Content-Type':'application/json','Accept':'application/json'},
        body:JSON.stringify({organization_id:organization,sender_name:senderName.trim(),sender_email:senderEmail.trim(),
          subject:subjectCodes[subject],message:message.trim(),privacy_acknowledged:true})});
      if(data.organization!==organization)return;
      if(response.status!==202){submissionError=response.status===429?'Προσπαθήστε ξανά αργότερα.':'Η ηλεκτρονική υποβολή δεν επιβεβαιώθηκε. Μπορείτε να χρησιμοποιήσετε το email.';return;}
      const result:unknown=await response.json();
      if(!result||typeof result!=='object'||(result as {code?:unknown}).code!=='received'){
        submissionError='Η παραλαβή δεν επιβεβαιώθηκε.';return;
      }
      if(data.organization!==organization)return;
      received=true;senderName='';senderEmail='';subject='';message='';privacyAcknowledged=false;
    }catch{if(data.organization===organization)submissionError='Η παραλαβή δεν επιβεβαιώθηκε. Δοκιμάστε αργότερα.';}
    finally{sending=false;}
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

<svelte:head>
  <title>Επικοινωνία | Λευτεριά FC &amp; Academy</title>
  <meta name="description" content="Επικοινωνήστε με τη Λευτεριά FC και την ακαδημία για εγγραφές, πληροφορίες, συνεργασίες και χορηγίες. Δείτε τα επίσημα στοιχεία επικοινωνίας." />
  <meta property="og:title" content="Επικοινωνία | Λευτεριά FC &amp; Academy" />
  <meta property="og:description" content="Επικοινωνήστε με τη Λευτεριά FC και την ακαδημία για εγγραφές, πληροφορίες, συνεργασίες και χορηγίες. Δείτε τα επίσημα στοιχεία επικοινωνίας." />
  <meta property="og:type" content="website" />
  <meta property="og:site_name" content="Λευτεριά FC" />
  <meta property="og:locale" content="el_CY" />
  <meta property="og:url" content="https://lefteriafc.cy/contact" />
  <meta property="og:image" content="https://lefteriafc.cy/club/logo512.png" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="Επικοινωνία | Λευτεριά FC &amp; Academy" />
  <meta name="twitter:description" content="Επικοινωνήστε με τη Λευτεριά FC και την ακαδημία για εγγραφές, πληροφορίες, συνεργασίες και χορηγίες. Δείτε τα επίσημα στοιχεία επικοινωνίας." />
  <meta name="twitter:image" content="https://lefteriafc.cy/club/logo512.png" />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  <section class="public-page-heading contact-page-heading" data-testid="contact-page">
    <div class="contact-frame">
      <div class="contact-masthead">
        <p class="contact-kicker">Επικοινωνήστε μαζί μας</p>
        <h1>Επικοινωνία</h1>
        {#if data.contactLead}<p class="contact-lead">{data.contactLead}</p>{/if}
      </div>
      <nav class="public-subnav" aria-label="Στοιχεία οργανισμού">
        <a href="/contact?organization_id=lefteria_fc" aria-current={data.organization === 'lefteria_fc' ? 'page' : undefined}>ΛΕΥΤΕΡΙΑ FC</a>
        <a href="/contact?organization_id=lefteria_fc_academy" aria-current={data.organization === 'lefteria_fc_academy' ? 'page' : undefined}>ΑΚΑΔΗΜΙΑ</a>
      </nav>
    </div>
  </section>

  {#if !data.available}
    <Unavailable />
  {:else}
    <section class="contact-original-layout public-section" data-testid="contact-details">
      <div class="contact-info-column">
        <h2>{data.organization === 'lefteria_fc_academy' ? 'Πληροφορίες Ακαδημίας' : 'Πληροφορίες συλλόγου'}</h2>
        <div class="contact-info-cards">
          {#if club?.address}
            <article class="contact-info-card">
              <span class="contact-icon"><PublicIcon name="pin" size={26} /></span>
              <div><h3>ΔΙΕΥΘΥΝΣΗ</h3><p>{club.address}</p>
                {#if club.city || club.country}<p>{[club.city,club.country].filter(Boolean).join(' · ')}</p>{/if}
              </div>
            </article>
          {/if}
          {#if validEmail}
            <article class="contact-info-card">
              <span class="contact-icon"><PublicIcon name="mail" size={26} /></span>
              <div><h3>EMAIL</h3>
                <p><a href={'mailto:'+validEmail}>{validEmail}</a></p>
              </div>
            </article>
          {/if}
          {#if club?.phone}
            <article class="contact-info-card">
              <span class="contact-icon"><PublicIcon name="phone" size={26} /></span>
              <div><h3>ΤΗΛΕΦΩΝΟ</h3><p><a href={'tel:'+club.phone}>{club.phone}</a></p></div>
            </article>
          {/if}
          {#if !club?.address && !club?.phone && !validEmail}
            <div class="contact-info-card"><p class="public-empty">Δεν έχουν καταχωριστεί στοιχεία επικοινωνίας για την επιλεγμένη ενότητα.</p></div>
          {/if}
        </div>
        <div class="contact-other-links">
          <a href={data.organization === 'lefteria_fc_academy' ? '/academy/registration' : '/events'}>
            {data.organization === 'lefteria_fc_academy' ? 'ΠΛΗΡΟΦΟΡΙΕΣ ΕΓΓΡΑΦΗΣ ΑΚΑΔΗΜΙΑΣ' : 'ΕΚΔΗΛΩΣΕΙΣ ΤΟΥ ΣΥΛΛΟΓΟΥ'}
            <PublicIcon name="arrow" size={17} />
          </a>
        </div>
      </div>

      <div class="contact-form-column">
        <h2>Στείλτε μήνυμα</h2>
        <form class="contact-message-form" onsubmit={submitContact} data-testid="contact-form">
          <div class="contact-direct-fields">
            <label for="contact-name">Ονοματεπώνυμο
              <input id="contact-name" data-testid="contact-name" type="text" required minlength="2" maxlength="120"
                autocomplete="name" placeholder="Εισάγετε το όνομά σας" bind:value={senderName} />
            </label>
            <label for="contact-email">Email
              <input id="contact-email" data-testid="contact-email" type="email" required maxlength="254"
                autocomplete="email" placeholder="Εισάγετε το email σας" bind:value={senderEmail} />
            </label>
          </div>
          <label for="contact-subject">ΘΕΜΑ</label>
          <select id="contact-subject" data-testid="contact-subject" bind:value={subject} required>
            <option value="" disabled>Επιλέξτε θέμα</option>
            <option value="Γενική Ερώτηση">Γενική Ερώτηση</option>
            <option value="Εγγραφή Ακαδημίας">Εγγραφή Ακαδημίας</option>
            <option value="Πληροφορίες Εισιτηρίων">Πληροφορίες Εισιτηρίων</option>
            <option value="Συνεργασία/Χορηγία">Συνεργασία/Χορηγία</option>
            <option value="Άλλο">Άλλο</option>
          </select>
          <label for="contact-message">ΜΗΝΥΜΑ</label>
          <textarea id="contact-message" data-testid="contact-message" required maxlength="2000"
            bind:value={message} placeholder="Γράψτε το μήνυμά σας" rows="5"></textarea>
          <label class="contact-privacy"><input type="checkbox" required bind:checked={privacyAcknowledged}/> <span>Έχω διαβάσει την <a href="/privacy">πολιτική απορρήτου</a> και κατανοώ ότι τα στοιχεία θα χρησιμοποιηθούν για απάντηση στο αίτημά μου.</span></label>
          <button class="public-button contact-send-button" type="submit" disabled={sending||!privacyAcknowledged} data-testid="contact-submit">
            {sending?'ΥΠΟΒΟΛΗ…':'ΑΠΟΣΤΟΛΗ ΜΗΝΥΜΑΤΟΣ'} <PublicIcon name="arrow" size={18} />
          </button>
          {#if received}<p class="contact-compose-status" role="status" data-testid="contact-received">Το μήνυμά σας καταχωρίστηκε στον σύλλογο.</p>{/if}
          {#if submissionError}<p class="contact-unavailable" role="alert">{submissionError}</p>{/if}
          {#if validEmail}
            <button type="button" class="public-button public-button-outline" disabled={sending||!senderName.trim()||!senderEmail.trim()||!subject||!message.trim()} onclick={openEmailDraft}>ΕΝΑΛΛΑΚΤΙΚΑ: ΑΝΟΙΓΜΑ EMAIL</button>
            {#if mailClientOpened}<p role="status" class="contact-compose-status" data-testid="contact-email-compose-status">Το πρόχειρο άνοιξε στην εφαρμογή email σας. Πατήστε Αποστολή εκεί. Δεν έχει επιβεβαιωθεί παραλαβή.</p>{/if}
          {/if}
          <p class="contact-form-note">Μην συμπεριλαμβάνετε ιατρικά ή άλλα ευαίσθητα δεδομένα παιδιών στο μήνυμα.</p>
        </form>
      </div>
    </section>
  {/if}
</PublicShell>

<style>
  :global(.public-site[data-experience="club"]) .contact-page-heading {
    display:block;
    padding:0;
    background:var(--lf-color-bg);
    border-block-end:1px solid var(--lf-color-border);
  }
  .contact-frame,.contact-original-layout {
    box-sizing:border-box;width:100%;margin-inline:auto;
    max-width:min(100%,var(--lf-layout-page-max-width,1280px));
    padding-inline:var(--club-page-padding,clamp(16px,4vw,48px));
  }
  .contact-masthead { padding-block:clamp(36px,6vw,80px) clamp(26px,4vw,52px); }
  .contact-kicker {
    display:inline-flex;align-items:center;margin:0 0 16px;padding:7px 12px;
    color:var(--lf-color-accent);background:color-mix(in srgb,var(--lf-color-accent) 10%,var(--lf-color-bg));
    border:1px solid color-mix(in srgb,var(--lf-color-accent) 40%,var(--lf-color-border));
    font-weight:700;letter-spacing:.06em;text-transform:uppercase;
  }
  .contact-masthead h1 { margin:0;text-transform:uppercase; }
  :global(.public-site[data-experience="club"]:not([data-global-design])) .contact-masthead h1 { color:var(--lf-color-accent); }
  .contact-lead { max-width:56ch;margin:12px 0 0;color:var(--lf-color-muted); }
  .contact-page-heading .public-subnav { display:flex;flex-wrap:wrap;gap:0 24px;border:0;margin:0; }
  .contact-page-heading .public-subnav a { min-height:46px;padding-inline:0;border-bottom:2px solid transparent; }
  .contact-page-heading .public-subnav a[aria-current="page"] { color:var(--lf-color-accent);border-color:currentColor; }
  .contact-original-layout {
    display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:clamp(30px,5vw,64px);align-items:start;
    padding-block:clamp(34px,5vw,72px);
  }
  .contact-info-column h2,.contact-form-column h2 {
    margin:0;font:800 clamp(1.45rem,2.4vw,2rem)/1.15 var(--club-display);text-transform:uppercase;
  }
  .contact-info-column h2::after,.contact-form-column h2::after {
    display:block;content:"";width:46px;height:2px;margin-top:10px;background:var(--lf-color-accent);
  }
  .contact-info-cards { display:grid;gap:clamp(14px,2vw,24px);margin-top:24px; }
  .contact-info-card {
    display:grid;grid-template-columns:26px minmax(0,1fr);gap:16px;align-items:start;
    padding:clamp(16px,2vw,28px);border:1px solid var(--lf-color-border);
    border-radius:var(--club-card-radius,3px);background:var(--lf-color-surface);
  }
  .contact-info-card > .public-empty { grid-column:1 / -1; }
  .contact-icon { display:inline-flex;color:var(--lf-color-accent); }
  .contact-info-card h3 { font:800 1.15rem/1.2 var(--club-display);color:var(--lf-color-text);margin:0 0 6px; }
  .contact-info-card p { margin:0;line-height:1.55;overflow-wrap:anywhere; }
  .contact-info-card a { color:var(--lf-color-text);text-decoration:underline;text-underline-offset:3px; }
  .contact-info-card a:hover,.contact-other-links a { color:var(--lf-color-link); }
  .contact-other-links a { display:inline-flex;align-items:center;gap:9px;min-height:44px;margin-top:8px;font-weight:700; }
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
  .contact-message-form :is(input,select,textarea):focus-visible,.contact-info-card a:focus-visible,.contact-other-links a:focus-visible {
    outline:2px solid var(--lf-color-accent);outline-offset:3px;
  }
  .contact-privacy { display:flex;gap:9px;align-items:flex-start;line-height:1.55; }
  .contact-privacy input { width:16px;height:16px;flex:none;margin-top:3px;accent-color:var(--lf-color-accent); }
  .contact-privacy a { color:var(--lf-color-link);text-decoration:underline; }
  .contact-send-button { margin-top:12px;width:100%; }
  .contact-send-button:disabled { opacity:.55;cursor:not-allowed; }
  .contact-compose-status,.contact-unavailable { padding:12px 14px;border-inline-start:2px solid var(--lf-color-accent);background:var(--lf-color-surface); }
  .contact-form-note { margin:7px 0 0;font-size:.8rem;line-height:1.55;color:var(--lf-color-muted); }
  @media(max-width:1023px) { .contact-original-layout { grid-template-columns:minmax(0,1fr); } }
  @media(max-width:440px) { .contact-direct-fields { grid-template-columns:minmax(0,1fr);gap:8px; } }
</style>
