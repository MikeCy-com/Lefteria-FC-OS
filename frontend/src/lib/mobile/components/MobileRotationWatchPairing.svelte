<script lang="ts">
  import { tick } from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  type Action='status'|'pair'|'revoke';
  let {matchId,allowPair,training=false,request}:{matchId:string;allowPair:boolean;training?:boolean;request:(action:Action,code?:string)=>Promise<{paired:boolean;expires_at:string|null}>}=$props();
  let expanded=$state(false),paired=$state(false),expires=$state(''),code=$state('');
  let message=$state(''),problem=$state(false),pending=$state<Action|null>(null);
  let input=$state<HTMLInputElement>(),disconnect=$state<HTMLButtonElement>();
  const compact=$derived(code.replace(/[\s-]/g,'').toLowerCase());
  const valid=$derived(/^[0-9a-f]{24}$/.test(compact));
  const writing=$derived(pending==='pair'||pending==='revoke');
  let generation=0;
  function toggle(){
    if(writing)return;
    expanded=!expanded;
    if(expanded)void submit('status');
    else{generation++;pending=null;code='';message='';problem=false;paired=false;expires='';}
  }
  async function submit(action:Action) {
    if(pending||!expanded||(action==='pair'&&(!valid||!allowPair||paired))||(action==='revoke'&&!paired))return;
    const current=matchId,token=++generation;
    pending=action;message='';problem=false;
    try {
      const response=await request(action,action==='pair'?compact:undefined);
      if(matchId!==current||token!==generation)return;
      if((action==='pair'&&!response.paired)||(action==='revoke'&&response.paired))throw new Error();
      paired=response.paired;expires=response.expires_at??'';
      if(paired||action!=='status')code='';
      if(action==='pair')message=training?'Το ρολόι συνδέθηκε με την προπόνηση.':'Το ρολόι συνδέθηκε για αυτόν τον αγώνα.';
      if(action==='revoke')message='Το ρολόι αποσυνδέθηκε.';
    } catch {
      if(matchId===current&&token===generation){
        problem=true;
        message=action==='status'?'Δεν επιβεβαιώθηκε η κατάσταση του ρολογιού.':
          'Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε τη σύνδεση του ρολογιού.';
      }
    } finally {
      if(matchId===current&&token===generation){
        pending=null;
        if(!problem&&action!=='status'){
          await tick();
          (paired?disconnect:input)?.focus({preventScroll:true});
        }
      }
    }
  }
</script>

<div class="watch">
  <button type="button" class="toggle" aria-expanded={expanded} disabled={writing} onclick={toggle}>
    <MobileIcon name="clock" size={18}/> Ρολόι προπονητή <span aria-hidden="true">{expanded?'−':'+'}</span>
  </button>
  {#if expanded}
    <section aria-label="Σύνδεση ρολογιού">
      {#if pending}<p role="status">{writing?'Αναμονή επιβεβαίωσης…':'Έλεγχος σύνδεσης…'}</p>{/if}
      {#if message}<p class:problem role="status">{message}</p>{/if}
      {#if problem}
        <button type="button" onclick={()=>submit('status')}>Έλεγχος ξανά</button>
      {/if}
      {#if paired}
        <p>Συνδεδεμένο μέχρι <time datetime={expires}>{new Date(expires).toLocaleString('el-GR',{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'})}</time></p>
        <button type="button" bind:this={disconnect} disabled={!!pending||problem} onclick={()=>submit('revoke')}>Αποσύνδεση ρολογιού</button>
      {:else if allowPair}
        <form onsubmit={event=>{event.preventDefault();if(!problem)void submit('pair');}}>
          <label>Κωδικός από το ρολόι
            <input bind:this={input} bind:value={code} disabled={writing} maxlength="36" autocomplete="off"
              autocapitalize="characters" spellcheck="false" aria-invalid={!!compact&&!valid}/>
          </label>
          <p>Πληκτρολόγησε τις έξι ομάδες των τεσσάρων χαρακτήρων από το ρολόι.</p>
          {#if compact&&!valid}<p role="status">Χρειάζονται 24 χαρακτήρες από 0–9 και A–F.</p>{/if}
          <button type="submit" class="primary" disabled={!!pending||problem||!valid}>{training?'Σύνδεση με την προπόνηση':'Σύνδεση με τον αγώνα'}</button>
        </form>
        <p>{training?'Στο ρολόι θα βλέπεις τις ασκήσεις και τα διαλείμματα αυτής της προπόνησης.':'Θα μπορείς να επιβεβαιώνεις αλλαγές μόνο σε αυτόν τον αγώνα.'}</p>
      {:else}
        <p>Η σύνδεση νέου ρολογιού γίνεται την ημέρα του αγώνα.</p>
      {/if}
    </section>
  {/if}
</div>
<style>
  .watch,section,label,form{display:grid;grid-template-columns:minmax(0,1fr);gap:8px;min-width:0}
  .watch{gap:0;overflow-wrap:anywhere}
  section{padding:12px;background:var(--lf-surface);border:1px solid var(--lf-line);border-top:0}
  button,input{min-height:44px;background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);padding:8px 10px;border-radius:var(--lf-radius)}
  button{font:700 16px/1.2 var(--lf-heading);cursor:pointer}
  .toggle{display:flex;align-items:center;text-align:left;gap:8px}
  .toggle span{margin-inline-start:auto;color:var(--lf-accent);font-size:22px}
  .toggle[aria-expanded=true]{border-color:var(--lf-brand-edge)}
  input{width:100%;box-sizing:border-box;font:600 16px/1.4 var(--lf-body);text-transform:uppercase}
  p{margin:0;color:var(--lf-muted);font-size:14px;line-height:1.45}
  time,.problem{color:var(--lf-accent)}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent)}
</style>
