<script lang="ts">
  import {onMount} from 'svelte';
  import {TAB_NAMES} from '../navigation.ts';
  import MobileProfileCover from './MobileProfileCover.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanCommunityProfile} from '../fan-community-profile.ts';

  let {controller,avatarUrl,onOpenMore}:{controller:MobileAuthController;avatarUrl?:string|null;onOpenMore?:()=>void}=$props();
  let profile=$state<FanCommunityProfile|null>(null);
  let busy=$state(false), editing=$state(false);
  let handle=$state(''), displayName=$state(''), bio=$state(''), city=$state('');
  let file=$state<File|null>(null), picker=$state<HTMLInputElement>();
  let cover=$state(''), error=$state(''), status=$state('');
  let failedAvatar=$state<string|null>(null);
  let alive=false;
  const id=$props.id();

  function releaseCover(){
    if(cover)URL.revokeObjectURL(cover);
    cover='';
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
        try{
          const image=await controller.getFanCommunityCover();
          if(alive)cover=URL.createObjectURL(image);
        }catch{if(alive)error='Η εικόνα εξωφύλλου δεν φορτώθηκε.';}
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
    return()=>{alive=false;releaseCover();};
  });
</script>

<section class="community-profile" aria-labelledby={id+'-profile'} data-testid="fan-community-owner">
  <header class="topbar"><h2 id={id+'-profile'}>{profile?.handle ? '@' + profile.handle : 'Το προφίλ φιλάθλου μου'}</h2>
    {#if onOpenMore}<button type="button" aria-label={TAB_NAMES.more} title={TAB_NAMES.more} onclick={onOpenMore} data-testid="fan-profile-more"><MobileIcon name="grid" size={18}/><span>Ενότητες</span></button>{/if}
  </header>
  <MobileProfileCover image={cover}/>
  <div class="content">
    {#if profile && !editing}
      <div class="identity"><span aria-hidden="true">
        {#if avatarUrl && avatarUrl!==failedAvatar}<img src={avatarUrl} alt="" onerror={()=>failedAvatar=avatarUrl??null}/>
        {:else}{profile.display_name.trim().charAt(0)}{/if}</span>
        <div><strong>{profile.display_name}</strong>{#if profile.handle}<p>@{profile.handle}</p>{/if}</div>
      </div>
      {#if profile.bio}<p class="bio">{profile.bio}</p>{/if}{#if profile.city}<p>{profile.city}</p>{/if}
    {/if}
    <nav aria-label="Δραστηριότητα φιλάθλου" class="profile-actions">
      <a href="/app?tab=home&channel=community&view=mine"><MobileIcon name="grid" size={18}/>Οι στιγμές μου</a>
      <a href="/app?tab=home&channel=members&view=followers"><MobileIcon name="users" size={18}/>Με ακολουθούν</a>
      <a href="/app?tab=home&channel=members&view=following"><MobileIcon name="messages" size={18}/>Επαφές &amp; μηνύματα</a>
      <a href="/app?tab=home&channel=community&view=friends"><MobileIcon name="users" size={18}/>Φίλοι &amp; συνομιλίες</a>
      <a href="/app?tab=home&channel=community&view=connections"><MobileIcon name="crest" size={18}/>Σελίδες &amp; παίκτες που ακολουθώ</a>
      <a href="/app?tab=home&channel=community&view=mine&write=1"><MobileIcon name="plus" size={18}/>Δημιουργία στιγμής</a>
      <a href="/app?tab=predict"><MobileIcon name="gamepad" size={18}/>Οι προβλέψεις μου</a>
    </nav>
    <a class="network-settings"  href="/app?tab=home&channel=members&view=settings">Ορατότητα &amp; επικοινωνία</a>
    {#if busy&&!profile}<p role="status">Φόρτωση προφίλ…</p>{/if}
    {#if profile}
      {#if editing}
        <form onsubmit={save}>
          <label>Όνομα εμφάνισης<input bind:value={displayName} required maxlength="60" disabled={busy}/></label>
          <label>Όνομα χρήστη<input bind:value={handle} required minlength="3" maxlength="30" autocomplete="off" autocapitalize="none" spellcheck="false" disabled={busy}/></label>
          <label>Βιογραφικό<textarea bind:value={bio} maxlength="240" rows="3" disabled={busy}></textarea></label>
          <label>Πόλη<input bind:value={city} maxlength="80" disabled={busy}/></label>
          <div class="actions"><button type="submit" class="primary" disabled={busy}>Αποθήκευση</button>
            <button type="button" disabled={busy} onclick={()=>{editing=false;}}>Ακύρωση</button></div>
        </form>
      {:else}
        <button type="button" disabled={busy} onclick={()=>{
          if(profile){handle=profile.handle??'';displayName=profile.display_name;bio=profile.bio;city=profile.city;editing=true;}
        }}>{profile.handle?'Επεξεργασία προφίλ':'Δημιουργία προφίλ φιλάθλου'}</button>
        {#if profile.can_use_cover}
          <label class="picker">Εικόνα εξωφύλλου <span>JPG, PNG ή WebP · έως 5 MiB</span>
            <input bind:this={picker} type="file" accept="image/jpeg,image/png,image/webp" disabled={busy}
              onchange={event=>file=event.currentTarget.files?.[0]??null}/>
          </label>
        {/if}
        <div class="actions">
          {#if file}<button type="button" class="primary" disabled={busy} onclick={()=>changeCover(file)}>Αποθήκευση εξωφύλλου</button>{/if}
          {#if profile.has_cover}<button type="button" disabled={busy} onclick={()=>changeCover(null)}>Αφαίρεση εξωφύλλου</button>{/if}
        </div>
      {/if}
    {/if}
    {#if status}<p role="status">{status}</p>{/if}
    {#if error}<p role="alert">{error}</p><button disabled={busy} onclick={()=>void reload()}>Ανανέωση προφίλ</button>{/if}
  </div>
</section>
<style>
  .community-profile { margin:0 0 16px; border-bottom:1px solid #292929; background:linear-gradient(180deg,#15110a,#0b0b0b 72%); color:var(--lf-text); }
  .topbar { display:grid; grid-template-columns:52px minmax(0,1fr) 52px; align-items:center; min-height:48px; padding:0 12px; border-bottom:1px solid #292929; background:#080808; }
  .topbar h2 { grid-column:2; margin:0; text-align:center; font:700 16px/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .topbar button { display:grid; place-content:center; justify-items:center; gap:2px; min-height:44px; padding:0; border:0; color:var(--lf-accent); background:transparent; font:600 11px/1.2 var(--lf-body); cursor:pointer; }
  .content { padding:0 14px 14px; }
  .identity { position:relative; display:flex; align-items:flex-end; gap:10px; min-width:0; margin-top:-34px; padding:0 2px; }
  .identity > span { display:grid; place-items:center; width:78px; height:78px; flex-shrink:0; border:3px solid var(--lf-accent); border-radius:50%; background:#171717; color:var(--lf-accent); box-shadow:0 4px 22px #000c; font:700 26px var(--lf-heading); }
  .identity img {width:100%;height:100%;border-radius:inherit;object-fit:cover}
  .profile-actions {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,9rem),1fr));gap:8px;margin:14px 0 4px}
  .profile-actions a {display:flex;align-items:center;gap:8px;min-height:44px;padding:8px 10px;border:1px solid var(--lf-line);border-radius:6px;color:var(--lf-text);text-decoration:none;font:600 15px var(--lf-heading)}
  .profile-actions a :global(svg) {flex:none;color:var(--lf-accent)}
  .identity strong { font:700 16px/1.2 var(--lf-heading); }
  .identity p { margin-bottom:2px; font-size:13px; }
  .network-settings { display:inline-flex;align-items:center;min-height:44px;color:var(--lf-accent); }
  p { color:var(--lf-muted); margin:4px 0 10px; overflow-wrap:anywhere; }
  .bio { white-space:pre-line; }
  form,label { display:grid; gap:5px; }
  form { gap:12px; }
  label { color:var(--lf-text); font-size:14px; }
  input,textarea,button { box-sizing:border-box; max-width:100%; min-height:44px; padding:8px 10px; border:1px solid var(--lf-brand-edge); border-radius:var(--lf-radius); background:var(--lf-bg); color:var(--lf-text); font:inherit; }
  textarea { resize:vertical; }
  .primary { background:var(--lf-accent); color:var(--lf-on-accent); }
  .picker { margin:14px 0 6px; }
  .picker span { color:var(--lf-muted); font-size:12px; }
  .actions { display:flex; flex-wrap:wrap; gap:8px; }
</style>
