<script lang="ts">
  import ImageResolutionHint from '../ui/ImageResolutionHint.svelte';
  import ImageFilePicker from '../ui/ImageFilePicker.svelte';
  import { managedWebsiteMediaUrl, validWebsiteMediaAlt } from './website-media-upload.ts';
  import RecordActions from '../public/RecordActions.svelte';
  import { tick } from 'svelte';
  import { page } from '$app/state';
  import { CLUB_SOCIAL_FIELDS, CLUB_TEXT_FIELDS, type ClubDraft, type ClubEditorController } from './club-controller.ts';
  let { controller }: { controller: ClubEditorController } = $props();
  type Section = { id: string; label: string; title: string; keys: Exclude<keyof ClubDraft,'social_links'>[] };
  const fieldGroups: Section[] = [
    { id: 'identity', label: 'Ταυτότητα', title: 'Ταυτότητα συλλόγου', keys: ['name', 'greek_name', 'motto', 'founded'] },
    { id: 'contact', label: 'Επικοινωνία', title: 'Δημόσια επικοινωνία', keys: ['city', 'country', 'address', 'email', 'phone', 'website'] },
    { id: 'images', label: 'Εικόνες', title: 'Λογότυπο & εικόνες', keys: ['logo_url', 'stadium_image_url'] }
  ];
  const sections: Section[] = [...fieldGroups,
    { id: 'story', label: 'Ιστορία', title: 'Περιγραφή & ιστορία', keys: ['description','history'] },
    { id: 'social', label: 'Κοινωνικά δίκτυα', title: 'Κοινωνικά δίκτυα', keys: [] }
  ];
  const changed = $derived.by(() => {
    const draft = $controller.draft, club = $controller.profile?.club;
    if (!draft || !club || !$controller.dirty) return [];
    return sections.filter(section => section.id === 'social'
      ? CLUB_SOCIAL_FIELDS.some(key => draft.social_links[key] !== (club.social_links[key] ?? ''))
      : section.keys.some(key => draft[key] !== String(club[key] ?? '')));
  });
  let feedback = $state<HTMLDivElement>();
  let imageAlt = $state({ logo_url: '', stadium_image_url: '' });
  const imageScope = $derived(JSON.stringify([$controller.organizationId,$controller.profile?.club.id,
    $controller.profile?.version,$controller.editing,$controller.canWrite]));
  $effect(() => { void imageScope; imageAlt = { logo_url: '', stadium_image_url: '' }; });

  function revealField(event: FocusEvent) {
    const field = event.target;
    if (!(field instanceof HTMLInputElement || field instanceof HTMLTextAreaElement)) return;
    const top = field.closest('.admin-app')?.querySelector('.admin-header')?.getBoundingClientRect().bottom ?? 0;
    const bottom = field.form?.querySelector('.club-save-actions')?.getBoundingClientRect().top ?? window.innerHeight;
    const bounds = field.getBoundingClientRect();
    if (bounds.top < top + 8 || bounds.bottom > Math.min(bottom,window.innerHeight) - 8)
      field.scrollIntoView({ block: 'center' });
  }

  function discard(reload: boolean) {
    if ($controller.saving || ($controller.dirty && !window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές αυτού του προφίλ;'))) return;
    if (reload) void controller.load();
    else controller.cancel();
  }
  async function save() {
    if (!$controller.dirty || $controller.saving || $controller.conflict) return;
    const editor = controller, owner = $controller.organizationId;
    await editor.save();
    await tick();
    if (editor === controller && owner === $controller.organizationId && feedback?.isConnected) {
      feedback.focus({ preventScroll: true });
      feedback.scrollIntoView({ block: 'center' });
    }
  }
</script>

<div class="club-editor" data-testid="admin-club-editor">
  <div class="club-content">
    <header class="club-heading">
      <div><p class="admin-eyebrow">ΔΗΜΟΣΙΟ ΠΡΟΦΙΛ</p><h1>Ταυτότητα & επικοινωνία</h1></div>
      <a href="/admin/settings" data-testid="club-back-to-settings">← Ρυθμίσεις</a>
    </header>
    {#if $controller.organizations.length && ($controller.status !== 'forbidden' || $controller.organizationId)}
    <div class="club-owner">
      <div class="club-selector">
      {#if $controller.organizations.length > 1}
        <label for="club-profile-target">Οργανισμός
          <select id="club-profile-target" data-testid="club-profile-target"
            value={$controller.organizationId ?? ''} disabled={$controller.saving}
            onchange={async e => {
              const input = e.currentTarget;
              const accepted = await controller.selectOrganization(input.value);
              if (!accepted) input.value = $controller.organizationId ?? '';
            }}>
            {#each $controller.organizations as org (org.id)}
              <option value={org.id}>{org.id === 'lefteria_fc' ? 'Λευτεριά FC' : 'Λευτεριά FC Academy'}</option>
            {/each}
          </select>
        </label>
      {:else}
        <span class="admin-organization-context-label" data-testid="club-organization">
          {$controller.organizations[0]?.name ?? 'Δεν υπάρχει πρόσβαση σε προφίλ'}
        </span>
      {/if}
      </div>
      {#if $controller.status === 'ready'}
        <div class="club-toolbar">
          {#if !$controller.editing && $controller.canWrite}
            <button class="admin-primary" type="button" disabled={$controller.conflict} onclick={controller.edit} data-testid="club-edit">Επεξεργασία</button>
          {/if}
          {#if !$controller.canWrite}<span class="admin-muted">Μόνο προβολή</span>{/if}
          <RecordActions label="Ενέργειες προφίλ συλλόγου" context={JSON.stringify([$controller.organizationId,$controller.canWrite,$controller.editing,$controller.conflict])}>
            {#snippet more()}
              {#if !$controller.editing && !$controller.conflict}
                <button type="button" onclick={() => void controller.load()}>Ανανέωση</button>
              {/if}
              <a href={`/about?organization_id=${$controller.organizationId}`} target="_blank" rel="noreferrer">Δημόσια σελίδα ↗</a>
            {/snippet}
          </RecordActions>
        </div>
      {/if}
    </div>
    {/if}
    {#if $controller.status === 'loading' || $controller.status === 'idle'}<p role="status">Φόρτωση στοιχείων συλλόγου…</p>
    {:else if $controller.status !== 'ready'}
      <div class="admin-panel"><p role="alert" class="admin-error">{$controller.error}</p>
        {#if $controller.status === 'unavailable'}<button class="admin-secondary" type="button" onclick={() => void controller.load()}>Δοκιμή ξανά</button>{/if}
      </div>
    {:else if $controller.draft}
      {#if $controller.error || $controller.success || $controller.conflict}
        <div class="club-feedback" tabindex="-1" bind:this={feedback}>
          {#if $controller.error}<p class="admin-error" role="alert" data-testid="club-error">{$controller.error}</p>{/if}
          {#if $controller.success}<p class="club-success" role="status" data-testid="club-saved">{$controller.success}</p>{/if}
          {#if $controller.conflict}
            <button class="admin-secondary" type="button" onclick={() => discard(true)} data-testid="club-reload-conflict">Φόρτωση τελευταίας έκδοσης και απόρριψη αλλαγών</button>
          {/if}
        </div>
      {/if}
      <div class="club-layout">
        <nav class="club-sections" id="club-sections" aria-label="Ενότητες προφίλ">
          {#each sections as section,i (section.id)}
            <a href={'#club-'+section.id} aria-current={page.url.hash==='#club-'+section.id?'location':undefined}>
              <span aria-hidden="true">0{i+1}</span> {section.label}
              {#if changed.includes(section)}<small data-testid="club-changed" aria-label="Μη αποθηκευμένες αλλαγές">●</small>{/if}
            </a>
          {/each}
        </nav>
      <form onfocusin={revealField} onsubmit={(event) => { event.preventDefault(); void save(); }} aria-busy={$controller.saving}>
        {#each fieldGroups as group (group.id)}
        <section id={`club-${group.id}`} class="admin-panel club-fields" aria-labelledby={`club-${group.id}-title`}>
          {@render heading(group)}
          {#each CLUB_TEXT_FIELDS.filter(field => group.keys.includes(field.key)) as field}
            <div class="club-field"><label for={`club-${field.key}`}>{field.label}{field.key === 'name' ? ' *' : ''}</label>
              <input id={`club-${field.key}`} type={field.key === 'email' ? 'email' : field.key === 'phone' ? 'tel' : field.key === 'website' ? 'url' : 'text'} value={$controller.draft[field.key]} maxlength={field.limit} required={field.key === 'name'}
                readonly={!$controller.editing} disabled={$controller.saving} autocomplete="off"
                oninput={(event) => controller.change(field.key, event.currentTarget.value)} data-testid={`club-${field.key}`} />
              {#if field.key==='logo_url' || field.key==='stadium_image_url'}
                {#if managedWebsiteMediaUrl($controller.draft[field.key])}
                  <figure class="club-image-preview">
                    <img src={$controller.draft[field.key]} alt={field.key==='logo_url'?'Προεπισκόπηση εμβλήματος':'Προεπισκόπηση γηπέδου'} referrerpolicy="no-referrer"/>
                    <figcaption>{($controller.profile?.club[field.key]??'')!==$controller.draft[field.key]?'Νέα ιδιωτική εικόνα · δεν έχει αποθηκευτεί στο δημόσιο προφίλ.':'Τρέχουσα αποθηκευμένη εικόνα.'}</figcaption>
                  </figure>
                {/if}
                {#if $controller.editing && $controller.canWrite}
                  {@const imageField = field.key}
                  <label for={'club-image-alt-'+imageField}>Περιγραφή νέας εικόνας</label>
                  <input id={'club-image-alt-'+imageField} maxlength="500" value={imageAlt[imageField]}
                    oninput={event=>{controller.cancelImageUpload();imageAlt[imageField]=event.currentTarget.value;}}
                    disabled={$controller.saving||$controller.conflict}/>
                  {#key imageScope+':'+imageField}
                    <ImageFilePicker kind={imageField==='logo_url'?'logo':'stadium'}
                      label={imageField==='logo_url'?'Επιλογή επίσημου εμβλήματος':'Επιλογή φωτογραφίας γηπέδου'}
                      acceptedTypes={['image/jpeg','image/png','image/webp']} maxBytes={10*1024*1024}
                      uploadDetails="JPEG, PNG ή WebP · έως 10 MiB. Προσθέστε πρώτα περιγραφή εικόνας."
                      disabled={$controller.saving||$controller.conflict||!validWebsiteMediaAlt(imageAlt[imageField])}
                      onConfirm={file=>void controller.uploadImage(imageField,file,imageAlt[imageField])}/>
                  {/key}
                  {#if $controller.uploadingImage===imageField}
                    <p role="status">Μεταφόρτωση και βελτιστοποίηση…</p>
                    <button class="admin-secondary" type="button" onclick={controller.cancelImageUpload}>Ακύρωση μεταφόρτωσης</button>
                  {:else if $controller.imageUploadRetry===imageField}
                    <p role="alert" class="admin-error">{$controller.imageUploadError}</p>
                    <div class="club-image-actions">
                      <button class="admin-primary" type="button" disabled={$controller.saving} onclick={()=>void controller.retryImageUpload()}>Δοκιμή ξανά</button>
                      <button class="admin-secondary" type="button" onclick={controller.cancelImageUpload}>Ακύρωση</button>
                    </div>
                  {/if}
                  {#if $controller.draft[imageField]}<button class="admin-secondary" type="button" disabled={$controller.saving||$controller.conflict}
                    onclick={()=>controller.change(imageField,'')}>Αφαίρεση εικόνας</button>{/if}
                {:else}
                  <ImageResolutionHint kind={field.key==='logo_url'?'logo':'stadium'}/>
                {/if}
              {/if}
            </div>
          {/each}
          {#if group.id === 'identity'}<div class="club-field"><label for="club-founded">Έτος ίδρυσης</label>
            <input id="club-founded" type="number" min="1800" max="2200" step="1" value={$controller.draft.founded}
              readonly={!$controller.editing} disabled={$controller.saving} oninput={(event) => controller.change('founded', event.currentTarget.value)} />
          </div>{/if}
          {#if group.id === 'images'}
            {#if $controller.imageUploadError && !$controller.imageUploadRetry}<p class="admin-error club-wide" role="alert">{$controller.imageUploadError}</p>{/if}
            <p class="admin-muted club-wide">Επιλέξτε αρχείο από τη συσκευή ή χρησιμοποιήστε ασφαλή σύνδεσμο εικόνας. Το επίσημο έμβλημα και η δημόσια φωτογραφία γηπέδου αλλάζουν μόνο μετά την αποθήκευση του προφίλ.</p>
          {/if}
        </section>{/each}
        <section id="club-story" class="admin-panel club-fields" aria-labelledby="club-story-title">
          {@render heading(sections[3])}
          <div class="club-field club-wide"><label for="club-description">Περιγραφή συλλόγου <small>{$controller.draft.description.length} / 20.000</small></label>
            <textarea id="club-description" rows="6" maxlength="20000" value={$controller.draft.description} readonly={!$controller.editing}
              disabled={$controller.saving} oninput={(event) => controller.change('description', event.currentTarget.value)}></textarea>
          </div>
          <div class="club-field club-wide"><label for="club-history">Ιστορία συλλόγου <small>{$controller.draft.history.length} / 100.000</small></label>
            <textarea id="club-history" rows="9" maxlength="100000" value={$controller.draft.history} readonly={!$controller.editing}
              disabled={$controller.saving} oninput={(event) => controller.change('history', event.currentTarget.value)} data-testid="club-history"></textarea>
          </div>
        </section>
        <section id="club-social" class="admin-panel club-fields" aria-labelledby="club-social-title">
          {@render heading(sections[4])}
          {#each CLUB_SOCIAL_FIELDS as key}<div class="club-field"><label for={`club-social-${key}`}>{key === 'twitter' ? 'X / Twitter' : key[0].toUpperCase() + key.slice(1)} (HTTPS)</label>
            <input id={`club-social-${key}`} type="url" pattern="https://.*" maxlength="2048" value={$controller.draft.social_links[key]}
              readonly={!$controller.editing} disabled={$controller.saving} oninput={(event) => controller.changeSocial(key, event.currentTarget.value)} />
          </div>{/each}
        </section>
        {#if $controller.editing && $controller.canWrite}<div class="club-save-actions">
          <div role="status" class="club-dirty">
            <strong>{$controller.organizationId === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία'}</strong>
            {$controller.conflict ? 'Νεότερη έκδοση' : $controller.uploadingImage ? 'Μεταφόρτωση…' : $controller.saving ? 'Αποθήκευση…' : $controller.dirty ? 'Μη αποθηκευμένες αλλαγές' : 'Επεξεργασία'}
          </div>
          <button type="submit" class="admin-primary" disabled={!$controller.dirty || $controller.saving || $controller.conflict} data-testid="club-save">Αποθήκευση</button>
          <button type="button" class="admin-secondary" disabled={$controller.saving} onclick={()=>discard(false)} data-testid="club-cancel">Ακύρωση</button>
        </div>{/if}
      </form>
      </div>
    {/if}
  </div>
</div>

{#snippet heading(group: Section)}
  <div class="club-wide section-heading">
    <h2 id={'club-'+group.id+'-title'}>{group.title}</h2>
    <a href="#club-sections" aria-label="Επιστροφή στις ενότητες προφίλ">↑</a>
  </div>
{/snippet}

<style>
  .club-image-preview{display:grid;gap:8px;margin:0;min-width:0}
  .club-image-preview img{display:block;width:100%;max-height:280px;object-fit:contain;background:var(--admin-surface);border:1px solid var(--admin-line)}
  .club-image-preview figcaption{font-size:.8125rem;color:var(--admin-muted)}
  .club-image-actions{display:flex;flex-wrap:wrap;gap:8px}
  .club-content{display:grid;grid-template-columns:minmax(0,1fr);gap:16px;container-type:inline-size}
  .club-heading,.club-owner,.club-toolbar,.club-save-actions,.section-heading,.club-field label{display:flex;align-items:center;justify-content:space-between;gap:8px 14px;flex-wrap:wrap}
  .club-heading h1,.section-heading h2,.club-field label,.club-feedback p{margin:0}
  .club-heading a,.section-heading a{display:inline-flex;align-items:center;min-height:44px;text-decoration:none}
  .club-heading a:hover{text-decoration:underline}
  .club-owner{padding:14px 18px;border:1px solid var(--admin-line);border-inline-start:3px solid var(--admin-gold);background:linear-gradient(112deg,transparent 80%,var(--admin-tint) 80% 82%,transparent 82% 83%,var(--admin-tint) 83% 85%,transparent 85%),var(--admin-surface)}
  .club-selector{flex:1 1 270px;max-width:380px;min-width:0}
  .club-selector label{display:grid;gap:4px;font-size:14px;color:var(--admin-muted)}
  .club-selector select{width:100%;font-weight:700}
  .club-toolbar{justify-content:start;gap:8px}
  .club-feedback{display:grid;gap:8px;justify-items:start;scroll-margin-block:110px}
  .club-success{padding:12px 16px;color:var(--admin-success-ink);border:1px solid var(--admin-success-border);background:var(--admin-success-fill)}
  .club-layout{display:grid;grid-template-columns:202px minmax(0,1fr);align-items:start;gap:16px}
  .club-layout form{margin:0;min-width:0}
  .club-sections{display:grid;position:sticky;top:calc(var(--admin-header-height) + 16px);border:1px solid var(--admin-line);background:var(--admin-surface)}
  .club-sections a{display:flex;align-items:center;min-height:48px;gap:8px;color:var(--admin-text);font:600 17px/1.2 var(--admin-display);text-decoration:none;padding:8px 12px}
  .club-sections a+a{border-block-start:1px solid var(--admin-line)}
  .club-sections a:hover,.club-sections a[aria-current]{background:var(--admin-tint);color:var(--admin-accent)}
  .club-sections span,.club-sections small{color:var(--admin-accent);font-size:14px}
  .club-sections small{margin-left:auto}
  .club-fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}
  .club-fields:target{border-color:var(--admin-accent-border)}
  .club-field{display:grid;min-width:0;gap:6px;align-content:start}
  .club-field label small{font-weight:400;color:var(--admin-muted)}
  .club-field input,.club-field textarea{width:100%;min-width:0;scroll-margin-block:115px}
  .club-field textarea{padding:12px;resize:vertical;font:inherit;line-height:1.45}
  .club-field :is(input,textarea)[readonly]{color:var(--admin-muted);border-color:var(--admin-line)}
  .club-wide{grid-column:1/-1}
  .section-heading{border-bottom:1px solid var(--admin-line);padding-block-end:12px}
  .section-heading h2{display:flex;gap:10px;align-items:center}
  .section-heading h2::before{content:'';flex:none;width:var(--club-title-mark);height:1em;background:var(--admin-gold)}
  .section-heading a{display:none;min-width:44px;justify-content:center;border:1px solid var(--admin-line);font-size:20px}
  .club-save-actions{position:sticky;bottom:0;z-index:2;gap:8px;padding:12px 0 calc(12px + env(safe-area-inset-bottom));background:var(--admin-canvas);border-top:1px solid var(--admin-accent-border)}
  .club-dirty{margin-right:auto;display:flex;gap:4px 10px;flex-wrap:wrap;align-items:center;font-size:14px;color:var(--admin-muted)}
  .club-dirty strong{color:var(--admin-accent)}
  @container(max-width:890px){
    .club-layout{grid-template-columns:minmax(0,1fr)}
    .club-sections{display:flex;flex-wrap:wrap;position:static;gap:4px;background:none;border:none}
    .club-sections a{background:var(--admin-surface);border:1px solid var(--admin-line);padding:7px 10px;min-height:44px;font-size:16px}
    .section-heading a{display:inline-flex}
    .section-heading{padding-block-end:6px}
  }
  @container(max-width:620px){
    .club-heading{display:grid;grid-template-columns:minmax(0,1fr) auto;gap:8px}
    .club-owner{padding:12px}
    .club-selector{max-width:none;flex-basis:100%}
    .club-toolbar{gap:4px 8px}
    .club-toolbar button,.club-save-actions button{padding-inline:10px}
    .club-fields{grid-template-columns:minmax(0,1fr);gap:12px}
    .club-dirty{flex-basis:100%;font-size:13px}
    .club-save-actions button{flex:1}
    .club-save-actions{padding-block-start:8px}
    .club-sections{display:grid;grid-template-columns:repeat(6,minmax(0,1fr))}
    .club-sections a{position:relative;grid-column:span 2;justify-content:center;text-align:center;padding:6px 3px}
    .club-sections a:nth-child(n+4){grid-column:span 3}
    .club-sections span{display:none}
    .club-sections small{position:absolute;top:2px;right:4px;font-size:10px;line-height:1}
    .club-field textarea{max-height:30dvh}
  }
  @media(max-height:500px){
    .club-save-actions,.club-sections{position:static}
  }
</style>
