<script lang="ts">
  import {onMount} from 'svelte';
  type Result=Record<string,unknown>;
  type Policy={version:number;season_start:string;season_end:string;age_reference_date:string;
    enabled:boolean;fan_requested:boolean;state:string;can_approve:boolean;bands:string[]};
  let {request,onChanged}:{request:(body:Result)=>Promise<Result>;onChanged:()=>void}=$props();
  const ages=Array.from({length:13},(_,i)=>i+6);
  const options=['U6','U8','U10','U12','U14','U16','U18'];
  const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  const validCase=(s:string)=>uuid.test(s)&&s!=='00000000-0000-0000-0000-000000000000';
  let policies=$state<Policy[]>([]),active=$state<number|null>(null),selected=$state(0);
  let start=$state(''),end=$state(''),reference=$state(''),bands=$state<string[]>(ages.map(()=>'')),fan=$state(false);
  let approval=$state(''),fanApproval=$state(''),attested=$state(false);
  let busy=$state(false),error=$state(''),notice=$state(''),expanded=$state(false);
  let generation=0;
  const current=$derived(policies.find(p=>p.version===selected));
  const prepareValid=$derived(active!==null&&start!==''&&end!==''&&reference!==''&&
    start<end&&reference>=start&&reference<=end&&bands.length===13&&bands.every(b=>options.includes(b)));
  const activateValid=$derived(active!==null&&current?.state==='prepared'&&current.can_approve&&
    attested&&validCase(approval.trim())&&(!current.fan_requested||
      (validCase(fanApproval.trim())&&approval.trim().toLowerCase()!==fanApproval.trim().toLowerCase())));
  function resetApproval(){approval='';fanApproval='';attested=false;}
  function parse(data:Result){
    if(data.status!=='policies'||typeof data.active_version!=='number'||!Number.isInteger(data.active_version)||
      data.active_version<0||!Array.isArray(data.policies)||data.policies.length>26)throw new Error();
    const rows=data.policies as unknown[];
    if(!rows.every(row=>{
      if(!row||typeof row!=='object')return false;
      const p=row as Policy;
      return Number.isInteger(p.version)&&p.version>0&&typeof p.season_start==='string'&&
        typeof p.season_end==='string'&&typeof p.age_reference_date==='string'&&
        typeof p.enabled==='boolean'&&typeof p.fan_requested==='boolean'&&typeof p.can_approve==='boolean'&&
        ['active','prepared','retired','historical'].includes(p.state)&&
        Array.isArray(p.bands)&&p.bands.length<=13&&p.bands.every(b=>options.includes(b));
    }))throw new Error();
    const next=rows as Policy[];
    if(next.filter(p=>p.enabled).length!==(data.active_version===0?0:1)||
      (data.active_version!==0&&!next.some(p=>p.enabled&&p.version===data.active_version)))throw new Error();
    policies=next;active=data.active_version;
    if(!next.some(p=>p.version===selected))selected=active||next[0]?.version||0;
    resetApproval();
  }
  async function load(){
    if(busy)return;
    const id=++generation;busy=true;error='';
    try{const data=await request({operation:'policy_list'});if(id===generation)parse(data);}
    catch{if(id===generation){active=null;policies=[];resetApproval();error='Δεν φορτώθηκαν οι πολιτικές. Δοκιμάστε ξανά.';}}
    finally{if(id===generation)busy=false;}
  }
  onMount(()=>()=>{generation++;});
  async function submit(action:'prepare'|'activate'|'disable'){
    if(busy||active===null)return;
    if(action==='prepare'&&!prepareValid||action==='activate'&&!activateValid||
      action==='disable'&&(!current?.enabled||current.version!==active))return;
    if(action!=='prepare'&&!window.confirm(action==='activate'?
      'Ενεργοποίηση της συγκεκριμένης εγκεκριμένης έκδοσης και απόσυρση της προηγούμενης;':
      'Απενεργοποίηση της ενεργής πολιτικής; Το ιστορικό παραμένει.'))return;
    const id=++generation;busy=true;error='';notice='';
    const body:Result={operation:'policy_'+action,expected_active_version:active,
      ...(action==='prepare'?{season_start:start,season_end:end,age_reference_date:reference,bands:[...bands],fan_requested:fan}:
        {policy_version:current!.version,attested:true,...(action==='activate'?
          {case_reference:approval.trim(),...(current!.fan_requested?{fan_case_reference:fanApproval.trim()}: {})}:{})})};
    try{
      const data=await request(body);
      if(id!==generation)return;
      if(data.status!==(action==='prepare'?'prepared':action==='activate'?'activated':'disabled')||
        typeof data.version!=='number'||!Number.isInteger(data.version)||data.version<1)throw new Error();
      notice=action==='prepare'?'Η νέα έκδοση αποθηκεύτηκε ανενεργή. Απαιτείται δεύτερος Super Admin.':
        action==='activate'?'Η εγκεκριμένη έκδοση ενεργοποιήθηκε.':'Η πολιτική απενεργοποιήθηκε.';
      selected=data.version;
      if(action==='prepare'){start='';end='';reference='';bands=ages.map(()=> '');fan=false;}
      resetApproval();onChanged();
      const refreshed=await request({operation:'policy_list'});if(id===generation)parse(refreshed);
    }catch{if(id===generation){active=null;policies=[];resetApproval();error='Η κατάσταση δεν επιβεβαιώθηκε. Φορτώστε ξανά πριν επαναλάβετε.';}}
    finally{if(id===generation)busy=false;}
  }
