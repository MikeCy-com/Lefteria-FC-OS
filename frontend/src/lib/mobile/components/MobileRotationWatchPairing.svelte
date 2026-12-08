<script lang="ts">
  type Action='status'|'pair'|'revoke';
  let {matchId,allowPair,training=false,request}:{matchId:string;allowPair:boolean;training?:boolean;request:(action:Action,code?:string)=>Promise<{paired:boolean;expires_at:string|null}>}=$props();
  let expanded=$state(false),paired=$state(false),expires=$state(''),code=$state(''),message=$state(''),busy=$state(false);
  const compact=$derived(code.replace(/[\s-]/g,'').toLowerCase());
  async function submit(action:Action) {
    if(busy)return;
    const current=matchId;
    busy=true;message='';
    try {
      const response=await request(action,action==='pair'?compact:undefined);
      if(matchId!==current)return;
      paired=response.paired;expires=response.expires_at??'';
      if(action!=='status')code='';
      message=paired?(training?'Το ρολόι συνδέθηκε με την προπόνηση.':'Το ρολόι συνδέθηκε για αυτόν τον αγώνα.'):action==='revoke'?'Το ρολόι αποσυνδέθηκε.':'';
    } catch {
      if(matchId===current)message='Η σύνδεση δεν ολοκληρώθηκε. Ελέγξτε τον κωδικό και την ενεργή σύνδεση του προπονητή.';
    } finally {if(matchId===current)busy=false;}
  }
</script>
<button type="button" aria-expanded={expanded} onclick={()=>{expanded=!expanded;if(expanded)void submit('status');}}>Ρολόι προπονητή</button>
{#if expanded}
  <section aria-label="Σύνδεση ρολογιού">
    {#if paired}
      <p>Συνδεδεμένο μέχρι {new Date(expires).toLocaleTimeString('el-GR',{hour:'2-digit',minute:'2-digit'})}.</p>
      <button type="button" disabled={busy} onclick={()=>submit('revoke')}>Αποσύνδεση ρολογιού</button>
    {:else if allowPair}
      <label>Κωδικός από το ρολόι
        <input bind:value={code} maxlength="36" autocomplete="off" autocapitalize="characters" spellcheck="false"/>
      </label>
      <p>Πληκτρολογήστε τις έξι ομάδες του κωδικού που εμφανίζεται στο ρολόι σας. {training?'Το ρολόι θα εμφανίζει τις ασκήσεις και τα διαλείμματα αυτής της προπόνησης.':'Η σύνδεση επιτρέπει την επιβεβαίωση αλλαγών μόνο σε αυτόν τον αγώνα.'}</p>
      <button type="button" disabled={busy||!/^[0-9a-f]{24}$/.test(compact)} onclick={()=>submit('pair')}>{training?'Σύνδεση με την προπόνηση':'Σύνδεση με τον αγώνα'}</button>
    {:else}
      <p>Η σύνδεση νέου ρολογιού γίνεται την ημέρα του αγώνα.</p>
    {/if}
    {#if message}<p role="status">{message}</p>{/if}
  </section>
{/if}
<style>
  section,label{display:grid;gap:.5rem}section{padding:.75rem 0}button,input{font:inherit;min-height:44px}
  input{width:100%;box-sizing:border-box}p{margin:.25rem 0}
</style>
