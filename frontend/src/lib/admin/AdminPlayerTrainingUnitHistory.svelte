<script lang="ts">
  import {flushSync,onMount,untrack} from 'svelte';
  import {playerTrainingUnitHistoryUrl,readPlayerTrainingUnitHistory,type PlayerTrainingUnitHistory,
    type TrainingUnitHistoryCursor} from './player-training-unit-history.ts';
  let {playerId,actorId,canView,contextRevision,onExpired,onRevoked}:{playerId:string;actorId:string;canView:boolean;
    contextRevision:number;onExpired:()=>void;onRevoked:()=>void}=$props();
  let expanded=$state(false),busy=$state(false),error=$state(''),history=$state.raw<PlayerTrainingUnitHistory|null>(null);
  let pageCursor=$state.raw<TrainingUnitHistoryCursor|null>(null);
  let alive=false,epoch=0,loadedContext='',request:AbortController|null=null;
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  function clear(){epoch++;request?.abort();request=null;history=null;pageCursor=null;busy=false;error='';}
  function close(){expanded=false;clear();}
  async function refresh(before:TrainingUnitHistoryCursor|null=null){
    if(!alive||!expanded||!canView||!actorId||document.hidden||document.visibilityState!=='visible')return;
    const player=playerId,actor=actorId,context=contextRevision,cursor=before?{...before}:null,url=playerTrainingUnitHistoryUrl(player,cursor);
    clear();if(!url)return;pageCursor=cursor;busy=true;
    const id=epoch,current=new AbortController();request=current;
    const valid=()=>alive&&expanded&&canView&&!document.hidden&&document.visibilityState==='visible'&&id===epoch&&
      !current.signal.aborted&&playerId===player&&actorId===actor&&contextRevision===context&&pageCursor===cursor;
    try{
      const response=await fetch(url,{method:'GET',credentials:'same-origin',cache:'no-store',signal:current.signal,headers:{Accept:'application/json'}});
      if(!valid())return;
      if(response.status===401){close();onExpired();return;}
      if(response.status===403){close();onRevoked();return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();if(!valid())return;
      const next=readPlayerTrainingUnitHistory(raw,player,cursor);if(!next)throw Error();history=next;
    }catch{if(valid())error='Το ιστορικό μάθησης δεν επιβεβαιώθηκε. Ελέγξτε ξανά τις νεότερες καταγραφές.';}
    finally{if(alive&&id===epoch){busy=false;request=null;}}
  }
  function toggle(){if(expanded)close();else if(canView){expanded=true;void refresh();}}
  $effect(()=>{
    const key=JSON.stringify([playerId,actorId,canView,contextRevision]);
    untrack(()=>{if(alive&&key!==loadedContext){loadedContext=key;close();}});
  });
  function hide(){flushSync(()=>close());}
  function visibility(){if(document.hidden||document.visibilityState!=='visible')hide();}
  onMount(()=>{
    alive=true;loadedContext=JSON.stringify([playerId,actorId,canView,contextRevision]);
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',hide);};
  });
</script>

{#if canView}
  <section class="unit-history" data-testid="admin-player-training-unit-history" aria-labelledby="player-unit-history-title" aria-busy={busy}>
    <header><div><h4 id="player-unit-history-title">Ιστορικό ψηφιακής μάθησης</h4>
      <p class="admin-muted">Καταγεγραμμένες ενότητες, ολοκλήρωση μαθήματος και αποτελέσματα αξιολόγησης.</p></div>
      <button type="button" class="admin-secondary" aria-expanded={expanded} onclick={toggle}>{expanded?'Απόκρυψη ιστορικού μάθησης':'Προβολή ιστορικού μάθησης'}</button>
    </header>
    {#if expanded}
      <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void refresh()}>Νεότερες καταγραφές μάθησης</button>
      <p class="admin-muted note" data-testid="player-unit-history-boundary">Έως 25 καταγραφές ανά προβολή, με νέο έλεγχο σε κάθε σελίδα. Οι καταγραφές δεν επιβεβαιώνουν σημερινή πρόσβαση ή προγραμματισμένη παράδοση. Τα αποτελέσματα αφορούν τη συγκεκριμένη αξιολόγηση. Ώρα Κύπρου.</p>
      <p class="admin-muted note" data-testid="player-unit-history-replacement-note">Ο αριθμός αντικατάστασης αφορά την ανάθεση ενότητας και δεν μετρά προσπάθειες αξιολόγησης. Οι αντικαταστάσεις διατηρούν την ημερομηνία της αρχικής διάθεσης.</p>
      {#if busy}<p role="status" data-testid="player-unit-history-loading">Ανάκτηση καταγεγραμμένης μάθησης…</p>{/if}
      {#if error}<p role="alert">{error}</p>{/if}
      {#if history}
        <div class="page" data-testid="player-unit-history-page" data-player-id={history.player_id} data-status={history.status}
          data-before-unit={pageCursor?.unit_number??''} data-before-attempt={pageCursor?.attempt??''}>
          <p class="admin-muted note">Έλεγχος ιστορικού: <time datetime={history.evaluated_at}>{date.format(new Date(history.evaluated_at))}</time></p>
          {#if history.status==='not_enrolled'}
            <p data-testid="player-unit-history-empty">Δεν υπάρχει εγγραφή στη νέα διαδρομή ψηφιακής μάθησης.</p>
          {:else if history.status==='not_assigned'}
            <p data-testid="player-unit-history-empty">Υπάρχει εγγραφή, αλλά δεν έχει καταγραφεί εκπαιδευτική ενότητα στη νέα διαδρομή.</p>
          {:else if history.entries.length===0}
            <p data-testid="player-unit-history-empty">Δεν υπάρχουν παλαιότερες καταγραφές σε αυτή την προβολή. Μπορείτε να ελέγξετε τις νεότερες καταγραφές.</p>
          {:else}
            <p class="admin-muted note" data-testid="player-unit-history-count">{history.entries.length} καταγραφές σε αυτή την προβολή</p>
            <ol class="entries" data-testid="player-unit-history-entries">
              {#each history.entries as entry (entry.unit_number+':'+entry.attempt)}
                <li data-testid={'player-unit-history-entry-'+entry.unit_number+'-'+entry.attempt}>
                  <div class="entry-heading"><div><h5>Ενότητα {entry.unit_number}</h5>
                    <p class="kind">{entry.attempt===0?'Αρχική ανάθεση':'Αντικατάσταση ενότητας #'+entry.attempt}</p></div>
                    <p class="release">Αρχική διάθεση: <time datetime={entry.released_at}>{date.format(new Date(entry.released_at))}</time></p>
                  </div>
                  <dl class="facts">
                    <div><dt>Ολοκλήρωση μαθήματος</dt><dd data-testid="player-unit-history-lesson">{entry.lesson_completed?'Έχει καταγραφεί':'Δεν έχει καταγραφεί'}</dd></div>
                    <div><dt>Καταγεγραμμένη αξιολόγηση</dt><dd>{#if entry.assessment!==null}<strong data-testid="player-unit-history-score">{entry.assessment.score} / {entry.assessment.total}</strong>{:else}<span data-testid="player-unit-history-no-assessment">Δεν έχει καταγραφεί</span>{/if}</dd></div>
                  </dl>
                </li>
              {/each}
            </ol>
          {/if}
          {#if history.status!=='recorded'}<p class="admin-muted note">Η προβολή δεν περιλαμβάνει παλαιότερα εκπαιδευτικά προγράμματα.</p>{/if}
        </div>
        {#if history.next_before!==null}<button type="button" class="admin-secondary" disabled={busy} onclick={()=>void refresh(history!.next_before)}>Παλαιότερες καταγραφές μάθησης</button>{/if}
      {/if}
    {/if}
  </section>
{/if}
<style>
  .unit-history{display:grid;gap:12px;min-width:0;margin-top:16px;padding:14px;border:1px solid var(--admin-border,var(--admin-line));border-radius:8px}
  header,.entry-heading{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;flex-wrap:wrap}header>div,.entry-heading>div{display:grid;gap:6px;min-width:0}
  h4,h5,p,dl,dd{margin:0}h4{font-size:17px}h5{font-size:15px}p,dt,dd{line-height:1.55;overflow-wrap:anywhere}.note{font-size:12px}
  .admin-secondary{min-height:44px;max-width:100%;white-space:normal;justify-self:start}.page{display:grid;gap:12px;min-width:0}
  .entries{display:grid;gap:10px;list-style:none;padding:0;margin:0;min-width:0}.entries>li{display:grid;gap:12px;padding:12px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  .kind,.release{font-size:12px}.release time{display:inline-block}.facts{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;min-width:0}.facts>div{display:grid;gap:4px;min-width:0;align-content:start}dt{font-size:12px}dd{font-size:13px}dd strong{font-size:16px;font-variant-numeric:tabular-nums}
</style>
