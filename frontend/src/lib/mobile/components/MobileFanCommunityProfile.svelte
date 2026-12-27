<script lang="ts">
  import {flushSync,onMount,tick} from 'svelte';
  import {TAB_NAMES} from '../navigation.ts';
  import MobileProfileCover from './MobileProfileCover.svelte';
  import MobileFanPlayerLinks from './MobileFanPlayerLinks.svelte';
  import MobileSocialChoices from './MobileSocialChoices.svelte';
  import MobileFanMoments from './MobileFanMoments.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanCommunityProfile} from '../fan-community-profile.ts';

  let {controller,avatarUrl,onOpenMore,onPhoto}:{controller:MobileAuthController;onPhoto?:()=>void;avatarUrl?:string|null;onOpenMore?:()=>void}=$props();
  let profile=$state<FanCommunityProfile|null>(null);
  let busy=$state(false), editing=$state(false);
  let handle=$state(''), displayName=$state(''), bio=$state(''), city=$state('');
  let file=$state<File|null>(null), picker=$state<HTMLInputElement>();
  let cover=$state(''), error=$state(''), status=$state('');
  let failedAvatar=$state<string|null>(null);
  const dirty=$derived(editing&&profile&&(handle!==(profile.handle??'')||displayName!==profile.display_name||bio!==profile.bio||city!==profile.city));
  let editor=$state<HTMLInputElement>(), editButton=$state<HTMLButtonElement>();
  let discard=$state<HTMLDialogElement>();
  let refreshing=$state(false);
  let alive=false;
  let managingCover=$state(false),coverBusy=$state(false),coverRetry=$state(false);
  let coverGeneration=0;
  let preview=$state('');
  $effect(()=>{
    const source=file&&file.size<=5*1024*1024&&['image/jpeg','image/png','image/webp'].includes(file.type)
      ? URL.createObjectURL(file):'';
    preview=source;
    return()=>{if(source)URL.revokeObjectURL(source);};
  });

  async function edit(){
    if(!profile||busy||file)return;
    managingCover=false;
    handle=profile.handle??'';displayName=profile.display_name;bio=profile.bio;city=profile.city;editing=true;
    await tick();
    editor?.focus();
  }
  async function cancel(refresh=false){
    if(dirty||file){
      refreshing=refresh;
      discard?.showModal();
      return;
    }
    await discardChanges(refresh);
  }
  async function discardChanges(refresh:boolean){
    discard?.close();
    if(refresh){void reload();return;}
    editing=false;
    await tick();
    editButton?.focus();
  }
  const id=$props.id();

  function releaseCover(){
    coverGeneration++;coverBusy=false;coverRetry=false;
    if(cover)URL.revokeObjectURL(cover);
    cover='';
  }
  function unavailable(source:string){
    if(cover!==source)return;
    releaseCover();coverRetry=true;
  }
  async function loadCover(){
    if(coverBusy||!profile?.has_cover||!profile.can_use_cover||document.visibilityState!=='visible')return;
    releaseCover();
    const attempt=coverGeneration;
    const current=()=>alive&&attempt===coverGeneration&&document.visibilityState==='visible'&&profile?.has_cover&&profile.can_use_cover;
    coverBusy=true;
    try{
      const image=await controller.getFanCommunityCover();
      if(current())cover=URL.createObjectURL(image);
    }catch{if(current())coverRetry=true;}
    finally{if(attempt===coverGeneration)coverBusy=false;}
  }

  async function apply(request:()=>Promise<FanCommunityProfile>,message='',refreshCover=false){
    if(busy)return;
    busy=true;error='';status='';
    try{
      const latest=await request();
      if(!alive)return;
      profile=latest;
      handle=latest.handle??'';displayName=latest.display_name;bio=latest.bio;city=latest.city;
      editing=false;file=null;if(picker)picker.value='';
      status=message;
      if(!latest.has_cover||!latest.can_use_cover){releaseCover();return;}
      if(!cover||refreshCover){
        releaseCover();
        if(document.visibilityState==='visible')void loadCover();
        else coverRetry=true;
      }
    }catch(cause){
      if(!alive)return;
      const denied=cause&&typeof cause==='object'&&'status' in cause&&(cause.status===401||cause.status===403);
      if(denied){releaseCover();profile=null;file=null;editing=false;handle='';displayName='';city='';bio='';}
      error=denied?'Απαιτείται νέα σύνδεση για το προφίλ φιλάθλου.':'Η ενέργεια δεν ολοκληρώθηκε. Ανανέωσε το προφίλ και δοκίμασε ξανά.';
    }
    finally{if(alive)busy=false;}
  }

  function reload(){return apply(()=>controller.getFanCommunityProfile(),'',true);}
  function save(event:SubmitEvent){
    event.preventDefault();
    if(!profile)return;
    const changes={handle,display_name:displayName,bio,city,expected_version:profile.revision};
    void apply(()=>controller.saveFanCommunityProfile(changes),'Οι αλλαγές αποθηκεύτηκαν.');
  }
  function changeCover(next:File|null){
    if(!profile)return;
    const version=profile.revision;
    void apply(()=>controller.updateFanCommunityCover(version,next),
      next?'Το εξώφυλλο ενημερώθηκε.':'Το εξώφυλλο αφαιρέθηκε.',true);
  }
  onMount(()=>{
    alive=true;void reload();
    const hide=()=>flushSync(()=>{
      releaseCover();coverRetry=!!profile?.has_cover&&profile.can_use_cover;
    });
    const visibility=()=>{if(document.visibilityState!=='visible')hide();};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',hide);
    return()=>{
      alive=false;releaseCover();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);
    };
  });
