<script lang="ts">
  import NativeRouteSections from '../../lib/public/NativeRouteSections.svelte';
  import { goto, refreshAll } from '$app/navigation';
  import type { GroupRequest } from '../../lib/public/academy-enquiries';
  import { recipientHref } from '../../lib/public/enquiry';
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import type { PublicPageData, PublicOrganization } from '../../lib/public/types';
  import PublicContactForm from '../../lib/public/PublicContactForm.svelte';
  import { safeContactEmail } from '../../lib/public/contact-email';

  let { data }: { data: PublicPageData & {group:GroupRequest|null;missingGroup:boolean;contactLead:string|null;initialSubject:string;reference:string|null;referenceUnavailable:boolean} } = $props();
  const club = $derived(data.available ? data.site?.club : null);
  async function changeRecipient(organization: PublicOrganization, topic: string) {
    if (!data.available && data.organization === organization) return refreshAll();
    await goto(recipientHref(organization, topic), { replace: true, reset: false });
  }
  const validEmail = $derived(safeContactEmail(club?.email));
</script>

<svelte:head>
  <title>Επικοινωνία | ΛΕΥΤΕΡΙΑ FC &amp; Academy</title>
  <meta name="description" content="Επικοινωνήστε με την ομάδα ΛΕΥΤΕΡΙΑ FC και την ακαδημία για εγγραφές, πληροφορίες, συνεργασίες και χορηγίες. Δείτε τα επίσημα στοιχεία επικοινωνίας." />
  <meta property="og:title" content="Επικοινωνία | ΛΕΥΤΕΡΙΑ FC &amp; Academy" />
  <meta property="og:description" content="Επικοινωνήστε με την ομάδα ΛΕΥΤΕΡΙΑ FC και την ακαδημία για εγγραφές, πληροφορίες, συνεργασίες και χορηγίες. Δείτε τα επίσημα στοιχεία επικοινωνίας." />
  <meta property="og:type" content="website" />
  <meta property="og:site_name" content="ΛΕΥΤΕΡΙΑ FC" />
  <meta property="og:locale" content="el_CY" />
  <meta property="og:url" content="https://lefteriafc.cy/contact" />
  <meta property="og:image" content="https://lefteriafc.cy/club/logo512.png" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="Επικοινωνία | ΛΕΥΤΕΡΙΑ FC &amp; Academy" />
  <meta name="twitter:description" content="Επικοινωνήστε με την ομάδα ΛΕΥΤΕΡΙΑ FC και την ακαδημία για εγγραφές, πληροφορίες, συνεργασίες και χορηγίες. Δείτε τα επίσημα στοιχεία επικοινωνίας." />
  <meta name="twitter:image" content="https://lefteriafc.cy/club/logo512.png" />
</svelte:head>

