<script lang="ts">
  import {flushSync,onMount,untrack} from 'svelte';
  import {playerTrainingUnitTimingUrl,readPlayerTrainingUnitTiming,type PlayerTrainingUnitTiming,
    type TrainingCadencePin,type TrainingAssessmentPin} from './player-training-unit-timing.ts';
  let {playerId,actorId,canView,contextRevision,onExpired,onRevoked}:{playerId:string;actorId:string;canView:boolean;
    contextRevision:number;onExpired:()=>void;onRevoked:()=>void}=$props();
  let expanded=$state(false),busy=$state(false),error=$state(''),timing=$state<PlayerTrainingUnitTiming|null>(null);
  let alive=false,epoch=0,loadedContext='',request:AbortController|null=null;
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  function provenance(pin:TrainingCadencePin|TrainingAssessmentPin){
    return pin.band===null?'Αρχικοί χρόνοι · εκδόσεις 0':
      'Αποθηκευμένες εκδόσεις · Σχολή #'+pin.all_revision+' · '+pin.band+' #'+pin.band_revision;
  }
  function clear(){epoch++;request?.abort();request=null;timing=null;busy=false;error='';}
  function close(){expanded=false;clear();}
  async function refresh(){
    if(!alive||!expanded||!canView||!actorId||document.hidden||document.visibilityState!=='visible')return;
    const player=playerId,actor=actorId,context=contextRevision,url=playerTrainingUnitTimingUrl(player);
    clear();if(!url)return;busy=true;
    const id=epoch,current=new AbortController();request=current;
    const valid=()=>alive&&expanded&&canView&&!document.hidden&&document.visibilityState==='visible'&&id===epoch&&
      !current.signal.aborted&&playerId===player&&actorId===actor&&contextRevision===context;
    try{
      const response=await fetch(url,{method:'GET',credentials:'same-origin',cache:'no-store',signal:current.signal,headers:{Accept:'application/json'}});
      if(!valid())return;
      if(response.status===401){close();onExpired();return;}
      if(response.status===403){close();onRevoked();return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();if(!valid())return;
      const next=readPlayerTrainingUnitTiming(raw,player);if(!next)throw Error();timing=next;
    }catch{if(valid())error='Οι χρόνοι της εκπαιδευτικής ενότητας δεν επιβεβαιώθηκαν. Δοκιμάστε ξανά.';}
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
  <section class="unit-timing" data-testid="admin-player-training-unit-timing" aria-labelledby="player-unit-timing-title" aria-busy={busy}>
    <header><div><h4 id="player-unit-timing-title">Τελευταία καταγεγραμμένη εκπαιδευτική ενότητα</h4>
      <p class="admin-muted">Οι χρόνοι που αποθηκεύτηκαν με την ενότητα του επιλεγμένου παίκτη.</p></div>
      <button type="button" class="admin-secondary" aria-expanded={expanded} onclick={toggle}>{expanded?'Απόκρυψη χρόνων ενότητας':'Προβολή χρόνων ενότητας'}</button>
    </header>
    {#if expanded}
      <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void refresh()}>Επανέλεγχος χρόνων ενότητας</button>
      <p class="admin-muted note" data-testid="player-unit-timing-boundary">Τα αποθηκευμένα χρονικά όρια δεν επιβεβαιώνουν σημερινή πρόσβαση ή παράδοση επόμενης ενότητας. Η διάθεση εξαρτάται και από τις τρέχουσες εγκρίσεις, την επιλεξιμότητα και την απαιτούμενη πρόοδο. Οι ώρες εμφανίζονται σε ώρα Κύπρου.</p>
      {#if busy}<p role="status" data-testid="player-unit-timing-loading">Ανάκτηση καταγεγραμμένων χρόνων…</p>{/if}
      {#if error}<p role="alert">{error}</p>{/if}
      {#if timing}
        <div class="record" data-testid="player-unit-timing-record" data-player-id={timing.player_id} data-status={timing.status}>
          <p class="admin-muted note">Έλεγχος καταγραφών: <time datetime={timing.evaluated_at}>{date.format(new Date(timing.evaluated_at))}</time></p>
          {#if timing.status==='not_enrolled'}
            <p data-testid="player-unit-timing-empty">Δεν υπάρχει εγγραφή στη νέα διαδρομή ψηφιακής μάθησης.</p>
          {:else if timing.status==='not_assigned'}
            <p data-testid="player-unit-timing-empty">Υπάρχει εγγραφή, αλλά δεν έχει καταγραφεί εκπαιδευτική ενότητα στη νέα διαδρομή.</p>
          {:else if timing.status==='recorded'}
            <h5 data-testid="player-unit-timing-number">Ενότητα {timing.unit.unit_number}</h5>
            <p>Αρχική διάθεση: <time data-testid="player-unit-timing-released" datetime={timing.unit.released_at}>{date.format(new Date(timing.unit.released_at))}</time></p>
            <dl class="completion">
              <div><dt>Ολοκλήρωση μαθήματος</dt><dd data-testid="player-unit-timing-lesson">{timing.unit.lesson_completed?'Έχει καταγραφεί':'Δεν έχει καταγραφεί'}</dd></div>
              <div><dt>Ολοκλήρωση αξιολόγησης</dt><dd data-testid="player-unit-timing-assessment">{timing.unit.assessment_completed?'Έχει καταγραφεί':'Δεν έχει καταγραφεί'}</dd></div>
            </dl>
            <dl class="thresholds">
              <div><dt>Προαιρετική εξάσκηση · ελάχιστος χρόνος</dt><dd><time data-testid="player-unit-timing-practice" datetime={timing.unit.practice_at}>{date.format(new Date(timing.unit.practice_at))}</time><span>{timing.unit.cadence.practice_hours} ώρες από την αρχική διάθεση</span></dd></div>
              <div><dt>Αξιολόγηση · ελάχιστος χρόνος</dt><dd><time data-testid="player-unit-timing-quiz" datetime={timing.unit.quiz_at}>{date.format(new Date(timing.unit.quiz_at))}</time><span>{timing.unit.assessment.quiz_hours} ώρες από την αρχική διάθεση</span></dd></div>
              <div><dt>Επόμενη ενότητα · ελάχιστος χρόνος</dt><dd><time data-testid="player-unit-timing-next" datetime={timing.unit.next_at}>{date.format(new Date(timing.unit.next_at))}</time><span>{timing.unit.cadence.next_hours} ώρες από την αρχική διάθεση</span></dd></div>
            </dl>
            <div class="pins">
              <div><h5>Ρυθμός ενότητας & εξάσκηση</h5><p data-testid="player-unit-timing-cadence-pin">{provenance(timing.unit.cadence)}</p></div>
              <div><h5>Χρόνος αξιολόγησης</h5><p data-testid="player-unit-timing-assessment-pin">{provenance(timing.unit.assessment)}</p></div>
            </div>
            <p class="admin-muted note">Οι εκδόσεις και οι κατηγορίες παραπάνω είναι όσες αποθηκεύτηκαν με την ενότητα. Μεταγενέστερες αλλαγές στις ρυθμίσεις της Σχολής διατηρούν αυτούς τους χρόνους.</p>
          {/if}
          {#if timing.status!=='recorded'}<p class="admin-muted note">Η προβολή δεν περιλαμβάνει παλαιότερα εκπαιδευτικά προγράμματα.</p>{/if}
        </div>
      {/if}
    {/if}
  </section>
{/if}
<style>
  .unit-timing{display:grid;gap:12px;min-width:0;margin-top:16px;padding:14px;border:1px solid var(--admin-border,var(--admin-line));border-radius:8px}
  header{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;flex-wrap:wrap}header>div{display:grid;gap:6px;min-width:0}
  h4,h5,p,dl,dd{margin:0}h4{font-size:17px}h5,dt{font-size:14px;font-weight:700}p,dt,dd{line-height:1.55;overflow-wrap:anywhere}
  .admin-secondary{min-height:44px;max-width:100%;white-space:normal;justify-self:start}.note{font-size:12px}
  .record{display:grid;gap:14px;min-width:0}.completion,.thresholds,.pins{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:12px;min-width:0}
  .completion>div,.thresholds>div,.pins>div{display:grid;gap:6px;min-width:0;align-content:start}.thresholds>div{padding:10px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px}
  dd{font-size:14px}dd span{display:block;font-size:12px;margin-top:4px}.pins{padding-top:12px;border-top:1px solid var(--admin-border,var(--admin-line))}.pins p{font-size:13px}
</style>