</script>

<section class="community-profile" aria-labelledby={id+'-profile'} data-testid="fan-community-owner">
  <header class="topbar">
    <div>
      {#if profile?.handle}<span class="eyebrow">Προφίλ κοινότητας</span>{/if}
      <h2 id={id+'-profile'}>{profile?.handle ? '@' + profile.handle : 'Το προφίλ φιλάθλου μου'}</h2>
    </div>
    {#if onOpenMore}<button type="button" aria-label={TAB_NAMES.more} title={TAB_NAMES.more} onclick={onOpenMore} data-testid="fan-profile-more"><MobileIcon name="grid" size={18}/><span>Ενότητες</span></button>{/if}
  </header>
  <MobileProfileCover image={preview||cover} onImageError={src=>{if(!preview)unavailable(src);}}/>
  {#if preview}<p class="preview-note" role="status">Προεπισκόπηση · Δεν έχει αποθηκευτεί</p>{/if}
  {#if coverBusy}
    <p class="cover-state" role="status">Φόρτωση εξωφύλλου…</p>
  {:else if coverRetry}
    <div class="cover-state"><button type="button" disabled={busy} onclick={()=>void loadCover()}>Επαναφόρτωση εξωφύλλου</button></div>
  {/if}
  <div class="content" class:editing>
    {#if profile && !editing}
      <div class="overview">
        <div class="identity"><span aria-hidden="true">
          {#if avatarUrl && avatarUrl!==failedAvatar}<img src={avatarUrl} alt="" onerror={()=>failedAvatar=avatarUrl??null}/>
          {:else}{profile.display_name.trim().charAt(0)}{/if}</span>
          <div><strong>{profile.display_name}</strong>
            {#if profile.handle}<span class="handle">@{profile.handle}</span>{/if}{#if profile.city}<p>{profile.city}</p>{/if}</div>
        </div>
        {#if profile.bio}<p class="bio">{profile.bio}</p>{/if}
        <div class="actions">
          <button class="primary edit" type="button" bind:this={editButton} disabled={busy||!!file} onclick={edit}>{profile.handle?'Επεξεργασία προφίλ':'Δημιουργία προφίλ φιλάθλου'}</button>
          {#if onPhoto}<button type="button" class="manage" disabled={busy||!!file} onclick={onPhoto}>Φωτογραφία</button>{/if}
          {#if profile.can_use_cover||profile.has_cover}
            <button type="button" class="manage" disabled={busy||!!file} aria-expanded={managingCover} onclick={()=>managingCover=!managingCover}>
              Εξώφυλλο <span aria-hidden="true">{managingCover?'−':'+'}</span>
            </button>
          {/if}
        </div>
        {#if managingCover&&(profile.can_use_cover||profile.has_cover)}
          <div class="cover-panel">
            {#if profile.can_use_cover}
              <label class="picker">
                <span>Επιλογή εικόνας εξωφύλλου</span>
                <input bind:this={picker} type="file" accept="image/jpeg,image/png,image/webp" disabled={busy}
                  onchange={event=>file=event.currentTarget.files?.[0]??null}/>
              </label>
              <small>Προτεινόμενη ανάλυση 1500 × 500 px · JPG, PNG ή WebP έως 5 MiB</small>
            {/if}
            {#if file}
              <p role="status">{file.name}</p>
              <div class="actions">
                <button type="button" class="primary" disabled={busy} onclick={()=>changeCover(file)}>Αποθήκευση εξωφύλλου</button>
                <button type="button" disabled={busy} onclick={()=>{file=null;if(picker)picker.value='';picker?.focus();}}>Ακύρωση επιλογής</button>
              </div>
            {:else if profile.has_cover}
              <button type="button" disabled={busy} onclick={()=>{if(window.confirm('Να αφαιρεθεί το εξώφυλλο από το προφίλ σου;'))changeCover(null);}}>Αφαίρεση εξωφύλλου</button>
            {/if}
          </div>
        {/if}
      </div>
    {/if}
    {#if !editing}
      <div class="links">
        <h3>Η δραστηριότητά μου</h3>
        {#if profile}<MobileFanMoments {controller}/>{/if}
        <nav aria-label="Δραστηριότητα φιλάθλου" class="profile-actions">
          <a href="/app?tab=home&channel=community&view=activity"><MobileIcon name="bell" size={18}/>Δραστηριότητα</a>
          <a href="/app?tab=home&channel=community&view=topics"><MobileIcon name="search" size={18}/>Τα θέματά μου</a>
          <a href="/app?tab=home&channel=community&view=saved"><MobileIcon name="star" size={18}/>Αποθηκευμένα</a>
          <a href="/app?tab=home&channel=community&view=mentions"><MobileIcon name="messages" size={18}/>Αναφορές σε εμένα</a>
          <a href="/app?tab=home&channel=community&view=reposts"><MobileIcon name="refresh" size={18}/>Αναδημοσιεύσεις</a>
          <a href="/app?tab=home&channel=mine"><MobileIcon name="grid" size={18}/>Οι αναρτήσεις μου</a>
          <a href="/app?tab=home&channel=community"><MobileIcon name="home" size={18}/>Feed</a>
          <a href="/app?tab=home&channel=community&view=friends"><MobileIcon name="users" size={18}/>Φίλοι &amp; συνομιλίες</a>
          <a href="/app?tab=home&channel=community&view=connections"><MobileIcon name="crest" size={18}/>Σελίδες &amp; παίκτες που ακολουθώ</a>
          <a href="/app?tab=team"><MobileIcon name="users" size={18}/>Πρώτη ομάδα &amp; Ακαδημία</a>
          <a href="/app?tab=home&channel=members&view=followers"><MobileIcon name="users" size={18}/>Με ακολουθούν</a>
          <a href="/app?tab=home&channel=members&view=following"><MobileIcon name="messages" size={18}/>Επαφές &amp; μηνύματα</a>
          <a href="/app?tab=predict"><MobileIcon name="gamepad" size={18}/>Οι προβλέψεις μου</a>
        </nav>
        {#if profile}<MobileSocialChoices {controller}/>{/if}
        <a class="network-settings"  href="/app?tab=home&channel=members&view=settings"><MobileIcon name="shield" size={18}/>Ορατότητα &amp; επικοινωνία</a>
      </div>
    {/if}
    {#if profile&&!editing}
      <MobileFanPlayerLinks {controller}/>
    {/if}
    {#if busy&&!profile}<p role="status">Φόρτωση προφίλ…</p>{/if}
    {#if profile}
      {#if editing}
        <form onsubmit={save}>
          <div class="form-title"><strong>Επεξεργασία προφίλ</strong>{#if dirty}<span>Μη αποθηκευμένες αλλαγές</span>{/if}</div>
          <label>Όνομα εμφάνισης<input bind:this={editor} bind:value={displayName} required maxlength="60" disabled={busy}/></label>
          <label>Όνομα χρήστη<input bind:value={handle} required minlength="3" maxlength="30" autocomplete="off" autocapitalize="none" spellcheck="false" disabled={busy}/></label>
          <label class="wide">Βιογραφικό<textarea bind:value={bio} maxlength="240" rows="3" disabled={busy}></textarea><span aria-hidden="true">{bio.length} / 240</span></label>
          <label>Πόλη<input bind:value={city} maxlength="80" disabled={busy}/></label>
          <div class="actions"><button type="submit" class="primary" disabled={busy}>Αποθήκευση</button>
            <button type="button" disabled={busy} onclick={()=>cancel()}>Ακύρωση</button></div>
        </form>
      {/if}
    {/if}
    {#if status}<p role="status">{status}</p>{/if}
    {#if error}<p role="alert">{error}</p><button disabled={busy} onclick={()=>cancel(true)}>Ανανέωση προφίλ</button>{/if}
  </div>
  {#if profile}
    <dialog bind:this={discard} aria-labelledby={id+'-discard'}>
      <h3 id={id+'-discard'}>Να απορριφθούν οι αλλαγές;</h3>
      <p>Οι αλλαγές που δεν αποθήκευσες θα χαθούν.</p>
      <div class="actions">
        <button type="button" class="primary" onclick={()=>discard?.close()}>Συνέχεια επεξεργασίας</button>
        <button type="button" onclick={()=>discardChanges(refreshing)}>{refreshing?'Απόρριψη και ανανέωση':'Απόρριψη'}</button>
      </div>
    </dialog>
  {/if}
</section>
<style>
  .community-profile { margin-bottom:16px; border:1px solid var(--lf-line); background:var(--lf-surface); color:var(--lf-text); overflow-wrap:anywhere; }
  .topbar,.form-title { display:flex; align-items:center; justify-content:space-between; gap:8px; }
  .topbar { padding:6px 14px; background:var(--lf-bg); }
  .eyebrow { color:var(--lf-accent);font-size:13px;font-weight:700; }
  .topbar h2,.form-title strong,h3 { margin:0; font:700 21px/1.2 var(--lf-heading); }
  .topbar button,.network-settings { display:flex; align-items:center; gap:8px; min-height:44px; color:var(--lf-accent); text-decoration:none; }
  .content { display:grid; gap:14px; padding:16px; grid-template-columns:minmax(0,1fr); }
  .content > * { grid-column:1/-1; }
  .identity { position:relative; display:flex; align-items:flex-start; gap:12px; }
  .identity > span { display:grid; place-items:center; width:74px; height:74px; margin-top:-42px; flex-shrink:0; border:3px solid var(--lf-accent); border-radius:50%; background:var(--lf-bg); color:var(--lf-accent); box-shadow:0 4px 22px var(--lf-bg); font:700 26px var(--lf-heading); }
  .identity img {width:100%;height:100%;border-radius:inherit;object-fit:cover}
  .profile-actions { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
  .profile-actions a { display:flex; align-items:center; gap:8px; min-height:48px; padding:8px; border:1px solid var(--lf-line); background:var(--lf-bg); color:var(--lf-text); text-decoration:none; font:600 16px/1.2 var(--lf-heading); }
  .profile-actions a :global(svg) { flex:none; color:var(--lf-accent); }
  .identity strong { font:700 22px/1.2 var(--lf-heading); }
  .identity p { margin:2px 0; }
  p { color:var(--lf-muted); margin:4px 0 10px; overflow-wrap:anywhere; }
  .bio { white-space:pre-line; }
  form,label { display:grid; min-width:0; gap:5px; }
  form { gap:12px; }
  label { color:var(--lf-text); font-size:14px; }
  input,textarea,button { box-sizing:border-box; max-width:100%; min-height:44px; padding:8px 10px; border:1px solid var(--lf-brand-edge); border-radius:var(--lf-radius); background:var(--lf-bg); color:var(--lf-text); font:inherit; }
  textarea { resize:vertical; }
  .primary { background:var(--lf-accent); color:var(--lf-on-accent); }
  .cover-state { padding:8px 14px 14px; margin:0; text-align:end; }
  .cover-state + .content .identity > span { margin-top:0; }
  .cover-panel { display:grid;grid-template-columns:minmax(0,1fr);gap:10px;padding:12px;background:#090909;border:1px solid #343434;margin-top:12px; }
  .picker { position:relative;display:grid;place-items:center;min-height:44px;background:#1a1a1a;border:1px dashed #646464;color:var(--lf-accent);font-weight:bold; }
  .picker input { position:absolute;inset:0;opacity:0;height:100%;cursor:pointer; }
  .picker:focus-within { outline:2px solid var(--lf-accent);outline-offset:3px; }
  .cover-panel small { color:var(--lf-muted);font-size:13px; }
  .cover-panel p { margin:0; }
  .overview .actions button { flex:1 1 auto; }
  .overview .manage span { color:var(--lf-accent); }
  .links h3 { font-size:17px;margin:0 0 10px; }
  .links { border-top:1px solid var(--lf-line);padding-top:12px; }
  .network-settings { margin-top:6px; }
  .form-title { flex-wrap:wrap; }
  .form-title span,.wide span { color:var(--lf-accent); font-size:14px; }
  .wide span { text-align:end; }
  input,textarea { width:100%; min-width:0; font-size:16px; }
  button { cursor:pointer; font:700 16px/1.2 var(--lf-heading); }
  button:disabled { opacity:.55; cursor:default; }
  .actions:empty { display:none; }
  dialog { width:min(92%,28rem); padding:22px; background:var(--lf-surface); color:var(--lf-text); border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); }
  dialog::backdrop { background:#000c; }
  :is(a,button):hover { border-color:var(--lf-accent); }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  @media(min-width:768px){
    .content:not(.editing) { grid-template-columns:minmax(0,1fr) minmax(0,1.3fr); gap:22px; padding:22px; }
    .content .overview { grid-column:1; }
    .content .links { grid-column:2;border-top:0;padding:0 0 0 20px;border-inline-start:1px solid var(--lf-line); }
    form { grid-template-columns:repeat(2,minmax(0,1fr)); }
    form :is(.wide,.form-title,.actions) { grid-column:1/-1; }
  }
  .actions { display:flex; flex-wrap:wrap; gap:8px; }
  .community-profile{border-radius:var(--lf-radius);overflow:hidden}
  .community-profile :global(.profile-cover){min-height:clamp(112px,28vw,248px);background:repeating-linear-gradient(110deg,transparent 0 42px,var(--lf-accent-wash) 42px 44px),linear-gradient(120deg,var(--lf-bg) 25%,var(--lf-accent-wash) 80%,var(--lf-bg))}
  .community-profile :global(.cover-image){height:clamp(112px,28vw,248px)}
  .overview .identity>span{width:clamp(84px,14vw,116px);height:auto;aspect-ratio:1;margin-top:-56px;overflow:hidden}
  .identity strong{font:800 clamp(26px,4vw,36px)/1.07 var(--lf-heading)}
  .handle{display:block;color:var(--lf-accent);margin-top:4px}
  .community-profile .bio{color:var(--lf-text);white-space:pre-line;font-size:16px;line-height:1.45;margin-block:16px}
  .community-profile .preview-note{padding:10px 16px 10px 30%;text-align:right;color:var(--lf-accent)}
  .topbar h2{overflow-wrap:anywhere}
  @media(max-width:729px){.content .links{order:2}.content .overview{order:0}}
</style>
