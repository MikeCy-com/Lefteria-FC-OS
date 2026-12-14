<script lang="ts">
  import {flushSync,onMount,untrack} from 'svelte';
  import {schoolGroupCalendarHistoryUrl,readSchoolGroupCalendarHistory,type SchoolGroupCalendarHistory,
    type SchoolGroupHistoryValues} from './training-school-group-calendar-history.ts';
  let {actorId,canView,groupId,groupName,contextRevision,onExpired,onRevoked}:{actorId:string;canView:boolean;
    groupId:string;groupName:string;contextRevision:number;onExpired:()=>void;onRevoked:()=>void}=$props();
  let expanded=$state(false),history=$state.raw<SchoolGroupCalendarHistory|null>(null),busy=$state(false),error=$state('');
  let pageCursor=$state<number|null>(null);
  let alive=false,epoch=0,active:AbortController|null=null,loadedContext='';
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  function describe(value:SchoolGroupHistoryValues){
    return value.mode==='normal'?'Χωρίς πρόσθετο περιορισμό τμήματος':value.mode==='paused'?'Παύση νέων ψηφιακών μαθημάτων':
      'Νέα ψηφιακά μαθήματα όχι πριν από '+date.format(new Date(value.not_before!));
  }
  function clear(){epoch++;active?.abort();active=null;history=null;pageCursor=null;busy=false;error='';}
  function close(){expanded=false;clear();}
  function current(id:number,actor:string,group:string,context:number,before:number|null,signal:AbortSignal){
    return alive&&expanded&&canView&&actorId===actor&&groupId===group&&contextRevision===context&&id===epoch&&
      pageCursor===before&&!signal.aborted&&document.visibilityState==='visible';
  }
  async function run(before:number|null=null){
    if(!alive||!expanded||!canView||document.visibilityState!=='visible')return;
    const actor=actorId,group=groupId,context=contextRevision,url=schoolGroupCalendarHistoryUrl(group,before);
    clear();if(!url)return;pageCursor=before;busy=true;
    const request=new AbortController(),id=epoch;active=request;
    const valid=()=>current(id,actor,group,context,before,request.signal);
    try{
      const response=await fetch(url,{method:'GET',credentials:'same-origin',cache:'no-store',signal:request.signal,headers:{Accept:'application/json'}});
      if(!valid())return;
      if(response.status===401){close();onExpired();return;}
      if(response.status===403){close();onRevoked();return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();if(!valid())return;
      const next=readSchoolGroupCalendarHistory(raw,group,canView,before);if(!next)throw Error();history=next;
    }catch{if(valid()){history=null;pageCursor=null;error='Το ιστορικό του τμήματος δεν επιβεβαιώθηκε. Επανελέγξτε τις νεότερες αποφάσεις.';}}
    finally{if(alive&&id===epoch){active=null;busy=false;}}
  }
  function toggle(){if(expanded)close();else if(canView){expanded=true;void run();}}
  $effect(()=>{
    const key=JSON.stringify([actorId,canView,groupId,contextRevision]);
    untrack(()=>{if(alive&&key!==loadedContext){loadedContext=key;close();}});
  });
  function hide(){flushSync(()=>close());}
  function visibility(){if(document.visibilityState!=='visible')hide();}
  onMount(()=>{
    alive=true;loadedContext=JSON.stringify([actorId,canView,groupId,contextRevision]);
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',hide);};
  });
</script>

{#if canView}
  <section class="group-history" data-testid="school-group-calendar-history" aria-labelledby="school-group-history-title">
    <header><div><h4 id="school-group-history-title">Ιστορικό αποφάσεων τμήματος</h4>
      <p class="admin-muted">Οι καταγεγραμμένες αλλαγές στον κανόνα ψηφιακών μαθημάτων για {groupName}.</p></div>
      <button class="admin-secondary" type="button" aria-expanded={expanded} onclick={toggle}>{expanded?'Απόκρυψη ιστορικού τμήματος':'Προβολή ιστορικού τμήματος'}</button>
    </header>
    {#if expanded}
      <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run()}>Επανέλεγχος ιστορικού τμήματος</button>
      <p class="admin-muted note">Προβολή έως 25 αποφάσεων κάθε φορά. Οι τιμές εμφανίζονται όπως αποθηκεύτηκαν, σε ώρα Κύπρου. Το όνομα είναι το σημερινό όνομα του τμήματος. Η πραγματική παράδοση εξαρτάται επίσης από τις συμμετοχές, τις εγκρίσεις, την επιλεξιμότητα και την πρόοδο κάθε παίκτη.</p>
      {#if busy}<p role="status" data-testid="school-group-history-loading">Ανάκτηση καταγεγραμμένων αποφάσεων τμήματος…</p>{/if}
      {#if error}<p role="alert">{error}</p>{/if}
      {#if history}
        <p class="admin-muted" data-testid="school-group-history-page" data-group-id={history.group_id} data-latest={history.latest_revision}>Νεότερη καταγεγραμμένη έκδοση κατά τον έλεγχο: #{history.latest_revision}</p>
        <details class="initial" data-testid="school-group-history-initial">
          <summary>Αρχικές τιμές · Έκδοση 0</summary>
          <p>{describe(history.initial_values)}</p><p class="admin-muted note">Αφετηρία πριν από την πρώτη καταγεγραμμένη αλλαγή.</p>
        </details>
        {#if !history.entries.length}<p data-testid="school-group-history-empty">{history.latest_revision===0?'Δεν υπάρχουν καταγεγραμμένες αλλαγές για αυτό το τμήμα.':'Δεν υπάρχουν παλαιότερες αποφάσεις σε αυτή την προβολή.'}</p>
        {:else}
          <ol class="entries" data-testid="school-group-history-entries">
            {#each history.entries as entry,index (entry.revision)}
              <li data-testid={'school-group-history-revision-'+entry.revision}>
                <details open={index===0}>
                  <summary><strong>Έκδοση #{entry.revision}</strong><time datetime={entry.recorded_at}>{date.format(new Date(entry.recorded_at))}</time></summary>
                  <div class="comparison">
                    <div><h5>Πριν · Έκδοση #{entry.revision-1}</h5><p data-testid="school-group-history-before">{describe(entry.before)}</p></div>
                    <div><h5>Αποθηκευμένη αλλαγή · Έκδοση #{entry.revision}</h5><p data-testid="school-group-history-after">{describe(entry.after)}</p></div>
                  </div>
                  <p class="reason" data-testid="school-group-history-reason"><strong>Αιτιολογία:</strong> {entry.reason}</p>
                </details>
              </li>
            {/each}
          </ol>
        {/if}
        {#if history.next_before_revision!==null}
          <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run(history!.next_before_revision)}>Παλαιότερες αποφάσεις τμήματος</button>
        {/if}
      {/if}
    {/if}
  </section>
{/if}
<style>
  .group-history{display:grid;gap:12px;padding:12px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}header>div{display:grid;gap:5px}
  h4,h5,p{margin:0}h4,h5{font-size:1rem}p{line-height:1.55;overflow-wrap:anywhere}.note{font-size:12px}
  .admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
  .initial,.entries>li{padding:10px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  summary{cursor:pointer;min-height:44px;align-content:center;line-height:1.5;overflow-wrap:anywhere}summary strong{margin-inline-end:12px}time{font-size:13px}
  .initial[open]>p{margin-top:8px}.entries{display:grid;gap:10px;list-style:none;padding:0;margin:0;min-width:0}
  .comparison{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,230px),1fr));gap:12px;padding-block:12px;min-width:0}.comparison>div{display:grid;gap:6px;align-content:start;min-width:0}
  .reason{padding:10px;border-inline-start:2px solid var(--admin-gold)}
</style>
