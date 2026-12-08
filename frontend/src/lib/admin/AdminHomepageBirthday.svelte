<script lang="ts">
  import { onMount } from 'svelte';
  let {owner,playerId,onExpired,onRevoked}:{owner:string;playerId:string;onExpired:()=>void;onRevoked:()=>void}=$props();
  let revision=$state<number|null>(null),consented=$state(false),birthDate=$state(''),fromProfile=$state(false);
  let busy=$state(false),notice=$state('');
  const path=$derived('/api/admin/football/players/'+encodeURIComponent(playerId)+'/birthday-publication?'+new URLSearchParams({organization_id:owner}));
  let controller=new AbortController();

  async function sync(save:boolean) {
    if(busy)return;
    busy=true;notice='';
    try {
      const response=await fetch(path,{method:save?'PUT':'GET',credentials:'same-origin',cache:'no-store',signal:controller.signal,
        ...(save?{headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify({
          expected_revision:revision,consented,birth_date:fromProfile?null:birthDate||null})}:{})});
      if(response.status===401){onExpired();return}
      if(response.status===403){onRevoked();return}
      if(response.status===409){revision=null;throw Error('Η ρύθμιση άλλαξε. Φόρτωσε την τελευταία έκδοση.')}
      if(!response.ok)throw Error('Η ρύθμιση γενεθλίων δεν είναι διαθέσιμη.');
      const data=await response.json();
      if(data.player_id!==playerId||data.organization_id!==owner||!Number.isSafeInteger(data.revision)||
        typeof data.consented!=='boolean'||typeof data.from_profile!=='boolean'||
        !(data.birth_date===null||/^\d{4}-\d{2}-\d{2}$/.test(data.birth_date)))throw Error('Η απόκριση δεν επαληθεύτηκε.');
      revision=data.revision;consented=data.consented;birthDate=data.birth_date??'';fromProfile=data.from_profile;
      if(save)notice=consented?'Η ευχή θα εμφανίζεται στην αρχική τον μήνα γενεθλίων.':'Η ευχή αφαιρέθηκε από την αρχική.';
    }catch(error){if(!controller.signal.aborted)notice=error instanceof Error?error.message:'Η ρύθμιση δεν φορτώθηκε.';}
    finally{if(!controller.signal.aborted)busy=false;}
  }
  onMount(()=>{void sync(false);return ()=>controller.abort()});
</script>

<section class="admin-panel" aria-label="Γενέθλια στην αρχική">
  <h4>Γενέθλια στην αρχική σελίδα</h4>
  <p>Η ευχή εμφανίζει όνομα, ημέρα και μήνα. Για τους παίκτες της Ακαδημίας εμφανίζεται μόνο το μικρό όνομα.</p>
  {#if revision!==null}
    <label>Ημερομηνία γέννησης<input type="date" bind:value={birthDate} disabled={fromProfile||busy} /></label>
    {#if fromProfile}<small>Από το προφίλ του παίκτη.</small>{/if}
    <label><input type="checkbox" bind:checked={consented} disabled={busy} />
      Έχω καταγράψει τη συγκατάθεση του ενήλικου παίκτη ή, για ανήλικο παίκτη, του κηδεμόνα του για τη δημόσια ευχή.</label>
    <button type="button" disabled={busy||(consented&&!birthDate)} onclick={()=>sync(true)}>Αποθήκευση προβολής</button>
  {:else if !busy && notice}<button type="button" onclick={()=>sync(false)}>Επαναφόρτωση</button>{/if}
  {#if busy}<p role="status">Παρακαλώ περίμενε…</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
</section>
