<script lang="ts">
  import {onMount} from 'svelte';
  import {validSportingPublicationReview,sportingPublicationDecision,type SportingPublicationReview} from './sporting-publication-review.ts';

  let {playerId,actorId,onExpired}:{playerId:string;actorId:string;onExpired:()=>void}=$props();
  let expanded=$state(false),busy=$state(false),confirmed=$state(false),notice=$state(''),error=$state('');
  let record=$state.raw<SportingPublicationReview|null>(null);
  let alive=false,epoch=0;
  let active:AbortController|null=null;
  function clear(){
    epoch++;active?.abort();active=null;record=null;busy=false;confirmed=false;notice='';error='';
  }
  function current(id:number,player:string,actor:string,signal:AbortSignal){
    return alive&&expanded&&id===epoch&&player===playerId&&actor===actorId&&
      !signal.aborted&&document.visibilityState==='visible';
  }
  function endpoint(player:string){return '/api/admin/football/players/'+encodeURIComponent(player)+'/sporting-publication?organization_id=lefteria_fc_academy';}
  async function run(operation?:'approve'|'withdraw'){
    if(!alive||!expanded||busy||document.visibilityState!=='visible')return;
    const player=playerId,actor=actorId;
    let payload:ReturnType<typeof sportingPublicationDecision>=null;
    if(operation){
      if(!record)return;
      payload=sportingPublicationDecision(record,operation,confirmed,crypto.randomUUID());
      if(!payload)return;
    }
    const previous=record?.revision??0;
    clear();busy=true;
    const request=new AbortController(),id=epoch;active=request;
    try{
      const response=await fetch(endpoint(player),{method:operation?'POST':'GET',credentials:'same-origin',cache:'no-store',
        signal:request.signal,headers:operation?{'Content-Type':'application/json','X-Lefteria-Admin':'1'}:{Accept:'application/json'},
        ...(payload?{body:JSON.stringify(payload)}:{})});
      if(!current(id,player,actor,request.signal))return;
      if(response.status===401){onExpired();return;}
      if(response.status===403){error='Η πρόσβαση ή η άδεια του κηδεμόνα άλλαξε. Επανελέγξτε την κατάσταση.';return;}
      if(response.status===409){error='Η απόφαση άλλαξε. Ανανεώστε πριν από νέα έγκριση.';return;}
      if(!response.ok)throw Error();
      const value:unknown=await response.json();
      if(!current(id,player,actor,request.signal))return;
      if(!validSportingPublicationReview(value,player)||(operation&&value.revision<=previous))throw Error();
      record=value;
      if(operation==='approve'&&value.approved&&value.consent_revision===payload?.consent_revision)
        notice='Η έγκριση καταχωρίστηκε. Δεν επιβεβαιώνει ενεργή δημοσίευση.';
      else if(operation==='withdraw'&&!value.has_recorded_approval)notice='Η έγκριση ανακλήθηκε.';
      else if(operation)notice='Η κατάσταση της άδειας άλλαξε. Ελέγξτε τη νέα απόφαση.';
    }catch{if(current(id,player,actor,request.signal))error='Η κατάσταση δεν επιβεβαιώθηκε. Επανελέγξτε πριν από νέα ενέργεια.';}
    finally{if(current(id,player,actor,request.signal)){busy=false;active=null;}}
  }
  function toggle(){expanded=!expanded;if(expanded)void run();else clear();}
  function visibility(){if(document.visibilityState!=='visible')clear();else if(expanded)void run();}
  onMount(()=>{
    alive=true;document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);};
  });
  // Parent keys this component by the exact actor and player. Also clear any
  // pending request if a future caller changes either prop without remounting.
  $effect(()=>{void playerId;void actorId;return()=>clear();});
</script>

