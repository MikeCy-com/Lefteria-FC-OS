<script lang="ts">
  import {flushSync,onMount,untrack} from 'svelte';
  import {schoolPlayerCalendarHistoryUrl,readSchoolPlayerCalendarHistory,type SchoolPlayerCalendarHistory,
    type SchoolPlayerHistoryValues} from './training-school-player-calendar-history.ts';
  let {actorId,canView,playerId,playerName,contextRevision,onExpired,onRevoked}:{actorId:string;canView:boolean;
    playerId:string;playerName:string;contextRevision:number;onExpired:()=>void;onRevoked:()=>void}=$props();
  let expanded=$state(false),history=$state.raw<SchoolPlayerCalendarHistory|null>(null),busy=$state(false),error=$state('');
  let pageCursor=$state<number|null>(null);
  let alive=false,epoch=0,active:AbortController|null=null,loadedContext='';
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  function describe(value:SchoolPlayerHistoryValues){
    return value.mode==='normal'?'Χωρίς πρόσθετο ατομικό περιορισμό':value.mode==='paused'?'Παύση νέων ψηφιακών ενοτήτων':
      'Νέες ψηφιακές ενότητες όχι πριν από '+date.format(new Date(value.not_before!));
  }
  function clear(){epoch++;active?.abort();active=null;history=null;pageCursor=null;busy=false;error='';}
  function close(){expanded=false;clear();}
  function current(id:number,actor:string,player:string,context:number,before:number|null,signal:AbortSignal){
    return alive&&expanded&&canView&&actorId===actor&&playerId===player&&contextRevision===context&&id===epoch&&
      pageCursor===before&&!signal.aborted&&!document.hidden&&document.visibilityState==='visible';
  }
  async function run(before:number|null=null){
    if(!alive||!expanded||!canView||!actorId||document.hidden||document.visibilityState!=='visible')return;
    const actor=actorId,player=playerId,context=contextRevision,url=schoolPlayerCalendarHistoryUrl(player,before);
    clear();if(!url)return;pageCursor=before;busy=true;
    const request=new AbortController(),id=epoch;active=request;
    const valid=()=>current(id,actor,player,context,before,request.signal);
    try{
      const response=await fetch(url,{method:'GET',credentials:'same-origin',cache:'no-store',signal:request.signal,headers:{Accept:'application/json'}});
      if(!valid())return;
      if(response.status===401){close();onExpired();return;}
      if(response.status===403){close();onRevoked();return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();if(!valid())return;
      const next=readSchoolPlayerCalendarHistory(raw,player,canView,before);if(!next)throw Error();history=next;
    }catch{if(valid()){history=null;pageCursor=null;error='Το ιστορικό ατομικών αποφάσεων δεν επιβεβαιώθηκε. Επανελέγξτε τις νεότερες αποφάσεις.';}}
    finally{if(alive&&id===epoch){active=null;busy=false;}}
  }
  function toggle(){if(expanded)close();else if(canView){expanded=true;void run();}}
  $effect(()=>{
    const key=JSON.stringify([actorId,canView,playerId,contextRevision]);
    untrack(()=>{if(alive&&key!==loadedContext){loadedContext=key;close();}});
  });
  function hide(){flushSync(()=>close());}
  function visibility(){if(document.hidden||document.visibilityState!=='visible')hide();}
  onMount(()=>{
    alive=true;loadedContext=JSON.stringify([actorId,canView,playerId,contextRevision]);
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',hide);};
  });
</script>

{#if canView}
  <section class="player-history" data-testid="school-player-calendar-history" aria-labelledby="school-player-history-title" aria-busy={busy}>
    <header><div><h4 id="school-player-history-title">Ιστορικό ατομικών αποφάσεων</h4>
      <p class="admin-muted">{playerName}</p></div>
      <button class="admin-secondary" type="button" aria-expanded={expanded} onclick={toggle}>{expanded?'Απόκρυψη ατομικού ιστορικού':'Προβολή ατομικού ιστορικού'}</button>
    </header>
    {#if expanded}
      <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run()}>Νεότερες ατομικές αποφάσεις</button>
      <p class="admin-muted note" data-testid="school-player-history-boundary">Έως 25 αποφάσεις · ώρα Κύπρου. Οι καταγραφές δεν επιβεβαιώνουν παράδοση μαθημάτων.</p>
      {#if busy}<p role="status" data-testid="school-player-history-loading">Ανάκτηση καταγεγραμμένων ατομικών αποφάσεων…</p>{/if}
      {#if error}<p role="alert">{error}</p>{/if}
      {#if history}
        <p class="admin-muted" data-testid="school-player-history-page" data-player-id={history.player_id} data-latest={history.latest_revision}
          data-before={pageCursor??''}>Νεότερη καταγεγραμμένη έκδοση κατά τον έλεγχο: #{history.latest_revision}</p>
        <details class="initial" data-testid="school-player-history-initial">
          <summary>Αρχικές τιμές · Έκδοση 0</summary>
          <p>{describe(history.initial_values)}</p><p class="admin-muted note">Αφετηρία πριν από την πρώτη καταγεγραμμένη απόφαση.</p>
        </details>
        {#if !history.entries.length}<p data-testid="school-player-history-empty">{history.latest_revision===0?'Δεν υπάρχουν καταγεγραμμένες ατομικές αποφάσεις.':'Δεν υπάρχουν παλαιότερες αποφάσεις σε αυτή την προβολή.'}</p>
        {:else}
          <ol class="entries" data-testid="school-player-history-entries">
            {#each history.entries as entry,index (entry.revision)}
              <li data-testid={'school-player-history-revision-'+entry.revision}>
                <details open={index===0}>
                  <summary><strong>Έκδοση #{entry.revision}</strong><time datetime={entry.recorded_at}>{date.format(new Date(entry.recorded_at))}</time></summary>
                  <div class="comparison">
                    <div><h5>Πριν · Έκδοση #{entry.revision-1}</h5><p data-testid="school-player-history-before">{describe(entry.before)}</p></div>
                    <div><h5>Αποθηκευμένη αλλαγή · Έκδοση #{entry.revision}</h5><p data-testid="school-player-history-after">{describe(entry.after)}</p></div>
                  </div>
                  <p class="reason" data-testid="school-player-history-reason"><strong>Αιτιολογία:</strong> {entry.reason}</p>
                </details>
              </li>
            {/each}
          </ol>
        {/if}
        {#if history.next_before_revision!==null}
          <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run(history!.next_before_revision)}>Παλαιότερες ατομικές αποφάσεις</button>
        {/if}
      {/if}
    {/if}
  </section>
{/if}
<style>
  .player-history{display:grid;gap:12px;padding:12px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}header>div{display:grid;gap:5px;min-width:0}
  h4,h5,p{margin:0}h4,h5{font-size:1rem}p{line-height:1.55;overflow-wrap:anywhere}.note{font-size:12px}
  .admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
  .initial,.entries>li{padding:10px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  summary{cursor:pointer;min-height:44px;align-content:center;line-height:1.5;overflow-wrap:anywhere}summary strong{margin-inline-end:12px}time{font-size:13px}
  .initial[open]>p{margin-top:8px}.entries{display:grid;gap:10px;list-style:none;padding:0;margin:0;min-width:0}
  .comparison{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,230px),1fr));gap:12px;padding-block:12px;min-width:0}.comparison>div{display:grid;gap:6px}
  .reason{padding:10px;border-inline-start:2px solid var(--admin-gold)}
</style>
