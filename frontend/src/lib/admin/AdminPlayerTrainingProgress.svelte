<script lang="ts">
  import {onMount} from 'svelte';
  import {educationalCatalog} from '../mobile/training-achievements.ts';
  import {validPlayerTrainingProgress,type PlayerTrainingProgress} from './player-training-progress.ts';
  import AdminPlayerTrainingUnitTiming from './AdminPlayerTrainingUnitTiming.svelte';
  import AdminPlayerTrainingUnitHistory from './AdminPlayerTrainingUnitHistory.svelte';
  let {playerId,actorId,onExpired}:{playerId:string;actorId:string;onExpired:()=>void}=$props();
  let progress=$state<PlayerTrainingProgress|null>(null),loading=$state(false),error=$state('');
  let timingAllowed=$state(false),timingContextRevision=$state(0);
  let alive=false,epoch=0,request:AbortController|null=null;
  function clear(){epoch++;request?.abort();request=null;progress=null;loading=false;error='';}
  function deny(){clear();timingAllowed=false;timingContextRevision++;error='Δεν επιτρέπεται η προβολή της εκπαιδευτικής προόδου.';}
  function expired(){clear();timingAllowed=false;timingContextRevision++;onExpired();}
  async function refresh(){
    clear();
    if(!alive||document.hidden||!actorId||!playerId)return;
    const id=epoch,player=playerId,actor=actorId;
    const current=new AbortController();request=current;loading=true;
    const valid=()=>alive&&!document.hidden&&epoch===id&&!current.signal.aborted&&playerId===player&&actorId===actor;
    try{
      const response=await fetch('/api/admin/hub/players/'+encodeURIComponent(player)+'/training-progress',{
        credentials:'same-origin',cache:'no-store',signal:current.signal,headers:{Accept:'application/json'}});
      if(!valid())return;
      if(response.status===401){expired();return;}
      if(response.status===403){deny();return;}
      if(!response.ok){error='Η εκπαιδευτική πρόοδος δεν είναι διαθέσιμη.';return;}
      const data:unknown=await response.json();
      if(!valid())return;
      if(!validPlayerTrainingProgress(data,player)){error='Η εκπαιδευτική πρόοδος δεν επαληθεύτηκε.';return;}
      progress=data;timingAllowed=true;
    }catch{if(valid())error='Η φόρτωση της εκπαιδευτικής προόδου απέτυχε.';}
    finally{if(valid()){loading=false;request=null;}}
  }
  function visible(){if(document.hidden)clear();else void refresh();}
  function focus(){if(!loading&&!document.hidden)void refresh();}
  onMount(()=>{
    alive=true;void refresh();
    document.addEventListener('visibilitychange',visible);window.addEventListener('focus',focus);
    const timer=window.setInterval(focus,30000);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visible);window.removeEventListener('focus',focus);window.clearInterval(timer);};
  });
</script>
<section class="training-progress" data-testid="admin-player-training-progress" aria-busy={loading}>
  <header><div><p class="kicker">TRAINING HUB · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ</p><h3>Εκπαιδευτική πρόοδος</h3></div>
    <button type="button" class="admin-secondary" disabled={loading} onclick={()=>void refresh()}>Ανανέωση</button></header>
  {#if loading}<p role="status">Επαλήθευση πρόσβασης…</p>
  {:else if error}<p role="status">{error}</p>
  {:else if progress?.status==='not_enrolled'}<p>Δεν έχει ξεκινήσει η εκπαιδευτική διαδρομή.</p>
  {:else if progress?.status==='available'}
    <div class="summary" data-testid="admin-training-progress-count">
      <strong>{progress.items.filter(item=>item.earned).length} / {educationalCatalog.length}</strong><span>Εκπαιδευτικά επιτεύγματα</span>
    </div>
    <div class="badges">
      {#each progress.items as badge,i (badge.code)}
        <article class:earned={badge.earned} data-testid={'admin-educational-badge-'+badge.code}>
          <div class="badge-heading"><span aria-hidden="true">{badge.earned?'✓':'○'}</span><strong>{educationalCatalog[i].title}</strong></div>
          <p>{badge.earned?'Ολοκληρώθηκε':'Σε εξέλιξη'} · {badge.progress}/{badge.target}</p>
          <meter min="0" max={badge.target} value={badge.progress} aria-label={educationalCatalog[i].title}>{badge.progress}/{badge.target}</meter>
          <small>{educationalCatalog[i].instruction}</small>
        </article>
      {/each}
    </div>
  {/if}
  <p class="note">Μόνο επαληθευμένη ψηφιακή μάθηση. Δεν αποτελεί αγωνιστική αξιολόγηση ή τρόπαιο.</p>
  <AdminPlayerTrainingUnitTiming {playerId} {actorId} canView={timingAllowed} contextRevision={timingContextRevision} onExpired={expired} onRevoked={deny}/>
  <AdminPlayerTrainingUnitHistory {playerId} {actorId} canView={timingAllowed} contextRevision={timingContextRevision} onExpired={expired} onRevoked={deny}/>
</section>
<style>
  .training-progress{min-width:0;margin-block:14px;padding:16px;border:1px solid var(--admin-line);border-radius:12px}
  header{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap}
  h3{margin:4px 0;font-size:20px}.kicker{color:var(--admin-accent);font-weight:700;font-size:11px;letter-spacing:.08em;margin:0}
  .summary{display:flex;align-items:center;gap:12px;padding:12px 0}.summary strong{font-size:28px;font-variant-numeric:tabular-nums}
  .badges{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,190px),1fr));gap:10px}
  article{display:grid;gap:8px;min-width:0;border:1px solid var(--admin-border);border-radius:8px;padding:12px}
  article.earned{border-color:var(--admin-accent-border)}.badge-heading{display:flex;gap:8px;align-items:center;overflow-wrap:anywhere}
  article.earned .badge-heading span{color:var(--admin-accent)}article p{margin:0;font-size:13px}meter{width:100%;accent-color:var(--admin-accent)}
  small,.note{font-size:12px;line-height:1.5;overflow-wrap:anywhere}
</style>
