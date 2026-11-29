<script lang="ts">
  import {browser} from '$app/env';
  import AdminTrainingFees from './AdminTrainingFees.svelte';
  let {playerId,actorId,canWrite,onExpired,onRevoked}:{
    playerId:string;actorId:string;canWrite:boolean;
    onExpired:()=>void;onRevoked:()=>void;
  }=$props();
  let configured=$state(false),denied=$state(false);
  $effect(()=>{
    const actor=actorId,player=playerId,writable=canWrite;
    configured=false;denied=false;
    if(!browser||!actor||!player||!writable)return;
    const controller=new AbortController();
    void(async()=>{
      try{
        const response=await fetch('/api/admin/finance/payabl/status?organization_id=lefteria_fc_academy',{
          credentials:'same-origin',cache:'no-store',signal:controller.signal});
        if(controller.signal.aborted||actorId!==actor||playerId!==player||!canWrite)return;
        if(response.status===401){denied=true;onExpired();return;}
        if(response.status===403){denied=true;onRevoked();return;}
        if(!response.ok)return;
        const raw:unknown=await response.json();
        if(controller.signal.aborted||actorId!==actor||playerId!==player||!canWrite)return;
        if(!raw||typeof raw!=='object'||Array.isArray(raw))return;
        const status=raw as Record<string,unknown>;
        configured=status.provider==='payabl'&&status.environment==='sandbox'&&
          status.live_transactions===false&&status.configured===true&&status.payment_links===true;
      }catch{/* Cash and PDF remain independent of provider availability. */}
    })();
    return()=>controller.abort();
  });
  function expire(){denied=true;configured=false;onExpired();}
  function revoke(){denied=true;configured=false;onRevoked();}
</script>

{#if denied}
  <p role="alert">Η πρόσβαση στα οικονομικά άλλαξε.</p>
{:else}
  {#key actorId+':'+playerId}
    <AdminTrainingFees owner="lefteria_fc_academy" {configured} {canWrite}
      sessionId={actorId} focusPlayerId={playerId} embedded={true} onExpired={expire} onRevoked={revoke}/>
  {/key}
{/if}
