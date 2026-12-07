<script lang="ts">
  import { browser } from '$app/env';
  import { untrack } from 'svelte';
  import type { WebAdminSession } from './controller.ts';

  type Player = { id:string; name:string };
  let {user}:{user:WebAdminSession['user']}=$props();
  const organizations=$derived(user.organizations.filter(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'));
  let selectedOwner=$state('');
  const owner=$derived(organizations.find(o=>o.id===selectedOwner)?.id??organizations[0]?.id??'');
  let players=$state<Player[]>([]);
  let playerId=$state('');
  let report=$state('');
  let loadStatus=$state<'loading'|'ready'|'failed'>('loading');
  let publishing=$state(false), published=$state(false), publishError=$state('');
  let reload=$state(0);
  let requestId='', previousText='';
  let revision=0;

  function clearDraft() {
    revision++;
    report=''; previousText=''; requestId='';
    publishing=false; published=false; publishError='';
  }
  $effect(()=>{
    const targetOwner=owner, actor=user.id, attempt=reload;
    const abort=new AbortController();
    void actor; void attempt;
    untrack(()=>{
      clearDraft();
      players=[]; playerId=''; loadStatus='loading';
      if(!browser||!targetOwner){loadStatus='failed';return;}
      void (async()=>{
        try {
          const response=await fetch('/api/admin/club/family-report-players?'+new URLSearchParams({organization_id:targetOwner}),
            {credentials:'same-origin',cache:'no-store',signal:abort.signal,headers:{Accept:'application/json'}});
          if(!response.ok)throw new Error();
          const result=await response.json();
          if(result.organization_id!==targetOwner||!Array.isArray(result.players)||
            !result.players.every((p:Player)=>p&&typeof p.id==='string'&&p.id.length>0&&typeof p.name==='string'))throw new Error();
          if(!abort.signal.aborted){players=result.players;loadStatus='ready';}
        }catch{if(!abort.signal.aborted)loadStatus='failed';}
      })();
    });
    return ()=>abort.abort();
  });
  async function publish() {
    const target=players.find(p=>p.id===playerId), text=report.trim(), active=revision, targetOwner=owner;
    if(!target||!text||published||publishing||loadStatus!=='ready')return;
    if(previousText!==text){previousText=text;requestId=crypto.randomUUID();}
    publishing=true;publishError='';
    try {
      const response=await fetch('/api/admin/club/players/'+encodeURIComponent(target.id)+'/family-reports?'+new URLSearchParams({organization_id:targetOwner}),{
        method:'POST',credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({request_id:requestId,text})
      });
      if(!response.ok)throw new Error();
      const receipt=await response.json();
      if(receipt.organization_id!==targetOwner||receipt.player_id!==target.id||typeof receipt.id!=='string')throw new Error();
      if(active===revision)published=true;
    }catch{if(active===revision)publishError='Η κοινοποίηση δεν επιβεβαιώθηκε. Δοκιμάστε ξανά.';}
    finally{if(active===revision)publishing=false;}
  }
</script>

<section class="admin-panel" data-testid="admin-coach-family-reports">
  <h2>Αναφορά προς την οικογένεια</h2>
  {#if organizations.length>1}
    <label>Οργανισμός <select value={owner} disabled={publishing} onchange={e=>selectedOwner=e.currentTarget.value}>
      {#each organizations as org (org.id)}<option value={org.id}>{org.name}</option>{/each}
    </select></label>
  {/if}
  {#if loadStatus==='loading'}<p role="status">Φόρτωση αθλητών…</p>
  {:else if loadStatus==='failed'}<p role="alert">Οι αθλητές δεν είναι διαθέσιμοι.</p>
    <button type="button" onclick={()=>reload++}>Δοκιμάστε ξανά</button>
  {:else if !players.length}<p>Δεν υπάρχουν αθλητές που έχουν ανατεθεί σε εσάς για αυτόν τον οργανισμό.</p>
  {:else}
    <form onsubmit={e=>{e.preventDefault();void publish();}}>
      <label>Αθλητής
        <select value={playerId} required disabled={publishing} onchange={e=>{clearDraft();playerId=e.currentTarget.value;}}>
          <option value="">Επιλέξτε αθλητή</option>
          {#each players as player (player.id)}<option value={player.id}>{player.name}</option>{/each}
        </select>
      </label>
      {#if playerId}
        {#if published}
          <p role="status">Η αναφορά κοινοποιήθηκε στους συνδεδεμένους κηδεμόνες του αθλητή {players.find(p=>p.id===playerId)?.name}.</p>
          <button type="button" onclick={clearDraft}>Νέα αναφορά</button>
        {:else}
          <label>Κείμενο αναφοράς <textarea bind:value={report} disabled={publishing} required maxlength="1600" rows="5"></textarea></label>
          <p>Οι συνδεδεμένοι κηδεμόνες του αθλητή {players.find(p=>p.id===playerId)?.name} θα δουν αυτό το κείμενο στο προφίλ του.</p>
          <button class="admin-primary" type="submit" disabled={publishing||!report.trim()}>{publishing?'Κοινοποίηση…':'Κοινοποίηση στους κηδεμόνες'}</button>
        {/if}
      {/if}
      {#if publishError}<p class="admin-error" role="alert">{publishError}</p>{/if}
    </form>
  {/if}
</section>
<style>
  section,form,label {display:grid;gap:.7rem}
  section {max-width:48rem}
  form button {justify-self:start}
  textarea,select {width:100%;min-width:0}
</style>
