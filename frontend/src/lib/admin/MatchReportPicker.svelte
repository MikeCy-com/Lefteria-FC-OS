<script lang="ts">
  import type {MatchReportLink} from '../public/website-pages';
  import {fixtureSegment} from '../public/public-urls';
  import {articlePublicSlug,greekDate} from '../public/content';
  import type {PublicSite,PublicNews} from '../public/types';
  let {current,disabled,change}:{current?:MatchReportLink|null;disabled:boolean;change:(value:MatchReportLink|null)=>void}=$props();
  let active=$state(false),loading=$state(false),failed=$state(false),retry=$state(0);
  let games=$state<PublicSite['fixtures']>([]),stories=$state<PublicNews['items']>([]);
  let fixture=$state(''),article=$state('');
  $effect(()=>{
    if(!active)return;
    void retry;
    const controller=new AbortController();
    const read=async(path:string)=>{
      const response=await fetch(path,{credentials:'omit',cache:'no-store',signal:controller.signal});
      if(!response.ok)throw Error();
      return response.json();
    };
    loading=true;failed=false;
    void Promise.all([read('/api/public/site?organization_id=lefteria_fc'),
      read('/api/public/news?organization_id=lefteria_fc&offset=0&limit=100&summaries=true')])
      .then(([site,news]:[PublicSite,PublicNews])=>{
        if(controller.signal.aborted)return;
        if(site.organization_id!=='lefteria_fc')throw Error();
        games=site.fixtures.filter(row=>row.organization_id==='lefteria_fc'&&!row.academy_group_id&&
          row.status==='Completed'&&fixtureSegment(row));
        stories=news.items.filter(row=>row.organization_id==='lefteria_fc'&&articlePublicSlug(row));
      }).catch(()=>{if(!controller.signal.aborted)failed=true;})
      .finally(()=>{if(!controller.signal.aborted)loading=false;});
    return ()=>controller.abort();
  });
</script>
<details ontoggle={event=>active=event.currentTarget.open}>
  <summary>Ρεπορτάζ αγώνα {current?'· Συνδεδεμένο':''}</summary>
  <fieldset disabled={disabled}>
    {#if current}
      <p>{current.fixture_slug} → {current.article_slug}</p>
      <button type="button" class="admin-secondary" onclick={()=>change(null)}>Αφαίρεση σύνδεσης</button>
    {/if}
    {#if loading}<p role="status">Ανάκτηση δημοσιευμένων αγώνων και νέων…</p>
    {:else if failed}<p role="alert">Η λίστα δεν είναι διαθέσιμη.</p><button type="button" onclick={()=>retry++}>Δοκίμασε ξανά</button>
    {:else if !games.length||!stories.length}<p>Απαιτείται δημοσιευμένο αποτέλεσμα και άρθρο του συλλόγου.</p>
    {:else}
      <label>Τελικό αποτέλεσμα<select bind:value={fixture}><option value="">Επιλογή αγώνα</option>
        {#each games as row}<option value={row.public_slug}>{greekDate(row.match_date)} · {row.home_team} – {row.away_team}</option>{/each}
      </select></label>
      <label>Δημοσιευμένο άρθρο<select bind:value={article}><option value="">Επιλογή άρθρου</option>
        {#each stories as row}<option value={row.public_slug}>{row.title}</option>{/each}
      </select></label>
      <button type="button" class="admin-secondary" disabled={!games.some(row=>row.public_slug===fixture)||!stories.some(row=>row.public_slug===article)}
        onclick={()=>change({fixture_slug:fixture,article_slug:article})}>Σύνδεση στο πρόχειρο</button>
    {/if}
  </fieldset>
</details>
