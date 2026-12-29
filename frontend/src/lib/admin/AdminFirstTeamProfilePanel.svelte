<script lang="ts">
  import FirstTeamDescriptionPublication from './FirstTeamDescriptionPublication.svelte';
  import {publicationChanged} from '../public/publication-updates';
  import PublishedMediaBrowser from './PublishedMediaBrowser.svelte';
  type Team={id:string;name:string;kind:'team'|'academy_group';active_players:number};
  type Profile={organization_id:'lefteria_fc';team_id:string;
    level:string;description:string;banner_url:string;revision:number};
  let {actorId,groups,onExpired,onRevoked,canPublish=false}:{
    canPublish?:boolean;
    actorId:string;groups:Team[];onExpired:()=>void;onRevoked:()=>void
  }=$props();
  const owner='lefteria_fc';
  let teamId=$state('');
  $effect(()=>{
    const eligible=groups.filter(g=>g.kind==='team');
    if(eligible.length===1&&teamId!==eligible[0].id)teamId=eligible[0].id;
    else if(!eligible.some(g=>g.id===teamId))teamId='';
  });
  let record=$state<Profile|null>(null);
  let level=$state("Α' Ομάδα");
  let description=$state('');
  let bannerUrl=$state('');
  let showBannerPicker=$state(false);
  let pickedBanner=$state('');
  const previewBanner=$derived(bannerUrl&&(bannerUrl===record?.banner_url||bannerUrl===pickedBanner)?bannerUrl:'');
  let loading=$state(false);
  let saving=$state(false);
  let publishing=$state(false);
  let activeApproval=$state(false);
  const dirty=$derived(!!record&&(description!==record.description||level!==record.level||bannerUrl!==record.banner_url));
  let error=$state('');
  let notice=$state('');
  let refresh=$state(0);
  const isValid=(raw:unknown,id:string):raw is Profile=>{
    if(!raw||typeof raw!=='object'||Array.isArray(raw))return false;
    const p=raw as Record<string,unknown>;
    return p.organization_id===owner&&p.team_id===id&&
      typeof p.level==='string'&&p.level.length>0&&p.level.length<=100&&
      typeof p.description==='string'&&p.description.length<=2000&&
      typeof p.banner_url==='string'&&p.banner_url.length<=2048&&
      Number.isSafeInteger(p.revision)&&(p.revision as number)>=0&&
      (p.revision as number)<=1000000000;
  };
  function populate(profile:Profile){
    level=profile.level;description=profile.description;bannerUrl=profile.banner_url;
  }
  $effect(()=>{
    const selected=teamId,actor=actorId,generation=refresh;
    void generation;
    record=null;showBannerPicker=false;pickedBanner='';loading=false;error='';notice='';
    if(typeof window === 'undefined'||!actor||!groups.some(t=>t.id===selected&&t.kind==='team'))
      return;
    const controller=new AbortController();loading=true;
    void(async()=>{
      try{
        const response=await fetch(
          '/api/admin/football/first-team-profiles/'+encodeURIComponent(selected)+'?'+
          new URLSearchParams({organization_id:owner}),{
            credentials:'same-origin',cache:'no-store',signal:controller.signal
          });
        if(controller.signal.aborted)return;
        if(response.status===401){onExpired();return;}
        if(response.status===403){onRevoked();return;}
        if(!response.ok)throw Error('Το προφίλ της ομάδας δεν είναι διαθέσιμο.');
        const raw:unknown=await response.json();
        if(!isValid(raw,selected))throw Error('Μη επαληθευμένο προφίλ ομάδας.');
        if(!controller.signal.aborted){record=raw;populate(raw);}
      }catch(e){
        if(!controller.signal.aborted)error=e instanceof Error?e.message:'Σφάλμα προφίλ.';
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return()=>controller.abort();
  });
  async function save(){
    if(typeof window === 'undefined'||!record||saving||publishing||loading)return;
    if(activeApproval&&!window.confirm('Η ιδιωτική αποθήκευση θα επαναφέρει την αρχική δημόσια περιγραφή μέχρι να εγκριθεί η νέα έκδοση. Συνέχεια;'))return;
    const selected=teamId,actor=actorId,revision=record.revision;
    if(level.trim()!==level||level.length<1||level.length>100||
      description.length>2000||bannerUrl.length>2048||
      [level,description,bannerUrl].some(s=>/[\x00-\x1f\x7f]/.test(s))||
      (bannerUrl&&!/^https:\/\/[A-Za-z0-9.-]+(?:\/[A-Za-z0-9_./%?&=-]*)?$/.test(bannerUrl))){
      error='Ελέγξτε το επίπεδο, την περιγραφή και τον ασφαλή σύνδεσμο banner.';
      return;
    }
    saving=true;notice='';error='';
    try{
      const response=await fetch(
        '/api/admin/football/first-team-profiles/'+encodeURIComponent(selected)+'?'+
        new URLSearchParams({organization_id:owner}),{
          method:'PUT',credentials:'same-origin',cache:'no-store',
          headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
          body:JSON.stringify({expected_revision:revision,level,description,
            banner_url:bannerUrl})
        });
      if(selected!==teamId||actor!==actorId)return;
      if(response.status===401){onExpired();return;}
      if(response.status===403){onRevoked();return;}
      if(response.status===409){refresh++;
        throw Error('Η ομάδα άλλαξε. Ελέγξτε τα νέα στοιχεία.');}
      if(!response.ok)throw Error('Η αποθήκευση απέτυχε.');
      const raw:unknown=await response.json();
      if(!isValid(raw,selected)||raw.revision!==revision+1)
        throw Error('Μη επαληθευμένη αποθήκευση.');
      if(activeApproval)publicationChanged();
      record=raw;populate(raw);notice='Η νέα έκδοση αποθηκεύτηκε. Η δημοσίευση της περιγραφής γίνεται ξεχωριστά.';
    }catch(e){
      if(selected===teamId&&actor===actorId)
        error=e instanceof Error?e.message:'Αδυναμία αποθήκευσης.';
    }finally{saving=false;}
  }
</script>

<section class="admin-panel first-team-profile" data-testid="admin-first-team-profile">
  <p class="admin-eyebrow">ΠΡΩΤΗ ΟΜΑΔΑ · ΠΡΟΦΙΛ</p>
  <h2>Στοιχεία ομάδας</h2>
  <p class="admin-muted">Τα πεδία επιπέδου, περιγραφής και banner ακολουθούν
    το αρχικό Lefteria FC. Οι παίκτες και οι προπονητές διαχειρίζονται
    από τους ξεχωριστούς επαληθευμένους καταλόγους.</p>
  {#if groups.filter(g=>g.kind==='team').length>1}
  <label for="first-team-profile-selection">Επιλέξτε ομάδα</label>
  <select id="first-team-profile-selection" bind:value={teamId} disabled={saving||publishing}>
    <option value="">Επιλέξτε ομάδα</option>
    {#each groups.filter(g=>g.kind==='team') as group (group.id)}
      <option value={group.id}>{group.name}</option>
    {/each}
  </select>
  {:else if groups.length===1}<p class="admin-muted" data-testid="group-profile-current-name"><strong>{groups[0].name}</strong></p>{/if}
  {#if loading}<p role="status">Φόρτωση…</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if record}
    <form class="first-team-fields" onsubmit={e=>{e.preventDefault();void save();}}>
      <label>Επίπεδο ομάδας
        <input type="text" maxlength="100" bind:value={level} disabled={saving||publishing} required/>
      </label>
      <label>Περιγραφή
        <textarea rows="4" maxlength="2000" bind:value={description} disabled={saving||publishing}/>
      </label>
      <label>Banner ομάδας (HTTPS)
        <input type="url" maxlength="2048" bind:value={bannerUrl} disabled={saving||publishing}
          placeholder="https://..."/>
      </label>
      <div class="group-banner-tools">
        <button type="button" class="admin-secondary" disabled={saving||publishing} onclick={()=>showBannerPicker=!showBannerPicker}
          aria-expanded={showBannerPicker}>{showBannerPicker?'Κλείσιμο βιβλιοθήκης':'Επιλογή από δημοσιευμένες εικόνες'}</button>
        {#if bannerUrl}<button type="button" class="admin-secondary" disabled={saving||publishing} onclick={()=>bannerUrl=''}>Αφαίρεση banner</button>{/if}
      </div>
      {#if showBannerPicker}
        <div class="group-banner-library" data-testid="group-banner-library">
          <PublishedMediaBrowser organization={owner} embedded onPick={asset=>{
            if(saving||asset.organization_id!==owner)return;
            if(!/^https:\/\/[A-Za-z0-9.-]+(?:\/[A-Za-z0-9_./%?&=-]*)?$/.test(asset.url)){
              error='Η εικόνα χρειάζεται συμβατή διεύθυνση HTTPS.';return;
            }
            bannerUrl=asset.url;pickedBanner=asset.url;showBannerPicker=false;error='';
          }}/>
        </div>
      {/if}
      {#if previewBanner}
        <div class="group-banner-preview"><span>{bannerUrl===record.banner_url?'Τρέχον banner':'Προεπισκόπηση νέου banner · αποθηκεύστε τις αλλαγές'}</span><img src={previewBanner} alt="Προεπισκόπηση banner ομάδας" loading="lazy" referrerpolicy="no-referrer"/></div>
      {/if}
      <div class="first-team-buttons">
        <button class="admin-secondary" type="submit" disabled={saving||publishing||(!dirty&&record.revision>0)}>
          {saving?'Αποθήκευση…':'Αποθήκευση στοιχείων'}
        </button>
        <button type="button" class="admin-secondary" disabled={saving||publishing}
          onclick={()=>refresh++}>Επαναφόρτωση</button>
      </div>
      <small>Η αποθήκευση αλλάζει την έκδοση της ομάδας. Τυχόν δημόσια περιγραφή της προηγούμενης έκδοσης παύει να εμφανίζεται.</small>
    </form>
    {#if canPublish && record.revision>0 && record.team_id===teamId}
      {#key JSON.stringify([actorId,teamId,record.revision])}
        <FirstTeamDescriptionPublication {actorId} {teamId} revision={record.revision} description={record.description}
          {dirty} {saving} {onExpired} {onRevoked} bind:publishing bind:activeApproval/>
      {/key}
    {/if}
  {/if}
</section>
<style>
.first-team-profile{display:grid;gap:12px;margin:18px 0}
.first-team-profile>select{max-width:500px}
.first-team-fields{display:grid;gap:14px;width:100%;max-width:none;min-width:0}
.first-team-fields label{display:grid;gap:6px}
.first-team-fields input,.first-team-fields textarea{width:100%}
.first-team-buttons{display:flex;gap:10px;flex-wrap:wrap}
.group-banner-preview{grid-column:1/-1;display:grid;gap:8px;max-width:100%;min-width:0}
.group-banner-preview img{width:100%;max-height:260px;object-fit:contain;background:var(--admin-surface);border-radius:8px}
.group-banner-tools{display:flex;flex-wrap:wrap;gap:8px;grid-column:1/-1}
.group-banner-library{grid-column:1/-1;min-width:0}
</style>
