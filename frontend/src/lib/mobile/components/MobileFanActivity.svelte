<script lang="ts">
  import {getContext,onMount} from 'svelte';
  import {FOOTVERS_CONTEXT, socialHref, type FootVersClient} from '../footvers/client';
  import FootVersAlerts from '../footvers/FootVersAlerts.svelte';
  import {activityFilters,activityKey,type ActivityFilter,type ActivityItem} from '../fan-discovery.ts';
  import type {MobileAuthController} from '../controller.ts';
  import MobileFanSocialComments from './MobileFanSocialComments.svelte';
  import MobileIcon from './MobileIcon.svelte';
  let {controller}:{controller:MobileAuthController}=$props();
  const footVers=getContext<FootVersClient|null>(FOOTVERS_CONTEXT);
  let showPreferences=$state(false);

  const tabs={all:'Όλα',conversation:'Συζητήσεις',mentions:'Αναφορές',reposts:'Αναδημοσιεύσεις'};
  const labels={comment:'σχολίασε την ανάρτησή σου',reply:'απάντησε στο σχόλιό σου',tagged:'σε ανέφερε σε σχόλιο',
    mention:'σε ανέφερε σε ανάρτηση',repost:'αναδημοσίευσε την ανάρτησή σου'};
  const time=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'});
  const postHref=(row:ActivityItem)=>'/app?'+new URLSearchParams({tab:'home',channel:'community',view:'activity',
    post:row.post_id,version:String(row.revision)});
  let rows=$state<ActivityItem[]>([]),filter=$state<ActivityFilter>('all'),next=$state<number|null>(null);
  let busy=$state(true),error=$state(''),notice=$state(''),focus=$state<ActivityItem|null>(null);
  let request:AbortController|undefined;
  async function load(offset=0){
    request?.abort();
    const {signal}=request=new AbortController();
    if(!offset){rows=[];next=null;}
    busy=true;error='';
    try{
      const data=await controller.getFanActivity(filter,offset,signal);
      if(signal.aborted)return;
      const used=new Set(rows.map(activityKey));
      rows=[...rows,...data.items.filter(row=>!used.has(activityKey(row)))];
      next=data.next_offset;
    }catch(cause){
      if(signal.aborted)return;
      const status=cause&&typeof cause==='object'&&'status' in cause?cause.status:null;
      if(status===401||status===403){rows=[];focus=null;next=null;}
      error='Η δραστηριότητα δεν φορτώθηκε. Δοκίμασε ξανά.';
    }finally{if(!signal.aborted)busy=false;}
  }
  function select(key:ActivityFilter){filter=key;notice='';void load();}
  function withdrawn(){focus=null;notice='Αυτή η συζήτηση δεν είναι πλέον διαθέσιμη.';void load();}
  onMount(()=>{
    function refresh(){
      request?.abort();focus=null;rows=[];next=null;notice='';error='';
      if(!document.hidden)void load();
    }
    refresh();document.addEventListener('visibilitychange',refresh);
    return()=>{request?.abort();document.removeEventListener('visibilitychange',refresh);};
  });
</script>

