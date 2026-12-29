<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import {flushSync,onMount} from 'svelte';
  import MobileWebPushControls from './MobileWebPushControls.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {AppNotification} from '../notification-inbox.ts';
  import {ANNOUNCEMENT_AUDIENCE_LABELS} from '../app-announcements.ts';

  let {controller,onOpen,scopeKey,onUnreadChange,previous}:{
    controller:MobileAuthController;
    onOpen:(notice:AppNotification,unreadOnly:boolean,offset:number)=>Promise<void>;
    previous?:()=>{unreadOnly:boolean;offset:number}|null;
    scopeKey:string|null;
    onUnreadChange?:(scope:string|null,count:number)=>void;
  }=$props();
  let items=$state<AppNotification[]>([]);
  let unreadOnly=$state(false);
  const unreadOnPage=$derived(items.filter(item=>!item.seen));
  const visibleNotices=$derived(unreadOnly ? unreadOnPage : items);
  let nextOffset=$state<number|null>(null);
  let enabled=$state(true);
  let busy=$state(true);
  let error=$state<string|null>(null);
  let previousOffsets=$state<number[]>([]);
  let currentOffset=$state(0);
  let request=0,alive=false;

  let suspended=true,pageAway=false;
  function pageVisible(){
    return alive&&!pageAway&&document.visibilityState==='visible';
  }
  function pageAvailable(){
    return pageVisible()&&navigator.onLine;
  }
  function current(marker:number,scope:string|null){
    return pageAvailable()&&!suspended&&marker===request&&scope===scopeKey;
  }
  function clearPrivatePage(){
    request++;suspended=true;
    items=[];nextOffset=null;previousOffsets=[];currentOffset=0;
    enabled=true;busy=true;error=null;
    if(pageVisible()&&!navigator.onLine){
      busy=false;error='Είσαι εκτός σύνδεσης. Οι ειδοποιήσεις θα επαληθευτούν μόλις συνδεθείς.';
    }
  }
  function suspendPage(){
    if(alive)flushSync(clearPrivatePage);
  }
  function resumePage(){
    if(pageAvailable()&&suspended){suspended=false;void refresh();}
  }
  onMount(()=>{
    alive=true;
    function availability(){
      if(pageAvailable())resumePage();
      else suspendPage();
    }
    function focus(){
      if(!pageAvailable())return;
      if(suspended)resumePage();
      else if(!busy)void loadPage(currentOffset,[...previousOffsets]);
    }
    function pagehide(){pageAway=true;suspendPage();}
    function pageshow(){pageAway=false;availability();}
    document.addEventListener('visibilitychange',availability);
    window.addEventListener('focus',focus);
    window.addEventListener('pagehide',pagehide);
    window.addEventListener('pageshow',pageshow);
    window.addEventListener('offline',availability);
    window.addEventListener('online',availability);
    // Initial state has no private rows. Event-time suspension flushes
    // synchronously before a background or stored page can retain them.
    if(pageAvailable()){
      const position=previous?.();
      if(position){
        unreadOnly=position.unreadOnly;
        suspended=false;
        // The authorized inbox paginates in 30-row steps. Keep only offsets.
        void loadPage(position.offset,Array.from({length:position.offset/30},(_,index)=>index*30),true);
      }else resumePage();
    }else clearPrivatePage();
    return()=>{
      alive=false;request++;
      document.removeEventListener('visibilitychange',availability);
      window.removeEventListener('focus',focus);
      window.removeEventListener('pagehide',pagehide);
      window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('offline',availability);
      window.removeEventListener('online',availability);
    };
  });
  async function loadPage(offset:number,history:number[],returning=false){
    if(!pageAvailable()||suspended)return;
    const marker=++request,scope=scopeKey;
    // Each page is a fresh server-authorized view. Never append private
    // rows from earlier pages whose audience access may have changed.
    busy=true;error=null;items=[];nextOffset=null;enabled=true;
    try{
      if(!scope)throw new Error('Unverified notification scope.');
      const page=await controller.getAppNotificationInbox(offset);
      if(!current(marker,scope))return;
      if(page.next_offset!==null&&page.next_offset<=offset)
        throw new Error('Non-advancing notification page.');
      if(returning&&page.enabled&&offset>0&&!page.notifications.length){
        await loadPage(0,[]);return;
      }
      enabled=page.enabled;
      items=page.enabled?page.notifications:[];
      nextOffset=page.enabled&&page.next_offset!==null&&page.next_offset<=100000
        ?page.next_offset:null;
      previousOffsets=page.enabled?history:[];
      currentOffset=page.enabled?offset:0;
      onUnreadChange?.(scope,page.unread_count);
    }catch{
      if(current(marker,scope)){
        items=[];nextOffset=null;previousOffsets=[];currentOffset=0;
        error='Δεν ήταν δυνατή η επαλήθευση των ειδοποιήσεων. Δοκίμασε ξανά.';
        onUnreadChange?.(scope,0);
      }
    }finally{if(current(marker,scope))busy=false;}
  }
  function refresh(){return loadPage(0,[]);}
  function loadMore(){
    if(nextOffset===null||busy)return;
    return loadPage(nextOffset,[...previousOffsets,currentOffset]);
  }
  function loadPrevious(){
    if(busy||!previousOffsets.length)return;
    return loadPage(previousOffsets[previousOffsets.length-1]!,previousOffsets.slice(0,-1));
  }
