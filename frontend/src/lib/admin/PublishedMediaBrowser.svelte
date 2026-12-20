<script lang="ts">
  import PublicImage from '../public/PublicImage.svelte';
  import RecordActions from '../public/RecordActions.svelte';
  import type { PublicOrganization } from '../public/types.ts';
  import { collectPublishedMedia, collectPublishedNewsMedia, mergePublishedMedia, type PublishedMediaAsset, type MediaSource } from './published-media.ts';
  let { organization, onPick, embedded=false }: {
    organization:PublicOrganization;onPick?:(asset:PublishedMediaAsset)=>void;embedded?:boolean
  }=$props();
  const categories=[
    {value:'all',label:'Όλες'}, {value:'gallery',label:'Φωτογραφίες'},
    {value:'sponsor',label:'Χορηγοί'}, {value:'partner',label:'Συνεργάτες'},
    {value:'event',label:'Εκδηλώσεις'}, {value:'news',label:'Νέα & άρθρα'}
  ] as const;
  let assets=$state<PublishedMediaAsset[]>([]);
  let loading=$state(false);
  let newsAssets=$state<PublishedMediaAsset[]>([]),newsLoading=$state(false),newsProblem=$state(''),newsTotal=$state<number|null>(null),newsRefresh=$state(0),newsLimit=$state(100);
  let problem=$state('');
  let notice=$state('');
  let query=$state('');
  let category=$state<'all'|MediaSource>('all');
  const combined=$derived(mergePublishedMedia(category==='news'?[newsAssets]:[assets,newsAssets],organization));
  const filtered=$derived(combined.filter(asset=>
    (category==='all'||asset.source===category)&&
    (!query.trim()||(asset.label+' '+asset.source).toLocaleLowerCase('el-GR')
      .includes(query.trim().toLocaleLowerCase('el-GR')))));
  $effect(()=>{
    const owner=organization,controller=new AbortController();
    loading=true;assets=[];problem='';notice='';
    void(async()=>{
      try{
        const response=await fetch('/api/public/sections?organization_id='+owner,{
          credentials:'omit',cache:'no-store',headers:{Accept:'application/json'},
          signal:controller.signal
        });
        if(!response.ok)throw Error('Το δημοσιευμένο υλικό δεν είναι διαθέσιμο.');
        const data:unknown=await response.json();
        const found=collectPublishedMedia(data,owner);
        if(found===null)throw Error('Η συλλογή δεν επαληθεύτηκε.');
        if(!controller.signal.aborted)assets=found;
      }catch(error){
        if(!controller.signal.aborted)problem=error instanceof Error?error.message:'Αποτυχία φόρτωσης εικόνων.';
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return()=>controller.abort();
  });
  $effect(()=>{
    const owner=organization,bound=newsLimit,controller=new AbortController();void newsRefresh;
    newsLoading=true;newsAssets=[];newsProblem='';newsTotal=null;
    void(async()=>{
      try{
        const collected:PublishedMediaAsset[][]=[];let total:number|null=null;
        for(let offset=0;offset<bound;offset+=100){
          const response=await fetch('/api/public/news?organization_id='+encodeURIComponent(owner)+'&offset='+offset+'&limit=100',{
            credentials:'omit',cache:'no-store',signal:controller.signal,headers:{Accept:'application/json'}});
          if(!response.ok)throw Error('Οι εικόνες των νέων δεν είναι διαθέσιμες.');
          const raw:unknown=await response.json(),page=collectPublishedNewsMedia(raw,owner,offset,100);
          if(!page||(total!==null&&page.total!==total))throw Error('Η συλλογή των νέων άλλαξε ή δεν επαληθεύτηκε.');
          total=page.total;collected.push(page.assets);
          if(page.nextOffset===null)break;
        }
        if(!controller.signal.aborted&&organization===owner){newsAssets=mergePublishedMedia(collected,owner);newsTotal=total;}
      }catch(error){if(!controller.signal.aborted)newsProblem=error instanceof Error?error.message:'Αποτυχία φόρτωσης νέων.';}
      finally{if(!controller.signal.aborted)newsLoading=false;}
    })();
    return()=>controller.abort();
  });
  async function copyUrl(asset:PublishedMediaAsset){
    if(asset.organization_id!==organization)return;
    try{await navigator.clipboard.writeText(asset.url);notice='Η διεύθυνση εικόνας αντιγράφηκε.';}
    catch{notice='Δεν ήταν δυνατή η αντιγραφή της διεύθυνσης.';}
  }
</script>

<section class:embedded class="published-media" data-testid="published-media-library"
  aria-label="Βιβλιοθήκη δημοσιευμένων εικόνων">
  <div class="published-media-filters">
    <label>Αναζήτηση εικόνας <input type="search" placeholder="Αναζήτηση τίτλου…" bind:value={query}/></label>
    <label>Πηγή εικόνων <select bind:value={category}>
      {#each categories as item (item.value)}<option value={item.value}>{item.label}</option>{/each}
    </select></label>
  </div>
  {#if (category!=='news'&&loading)||(category==='news'&&newsLoading)}
    <p role="status">Φόρτωση εγκεκριμένων εικόνων…</p>
  {:else if (category==='news'&&newsProblem)||(category!=='news'&&problem)}
    <p role="alert" class="media-error">{category==='news'?newsProblem:problem} Δεν παρουσιάζεται ψεύτικη κενή συλλογή.</p>
    {#if category==='news'}<button type="button" onclick={()=>newsRefresh++}>Δοκιμή ξανά</button>{/if}
  {:else}
    <p class="media-count" role="status">{filtered.length} από {combined.length} ήδη δημοσιευμένες εικόνες · {organization==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</p>
    {#if (category==='all'||category==='news')&&newsLoading}<p role="status">Φόρτωση εικόνων από νέα…</p>{/if}
    {#if category==='all'&&newsProblem}<p role="alert" class="media-error">{newsProblem} <button type="button" onclick={()=>newsRefresh++}>Δοκιμή ξανά</button></p>{/if}
    {#if !filtered.length}
      <p class="media-empty">Δεν βρέθηκαν εικόνες. Στον Visual Builder μπορείτε επίσης να προσθέσετε δικό σας ασφαλές URL εικόνας.</p>
    {:else}
      <div class="published-media-grid">
        {#each filtered as asset (asset.id)}
          <article class="published-media-card" data-testid="published-media-asset" data-source={asset.source}>
            <div class="published-media-image"><PublicImage src={asset.url} alt={asset.alt}/></div>
            <div class="published-media-copy">
              <p class="media-source">{categories.find(item=>item.value===asset.source)?.label??'Δημοσιευμένο'}</p>
              <h3>{asset.label}</h3>
              <div class="published-media-actions">
                <RecordActions label={'Ενέργειες εικόνας: '+asset.label} context={[organization,asset.id,asset.url,!!onPick].join(':')}>
                  {#snippet primary()}
                    {#if onPick}<button type="button" class="media-select"
                      onclick={()=>{if(asset.organization_id===organization)onPick?.(asset);}}>Χρήση εικόνας</button>{/if}
                  {/snippet}
                  {#snippet more()}
                    <button type="button" onclick={()=>void copyUrl(asset)}>Αντιγραφή URL</button>
                  {/snippet}
                </RecordActions>
              </div>
            </div>
          </article>
        {/each}
      </div>
    {/if}
  {/if}
  {#if (category==='all'||category==='news')&&!newsLoading&&!newsProblem&&newsTotal!==null&&newsTotal>newsLimit}<div><p class="media-count">Ελέγχθηκαν τα νεότερα {newsLimit} από {newsTotal} άρθρα.</p>{#if newsLimit<500}<button type="button" onclick={()=>newsLimit=Math.min(500,newsLimit+100)}>Περισσότερα άρθρα</button>{:else}<p class="media-count">Όριο 500 άρθρων ανά συλλογή.</p>{/if}</div>{/if}
  {#if notice}<p role="status" class="media-notice">{notice}</p>{/if}
</section>
<style>
.published-media{display:grid;gap:14px;min-width:0}
.published-media-filters{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}
.published-media label{display:grid;gap:7px;font-size:12px;font-weight:750;color:var(--admin-text)}
.published-media :is(input,select){width:100%;min-width:0;border:1px solid var(--admin-line);background:var(--admin-surface);color:var(--admin-text);padding:10px 12px;border-radius:5px;font:400 13px/1.45 'Fira Sans',sans-serif}
.published-media-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(185px,100%),1fr));gap:14px}
.published-media-card{min-width:0;overflow:hidden;background:var(--admin-soft);border:1px solid var(--admin-line);border-radius:9px;display:flex;flex-direction:column}
.published-media-image{aspect-ratio:1.4;background:linear-gradient(135deg,var(--admin-elevated),var(--admin-surface));display:grid;place-items:center;overflow:hidden}
.published-media-image :global(img){width:100%;height:100%;object-fit:contain;padding:11px}
.published-media-copy{display:grid;align-content:space-between;gap:9px;padding:13px;flex:1}
.published-media-copy h3{font:750 14px/1.35 'Fira Sans',sans-serif;color:var(--admin-text);margin:0;overflow-wrap:anywhere}
.media-source{color:var(--admin-accent);font-size:11px;font-weight:800;margin:0}
.published-media-actions{display:flex;gap:8px;flex-wrap:wrap;margin-top:6px}
.published-media-actions button{font:750 12px/1.3 'Fira Sans',sans-serif;min-height:39px;border:1px solid var(--admin-border);border-radius:5px;background:var(--admin-elevated);color:var(--admin-text);padding:8px 10px;cursor:pointer}
.published-media-actions button.media-select{background:var(--admin-gold);border-color:var(--admin-accent-border);color:#171a1b}
.published-media :is(button,input,select):focus-visible{outline:3px solid var(--admin-accent-border);outline-offset:2px}
.media-error{color:var(--admin-error-ink)}.media-notice{color:var(--admin-success-ink)}.media-count,.media-empty{font-size:13px;color:var(--admin-muted);margin:0}
.embedded{border-top:1px solid var(--admin-line);padding-top:14px}
.embedded .published-media-grid{grid-template-columns:repeat(auto-fill,minmax(min(150px,100%),1fr))}
@media(max-width:640px){.published-media-filters{grid-template-columns:1fr}.published-media-grid{grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}}
@media(max-width:400px){.published-media-grid{grid-template-columns:1fr}}
</style>
