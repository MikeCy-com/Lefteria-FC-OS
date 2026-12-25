<script lang="ts">
  import {flushSync,onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {ActivityFilter,NotificationActivity} from '../notification-activity.ts';
  let {controller,privateAllowed,scopeKey,onOpen,onRefresh}:{controller:MobileAuthController;
    privateAllowed:boolean;scopeKey:string|null;onOpen:(item:NotificationActivity)=>Promise<void>;onRefresh:()=>void}=$props();
  const filters:{id:ActivityFilter;label:string}[]=[
    {id:'all',label:'Όλα'},{id:'announcement',label:'Ανακοινώσεις'},
    {id:'group_message',label:'Ομάδες'},{id:'private_message',label:'Ιδιωτικά'}];
  let filter=$state<ActivityFilter>('all'),items=$state<NotificationActivity[]>([]);
  let offset=$state(0),next=$state<number|null>(null),busy=$state(true),available=$state(false),error=$state<string|null>(null);
  let alive=false,request=0;
  let suspended=true,pageAway=false;
  function pageVisible(){
    return alive&&!pageAway&&document.visibilityState==='visible';
  }
  function pageAvailable(){
    return pageVisible()&&navigator.onLine&&!!scopeKey;
  }
  function current(marker:number,scope:string|null,allowed:boolean){
    return pageAvailable()&&!suspended&&marker===request&&scope===scopeKey&&allowed===privateAllowed;
  }
  function clearPrivatePage(){
    request++;suspended=true;available=false;
    items=[];next=null;offset=0;busy=true;error=null;
    if(pageVisible()&&!navigator.onLine){
      busy=false;error='Είσαι εκτός σύνδεσης. Οι ενημερώσεις θα επαληθευτούν μόλις συνδεθείς.';
    }else if(pageVisible()&&!scopeKey){
      busy=false;error='Η πρόσβαση στις ενημερώσεις δεν έχει επιβεβαιωθεί.';
    }
  }
  function suspendPage(){if(alive)flushSync(clearPrivatePage);}
  function resumePage(){
    if(pageAvailable()&&suspended){
      suspended=false;available=true;
      void load(filter==='private_message'&&!privateAllowed?'all':filter,0);
    }
  }
  async function load(kind:ActivityFilter,page:number){
    if(!pageAvailable()||suspended||kind==='private_message'&&!privateAllowed)return;
    const marker=++request,scope=scopeKey,allowed=privateAllowed;
    filter=kind;offset=page;items=[];next=null;busy=true;error=null;
    try{
      const result=await controller.getNotificationActivity(kind,page);
      if(!current(marker,scope,allowed))return;
      items=result.items;next=result.next_offset;
      onRefresh();
    }catch{
      if(current(marker,scope,allowed)){
        items=[];next=null;offset=0;error='Δεν ήταν δυνατή η επαλήθευση των ενημερώσεων.';
        onRefresh();
      }
    }finally{if(current(marker,scope,allowed))busy=false;}
  }
  function open(item:NotificationActivity){
    if(!pageAvailable()||suspended||busy||item.kind==='private_message'&&!privateAllowed||
      !items.some(row=>row.kind===item.kind&&row.entity_id===item.entity_id))return;
    void onOpen(item);
  }
  onMount(()=>{
    alive=true;
    function availability(){if(pageAvailable())resumePage();else suspendPage();}
    function focus(){
      if(!pageAvailable())return;
      if(suspended)resumePage();
      else if(!busy)void load(filter,offset);
    }
    function pagehide(){pageAway=true;suspendPage();}
    function pageshow(){pageAway=false;availability();}
    document.addEventListener('visibilitychange',availability);
    window.addEventListener('focus',focus);
    window.addEventListener('pagehide',pagehide);
    window.addEventListener('pageshow',pageshow);
    window.addEventListener('offline',availability);
    window.addEventListener('online',availability);
    if(pageAvailable())resumePage();else clearPrivatePage();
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
  function label(item:NotificationActivity){
    return item.kind==='announcement'?'Ανακοίνωση':item.kind==='group_message'?'Ομαδικό μήνυμα':'Ιδιωτικό μήνυμα';
  }
</script>
<section class="activity app-surface" aria-labelledby="activity-title" data-testid="mobile-notification-activity">
  <header><h2 id="activity-title">Μη αναγνωσμένες ενημερώσεις</h2>
    <button type="button" disabled={busy||!available} onclick={()=>void load(filter,0)}>Ανανέωση</button>
  </header>
  <div class="filters" role="group" aria-label="Φίλτρο ενημερώσεων">
    {#each filters.filter(f=>privateAllowed||f.id!=='private_message') as f (f.id)}
      <button type="button" class:active={filter===f.id} aria-pressed={filter===f.id}
        disabled={!available} onclick={()=>void load(f.id,0)}>{f.label}</button>
    {/each}
  </div>
  <p class="hint">Οι ενημερώσεις ανοίγουν την αντίστοιχη ανακοίνωση ή συνομιλία. Η λίστα δεν καταγράφει ανάγνωση.</p>
  {#if busy}<p role="status">Έλεγχος ενημερώσεων…</p>
  {:else if error}<p role="alert">{error}</p>
  {:else if !items.length}<p role="status">Δεν υπάρχουν μη αναγνωσμένες ενημερώσεις σε αυτή τη σελίδα.</p>
  {:else}
    <ol>{#each items as item (item.kind+':'+item.entity_id)}
      <li><button type="button" class="entry" onclick={()=>open(item)}>
        <span class="category">{label(item)}</span>
        <strong>{item.title??(item.kind==='private_message'?'Νέο ιδιωτικό μήνυμα':'Νέο μήνυμα ομάδας')}</strong>
        {#if item.group_name}<span>{item.group_name}</span>{/if}
        <time datetime={item.occurred_at}>{new Date(item.occurred_at).toLocaleString('el-CY',{dateStyle:'medium',timeStyle:'short'})}</time>
        <span class="category">Άνοιγμα ›</span>
      </button></li>
    {/each}</ol>
  {/if}
  {#if !busy&&!error&&(offset>0||next!==null)}
    <nav aria-label="Σελίδες ενημερώσεων">
      <button type="button" disabled={offset===0} onclick={()=>void load(filter,Math.max(0,offset-30))}>Προηγούμενη</button>
      <span>Σελίδα {Math.floor(offset/30)+1}</span>
      <button type="button" disabled={next===null} onclick={()=>{if(next!==null)void load(filter,next);}}>Επόμενη</button>
    </nav>
  {/if}
</section>
<style>
  .activity{color:var(--lf-text);font-family:var(--lf-body)}
  header,nav{display:flex;justify-content:space-between;align-items:center;gap:8px;flex-wrap:wrap}
  h2{font-family:var(--lf-heading);font-size:25px;margin:0}p{font-size:14px;line-height:1.5}
  .filters{display:flex;flex-wrap:wrap;gap:6px;margin-top:12px}
  button{min-height:44px;padding:8px 10px;border:1px solid var(--lf-brand-edge);background:var(--lf-elevated);color:var(--lf-gold-light);border-radius:9px;cursor:pointer}
  button.active{background:var(--lf-gold);color:var(--lf-surface)}button:disabled{opacity:.5;cursor:default}
  button:focus-visible{outline:2px solid var(--lf-gold);outline-offset:2px}
  ol{list-style:none;margin:12px 0;padding:0;display:grid;gap:8px}
  .entry{display:grid;gap:5px;width:100%;text-align:left;border-color:var(--lf-line);color:var(--lf-text)}
  .category{color:var(--lf-gold-light);font-size:12px}time,.hint{color:var(--lf-muted);font-size:12px}
</style>
