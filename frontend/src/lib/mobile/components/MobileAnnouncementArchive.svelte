<script lang="ts">
  const searchId = $props.id();
  import { onMount } from 'svelte';
  import { watchActiveView } from '../../active-view';
  import type { MobileAuthController } from '../controller.ts';
  import { announcementArchiveHref,announcementDetailHref,type AnnouncementArchivePage } from '../app-announcements.ts';
  import MobileIcon from './MobileIcon.svelte';

  let {controller,offset,onNavigate}:{controller:MobileAuthController;offset:number;onNavigate:(href:string)=>Promise<void>}=$props();
  let page=$state<AnnouncementArchivePage|null>(null);
  let failed=$state(false);
  let search=$state('');
  let field=$state<HTMLInputElement>();
  const teams=$derived([...new Map<string,string>(page?.announcements.map(item=>[
    item.organization_id+'/'+item.group_id,item.group_name+' · '+(item.organization_id==='lefteria_fc'?'Σύλλογος':'Ακαδημία')
  ] as const)).entries()]);
  let team=$state('');
  const normalize=(text:string)=>text.trim().normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR').replace(/ς/g,'σ');
  const query=$derived(normalize(search));
  const matches=$derived((page?.announcements??[]).filter(notice=>
    (!team||team===notice.organization_id+'/'+notice.group_id)&&(!query||
    [notice.group_name,notice.title,notice.body].some(text=>normalize(text).includes(query)))));
  let revision=0;
  const date=new Intl.DateTimeFormat('el-CY',{day:'numeric',month:'long',year:'numeric',timeZone:'Asia/Nicosia'});

  let pending=false;
  function clear(){
    revision++;pending=false;
    page=null;failed=false;team='';search='';
  }
  async function refresh(signal?:AbortSignal){
    if(signal && pending)return;
    if(document.visibilityState!=='visible'){clear();return;}
    const request=++revision,source=controller,requestedOffset=offset;
    const live=()=>request===revision && source===controller && offset===requestedOffset &&
      !signal?.aborted && document.visibilityState==='visible';
    pending=true;
    if(!signal){page=null;team='';}
    failed=false;
    try{
      const result=await source.getAnnouncementArchive(requestedOffset);
      if(!live())return;
      page=result;
      if(team && !result.announcements.some(item=>item.organization_id+'/'+item.group_id===team))team='';
    }catch{
      if(live()){page=null;failed=true;search='';team='';}
    }finally{if(request===revision)pending=false;}
  }
  onMount(()=>{
    void refresh();
    // Refresh the archive only. Opening a notice and marking it read are
    // separate user actions in the detail view.
    const stop=watchActiveView(refresh);
    function hidden(){if(document.hidden)clear();}
    document.addEventListener('visibilitychange',hidden);
    window.addEventListener('pagehide',clear);
    return ()=>{
      revision++;stop();
      document.removeEventListener('visibilitychange',hidden);
      window.removeEventListener('pagehide',clear);
    };
  });
</script>

