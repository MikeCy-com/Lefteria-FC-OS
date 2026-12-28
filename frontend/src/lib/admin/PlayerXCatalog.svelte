<script lang="ts">
  import {createApiClient} from '../api/client.ts';
  import {asCatalog,contentKinds,contentStates,countFor,type CatalogPage,type CatalogFilter,type Selection} from './playerx-catalog.ts';
  import type {HubOrganization,HubEditorialItem} from './hub-editorial.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import PlayerXProgress from './PlayerXProgress.svelte';

  let {organization,overview=false,initial='all',busy,canWrite,selected,onOpen,onFilter,onExpired,onRevoked,onCreate}:{
    organization:HubOrganization;overview?:boolean;initial?:Selection;busy:boolean;canWrite:boolean;
    selected?:string;onOpen:(item:HubEditorialItem,source:HTMLButtonElement)=>void;onFilter:(state:Selection)=>void;
    onExpired:()=>void;onRevoked:()=>void;onCreate:()=>void;
  }=$props();

  let query=$state(''),submitted=$state(''),kind=$state('all'),audience=$state('all');
  let status=$state<Selection|null>(null),offset=$state(0),revision=$state(0);
  let page=$state.raw<CatalogPage|null>(null);
  let issue=$state(''),loading=$state(true);
  const selection=$derived(overview?'review_required':status??initial);
  const count=$derived(page?countFor(page,selection):0);
  const options=Object.keys(contentStates) as (keyof typeof contentStates)[];
  const filtered=$derived(submitted!==''||kind!=='all'||audience!=='all'||selection!=='all');
  function reset(){
    query=submitted='';kind=audience='all';status='all';offset=0;
  }
  $effect(()=>{
    const filter:CatalogFilter={organization_id:organization,q:submitted,kind,audience,status:selection,offset};
    void revision;
    const controller=new AbortController();
    loading=true;page=null;issue='';
    void (async()=>{
      try{
        const api=createApiClient({baseUrl:location.origin});
        const {response,data}=await api.POST('/api/admin/playerx/catalog/search',{
          body:filter,credentials:'same-origin',redirect:'error',headers:{'X-Lefteria-Admin':'1'},
          signal:AbortSignal.any([controller.signal,AbortSignal.timeout(15000)])
        });
        if(controller.signal.aborted)return;
        if(response.status===401){onExpired();return;}
        if(response.status===403){issue='Δεν έχετε πλέον πρόσβαση στη βιβλιοθήκη.';onRevoked();return;}
        const next=response.ok?asCatalog(data,filter):null;
        if(!next)throw Error();
        page=next;
      }catch{if(!controller.signal.aborted)issue='Δεν φορτώθηκε το υλικό της σχολής.';}
      finally{if(!controller.signal.aborted)loading=false;}
    })();
    return ()=>controller.abort();
  });
</script>

