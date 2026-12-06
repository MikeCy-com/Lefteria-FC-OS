<script lang="ts">
  import {onMount} from 'svelte';
  import {validCohortRelease,validReleaseApproval,type CohortRelease} from './training-cohort-release.ts';
  const endpoint='/api/admin/hub/training-cohort-release';
  let expanded=$state(false),busy=$state(false),current=$state<CohortRelease|null>(null);
  let enabled=$state(false),approval=$state(''),attested=$state(false);
  let notice=$state(''),error=$state('');
  let generation=0;
  const changed=$derived(current?.status==='available'&&enabled!==current.enabled);
  const canSave=$derived(changed&&attested&&validReleaseApproval(approval.trim())&&!busy);
  function resetApproval(){approval='';attested=false;}
  function apply(value:CohortRelease){current=value;enabled=value.enabled;resetApproval();}
  async function request(body:Record<string,unknown>):Promise<CohortRelease>{
    const response=await fetch(endpoint,{method:'POST',credentials:'same-origin',cache:'no-store',
      headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)});
    if(!response.ok)throw new Error(response.status===409?'Οι ρυθμίσεις άλλαξαν. Απαιτείται ανανέωση.':
      response.status===503?'Η λειτουργία ή η απαιτούμενη έγκριση δεν είναι διαθέσιμη.':'Η εξουσιοδότηση ή η απόφαση δεν επιβεβαιώθηκε.');
    const data:unknown=await response.json();
    if(!validCohortRelease(data))throw new Error('Μη έγκυρη κατάσταση πρόσβασης.');
    return data;
  }
  async function load(){
    if(busy)return;
    const id=++generation;busy=true;current=null;error='';notice='';resetApproval();
    try{const data=await request({operation:'read'});if(id===generation)apply(data);}
    catch(e){if(id===generation)error=e instanceof Error?e.message:'Αποτυχία φόρτωσης.';}
    finally{if(id===generation)busy=false;}
  }
  async function save(){
    if(!current||!canSave)return;
    const prior=current,wantedEnabled=enabled;
    if(!window.confirm('Καταχώριση της συγκεκριμένης απόφασης λειτουργίας AI ζήτησης;'))return;
    const id=++generation;busy=true;error='';notice='';
    try{
      const data=await request({operation:'update',expected_revision:prior.revision,
        enabled:wantedEnabled,approval_reference:approval.trim(),attested:true});
      if(id!==generation)return;
      if(data.status!=='available'||data.revision!==prior.revision+1||
        data.enabled!==wantedEnabled)throw new Error('Η νέα κατάσταση δεν επιβεβαιώθηκε.');
      apply(data);notice='Η απόφαση καταχωρίστηκε.';
    }catch(e){if(id===generation){current=null;resetApproval();error=e instanceof Error?e.message:'Η απόφαση δεν επιβεβαιώθηκε.';}}
    finally{if(id===generation)busy=false;}
  }
  function stopDraft(){enabled=false;resetApproval();}
  onMount(()=>()=>{generation++;});
</script>
<section class="release-panel" data-testid="training-cohort-release-management">
  <header><h3>AI · Έγκριση συλλογικής εκπαιδευτικής ζήτησης</h3>
    <button type="button" disabled={busy} aria-expanded={expanded} onclick={()=>{expanded=!expanded;if(expanded)void load();else{generation++;current=null;resetApproval();}}}>
      {expanded?'Απόκρυψη':'Ρυθμίσεις AI'}</button>
  </header>
  {#if expanded}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if busy}<p role="status">Επαλήθευση…</p>{/if}
    <button type="button" disabled={busy} onclick={()=>void load()}>Ανανέωση κατάστασης</button>
    {#if current?.status==='unavailable'}<p>Δεν έχει οριστεί εγκεκριμένη παράδοση Training Hub.</p>{/if}
    {#if current?.status==='available'}
      <div class="status-grid">
        <div><span>Συλλογική εκπαιδευτική ζήτηση</span><strong>{current.enabled?'Ενεργή':'Ανενεργή'}</strong></div>
      </div>
      <p class="note">Έκδοση απόφασης #{current.revision}. Η απόφαση δεν ενεργοποιεί τον εξωτερικό πάροχο AI και δεν παρακάμπτει τον έλεγχο προστασίας παιδιών.</p>
      <fieldset disabled={busy}>
        <legend>Νέα απόφαση</legend>
        <label class="toggle"><input type="checkbox" bind:checked={enabled} onchange={resetApproval}/> Επιτρέπεται η συλλογή εκπαιδευτικής ζήτησης και η δημιουργία γενικών προσχεδίων μετά από έγκριση</label>
        {#if current.enabled}
          <button type="button" class="stop" onclick={stopDraft}>Προετοιμασία διακοπής λειτουργίας AI ζήτησης</button>
        {/if}
        {#if changed}
          <label>Αναφορά εγκεκριμένης απόφασης (UUID)
            <input bind:value={approval} oninput={()=>{attested=false;}} maxlength="36" autocomplete="off"/>
          </label>
          <label class="toggle"><input type="checkbox" bind:checked={attested}/> Επιβεβαιώνω την απόφαση και τον απαιτούμενο έλεγχο προστασίας παιδιών.</label>
          <button type="button" class="save" disabled={!canSave} onclick={()=>void save()}>Καταχώριση απόφασης</button>
        {/if}
      </fieldset>
      <p class="note">Η διακοπή διαγράφει τα ατομικά σήματα ζήτησης και αποκλείει την έναρξη νέων σχετικών εργασιών. Εργασίες που έχουν ήδη ξεκινήσει ενδέχεται να ολοκληρωθούν ως μη δημοσιευμένα προσχέδια. Η πρόσβαση στα εγκεκριμένα μαθήματα δεν αλλάζει.</p>
    {/if}
  {/if}
</section>
<style>
  .release-panel{border:1px solid var(--admin-border,var(--admin-line));padding:12px;margin-block:12px;min-width:0}
  header{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}
  h3{margin:0;font-size:16px}p{line-height:1.55;overflow-wrap:anywhere}
  .status-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,170px),1fr));gap:10px;margin:12px 0}
  .status-grid div{border:1px solid var(--admin-border,var(--admin-line));padding:12px;border-radius:8px;display:grid;gap:6px}
  .status-grid span,.note{font-size:13px}.status-grid strong{font-size:18px}
  fieldset{display:grid;gap:10px;border:0;margin:12px 0;padding:0;min-width:0}
  legend{font-weight:700;margin-bottom:8px}label{display:grid;gap:6px;font-size:14px;min-width:0}
  .toggle{display:flex;align-items:center;gap:10px}.toggle input{width:20px;height:20px;min-height:20px;flex-shrink:0}
  input,button{box-sizing:border-box;font:inherit;min-height:44px;padding:8px 12px;color:inherit;background:var(--admin-surface,var(--admin-surface));border:1px solid var(--admin-border);border-radius:6px}
  button{font-weight:700;cursor:pointer}button:disabled{opacity:.5;cursor:default}.save{background:var(--admin-gold);color:#17191d;border-color:var(--admin-accent-border)}.stop{border-color:var(--admin-error-border)}
</style>