<section class="activity" aria-label="Η δραστηριότητά μου">
  {#if footVers}
    <nav class="inboxes" aria-label="Προσωπικές ειδοποιήσεις">
      <a href={socialHref('friends')}><MobileIcon name="messages" size={18}/>Μηνύματα</a>
      <a href="/app?tab=home&channel=community&view=world&panel=meet"><MobileIcon name="calendar" size={18}/>Προσκλήσεις σε συνάντηση</a>
    </nav>
    <details bind:open={showPreferences}>
      <summary>Ρυθμίσεις ειδοποιήσεων συσκευής</summary>
      {#if showPreferences}<FootVersAlerts {controller}/>{/if}
    </details>
  {/if}
  <header><span>Τελευταίες 30 ημέρες</span>
    {#if !footVers}<a href={socialHref('friends')}><MobileIcon name="messages" size={18}/>Μηνύματα</a>{/if}
    <button type="button" disabled={busy} onclick={()=>select(filter)} aria-label="Ανανέωση δραστηριότητας"><MobileIcon name="refresh" size={18}/></button>
  </header>
  <nav aria-label="Είδος ενημέρωσης">
    {#each activityFilters as key}
      <button type="button" aria-pressed={key===filter} onclick={()=>select(key)}>{tabs[key]}</button>
    {/each}
  </nav>
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if rows.length}
    <ol aria-busy={busy}>
      {#each rows as row (activityKey(row))}
        <li>
          <span class="symbol" aria-hidden="true">
            {#if row.kind==='mention'||row.kind==='tagged'}@{:else}<MobileIcon name={row.kind==='repost'?'refresh':'messages'} size={19}/>{/if}
          </span>
          <div class="detail">
            <time datetime={row.created_at}>{time.format(new Date(row.created_at))}</time>
            <p><strong>{row.name}</strong> {labels[row.kind]}</p>
            {#if row.excerpt}<blockquote>{row.excerpt}</blockquote>{/if}
            <div class="links">
              {#if row.comment_id}
                <button type="button" onclick={()=>{focus=row;notice='';}}>Συζήτηση <MobileIcon name="messages" size={16}/></button>
              {/if}
              <a href={postHref(row)}>Ανάρτηση <MobileIcon name="arrow" size={17}/></a>
            </div>
          </div>
        </li>
      {/each}
    </ol>
  {:else if !busy&&!error}
    <div class="empty">
      <MobileIcon name="bell" size={36}/>
      <h2>{footVers?'Δεν υπάρχουν αντιδράσεις σε αυτή την προβολή':filter==='all'?'Όλα ήσυχα στην κερκίδα':'Δεν υπάρχουν νέες ενημερώσεις'}</h2>
      <p>Εδώ θα βρεις σχόλια στις αναρτήσεις σου, απαντήσεις, αναφορές και αναδημοσιεύσεις.</p>
      <a href="/app?tab=home&channel=community&view=discover">Ανακάλυψε την κοινότητα <MobileIcon name="arrow" size={18}/></a>
    </div>
  {/if}
  {#if busy}<p role="status">Φόρτωση ενημερώσεων…</p>
  {:else if error}<p role="alert">{error}</p><button class="more" onclick={()=>void load(next??0)}>Ανανέωση</button>
  {:else if next!==null}<button class="more" onclick={()=>void load(next??0)}>Παλαιότερες ενημερώσεις</button>{/if}
</section>
{#if focus?.comment_id}
  <MobileFanSocialComments {controller} postId={focus.post_id} context={{revision:focus.revision,commentId:focus.comment_id}}
    onClose={()=>focus=null} onUnavailable={withdrawn} onChanged={()=>void load()}/>
{/if}

<style>
  .activity{min-width:0;color:var(--lf-text);border-top:2px solid var(--lf-accent);padding-bottom:20px}
  header,nav,.links,a,button{display:flex;align-items:center;gap:8px}
  header{justify-content:space-between;padding:4px 0}
  header span,time,.empty p,blockquote{color:var(--lf-muted)}
  header span,time{font-size:12px;line-height:1.35}
  header a{margin-inline-start:auto}
  a,button{min-height:44px;border:0;background:transparent;color:var(--lf-accent);padding:0 6px;cursor:pointer;text-decoration:none;font:inherit;font-weight:700;font-size:13px;justify-content:center}
  header button{width:44px}
  nav.inboxes{flex-wrap:wrap;padding-block:.5rem}
  .inboxes a{flex:auto;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);text-align:center}
  details{border-bottom:1px solid var(--lf-line)}
  summary{cursor:pointer;min-height:44px;padding:.75rem 0;font-weight:600;line-height:1.35}
  summary:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  nav{overflow-x:auto;border-bottom:1px solid var(--lf-line);scrollbar-width:thin;padding-bottom:8px}
  nav button{border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:4px 12px;color:var(--lf-text)}
  nav button[aria-pressed=true]{background:var(--lf-accent);color:var(--lf-on-accent);border-color:transparent}
  ol{margin:0;padding:0;list-style:none}
  li{display:grid;grid-template-columns:40px minmax(0,1fr);gap:12px;border-bottom:1px solid var(--lf-line);padding:16px 0 8px}
  .symbol{display:grid;place-items:center;aspect-ratio:1;align-self:start;border-radius:50%;background:var(--lf-accent-wash);color:var(--lf-accent);font:800 22px/1 var(--lf-heading)}
  p,blockquote{font-size:14px;line-height:1.45;overflow-wrap:anywhere;margin:4px 0}
  blockquote{margin-block:8px;padding:8px 12px;border-inline-start:2px solid var(--lf-accent);background:var(--lf-surface);display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;line-clamp:3;overflow:hidden}
  .links{flex-wrap:wrap;column-gap:16px;row-gap:0}
  .links a,.links button{padding-inline:0}
  .links button+a{color:var(--lf-muted)}
  .empty{text-align:center;padding:32px 16px}
  .empty h2{font:800 26px/1.1 var(--lf-heading);margin-block:16px 8px}
  .more{width:100%;margin-top:8px;background:var(--lf-surface);border-radius:var(--lf-radius)}
</style>