{#if overview&&organization==='lefteria_fc_academy'}
  <PlayerXProgress {onExpired}/>
{/if}
{#if overview&&page}
  <section class="summary" aria-label="Κατάσταση περιεχομένου">
    {#each options as key}
      <button type="button" class:pending={key==='review_required'&&page.review>0} disabled={busy} onclick={()=>onFilter(key)}>
        <span>{contentStates[key]}</span><strong>{countFor(page,key).toLocaleString('el-CY')}</strong>
      </button>
    {/each}
  </section>
{/if}
<section class="catalog" aria-busy={loading} aria-label={overview?'Πρόσφατο υλικό για έλεγχο':'Βιβλιοθήκη σχολής'}>
  <header>
    <h2>{overview?'Περιμένουν έλεγχο':'Βιβλιοθήκη'}</h2>
    <div class="commands">
      {#if overview}<button type="button" onclick={()=>onFilter('all')} disabled={busy}>Όλο το υλικό <PublicIcon name="arrow" size={16}/></button>{/if}
      <button type="button" onclick={()=>revision++} disabled={busy||loading}>Ανανέωση</button>
    </div>
  </header>
  {#if !overview}
    <form onsubmit={event=>{event.preventDefault();submitted=query.trim();offset=0;revision++;}}>
      <label>Τίτλος<input type="search" maxlength="100" placeholder="Αναζήτηση υλικού" bind:value={query}/></label>
      <label>Τύπος<select bind:value={kind} onchange={()=>offset=0}>
        <option value="all">Όλοι οι τύποι</option>
        {#each Object.entries(contentKinds) as [key,title]}<option value={key}>{title}</option>{/each}
      </select></label>
      <label>Κοινό<select bind:value={audience} onchange={()=>offset=0}>
        <option value="all">Όλοι</option><option value="player">Αθλητές</option><option value="parent">Γονείς</option>
      </select></label>
      <label>Κατάσταση<select value={selection} onchange={event=>{status=event.currentTarget.value as Selection;offset=0;}}>
        <option value="all">Όλες</option>
        {#each options as key}<option value={key}>{contentStates[key]}</option>{/each}
      </select></label>
      <button type="submit" class="find" disabled={busy}>Αναζήτηση</button>
      {#if filtered||query}<button type="button" onclick={reset}>Καθαρισμός</button>{/if}
    </form>
  {/if}
  {#if loading}<p role="status">Φόρτωση υλικού…</p>
  {:else if issue}<p role="alert">{issue}</p>
  {:else if page}
    {#if !page.items.length}
      <p role="status">{overview?'Δεν εκκρεμεί έλεγχος.':filtered?'Δεν βρέθηκε υλικό με αυτά τα φίλτρα.':'Δεν υπάρχει ακόμη υλικό.'}</p>
      {#if canWrite&&!filtered}<button type="button" onclick={onCreate}>Δημιουργία μαθήματος</button>{/if}
    {:else}
      <ul>
        {#each page.items.slice(0,overview?5:20) as item (item.id)}
          <li><button type="button" class="row" aria-current={selected===item.id?'true':undefined}
            disabled={busy} onclick={event=>onOpen(item,event.currentTarget)}>
            <span class="icon"><PublicIcon name={item.kind==='video'?'play':item.kind==='course'?'academy':'file'} size={21}/></span>
            <span class="item"><strong>{item.title}</strong>
              <small>{contentKinds[item.kind as keyof typeof contentKinds]} · {item.audience_player&&item.audience_parent?'Αθλητές και γονείς':item.audience_player?'Αθλητές':'Γονείς'}{item.age_min!==null?' · '+item.age_min+'–'+item.age_max+' ετών':''}</small>
            </span>
            {#if !overview}<span class="state" class:live={item.status==='published'}>{contentStates[item.status]}</span>{/if}
            <PublicIcon name="chevron" size={16}/>
          </button></li>
        {/each}
      </ul>
    {/if}
    {#if overview&&count>5}
      <button type="button" onclick={()=>onFilter('review_required')}>Όλα για έλεγχο ({count})</button>
    {:else if !overview&&count+offset>0}
      <footer>
        <span role="status">{page.items.length?offset+1+'–'+(offset+page.items.length)+' από '+count:'Τέλος λίστας'}</span>
        <button type="button" disabled={busy||!offset} onclick={()=>offset=Math.max(0,offset-20)}>Προηγούμενα</button>
        <button type="button" disabled={busy||offset+20>=count} onclick={()=>offset+=20}>Επόμενα</button>
      </footer>
    {/if}
  {/if}
</section>
<style>
  .summary{display:grid;grid-template-columns:repeat(5,minmax(0,1fr));gap:10px;margin-bottom:24px}
  button,input,select{min-height:44px;color:var(--admin-text);background:var(--admin-soft);border:1px solid var(--admin-line);border-radius:var(--admin-radius);font:inherit;padding:8px 12px;max-width:100%;min-width:0}
  button{display:inline-flex;align-items:center;justify-content:center;gap:8px;font-weight:600;cursor:pointer}
  button:enabled:hover,button[aria-current]{border-color:var(--playerx-green);color:var(--playerx-green)}
  button:disabled{opacity:.55;cursor:default}
  .summary button{display:grid;align-content:space-between;justify-content:stretch;justify-items:start;text-align:start;padding:16px;background:var(--admin-surface);overflow-wrap:anywhere;font-weight:500;color:var(--admin-muted)}
  .summary strong{font:800 1.65rem/1 var(--admin-display);color:var(--admin-text)}
  button.pending{background:var(--admin-tint);border-color:var(--playerx-edge)}
  .pending strong,.live,.icon{color:var(--playerx-green)}
  .catalog{padding:clamp(14px,2vw,24px);background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius);min-width:0}
  header,.commands,footer,form{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  header{justify-content:space-between}
  h2{margin:0;font:750 1.35rem/1.2 var(--admin-display)}
  form{align-items:flex-end;margin-top:18px}
  label{display:grid;gap:5px;color:var(--admin-muted);font-size:.875rem;flex:1 1 124px;min-width:0}
  label:first-child{flex-basis:190px}
  input,select{width:100%;border-color:var(--admin-border);font-size:1rem}
  .find{background:var(--admin-accent);color:var(--admin-ink)}
  button.find:enabled:hover{background:var(--admin-tint)}
  ul{padding:0;margin:16px 0 0;list-style:none}
  li{border-top:1px solid var(--admin-line)}
  .row{display:flex;text-align:left;width:100%;background:transparent;padding:14px 6px;gap:14px;border:1px solid transparent}
  .item{display:grid;gap:3px;flex:1;overflow-wrap:anywhere}
  small,.state,footer{font-weight:400;font-size:.875rem;color:var(--admin-muted)}
  .live{color:var(--playerx-green)}
  footer{margin-top:16px}footer span{margin-right:auto}
  @media(max-width:980px){.summary{grid-template-columns:repeat(3,minmax(0,1fr))}}
  @media(max-width:600px){
    .summary{grid-template-columns:repeat(2,minmax(0,1fr));gap:6px;margin-bottom:16px}
    .summary button{padding:12px;display:flex;justify-content:space-between;font-size:.875rem}
    .summary button:last-child{grid-column:span 2}
    .row{display:grid;grid-template-columns:minmax(0,1fr) auto;gap:4px;padding-block:12px}
    .state{grid-area:2/1}.icon{display:none}label:first-child{flex-basis:100%}
    header{gap:12px}.commands{gap:6px}button{padding-inline:10px}
  }
</style>