</script>

<section class="policy-panel" data-testid="training-age-policy-management">
  <h3>Ηλικιακές πολιτικές Training Hub</h3>
  <button type="button" disabled={busy} aria-expanded={expanded} onclick={()=>{expanded=!expanded;if(expanded)void load();}}>{expanded?'Απόκρυψη':'Διαχείριση πολιτικών'}</button>
  {#if expanded}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    <p>Ενεργή έκδοση: {active===null?'—':active===0?'Καμία':active}</p>
    <button type="button" disabled={busy} onclick={()=>void load()}>Ανανέωση</button>
    {#if policies.length}
      <label>Τελευταίες εκδόσεις<select bind:value={selected} disabled={busy} onchange={resetApproval}>
        {#each policies as p}<option value={p.version}>#{p.version} · {p.season_start} – {p.season_end} · {p.state==='active'?'Ενεργή':p.state==='prepared'?'Προς έγκριση':p.state==='retired'?'Αποσυρμένη':'Ιστορική'}</option>{/each}
      </select></label>
    {/if}
    {#if current}
      <p>Ημερομηνία αναφοράς: {current.age_reference_date} · Συνδρομητές: {current.fan_requested?'Ναι':'Όχι'}</p>
      <div class="age-grid">{#each current.bands as value,i}<span>{i+6} ετών: <strong>{value}</strong></span>{/each}</div>
      {#if current.state==='prepared'}
        {#if current.can_approve}
          <fieldset disabled={busy}>
            <legend>Ανεξάρτητη έγκριση έκδοσης #{current.version}</legend>
            <label>Αναφορά εγκεκριμένης πολιτικής (UUID)<input bind:value={approval} oninput={()=>attested=false} maxlength="36" autocomplete="off"/></label>
            {#if current.fan_requested}<label>Ξεχωριστή έγκριση προστασίας συνδρομητών (UUID)<input bind:value={fanApproval} oninput={()=>attested=false} maxlength="36" autocomplete="off"/></label>{/if}
            <label class="attest"><input type="checkbox" bind:checked={attested}/> Επιβεβαιώνω την ανεξάρτητη έγκριση της ακριβούς έκδοσης και των αντιστοιχίσεων.</label>
            <button type="button" disabled={!activateValid||busy} onclick={()=>void submit('activate')}>Έγκριση και ενεργοποίηση</button>
          </fieldset>
        {:else}<p>Απαιτείται διαφορετικός εξουσιοδοτημένος Super Admin.</p>{/if}
      {:else if current.enabled}
        <button type="button" disabled={busy||active!==current.version} onclick={()=>void submit('disable')}>Απενεργοποίηση</button>
      {/if}
    {/if}
    <fieldset disabled={busy||active===null}>
      <legend>Προετοιμασία νέας έκδοσης</legend>
      <label>Έναρξη περιόδου<input type="date" bind:value={start}/></label>
      <label>Λήξη περιόδου<input type="date" bind:value={end}/></label>
      <label>Ημερομηνία αναφοράς ηλικίας<input type="date" bind:value={reference}/></label>
      <div class="age-grid">{#each ages as age,i}<label>{age} ετών<select bind:value={bands[i]}>
        <option value="">Επιλογή</option>{#each options as option}<option value={option}>{option}</option>{/each}
      </select></label>{/each}</div>
      <label class="attest"><input type="checkbox" bind:checked={fan}/> Η έκδοση ζητά ξεχωριστή έγκριση για συνδρομητές.</label>
      <button type="button" disabled={!prepareValid||busy} onclick={()=>void submit('prepare')}>Αποθήκευση ανενεργής έκδοσης</button>
    </fieldset>
  {/if}
</section>
<style>
  .policy-panel{border:1px solid var(--admin-border,var(--admin-line));padding:12px;margin-block:12px;min-width:0}
  h3{margin:0 0 10px;font-size:16px}p{overflow-wrap:anywhere;line-height:1.5}
  fieldset{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:10px;border:0;padding:12px 0;margin:0;min-width:0}
  legend{font-weight:700}label{display:grid;gap:5px;min-width:0;font-size:14px}
  .age-grid{grid-column:1/-1;display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,100px),1fr));gap:8px;margin-block:8px}
  input,select,button{box-sizing:border-box;min-width:0;min-height:44px;font:inherit;padding:8px;border:1px solid var(--admin-border);background:var(--admin-surface,var(--admin-surface));color:inherit}
  button{font-weight:700;cursor:pointer}button:disabled{opacity:.5;cursor:default}
  .attest{grid-column:1/-1;display:flex;align-items:center;gap:8px}.attest input{width:20px;flex-shrink:0}
</style>
