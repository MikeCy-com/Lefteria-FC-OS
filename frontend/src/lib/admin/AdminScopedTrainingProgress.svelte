<script lang="ts">
  import {onMount} from 'svelte';
  import {validScopedTrainingProgress,type ScopedTrainingProgress,type StaffProgressScope} from './scoped-training-progress.ts';
  let {playerId,groupId,actorId,scope,onExpired}:{playerId:string;groupId:string;actorId:string;scope:StaffProgressScope;onExpired:()=>void}=$props();
  let data=$state<ScopedTrainingProgress|null>(null),loading=$state(false),error=$state('');
  let alive=false,epoch=0,request:AbortController|null=null;
  function clear(){epoch++;request?.abort();request=null;data=null;loading=false;error='';}
  async function refresh(){
    clear();
    if(!alive||document.hidden||!actorId||!groupId||!playerId)return;
    const id=epoch,player=playerId,group=groupId,actor=actorId,expectedScope=scope;
    const current=new AbortController();request=current;loading=true;
    const valid=()=>alive&&!document.hidden&&epoch===id&&!current.signal.aborted&&playerId===player&&groupId===group&&actorId===actor&&scope===expectedScope;
    try{
      const response=await fetch('/api/admin/hub/groups/'+encodeURIComponent(group)+'/players/'+encodeURIComponent(player)+'/training-progress',{
        credentials:'same-origin',cache:'no-store',signal:current.signal,headers:{Accept:'application/json'}});
      if(!valid())return;
      if(response.status===401){clear();onExpired();return;}
      if(!response.ok){error=response.status===403?'Δεν επιτρέπεται η προβολή της προόδου.':'Η εκπαιδευτική πρόοδος δεν είναι διαθέσιμη.';return;}
      const raw:unknown=await response.json();
      if(!valid())return;
      if(!validScopedTrainingProgress(raw,player,group,expectedScope)){error='Μη επαληθευμένη εκπαιδευτική πρόοδος.';return;}
      data=raw;
    }catch{if(valid())error='Η φόρτωση της εκπαιδευτικής προόδου απέτυχε.';}
    finally{if(valid()){loading=false;request=null;}}
  }
  function visible(){if(document.hidden)clear();else void refresh();}
  function focus(){if(!loading&&!document.hidden)void refresh();}
  onMount(()=>{
    alive=true;void refresh();document.addEventListener('visibilitychange',visible);window.addEventListener('focus',focus);
    const timer=window.setInterval(focus,30000);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visible);window.removeEventListener('focus',focus);window.clearInterval(timer);};
  });
</script>
<section class="scoped-progress" data-testid="admin-scoped-training-progress" aria-busy={loading}>
  <header><div><p class="kicker">TRAINING HUB · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ</p><h4>Πρόοδος {scope==='group'?'τμήματος':'τοποθεσίας'}</h4></div>
    <button type="button" class="admin-secondary" disabled={loading} onclick={()=>void refresh()}>Ανανέωση</button></header>
  {#if loading}<p role="status">Επαλήθευση πρόσβασης…</p>
  {:else if error}<p role="status">{error}</p>
  {:else if data}
    <div class="metrics">
      {#each [{label:'Διαθέσιμες ενότητες',value:data.released_units},{label:'Ολοκληρωμένα μαθήματα',value:data.completed_lessons},{label:'Αξιολογημένες ενότητες',value:data.assessed_units},{label:'Ενότητες Football IQ',value:data.practice_units}] as item (item.label)}
        <div><strong>{item.value}</strong><span>{item.label}</span></div>
      {/each}
    </div>
    {#if data.released_units===0}<p>Δεν υπάρχουν ενότητες με επαληθευμένη προέλευση σε αυτό το πεδίο πρόσβασης.</p>{/if}
  {/if}
  <p class="note">Μόνο επαληθευμένη δραστηριότητα του επιτρεπόμενου {scope==='group'?'τμήματος':'χώρου'}. Δεν εμφανίζονται συνολικά επιτεύγματα, ιδιωτικές απαντήσεις ή αγωνιστικά τρόπαια.</p>
</section>
<style>
  .scoped-progress{min-width:0;margin:12px 0;padding:14px;border:1px solid var(--admin-line);border-radius:10px}
  header{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap}
  .kicker{color:var(--admin-accent);font-weight:700;font-size:11px;letter-spacing:.06em;margin:0}
  h4{margin:4px 0;font-size:18px}.metrics{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr));gap:8px;margin:12px 0}
  .metrics div{display:grid;gap:4px;border:1px solid var(--admin-border);padding:10px;border-radius:6px;min-width:0}
  .metrics strong{font-size:25px;font-variant-numeric:tabular-nums;color:var(--admin-accent)}.metrics span,.note{font-size:12px;overflow-wrap:anywhere;line-height:1.5}
</style>
