<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import { completeFixtureFeed } from '../public/fixture-directory';
  import {createApiClient} from '../api/client';
  import {articlePublicSlug,greekDate} from '../public/content';
  import {validMatchDate} from '../public/fixture-clock';
  import {fixtureSegment} from '../public/public-urls';
  import type {PublicFixture,PublicSectionFixture} from '../public/types';
  import type {MatchReportLink} from '../public/website-pages';

  let {current,disabled,change}:{
    current?:MatchReportLink|null;disabled:boolean;change:(value:MatchReportLink|null)=>void
  }=$props();

  const api=createApiClient({baseUrl:''});
  const owner='lefteria_fc';
  const limit=25;
  const maxOffset=20000;
  type Option={slug:string;label:string};
  let active=$state(false);
  let games=$state<Option[]>([]),stories=$state<Option[]>([]);
  let fixture=$state(''),article=$state(''),search=$state(''),category=$state('');
  let gamesBusy=$state(false),gamesError=$state(false),limited=$state(false),reloadGames=$state(0);
  let newsBusy=$state(false),newsError=$state(false),reloadNews=$state(0);
  let offset=$state(0),total=$state(0),categories=$state<string[]>([]);
  const rangeEnd=$derived(Math.min(offset+limit,total));
  const gameOptions=$derived(games.filter(row=>row.label.toLocaleLowerCase('el').includes(search.trim().toLocaleLowerCase('el'))));
  const canLink=$derived(!disabled && !gamesBusy && !newsBusy && !gamesError && !newsError &&
    gameOptions.some(row=>row.slug===fixture) && stories.some(row=>row.slug===article));
  const requestOptions=(controller:AbortController)=>({
    credentials:'omit',cache:'no-store',redirect:'error',
    signal:AbortSignal.any([controller.signal,AbortSignal.timeout(10000)])
  } as const);

  function results(rows:readonly (PublicFixture|PublicSectionFixture)[]):Option[]{
    return rows.filter(row=>row.organization_id===owner && !row.academy_group_id && row.status==='Completed' &&
      !/academy|ακαδημ/i.test(row.competition??'') && row.match_date && validMatchDate(row.match_date) &&
      row.home_team && row.away_team && fixtureSegment(row))
      .sort((a,b)=>b.match_date!.localeCompare(a.match_date!) || (b.match_time??'').localeCompare(a.match_time??''))
      .map(row=>({slug:fixtureSegment(row)!,label:greekDate(row.match_date!)+' · '+row.home_team+' – '+row.away_team}));
  }

  // The homepage projection is capped at 50 and can contain only upcoming
  // games. Use the complete published fixture list independently of news pages.
  $effect(()=>{
    if(!active)return;
    void reloadGames;
    const controller=new AbortController();
    const params={query:{organization_id:owner}};
    gamesBusy=true;gamesError=false;limited=false;
    void (async()=>{
      try{
        const {response,data}=await api.GET('/api/public/sections',{...requestOptions(controller),params:{query:{...params.query,projection:'fixtures'}}});
        if(controller.signal.aborted)return;
        if(!response.ok||data?.organization_id!==owner||!Array.isArray(data.fixtures))throw Error();
        games=results(data.fixtures);
        limited=!completeFixtureFeed(data,owner);
      }catch{
        if(controller.signal.aborted)return;
        try{
          const {response,data}=await api.GET('/api/public/site',{...requestOptions(controller),params});
          if(controller.signal.aborted)return;
          if(!response.ok||data?.organization_id!==owner||!Array.isArray(data.fixtures))throw Error();
          games=results(data.fixtures);
          limited=true;
        }catch{if(!controller.signal.aborted)gamesError=true;}
      }finally{if(!controller.signal.aborted)gamesBusy=false;}
    })();
    return ()=>controller.abort();
  });

  function selectPage(start:number){
    if(start<0||start>maxOffset||start%limit!==0)return;
    article='';
    offset=start;
  }
  $effect(()=>{
    if(!active)return;
    void reloadNews;
    const start=offset,section=category;
    const controller=new AbortController();
    newsBusy=true;newsError=false;
    void api.GET('/api/public/news',{...requestOptions(controller),
      params:{query:{organization_id:owner,offset:start,limit,summaries:true,...(section?{category:section}:{})}}})
      .then(({response,data})=>{
        if(controller.signal.aborted)return;
        const count=Number(data?.total);
        if(!response.ok || !data || !Array.isArray(data.items) || Number(data.offset)!==start ||
          Number(data.limit)!==limit || !Number.isSafeInteger(count) || count<0 ||
          data.items.length!==Math.min(limit,Math.max(0,count-start)) ||
          data.items.some(row=>row.organization_id!==owner || (section && row.category!==section)))throw Error();
        if(start>0 && start>=count){selectPage(0);return;}
        const choices=data.items.flatMap(row=>{
          const slug=articlePublicSlug(row);
          return slug && row.title?.trim() ? [{slug,label:[greekDate(row.created_at),row.title].filter(Boolean).join(' · ')}] : [];
        });
        if(new Set(choices.map(row=>row.slug)).size!==choices.length)throw Error();
        categories=(data.categories??[]).map(row=>row.name).filter(name=>name?.trim() && name.length<=200);
        stories=choices;
        total=count;
      }).catch(()=>{if(!controller.signal.aborted)newsError=true;})
      .finally(()=>{if(!controller.signal.aborted)newsBusy=false;});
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
    {#if gamesBusy}
      <p role="status">Ανάκτηση αποτελεσμάτων…</p>
    {:else if gamesError}
      <p role="alert">Δεν φορτώθηκαν οι αγώνες.</p>
      <button type="button" class="admin-secondary" onclick={()=>reloadGames++}>Δοκίμασε ξανά</button>
    {:else}
      {#if limited}
        <p role="status">Εμφανίζονται μόνο τα αποτελέσματα της αρχικής σελίδας.</p>
        <button type="button" class="admin-secondary" onclick={()=>reloadGames++}>Φόρτωση όλων των αγώνων</button>
      {/if}
      {#if !games.length}
        <p>Δεν υπάρχουν διαθέσιμα δημοσιευμένα αποτελέσματα.</p>
      {:else}
        {#if games.length>10}
          <label>Αναζήτηση αγώνα<input type="search" placeholder="Ομάδα ή ημερομηνία" maxlength="100"
            bind:value={search} oninput={()=>fixture=''}/></label>
        {/if}
        <ChoiceSearch title="Αποτέλεσμα αγώνα">
          <label>Τελικό αποτέλεσμα<select bind:value={fixture}>
            <option value="">{gameOptions.length?'Επιλογή αγώνα':'Δεν βρέθηκε αγώνας'}</option>
            {#each gameOptions as row}<option value={row.slug}>{row.label}</option>{/each}
          </select></label>
        </ChoiceSearch>
      {/if}
    {/if}
    {#if categories.length || category}
      <label>Κατηγορία άρθρου<select value={category} onchange={event=>{category=event.currentTarget.value;selectPage(0);}}>
        <option value="">Όλες οι κατηγορίες</option>
        {#each categories as name}<option value={name}>{name}</option>{/each}
      </select></label>
    {/if}
    {#if newsBusy}
      <p role="status">Ανάκτηση άρθρων…</p>
    {:else if newsError}
      <p role="alert">Δεν φορτώθηκαν τα άρθρα. Η σύνδεση του πρόχειρου παραμένει όπως ήταν.</p>
      <button type="button" class="admin-secondary" onclick={()=>reloadNews++}>Δοκίμασε ξανά</button>
    {:else}
      {#if stories.length}
        <ChoiceSearch title="Δημοσιευμένο άρθρο">
          <label>Δημοσιευμένο άρθρο<select bind:value={article}>
            <option value="">Επιλογή άρθρου</option>
            {#each stories as row}<option value={row.slug}>{row.label}</option>{/each}
          </select></label>
        </ChoiceSearch>
      {:else}<p role="status">Δεν υπάρχει διαθέσιμο άρθρο σε αυτή τη σελίδα.</p>{/if}
      {#if total>limit}
        <nav aria-label="Σελίδες άρθρων για το ρεπορτάζ">
          <button type="button" class="admin-secondary" disabled={!offset} onclick={()=>selectPage(offset-limit)}>Προηγούμενη</button>
          <span role="status">{offset+1}–{rangeEnd} από {total}</span>
          <button type="button" class="admin-secondary" disabled={rangeEnd>=total || offset+limit>maxOffset}
            onclick={()=>selectPage(offset+limit)}>Επόμενη</button>
        </nav>
        {#if rangeEnd<total && offset+limit>maxOffset}<p>Επιλέξτε κατηγορία για να περιορίσετε τα αποτελέσματα.</p>{/if}
      {/if}
    {/if}
    <button type="button" class="admin-secondary" disabled={!canLink}
      onclick={()=>{if(canLink)change({fixture_slug:fixture,article_slug:article});}}>Σύνδεση στο πρόχειρο</button>
  </fieldset>
</details>
<style>
  summary{cursor:pointer;min-height:44px;padding-block:12px}
  fieldset,label{display:grid;min-width:0;gap:8px;overflow-wrap:anywhere}
  select,input{width:100%;min-width:0;min-height:44px}
  nav{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:6px}
  button{min-height:44px}
</style>
