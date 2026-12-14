<script lang="ts">
  import {flushSync,onMount,untrack} from 'svelte';
  import {schoolCalendarScopes,type SchoolCalendarScope} from './training-school-calendar.ts';
  import {schoolHistoryKinds,schoolSettingsHistoryUrl,readSchoolSettingsHistory,
    type SchoolHistoryKind,type SchoolHistoryValues,type SchoolSettingsHistory} from './training-school-settings-history.ts';
  let {actorId,canViewReasons,refreshRevision=0,onExpired,onRevoked}:{actorId:string;canViewReasons:boolean;refreshRevision?:number;
    onExpired:()=>void;onRevoked:()=>void}=$props();
  let expanded=$state(false),kind=$state<SchoolHistoryKind>('calendar'),scope=$state<SchoolCalendarScope>('all');
  let history=$state.raw<SchoolSettingsHistory|null>(null),busy=$state(false),error=$state('');
  let pageCursor=$state<number|null>(null);
  let alive=false,epoch=0,active:AbortController|null=null,loadedContext='';
  const labels:Record<SchoolHistoryKind,string>={calendar:'Ημερολόγιο μαθημάτων',cadence:'Ρυθμός μαθημάτων & εξάσκησης',assessment:'Άνοιγμα αξιολόγησης'};
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  function describe(value:SchoolHistoryValues){
    if('mode' in value)return value.mode==='normal'?'Κανονική ροή — χωρίς πρόσθετο περιορισμό':
      value.mode==='paused'?'Παύση νέων μαθημάτων':'Νέα μαθήματα όχι πριν από '+date.format(new Date(value.not_before!));
    if('next_days' in value)return 'Επόμενο μάθημα: τουλάχιστον '+value.next_days+' ημέρες · Football IQ: μετά από '+value.practice_hours+' ώρες';
    return 'Άνοιγμα αξιολόγησης: μετά από '+value.quiz_hours+' ώρες';
  }
  function clear(){epoch++;active?.abort();active=null;history=null;pageCursor=null;busy=false;error='';}
  function current(id:number,actor:string,reasons:boolean,refresh:number,requestedKind:SchoolHistoryKind,
    requestedScope:SchoolCalendarScope,before:number|null,signal:AbortSignal){
    return alive&&expanded&&id===epoch&&actorId===actor&&canViewReasons===reasons&&refreshRevision===refresh&&
      kind===requestedKind&&scope===requestedScope&&pageCursor===before&&!signal.aborted&&document.visibilityState==='visible';
  }
  async function run(before:number|null=null){
    if(!alive||!expanded||document.visibilityState!=='visible')return;
    const actor=actorId,reasons=canViewReasons,refresh=refreshRevision,requestedKind=kind,requestedScope=scope;
    const url=schoolSettingsHistoryUrl(requestedKind,requestedScope,before);
    clear();if(!url)return;
    pageCursor=before;busy=true;
    const request=new AbortController(),id=epoch;active=request;
    const valid=()=>current(id,actor,reasons,refresh,requestedKind,requestedScope,before,request.signal);
    try{
      const response=await fetch(url,{method:'GET',credentials:'same-origin',cache:'no-store',signal:request.signal,headers:{Accept:'application/json'}});
      if(!valid())return;
      if(response.status===401){clear();onExpired();return;}
      if(response.status===403){clear();onRevoked();return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();
      if(!valid())return;
      const next=readSchoolSettingsHistory(raw,reasons,requestedKind,requestedScope,before);
      if(!next)throw Error();
      history=next;
    }catch{if(valid()){history=null;pageCursor=null;error='Το ιστορικό δεν επιβεβαιώθηκε. Επανελέγξτε τις νεότερες αποφάσεις.';}}
    finally{if(alive&&id===epoch){active=null;busy=false;}}
  }
  function toggle(){expanded=!expanded;clear();if(expanded)void run();}
  function chooseKind(value:string){if(schoolHistoryKinds.includes(value as SchoolHistoryKind)){kind=value as SchoolHistoryKind;clear();void run();}}
  function chooseScope(value:string){if(schoolCalendarScopes.includes(value as SchoolCalendarScope)){scope=value as SchoolCalendarScope;clear();void run();}}
  $effect(()=>{
    const key=actorId+':'+canViewReasons+':'+refreshRevision;
    untrack(()=>{if(alive&&loadedContext!==key){loadedContext=key;clear();void run();}});
  });
  function hide(){flushSync(()=>clear());}
  function visibility(){if(document.visibilityState!=='visible')hide();else void run();}
  function show(){if(document.visibilityState==='visible')void run();}
  onMount(()=>{
    alive=true;loadedContext=actorId+':'+canViewReasons+':'+refreshRevision;
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);window.addEventListener('pageshow',show);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);window.removeEventListener('pageshow',show);};
  });
</script>

