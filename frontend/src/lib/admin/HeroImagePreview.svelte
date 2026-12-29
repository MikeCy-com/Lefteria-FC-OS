<script lang="ts">
  import {createApiClient} from '../api/client';
  import {clubDay,followSnapshot,snapshotInstant,validMatchDate} from '../public/fixture-clock';
  import type { PublicOrganization,PublicSite } from '../public/types';
  import type {WebsitePageContent} from '../public/website-pages';
  import {managedWebsiteMediaUrl} from './website-media-upload';
  import {publicImages} from '../public/images';
  import {firstTeamHeroBanner} from '../public/first-team-hero';
  let {owner,settings,image}:{owner:PublicOrganization;settings:NonNullable<WebsitePageContent['hero_window']>;image:string|null}=$props();
  const api=createApiClient({baseUrl:''});
  let published=$state<PublicSite|null>(null);
  let unavailable=$state(false);
  let instant=$state<number|null>(null);
  const snapshot=$derived(published?.organization_id===owner && published.generated_at && published.time_zone
    ? snapshotInstant({generated_at:published.generated_at,time_zone:published.time_zone}) : null);
  $effect(()=>followSnapshot(snapshot,value=>instant=value,30000));
  const day=$derived(snapshot===null || instant===null ? null : clubDay(instant));
  const status=$derived.by(()=>{
    if(!validMatchDate(settings.starts_on)||!validMatchDate(settings.ends_on)||settings.starts_on>settings.ends_on)
      return 'Επιλέξτε έγκυρη περίοδο προβολής.';
    if(!day)return unavailable?'Η ώρα Κύπρου δεν είναι διαθέσιμη.':'Ανάκτηση ώρας Κύπρου…';
    if(day<settings.starts_on)return 'Μελλοντική προβολή · Έναρξη στις '+settings.starts_on;
    if(day>settings.ends_on)return 'Η περίοδος προβολής έληξε στις '+settings.ends_on;
    return 'Εντός περιόδου έως και '+settings.ends_on+' · Η αλλαγή απαιτεί δημοσίευση.';
  });
  $effect(()=>{
    const organization=owner;
    const controller=new AbortController();
    unavailable=false;
    published=null;
    void api.GET('/api/public/site',{params:{query:{organization_id:organization}},credentials:'omit',redirect:'error',
      signal:AbortSignal.any([controller.signal,AbortSignal.timeout(8000)])})
      .then(({data:site,response})=>{
        if(!response.ok)throw Error();
        if(!site||site.organization_id!==organization||!Array.isArray(site.teams)||!Array.isArray(site.academy_groups))throw Error();
        if(!controller.signal.aborted){
          published=site;
          unavailable=!site.generated_at||!site.time_zone||snapshotInstant({generated_at:site.generated_at,time_zone:site.time_zone})===null;
        }
      }).catch(()=>{if(!controller.signal.aborted)unavailable=true;});
    return ()=>controller.abort();
  });
  const fallback=$derived(published?.organization_id!==owner?null:owner==='lefteria_fc_academy'
    ? published.academy_groups.find(group=>group.organization_id===owner&&group.banner_url)?.banner_url||publicImages.hero
    : firstTeamHeroBanner(published.teams)||published.club?.stadium_image_url||publicImages.pitch);
  const approved=$derived(managedWebsiteMediaUrl(image));
  let failedImage=$state<string|null>(null);
</script>
<p role="status">{status}</p>
<div class="hero-images">
  <figure><figcaption>Κινητό</figcaption>
    {#if approved && failedImage===approved}
      <p role="alert">Η προεπισκόπηση της εικόνας δεν είναι διαθέσιμη.</p>
      <button type="button" class="admin-secondary" onclick={()=>failedImage=null}>Δοκίμασε ξανά</button>
    {:else if approved}<img src={approved} onerror={event=>failedImage=event.currentTarget.getAttribute('src')} alt="Προεπισκόπηση περικοπής" style:object-position={settings.phone_x+'% '+settings.phone_y+'%'}/>
    {:else}<p>Επιλέξτε εικόνα.</p>{/if}
  </figure>
  <figure><figcaption>Εκτός περιόδου</figcaption>
    {#if fallback}<img src={fallback} alt="Προεπιλεγμένη εικόνα" referrerpolicy="no-referrer"/>
    {:else}<p role="status">{unavailable?'Η εικόνα δεν είναι διαθέσιμη.':'Ανάκτηση εικόνας…'}</p>{/if}
  </figure>
</div>
<style>
  .hero-images{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}
  figure{margin:0;min-width:0} figcaption{font-weight:700;margin-bottom:6px}
  img{width:100%;aspect-ratio:4/5;object-fit:cover;object-position:center top}
</style>
