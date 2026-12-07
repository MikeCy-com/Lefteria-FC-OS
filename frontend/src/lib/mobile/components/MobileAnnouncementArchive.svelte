<script lang="ts">
  import { onMount } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import { announcementArchiveHref,announcementDetailHref,type AnnouncementArchivePage } from '../app-announcements.ts';
  import MobileIcon from './MobileIcon.svelte';

  let {controller,offset,onNavigate}:{controller:MobileAuthController;offset:number;onNavigate:(href:string)=>Promise<void>}=$props();
  let page=$state<AnnouncementArchivePage|null>(null);
  let failed=$state(false);
  let revision=0;
  const date=new Intl.DateTimeFormat('el-CY',{day:'numeric',month:'long',year:'numeric',timeZone:'Asia/Nicosia'});

  async function refresh(){
    const request=++revision;
    page=null;failed=false;
    try{
      const result=await controller.getAnnouncementArchive(offset);
      if(request===revision)page=result;
    }catch{
      if(request===revision)failed=true;
    }
  }
  onMount(()=>{
    void refresh();
    return ()=>{revision++;};
  });
</script>

<section class="app-destination archive" aria-label="Αρχείο ανακοινώσεων" data-testid="mobile-announcement-archive">
  <header>
    <h1>Ανακοινώσεις ομάδων</h1>
    <button class="refresh" type="button" aria-label="Ανανέωση ανακοινώσεων" disabled={!page&&!failed} onclick={()=>void refresh()}><MobileIcon name="refresh" size={18}/></button>
  </header>
  <button class="directory" type="button" onclick={()=>void onNavigate('/app?tab=announcements&view=groups'+(offset?'&archive_offset='+offset:''))}>Ανά ομάδα <MobileIcon name="arrow" size={14}/></button>
  {#if failed}
    <p role="alert">Δεν ήταν δυνατή η φόρτωση των ανακοινώσεων.</p>
  {:else if !page}
    <p role="status">Φόρτωση ανακοινώσεων…</p>
  {:else}
    {#if !page.announcements.length}
      <p role="status">{offset?'Δεν υπάρχουν άλλες ανακοινώσεις.':'Δεν υπάρχουν δημοσιευμένες ανακοινώσεις για τις ομάδες σου.'}</p>
    {:else}
      <ol>
        {#each page.announcements as notice (notice.id)}
          <li>
            <button type="button" class="notice" data-testid="announcement-archive-card" onclick={()=>void onNavigate(announcementDetailHref(notice,offset))}>
              <span class="origin">{notice.organization_id==='lefteria_fc'?'Σύλλογος':'Ακαδημία'} · {notice.group_name}</span>
              <strong>{notice.title}</strong><span class="excerpt">{notice.body}</span>
              <span class="foot"><time datetime={notice.published_at}>{date.format(new Date(notice.published_at))}</time><MobileIcon name="arrow" size={16}/></span>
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
  h1{font:700 21px/1.24 var(--lf-heading);margin:0}
  button{font:inherit;cursor:pointer}
  .directory,.refresh,nav button{background:transparent;color:var(--lf-text);border:1px solid var(--lf-line);border-radius:9px;min-height:44px;padding:8px 12px}
  .directory{justify-self:start;color:var(--lf-gold-light)}
  .refresh{display:grid;place-items:center;width:44px}
  .refresh:disabled{opacity:.5;cursor:default}
  ol{list-style:none;padding:0;margin:0;display:grid;gap:12px}
  .notice{width:100%;text-align:left;display:grid;gap:8px;padding:16px;background:var(--lf-elevated);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:15px;overflow-wrap:anywhere}
  .notice:hover{border-color:var(--lf-accent)}
  .origin{font-size:12px;font-weight:700;color:var(--lf-gold-light)}
  strong{font-size:17px;line-height:1.3}
  .excerpt{display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;line-clamp:3;overflow:hidden;white-space:pre-wrap;line-height:1.45;font-size:14px;color:var(--lf-muted)}
  .foot{margin-top:3px;font-size:12px;color:var(--lf-muted)}
  button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
</style>