<PublicShell inlineSections site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  <section class="public-page-heading contact-page-heading" data-testid="contact-page">
    <div class="contact-frame">
      <div class="contact-masthead">
        <h1>Επικοινωνία</h1>
        {#if data.contactLead}<p class="contact-lead">{data.contactLead}</p>{/if}
        <a class="contact-jump" href="#contact-compose"><PublicIcon name="mail" size={18}/>Στείλτε μήνυμα</a>
      </div>
    </div>
  </section>

  <NativeRouteSections region="canonical-contact-sections" owner={data.organization}>
  <section class="contact-original-layout public-section" data-testid="contact-details">
    <div class="contact-info-column" aria-live="polite">
      {#if !data.available}
        <p class="public-empty" role="status">Τα στοιχεία επικοινωνίας δεν είναι προσωρινά διαθέσιμα.</p>
      {:else}
        <p data-section-eyebrow>Στοιχεία επικοινωνίας</p>
        <h2 data-section-title>{data.organization === 'lefteria_fc_academy' ? 'Πληροφορίες Ακαδημίας' : 'Πληροφορίες συλλόγου'}</h2>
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
            <div class="contact-info-card"><p class="public-empty">Δεν έχουν δημοσιευτεί ακόμη στοιχεία επικοινωνίας.</p></div>
          {/if}
        </div>
        <div class="contact-other-links">
          <a href={data.organization === 'lefteria_fc_academy' ? '/academy/registration' : '/events'}>
            {data.organization === 'lefteria_fc_academy' ? 'ΠΛΗΡΟΦΟΡΙΕΣ ΕΓΓΡΑΦΗΣ ΑΚΑΔΗΜΙΑΣ' : 'ΕΚΔΗΛΩΣΕΙΣ ΤΟΥ ΣΥΛΛΟΓΟΥ'}
            <PublicIcon name="arrow" size={17} />
          </a>
        </div>
      {/if}
    </div>

    <div class="contact-form-column" id="contact-compose" tabindex="-1">
      <p data-section-eyebrow>{data.organization === 'lefteria_fc_academy' ? 'Προς την Ακαδημία' : 'Προς τον σύλλογο'}</p>
      <h2 data-section-title>Στείλτε μήνυμα</h2>
      <PublicContactForm organization={data.organization} email={validEmail} initialSubject={data.initialSubject}
        {changeRecipient} group={data.group} missingGroup={data.missingGroup} available={data.available} reference={data.reference}
        referenceUnavailable={data.referenceUnavailable} />
    </div>
  </section>
  </NativeRouteSections>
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
    max-width:min(100%,var(--club-page-width));
    padding-inline:var(--club-page-padding,clamp(16px,4vw,48px));
  }
  .contact-masthead {display:grid;grid-template-columns:minmax(0,1fr);justify-items:start;gap:12px}
  @media(min-width:960px) {
    .contact-masthead {grid-template-columns:minmax(0,1fr) auto;align-items:center;column-gap:32px}
    .contact-masthead .contact-jump {grid-area:1/2}
    .contact-masthead .contact-lead {grid-column:1/-1;margin:0}
  }
  .contact-jump {
    display:inline-flex;align-items:center;gap:8px;min-height:48px;padding:12px 16px;
    font-weight:700;color:var(--lf-color-on-accent);text-decoration:none;
    background:var(--lf-color-accent);border-radius:var(--club-button-radius)
  }
  .contact-jump:hover {text-decoration:underline;text-underline-offset:4px}
  .contact-jump:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  .contact-form-column {scroll-margin-top:calc(var(--public-header,64px) + 18px);min-width:0}
  .contact-masthead h1 { margin:0;text-transform:uppercase; }
  :global(.public-site[data-experience="club"]:not([data-global-design])) .contact-masthead h1 { color:var(--lf-color-accent); }
  .contact-lead { max-width:56ch;margin:12px 0 0;color:var(--lf-color-muted); }
  .contact-original-layout {
    display:grid;grid-template-columns:minmax(0,2fr) minmax(0,3fr);gap:clamp(18px,3vw,40px);align-items:start;
    padding-block:clamp(16px,2vw,32px);
  }
  .contact-info-column h2,.contact-form-column h2 {
    margin:0;font:800 clamp(1.45rem,2.4vw,2rem)/1.15 var(--club-display);text-transform:uppercase;
  }
  .contact-info-column h2::after,.contact-form-column h2::after {
    display:block;content:"";width:46px;height:2px;margin-top:10px;background:var(--lf-color-accent);
  }
  .contact-info-cards { display:grid;gap:var(--lf-layout-card-gap,10px);margin-top:14px; }
  .contact-info-card {
    display:grid;grid-template-columns:26px minmax(0,1fr);gap:10px;align-items:center;
    padding:clamp(10px,1vw,16px);border:1px solid var(--lf-color-border);
    border-radius:var(--club-card-radius,3px);background:var(--lf-color-surface);
  }
  .contact-info-card > .public-empty { grid-column:1 / -1; }
  .contact-icon { display:inline-flex;color:var(--lf-color-accent); }
  .contact-info-card:focus-within {border-color:var(--lf-color-accent)}
  .contact-info-card :is(div,p,a) {min-width:0;overflow-wrap:anywhere}
  @media(min-width:680px) and (max-width:1023px) {
    .contact-info-cards {grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr))}
  }
  .contact-info-card h3 { font:800 1.15rem/1.2 var(--club-display);color:var(--lf-color-text);margin:0 0 6px; }
  .contact-info-card p { margin:0;line-height:1.55;overflow-wrap:anywhere; }
  .contact-info-card a { display:flex;align-items:center;min-height:44px;color:var(--lf-color-text);text-decoration:underline;text-underline-offset:3px; }
  .contact-info-card a:hover,.contact-other-links a { color:var(--lf-color-link); }
  .contact-other-links a { display:inline-flex;align-items:center;gap:9px;min-height:44px;margin-top:8px;font-weight:700; }
  .contact-info-card a:focus-visible,.contact-other-links a:focus-visible { outline:2px solid var(--lf-color-accent);outline-offset:3px; }
  @media(max-width:1023px) { .contact-original-layout { grid-template-columns:minmax(0,1fr); } }
  @media(max-width:767px) {
    .contact-info-card > div {display:flex;align-items:center;gap:8px;flex-wrap:wrap}
    .contact-info-card h3 {margin:0;font-size:1rem}
    .contact-info-card p {min-width:0}
    .contact-info-card p:has(a) {flex:1 1 9rem}
    .contact-info-card > div:not(:has(a)) h3 {width:100%}
    .contact-other-links a {margin-top:0}
  }
</style>
