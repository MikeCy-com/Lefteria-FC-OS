<script lang="ts">
  import { onDestroy } from 'svelte';
  import { browser } from '$app/env';
  import {readFamilyVisibility,confirmedFamilyVisibility} from './goal-family-visibility.ts';

  type Goal = { id:string; version:number; title:string; progress:number; status:string; target_date:string|null };
  let {playerId,goal,onExpired,onRevoked,onRefresh}:{
    playerId:string; goal:Goal; onExpired:()=>void; onRevoked:()=>void; onRefresh:()=>void;
  }=$props();

  const owner='lefteria_fc_academy';
  const base=$derived('/api/admin/club/players/'+encodeURIComponent(playerId)+'/development-goals');
  const query='?organization_id='+owner;
  let phase=$state<'loading'|'ready'|'saving'|'failed'|'stale'>('loading');
  let shared=$state(false), sharingVersion=$state(0), error=$state(''), notice=$state('');
  let attempt=$state(0), requestId='';
  let disposed=false;
  onDestroy(()=>{disposed=true;});

  function denied(response:Response){
    if(response.status===401){onExpired();return true;}
    if(response.status===403){onRevoked();return true;}
    return false;
  }
  $effect(()=>{
    const endpoint=base+'/family-sharing'+query, target=playerId, id=goal.id, version=goal.version;
    void attempt;
    if(!browser)return;
    const controller=new AbortController();
    phase='loading';error='';notice='';requestId='';
    void(async()=>{
      try{
        const response=await fetch(endpoint,{credentials:'same-origin',cache:'no-store',
          signal:controller.signal,headers:{Accept:'application/json'}});
        if(controller.signal.aborted||denied(response))return;
        if(!response.ok)throw Error();
        const data:unknown=await response.json();
        if(controller.signal.aborted)return;
        const current=readFamilyVisibility(data,target,id,version);
        if(current.stale){phase='stale';return;}
        shared=current.shared;sharingVersion=current.sharingVersion;
        phase='ready';
      }catch{if(!controller.signal.aborted){phase='failed';error='Η κατάσταση κοινοποίησης δεν φορτώθηκε.';}}
    })();
    return ()=>controller.abort();
  });

  async function changeVisibility(){
    if(phase!=='ready')return;
    const next=!shared, previous=sharingVersion, target=playerId, id=goal.id, version=goal.version;
    if(!requestId)requestId=crypto.randomUUID();
    phase='saving';error='';notice='';
    try{
      const response=await fetch(base+'/'+encodeURIComponent(id)+'/family-sharing'+query,{
        method:'PUT',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({request_id:requestId,expected_goal_version:version,expected_sharing_version:previous,shared:next})
      });
      if(disposed||denied(response))return;
      if(response.status===409){phase='stale';return;}
      if(!response.ok)throw Error();
      const receipt:unknown=await response.json();
      if(disposed)return;
      if(!confirmedFamilyVisibility(receipt,target,id,version,previous,next))throw Error();
      shared=next;sharingVersion=previous+1;requestId='';phase='ready';
      notice=next?'Ο στόχος κοινοποιήθηκε.':'Η κοινοποίηση ανακλήθηκε.';
    }catch{
      if(!disposed){phase='ready';error='Η αλλαγή δεν επιβεβαιώθηκε. Δοκιμάστε ξανά.';}
    }
  }
</script>

<section class="sharing" aria-label="Κοινοποίηση αθλητικού στόχου" data-testid="goal-family-sharing">
  {#if phase==='loading'}<p role="status">Έλεγχος κοινοποίησης…</p>
  {:else if phase==='stale'}<p role="alert">Ο στόχος ή η κοινοποίησή του άλλαξε.</p>
    <button type="button" class="admin-secondary" onclick={onRefresh}>Ανανέωση στόχων</button>
  {:else if phase==='failed'}<p role="alert">{error}</p><button type="button" class="admin-secondary" onclick={()=>attempt++}>Δοκιμάστε ξανά</button>
  {:else}
    <p><strong>{shared?'Κοινοποιημένος στόχος':'Ιδιωτικός στόχος'}</strong></p>
    <p>Ο παίκτης και οι συνδεδεμένοι κηδεμόνες του {shared?'βλέπουν':'θα βλέπουν'} αυτά τα στοιχεία:</p>
    <p class="preview">{goal.title} · {goal.progress}% · {goal.status==='completed'?'Ολοκληρώθηκε':'Σε εξέλιξη'}{goal.target_date?' · '+goal.target_date:''}</p>
    <p>Μετά από αλλαγή στον στόχο χρειάζεται νέα κοινοποίηση.</p>
    <button type="button" class="admin-secondary" disabled={phase==='saving'} onclick={changeVisibility}>
      {phase==='saving'?'Αποθήκευση…':shared?'Ανάκληση κοινοποίησης':'Κοινοποίηση στον παίκτη και στους κηδεμόνες'}
    </button>
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
  {/if}
</section>
<style>
  .sharing{display:grid;gap:8px;border-inline-start:2px solid var(--admin-accent);padding:4px 12px}
  .sharing p{margin:0;overflow-wrap:anywhere}
  .sharing button{justify-self:start}
  .preview{font-weight:650}
</style>
