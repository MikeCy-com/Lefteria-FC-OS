<script lang="ts">
  import type { PublicOrganization,PublicSite } from '../public/types';
  import type {WebsitePageContent} from '../public/website-pages';
  import {managedWebsiteMediaUrl} from './website-media-upload';
  import {publicImages} from '../public/images';
  import {firstTeamHeroBanner} from '../public/first-team-hero';
  let {owner,settings,image}:{owner:PublicOrganization;settings:NonNullable<WebsitePageContent['hero_window']>;image:string|null}=$props();
  let published=$state<PublicSite|null>(null);
  let unavailable=$state(false);
  $effect(()=>{
    const organization=owner;
    const controller=new AbortController();
    unavailable=false;
    published=null;
    void fetch('/api/public/site?organization_id='+organization,{credentials:'omit',cache:'no-store',signal:controller.signal})
      .then(async response=>{
        const site:PublicSite=response.ok?await response.json():null;
        if(!site||site.organization_id!==organization||!Array.isArray(site.teams)||!Array.isArray(site.academy_groups))throw Error();
        if(!controller.signal.aborted)published=site;
      }).catch(()=>{if(!controller.signal.aborted)unavailable=true;});
    return ()=>controller.abort();
  });
  const fallback=$derived(published?.organization_id!==owner?null:owner==='lefteria_fc_academy'
    ? published.academy_groups.find(group=>group.organization_id===owner&&group.banner_url)?.banner_url||publicImages.hero
    : firstTeamHeroBanner(published.teams)||published.club?.stadium_image_url||publicImages.pitch);
  const approved=$derived(managedWebsiteMediaUrl(image));
</script>
<div class="hero-images">
  <figure><figcaption>Κινητό</figcaption>
    {#if approved}<img src={approved} alt="Προεπισκόπηση περικοπής" style:object-position={settings.phone_x+'% '+settings.phone_y+'%'}/>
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