<section class="history" data-testid="school-settings-history" aria-labelledby="school-history-title">
  <header><div><h3 id="school-history-title">Ιστορικό ρυθμίσεων σχολής</h3>
    <p class="admin-muted">Οι καταγεγραμμένες αλλαγές στους κανόνες για νέες αναθέσεις μαθημάτων.</p></div>
    <button class="admin-secondary" type="button" aria-expanded={expanded} onclick={toggle}>{expanded?'Απόκρυψη ιστορικού':'Προβολή ιστορικού'}</button>
  </header>
  {#if expanded}
    <div class="filters">
      <label>Είδος ρύθμισης<select aria-label="Είδος ρύθμισης ιστορικού" value={kind} onchange={event=>chooseKind(event.currentTarget.value)}>
        {#each schoolHistoryKinds as item}<option value={item}>{labels[item]}</option>{/each}
      </select></label>
      <label>Σχολή ή ηλικιακή κατηγορία<select aria-label="Πεδίο ιστορικού" value={scope} onchange={event=>chooseScope(event.currentTarget.value)}>
        {#each schoolCalendarScopes as item}<option value={item}>{item==='all'?'Όλη η Ακαδημία':item}</option>{/each}
      </select></label>
      <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run()}>Επανέλεγχος νεότερων αποφάσεων</button>
    </div>
    <p class="admin-muted note">Προβολή έως 25 αποφάσεων κάθε φορά. Οι τιμές και οι ημερομηνίες εμφανίζονται όπως αποθηκεύτηκαν, σε ώρα Κύπρου. Η πραγματική παράδοση εξαρτάται επίσης από τις εγκρίσεις, την επιλεξιμότητα, την πρόοδο και τους κανόνες κάθε ανάθεσης.</p>
    {#if busy}<p role="status" data-testid="school-history-loading">Ανάκτηση καταγεγραμμένων αποφάσεων…</p>{/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if history}
      <p class="admin-muted" data-testid="school-history-page" data-kind={history.kind} data-scope={history.scope} data-latest={history.latest_revision}>{labels[history.kind]} · {history.scope==='all'?'Όλη η Ακαδημία':history.scope} · Νεότερη καταγεγραμμένη έκδοση #{history.latest_revision}</p>
      <details class="initial" data-testid="school-history-initial">
        <summary>Αρχικές τιμές · Έκδοση 0</summary>
        <p>{describe(history.initial_values)}</p>
        <p class="admin-muted note">Αφετηρία πριν από την πρώτη καταγεγραμμένη αλλαγή.</p>
      </details>
      {#if !history.entries.length}<p data-testid="school-history-empty">Δεν υπάρχουν καταγεγραμμένες αλλαγές σε αυτή την προβολή.</p>
      {:else}
        <ol class="entries" data-testid="school-history-entries">
          {#each history.entries as entry,index (entry.revision)}
            <li data-testid={'school-history-revision-'+entry.revision}>
              <details open={index===0}>
                <summary><strong>Έκδοση #{entry.revision}</strong><time datetime={entry.recorded_at}>{date.format(new Date(entry.recorded_at))}</time></summary>
                <div class="comparison">
                  <div><h4>Πριν · Έκδοση #{entry.revision-1}</h4><p data-testid="school-history-before">{describe(entry.before)}</p></div>
                  <div><h4>Αποθηκευμένη αλλαγή · Έκδοση #{entry.revision}</h4><p data-testid="school-history-after">{describe(entry.after)}</p></div>
                </div>
                {#if entry.reason}<p class="reason" data-testid="school-history-reason"><strong>Αιτιολογία:</strong> {entry.reason}</p>{/if}
              </details>
            </li>
          {/each}
        </ol>
      {/if}
      {#if history.next_before_revision!==null}
        <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run(history!.next_before_revision)}>Παλαιότερες αποφάσεις</button>
      {/if}
      {#if !canViewReasons}<p class="admin-muted note">Οι αιτιολογίες αποφάσεων προβάλλονται μόνο σε Super Admin.</p>{/if}
    {/if}
  {/if}
</section>
<style>
  .history{display:grid;gap:12px;padding:clamp(12px,2vw,20px);border:1px solid var(--admin-border,var(--admin-line));border-radius:8px;min-width:0}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}header>div{display:grid;gap:5px}
  h3,h4,p{margin:0}h3{font-size:1.1rem}h4{font-size:1rem}p{line-height:1.55;overflow-wrap:anywhere}.note{font-size:12px}
  .filters{display:flex;align-items:flex-end;gap:12px;flex-wrap:wrap;min-width:0}label{display:grid;gap:5px;flex:1 1 210px;min-width:0;font-size:14px}
  select{font:inherit;color:inherit;box-sizing:border-box;min-width:0;width:100%;min-height:44px;background:var(--admin-surface);border:1px solid var(--admin-border);border-radius:6px;padding:8px}
  .admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
  .initial,.entries>li{padding:12px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  summary{cursor:pointer;min-height:44px;align-content:center;line-height:1.5;overflow-wrap:anywhere}summary strong{margin-inline-end:12px}time{font-size:13px}
  .initial[open]>p{margin-top:8px}.entries{display:grid;gap:10px;list-style:none;padding:0;margin:0;min-width:0}
  .comparison{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:12px;padding-block:12px;min-width:0}.comparison>div{display:grid;gap:6px;align-content:start;min-width:0}
  .reason{padding:10px;border-inline-start:2px solid var(--admin-gold)}
</style>
