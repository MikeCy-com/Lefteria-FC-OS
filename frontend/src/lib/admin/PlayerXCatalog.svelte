<script lang="ts">
  import {orderRecords,type ListOrder} from './records-table.ts';
  import {createApiClient} from '../api/client.ts';
  import {asCatalog,contentKinds,contentStates,countFor,type CatalogPage,type CatalogFilter,type Selection} from './playerx-catalog.ts';
  import type {HubOrganization,HubEditorialItem} from './hub-editorial.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import PlayerXProgress from './PlayerXProgress.svelte';
  import type {PublicIconName} from '../public/icon-types';
  import AdminDashboardSummary from './AdminDashboardSummary.svelte';
  import AdminStatTile from './AdminStatTile.svelte';
  import AdminProgress from './AdminProgress.svelte';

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
  const stateIcons:Record<keyof typeof contentStates,PublicIconName>={
    ai_draft:'pencil',review_required:'eye',approved:'shield',published:'academy',rejected:'ban'
  };
  const orders:ListOrder<HubEditorialItem>[]=[
    {label:'Τίτλος Α–Ω',by:item=>item.title},
    {label:'Τύπος',by:item=>contentKinds[item.kind as keyof typeof contentKinds]},
    {label:'Ηλικία από',by:item=>item.age_min??Number.MAX_SAFE_INTEGER}
  ];
  let order=$state(-1);
  const items=$derived(overview?page?.items.slice(0,5)??[]:orderRecords(page?.items??[],orders[order]));
  const pending=$derived(query.trim()!==submitted);
  const filtered=$derived(submitted!==''||kind!=='all'||audience!=='all'||selection!=='all');
  function reset(){
    order=-1;query=submitted='';kind=audience='all';status='all';offset=0;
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
  {@const catalog=page}
  <AdminDashboardSummary title="Κατάσταση περιεχομένου">
    {#snippet progress()}
      <AdminProgress label="Δημοσιευμένο υλικό" value={catalog.published} total={catalog.total}/>
    {/snippet}
    <AdminStatTile icon="file" label="Όλο το υλικό" value={catalog.total.toLocaleString('el-CY')}
      disabled={busy} onclick={()=>onFilter('all')}/>
    {#each options as key (key)}
      <AdminStatTile icon={stateIcons[key]} label={contentStates[key]} value={countFor(catalog,key).toLocaleString('el-CY')}
        highlight={key==='review_required'&&catalog.review>0} disabled={busy} onclick={()=>onFilter(key)}/>
    {/each}
  </AdminDashboardSummary>
{/if}
<section class="catalog" aria-busy={loading} aria-label={overview?'Πρόσφατο υλικό για έλεγχο':'Βιβλιοθήκη σχολής'}>
  <header>
    <h2>{overview?'Περιμένουν έλεγχο':'Βιβλιοθήκη'}</h2>
    <div class="commands">
      {#if overview&&!page}<button type="button" onclick={()=>onFilter('all')} disabled={busy}>Όλο το υλικό <PublicIcon name="arrow" size={16}/></button>{/if}
      <button type="button" onclick={()=>revision++} disabled={busy||loading}>Ανανέωση</button>
    </div>
  </header>
  {#if !overview}
    <form onsubmit={event=>{event.preventDefault();if(busy)return;submitted=query.trim();offset=0;revision++;}}>
      <label>Τίτλος<input type="search" maxlength="100" placeholder="Αναζήτηση υλικού" bind:value={query} disabled={busy}/></label>
      <label>Τύπος<select bind:value={kind} disabled={busy} onchange={()=>offset=0}>
        <option value="all">Όλοι</option>
        {#each Object.entries(contentKinds) as [key,title]}<option value={key}>{title}</option>{/each}
      </select></label>
      <label>Κοινό<select bind:value={audience} disabled={busy} onchange={()=>offset=0}>
        <option value="all">Όλοι</option><option value="player">Αθλητές</option><option value="parent">Γονείς</option>
      </select></label>
      <label>Κατάσταση<select value={selection} disabled={busy} onchange={event=>{status=event.currentTarget.value as Selection;offset=0;}}>
        <option value="all">Όλες</option>
        {#each options as key}<option value={key}>{contentStates[key]}</option>{/each}
      </select></label>
      <label>Σειρά στη σελίδα<select bind:value={order} disabled={busy}>
        <option value={-1}>Αρχική σειρά</option>
        {#each orders as item,index}<option value={index}>{item.label}</option>{/each}
      </select></label>
      <button type="submit" class="find" disabled={busy}>Αναζήτηση</button>
      {#if filtered||query||order!==-1}<button type="button" disabled={busy} onclick={reset}>Καθαρισμός</button>{/if}
    </form>
    {#if pending}
      <div class="pending">
        <span role="status">Η νέα αναζήτηση δεν έχει εφαρμοστεί. {submitted?'Ενεργή αναζήτηση «'+submitted+'».':'Χωρίς φίλτρο τίτλου.'}</span>
        <button type="button" disabled={busy} onclick={()=>query=submitted}>Αναίρεση αλλαγής</button>
      </div>
    {/if}
  {/if}
  {#if loading}<p role="status">Φόρτωση υλικού…</p>
  {:else if issue}<p role="alert">{issue}</p>
  {:else if page}
    {#if overview&&count>5}
      <p class="limit">5 πιο πρόσφατες καταχωρίσεις από {count.toLocaleString('el-CY')}</p>
    {/if}
    {#if !page.items.length}
      <p role="status">{overview?'Δεν εκκρεμεί έλεγχος.':filtered?'Δεν βρέθηκε υλικό με αυτά τα φίλτρα.':'Δεν υπάρχει ακόμη υλικό.'}</p>
      {#if canWrite&&!filtered}<button type="button" onclick={onCreate}>Δημιουργία μαθήματος</button>{/if}
    {:else}
      <ul>
        {#each items as item (item.id)}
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
      <button type="button" disabled={busy} onclick={()=>onFilter('review_required')}>Όλα για έλεγχο ({count})</button>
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
  button,input,select{min-height:44px;color:var(--admin-text);background:var(--admin-soft);border:1px solid var(--admin-line);border-radius:var(--admin-radius);font:inherit;padding:8px 12px;max-width:100%;min-width:0}
  button{display:inline-flex;align-items:center;justify-content:center;gap:8px;font-weight:600;cursor:pointer}
  button:enabled:hover,button[aria-current]{border-color:var(--playerx-green);color:var(--playerx-green)}
  button:disabled{opacity:.55;cursor:default}
  .icon{color:var(--playerx-green)}
  .pending{display:flex;align-items:center;gap:8px 14px;flex-wrap:wrap;margin-top:12px;color:var(--playerx-green);font-size:.875rem;overflow-wrap:anywhere}
  .limit{color:var(--admin-muted);font-size:.875rem}
  .catalog{padding:clamp(14px,2vw,24px);background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius);min-width:0}
  header,.commands,footer,form{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  header{justify-content:space-between}
  h2{margin:0;font:750 1.35rem/1.2 var(--admin-display)}
  form{align-items:flex-end;margin-top:18px;gap:var(--admin-field-gap)}
  label{display:grid;gap:var(--admin-label-gap);color:var(--admin-muted);font-size:.875rem;flex:1 1 124px;min-width:0}
  label:first-child{flex-basis:180px}
  label:nth-of-type(4){flex-basis:154px}
  label:last-of-type{flex-basis:142px}
  input,select{min-width:0;width:100%;border-radius:var(--admin-inner-radius);border-color:var(--admin-border);font-size:1rem}
  .find{background:var(--admin-accent);color:var(--admin-ink)}
  button.find:enabled:hover{background:var(--admin-tint)}
  ul{padding:0;margin:16px 0 0;list-style:none}
  li{border-top:1px solid var(--admin-line)}
  .row{display:flex;text-align:left;width:100%;background:transparent;padding:14px 6px;gap:14px;border:1px solid transparent}
  .item{display:grid;gap:3px;flex:1;overflow-wrap:anywhere}
  small,.state,footer{font-weight:400;font-size:.875rem;color:var(--admin-muted)}
  .live{color:var(--playerx-green)}
  footer{margin-top:16px}footer span{margin-right:auto}
  @media(max-width:600px){
    .row{display:grid;grid-template-columns:minmax(0,1fr) auto;gap:4px;padding-block:12px}
    .state{grid-area:2/1}.icon{display:none}label:first-child{flex-basis:100%}
    header{gap:12px}.commands{gap:6px}button{padding-inline:10px}
  }
</style>