<section class="app-destination archive" aria-label="Αρχείο ανακοινώσεων" data-testid="mobile-announcement-archive">
  <header class="app-workspace-heading">
    <h1>Ανακοινώσεις ομάδων</h1>
    <button class="refresh" type="button" aria-label="Ανανέωση ανακοινώσεων" disabled={!page&&!failed} onclick={()=>void refresh()}><MobileIcon name="refresh" size={18}/></button>
  </header>
  <div class="toolbar">
    <button class="directory" type="button" onclick={()=>void onNavigate('/app?tab=announcements&view=groups'+(offset?'&archive_offset='+offset:''))}>Τμήματα <MobileIcon name="arrow" size={16}/></button>
    {#if page?.announcements.length}
      <div class="filter-field">
        <label for={searchId}>Αναζήτηση στη σελίδα</label>
      <div class="search app-search-frame">
        <MobileIcon name="search" size={18}/>
        <input id={searchId} bind:this={field} bind:value={search} type="search" autocomplete="off" placeholder="Τίτλος ή κείμενο"
          aria-label="Αναζήτηση στην τρέχουσα σελίδα ανακοινώσεων"/>
        {#if search}
          <button type="button" class="clear" aria-label="Εκκαθάριση αναζήτησης" onclick={()=>{search='';field?.focus();}}><MobileIcon name="close" size={18}/></button>
        {/if}
      </div>
      </div>
      {#if teams.length>1}
        <label class="filter-field">Ομάδα
        <select bind:value={team} aria-label="Ομάδες σε αυτή τη σελίδα">
          <option value="">Όλες οι ομάδες της σελίδας</option>
          {#each teams as [key,label] (key)}<option value={key}>{label}</option>{/each}
        </select>
        </label>
      {/if}
      <span class="results" role="status">Σελίδα {offset/20+1} · {matches.length} από {page.announcements.length}</span>
    {/if}
  </div>
  {#if failed}
    <p role="alert">Δεν ήταν δυνατή η φόρτωση των ανακοινώσεων.</p>
  {:else if !page}
    <p role="status">Φόρτωση ανακοινώσεων…</p>
  {:else}
    {#if !page.announcements.length}
      <p role="status">{offset?'Δεν υπάρχουν άλλες ανακοινώσεις.':'Δεν υπάρχουν δημοσιευμένες ανακοινώσεις για τις ομάδες σου.'}</p>
    {:else if !matches.length}
      <p>Δεν βρέθηκε ανακοίνωση σε αυτή τη σελίδα.</p>
      <button class="directory" type="button" onclick={()=>{team='';search='';field?.focus();}}>Επαναφορά φίλτρων</button>
    {:else}
      <ol>
        {#each matches as notice (notice.id)}
          <li>
            <button type="button" class="notice" data-testid="announcement-archive-card" onclick={()=>void onNavigate(announcementDetailHref(notice,offset))}>
              <span class="origin">{notice.organization_id==='lefteria_fc'?'Σύλλογος':'Ακαδημία'} · {notice.group_name}</span>
              <strong>{notice.title}</strong><span class="excerpt">{notice.body}</span>
              <span class="foot"><time datetime={notice.published_at}>{date.format(new Date(notice.published_at))}</time><span>Προβολή <MobileIcon name="arrow" size={16}/></span></span>
            </button>
          </li>
        {/each}
      </ol>
    {/if}
    {#if offset||page.next_offset!==null}
      <nav aria-label="Σελίδες αρχείου ανακοινώσεων">
        {#if offset}<button type="button" onclick={()=>void onNavigate(announcementArchiveHref(Math.max(0,offset-20)))}>Προηγούμενη</button>{/if}
        {#if page.next_offset!==null}<button type="button" onclick={()=>{if(page?.next_offset!=null)void onNavigate(announcementArchiveHref(page.next_offset));}}>Επόμενη</button>{/if}
      </nav>
    {/if}
  {/if}
</section>

<style>
  .archive{display:grid;align-content:start;gap:12px;color:var(--lf-text);min-width:0}
  header,.foot,nav,.directory{display:flex;align-items:center;justify-content:space-between;gap:8px}
  .archive .app-workspace-heading{grid-template-columns:minmax(0,1fr) auto;align-items:center}
  .toolbar,.search,.foot span{display:flex;gap:8px;align-items:center}
  .toolbar,nav{flex-wrap:wrap}
  .filter-field{display:grid;gap:6px;min-width:0;flex:1 1 230px;font-weight:650}
  .toolbar{align-items:flex-end}
  .search{color:var(--lf-muted);padding-inline-end:0}

  .search input,.clear{background:none;border:0;color:var(--lf-text);font-size:16px;min-height:44px}
  .search input{flex:1;min-width:0;padding:0 6px}
  .search input::-webkit-search-cancel-button{display:none}
  .clear{flex:none;width:44px;display:grid;place-items:center}
  .results{color:var(--lf-muted);font-size:14px;font-variant-numeric:tabular-nums}
  button{font:inherit;cursor:pointer}
  .directory,.refresh,nav button{background:var(--lf-elevated);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:2px;min-height:46px;padding:8px 12px}
  @media(max-width:639px){.filter-field{order:1;flex-basis:100%}.toolbar{justify-content:space-between}}
  .directory{display:flex;align-items:center;gap:8px;justify-self:start;background:var(--lf-accent);color:var(--lf-on-accent);font:700 16px/1.2 var(--lf-heading)}
  select{min-width:0;max-width:min(100%,290px);min-height:46px;padding:8px;background:var(--lf-surface);border:1px solid var(--lf-line);color:var(--lf-text);font-size:16px;text-overflow:ellipsis}
  select:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  @media(max-width:639px){select{order:2;max-width:100%;width:100%}}
  .refresh{display:grid;place-items:center;width:44px}
  .refresh:disabled{opacity:.5;cursor:default}
  ol{list-style:none;padding:0;margin:0;display:grid;gap:12px}
  @media(min-width:740px){ol{grid-template-columns:repeat(2,minmax(0,1fr))}}
  .notice{width:100%;height:100%;text-align:left;display:grid;grid-template-rows:auto auto 1fr auto;gap:8px;padding:clamp(14px,2vw,24px);background:var(--lf-surface);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:2px;overflow-wrap:anywhere}
  .notice:hover{border-color:var(--lf-accent)}
  .origin,.foot span{font-size:14px;font-weight:700;color:var(--lf-gold-light)}
  .origin::before{content:'';display:inline-block;width:var(--lf-title-mark);height:.95em;margin-inline-end:8px;vertical-align:middle;background:var(--lf-accent)}
  strong{font:700 clamp(20px,2vw,25px)/1.2 var(--lf-heading)}
  .excerpt{display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;line-clamp:3;overflow:hidden;white-space:pre-wrap;line-height:1.45;font-size:15px;color:var(--lf-muted)}
  .foot{margin-top:3px;padding-top:10px;border-top:1px solid var(--lf-line);font-size:13px;color:var(--lf-muted);flex-wrap:wrap}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
</style>