<section class="sporting-review" aria-label="Δημοσίευση αγωνιστικών στατιστικών" data-testid="admin-sporting-publication">
  <button type="button" class="admin-secondary heading" aria-expanded={expanded} onclick={toggle}>
    Δημοσίευση αγωνιστικών στατιστικών
    <span aria-hidden="true">{expanded?'−':'+'}</span>
  </button>
  {#if expanded}
    <p class="admin-muted">Η έγκριση αφορά μόνο επαληθευμένα στατιστικά επίσημων αγώνων και τις διακρίσεις Παίκτης του Αγώνα και Hat-trick. Δεν δημιουργεί άδεια κηδεμόνα, δεν δημοσιεύει προσωπικά στοιχεία ή φωτογραφίες και δεν ενεργοποιεί τη γενική δημοσίευση.</p>
    {#if record}
      <dl class="decisions">
        <div><dt>Τρέχουσα άδεια κηδεμόνα</dt><dd>{record.consent_revision?'Επιβεβαιωμένη':'Δεν υπάρχει ενεργή άδεια'}</dd></div>
        <div><dt>Έγκριση διοίκησης</dt><dd>{record.approved?'Ενεργή έγκριση':record.has_recorded_approval?'Παλαιά έγκριση — δεν ισχύει':'Δεν έχει δοθεί έγκριση'}</dd></div>
        <div><dt>Προϋποθέσεις δημόσιου ρόστερ</dt><dd>{record.publication_eligible?'Πληρούνται':'Δεν πληρούνται'}</dd></div>
      </dl>
      <p class="admin-muted">Η δημόσια προβολή εξαρτάται επίσης από τις ανεξάρτητες ρυθμίσεις ενεργοποίησης της ιστοσελίδας. Η κατάσταση αυτή δεν αποτελεί επιβεβαίωση ότι το προφίλ εμφανίζεται στο κοινό.</p>
      {#if record.can_approve||record.has_recorded_approval}
        <label class="confirmation"><input type="checkbox" bind:checked={confirmed} disabled={busy}/>
          Επιβεβαιώνω την απόφαση για τον συγκεκριμένο παίκτη και την τρέχουσα άδεια (έκδοση πολιτικής 1).</label>
        <div class="actions">
          {#if record.can_approve}
            <button type="button" class="admin-primary" disabled={busy||!confirmed} onclick={()=>void run('approve')}>Έγκριση δημοσίευσης στατιστικών</button>
          {/if}
          {#if record.has_recorded_approval}
            <button type="button" class="admin-secondary" disabled={busy||!confirmed||record.revision>=2147483646} onclick={()=>void run('withdraw')}>Ανάκληση έγκρισης</button>
          {/if}
        </div>
      {:else if record.consent_revision&&!record.approved}
        <p>Η καταχώριση νέας έγκρισης δεν είναι διαθέσιμη προς το παρόν.</p>
      {/if}
    {/if}
    {#if busy}<p role="status">Επαλήθευση…</p>{/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    <button type="button" class="admin-secondary refresh" disabled={busy} onclick={()=>void run()}>Επανέλεγχος κατάστασης</button>
  {/if}
</section>
<style>
  .sporting-review{display:grid;gap:12px;min-width:0;padding:14px;border:1px solid var(--admin-border,var(--admin-line));border-radius:8px}
  .heading{display:flex;justify-content:space-between;align-items:center;text-align:start;gap:12px;width:100%;min-height:44px}
  .heading span{flex:none}
  .sporting-review p{margin:0;line-height:1.55;overflow-wrap:anywhere}
  .decisions{display:grid;gap:8px;margin:0}
  .decisions div{display:grid;gap:4px;padding-block:9px;border-bottom:1px solid var(--admin-border,var(--admin-line))}
  .decisions dt{font-size:.8rem;color:var(--admin-muted)}
  .decisions dd{margin:0;font-weight:600;overflow-wrap:anywhere}
  .confirmation{display:flex;align-items:flex-start;gap:9px;font-size:.9rem;line-height:1.5}
  .confirmation input{flex:none;width:18px;height:18px;margin-top:3px}
  .actions{display:flex;flex-wrap:wrap;gap:8px}
  .actions button,.refresh{min-height:44px;max-width:100%;white-space:normal}
  .refresh{justify-self:start}
</style>