</script>

<section class="notification-layout app-surface" aria-labelledby="app-notifications-title"
  data-testid="mobile-app-notification-inbox">
  <header class="header">
    <div class="inbox-title">
      <h2 id="app-notifications-title" tabindex="-1">Ομαδικές ανακοινώσεις</h2>
      {#if items.length}<ContextHint label="Πότε διαβάζεται μια ανακοίνωση" text="Οι ανακοινώσεις μένουν αδιάβαστες όσο βλέπεις τη λίστα."/>{/if}
    </div>
    <button type="button" class="outline" disabled={busy}
      onclick={()=>void refresh()}>Ανανέωση</button>
  </header>
  {#if busy&&items.length===0}<p role="status">Φόρτωση ειδοποιήσεων…</p>{/if}
  {#if !enabled}
    <p class="notice" role="status">Οι ενημερώσεις συλλόγου είναι απενεργοποιημένες στις
      προτιμήσεις του προφίλ σου. Μπορείς να διαβάζεις τις ανακοινώσεις από την
      αντίστοιχη καρτέλα.</p>
  {:else if !busy&&items.length===0&&!error}
    <p class="notice" role="status">Δεν υπάρχουν ανακοινώσεις σε αυτή τη σελίδα.</p>
  {/if}
  {#if items.length}
    <div class="page-filter" role="group" aria-label="Ανακοινώσεις σε αυτή τη σελίδα">
      <span>Σε αυτή τη σελίδα</span>
      <button type="button" aria-pressed={!unreadOnly} onclick={()=>unreadOnly=false}>Όλες ({items.length})</button>
      <button type="button" aria-pressed={unreadOnly} onclick={()=>unreadOnly=true}
        data-testid="notifications-page-unread">Αδιάβαστες ({unreadOnPage.length})</button>
    </div>
    <ol class="items">
      {#each visibleNotices as notice (notice.announcement_id)}
        <li class:unread={!notice.seen}>
          <button type="button" class="notification"
            onclick={()=>{
              if(pageAvailable()&&!suspended&&!busy&&scopeKey&&visibleNotices.includes(notice))
                void onOpen(notice,unreadOnly,currentOffset);
            }}>
            <span class="top">
              <span class="group">{notice.group_name}</span>
              {#if !notice.seen}<span class="unread-label">Μη αναγνωσμένη</span>
              {:else}<span class="seen-label">Διαβάστηκε</span>{/if}
            </span>
            <strong>{notice.title}</strong>
            <span class="notice-audience">{ANNOUNCEMENT_AUDIENCE_LABELS[notice.audience]}</span>
            <time datetime={notice.published_at}>
              {new Date(notice.published_at).toLocaleString('el-CY',
                {dateStyle:'medium',timeStyle:'short'})}
            </time>
            <span class="open-link">Προβολή ανακοίνωσης</span>
          </button>
        </li>
      {:else}
        <li class="notice"><span role="status">Δεν υπάρχουν αδιάβαστες ανακοινώσεις σε αυτή τη σελίδα.</span></li>
      {/each}
    </ol>
  {/if}
  {#if enabled&&!error&&!busy&&(previousOffsets.length||nextOffset!==null)}
    <nav class="pagination" aria-label="Σελίδες ειδοποιήσεων">
      <button type="button" class="outline" disabled={!previousOffsets.length}
        onclick={()=>void loadPrevious()}>Προηγούμενη</button>
      <span aria-live="polite">Σελίδα {previousOffsets.length+1}</span>
      <button type="button" class="outline" disabled={nextOffset===null}
        onclick={()=>void loadMore()}>Επόμενη</button>
    </nav>
  {/if}
  {#if error}
    <div class="error" role="alert">{error}
      <button type="button" class="outline retry" onclick={()=>void refresh()}>Δοκίμασε ξανά</button>
    </div>
  {/if}
  <MobileWebPushControls {controller}/>
</section>
<style>
  .notice-audience{font-size:11px;color:var(--lf-accent);line-height:1.5}
  .notification-layout{color:var(--lf-text);font-family:var(--lf-body);font-size:15px}
  .header{display:flex;justify-content:space-between;align-items:start;gap:8px 12px;flex-wrap:wrap}
  .header h2{font-size:var(--lf-workspace-section);line-height:1.2;margin:0;font-family:var(--lf-heading)}
  .header{align-items:center}
  .inbox-title{display:flex;align-items:center;gap:4px;min-width:0}
  .notice{font-size:14px;color:var(--lf-muted);line-height:1.55;margin:12px 0}
  .page-filter{display:flex;align-items:center;gap:6px;flex-wrap:wrap;margin-bottom:12px}
  .page-filter span{flex-basis:100%;font-size:13px;color:var(--lf-muted)}
  .page-filter button{flex:1 0 auto;padding:6px 10px;min-height:44px;background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);font:600 15px var(--lf-heading);cursor:pointer}
  .page-filter button[aria-pressed=true]{color:var(--lf-on-accent);background:var(--lf-accent);border-color:var(--lf-accent)}
  .outline{min-height:44px;border:1px solid var(--lf-brand-edge);
    background:transparent;color:var(--lf-gold-light);padding:8px 12px;border-radius:9px}
  .items{list-style:none;margin:0;padding:0;display:grid;gap:10px}
  .items li{min-width:0;overflow-wrap:anywhere;border-inline-start:3px solid var(--lf-line);background:var(--lf-bg)}
  .items li.unread{border-color:var(--lf-gold);background:var(--lf-elevated)}
  .items li.notice{padding:12px;margin:0}
  .notification{display:grid;text-align:left;gap:8px;width:100%;padding:14px;
    background:none;color:var(--lf-text);border:0;cursor:pointer;min-height:95px}
  .top{display:flex;gap:8px;justify-content:space-between;align-items:center;flex-wrap:wrap}
  .group{color:var(--lf-text);font-size:14px;font-weight:700}
  .unread-label,.seen-label{font-size:13px;color:var(--lf-gold)}
  .seen-label{color:var(--lf-muted)}
  strong{font-family:var(--lf-heading);font-size:19px}
  time{font-size:13px;color:var(--lf-muted)}
  .open-link{font-size:14px;color:var(--lf-gold-light);text-decoration:underline;text-underline-offset:3px}
  .notification:hover .open-link{color:var(--lf-text)}
  .notification-layout :global(.push-controls){margin-bottom:0;border-radius:var(--lf-radius);font-size:14px}
  .notification-layout :global(.push-controls p){font-size:14px}
  .pagination{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:8px;margin-top:16px}
  .pagination span{font-size:12px;color:var(--lf-muted)}
  .retry{display:block;margin-top:10px}
  .error{padding:12px;border:1px solid #7b3e35;background:#2a1b1a;
    color:#ffcdbe;border-radius:8px;font-size:12px}
  button:disabled{opacity:.5;cursor:default}
  button:focus-visible{outline:2px solid var(--lf-gold);outline-offset:2px}
</style>
