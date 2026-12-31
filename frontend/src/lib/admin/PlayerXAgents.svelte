<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {HubOrganization} from './hub-editorial.ts';
  import {
    agentBoard,agentTopics,draftHref,pendingRun,runLabels,validAges,
    type AgentBoard,type AgentTopic,type SchoolAgent
  } from './playerx-agents.ts';

  let {organizationId,canWrite,onExpired,onRevoked}:{
    organizationId:HubOrganization; canWrite:boolean; onExpired:()=>void; onRevoked:()=>void;
  }=$props();

  let board=$state<AgentBoard|null>(null);
  let selected=$state<AgentTopic>('confidence');
  let current=$derived(board?.agents.find(item=>item.agent===selected));
  let enabled=$state(false), language=$state<'el'|'en'>('el');
  let minimum=$state<number|undefined>(10), maximum=$state<number|undefined>(12);
  let busy=$state(false), notice=$state(''), error=$state('');
  let dirty=$derived(!!current && (enabled!==current.enabled || minimum!==current.age_min ||
    maximum!==current.age_max || language!==current.language));
  export function hasUnsavedSettings(){return dirty;}
  const pending=new AbortController();
  const date=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});

  function populate(row:SchoolAgent){
    selected=row.agent;
    enabled=row.enabled; minimum=row.age_min; maximum=row.age_max; language=row.language;
  }

  function choose(row:SchoolAgent){
    if(busy||row.agent===selected)return;
    if(dirty&&!window.confirm('Να απορριφθούν οι αλλαγές που δεν αποθήκευσες;'))return;
    populate(row);
    notice='';error='';
  }

  async function sync(action:'read'|'settings'|'run'='read',automatic=false){
    if(busy||pending.signal.aborted)return;
    const owner=organizationId, row=current;
    if(action==='read' && dirty)return;
    if(action!=='read'&&(!canWrite||!row||board?.organization_id!==owner))return;
    if(action==='settings'&&(!dirty||!validAges(minimum,maximum)))return;
    if(action==='run'&&(!row?.enabled||dirty||pendingRun(row)))return;
    busy=true;error='';
    if(!automatic)notice='';
    const live=()=>!pending.signal.aborted&&organizationId===owner;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,redirect:'error' as const,cache:'no-store' as const,
      signal:AbortSignal.any([pending.signal,AbortSignal.timeout(15000)])};
    const query={organization_id:owner};
    const command={...options,headers:{'X-Lefteria-Admin':'1'},params:{query,path:{agent:selected}}};
    try {
      const result=action==='settings' && row && minimum!==undefined && maximum!==undefined
        ? await api.POST('/api/admin/playerx/agents/{agent}/settings',{...command,
            body:{expected_revision:row.revision,enabled,age_min:minimum,age_max:maximum,language}})
        : action==='run' && row
        ? await api.POST('/api/admin/playerx/agents/{agent}/runs',{...command,body:{expected_revision:row.revision}})
        : await api.GET('/api/admin/playerx/agents',{...options,params:{query}});
      if(!live())return;
      if(result.response.status===401){board=null;onExpired();return;}
      if(result.response.status===403){board=null;onRevoked();return;}
      if(result.response.status===409){
        board=null;
        error='Οι ρυθμίσεις ή η ουρά άλλαξαν. Φόρτωσε την τελευταία έκδοση πριν συνεχίσεις.';
        return;
      }
      const next=result.response.ok?agentBoard(result.data,owner):null;
      const updated=next?.agents.find(item=>item.agent===selected);
      if(!next||!updated||(action!=='read'&&row&&updated.revision!==row.revision+1))throw Error();
      if(action==='settings'&&(updated.enabled!==enabled||updated.language!==language||
         updated.age_min!==minimum||updated.age_max!==maximum))throw Error();
      if(action==='run'&&(!updated.runs[0]||updated.runs[0].run_id===row?.runs[0]?.run_id))throw Error();
      board=next;
      populate(updated);
      if(action==='settings')notice='Οι ρυθμίσεις αποθηκεύτηκαν.';
      if(action==='run')notice='Το αίτημα μπήκε στην ουρά για δημιουργία προσχεδίου.';
    }catch{
      if(!live())return;
      board=null;
      error=action==='read'?'Δεν φορτώθηκαν οι βοηθοί AI. Δοκίμασε ξανά.':
        'Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε πρώτα την τρέχουσα κατάσταση.';
    }finally{if(live())busy=false;}
  }

  onMount(()=>{
    void sync();
    const timer=setInterval(()=>{
      if(!document.hidden&&!dirty&&board?.provider_enabled&&board.agents.some(pendingRun))void sync('read',true);
    },20000);
    return()=>{clearInterval(timer);pending.abort();};
  });
</script>

<section class="agents" aria-labelledby="agents-title" aria-busy={busy}>
  <header>
    <div>
      <h2 id="agents-title">Βοηθοί AI</h2>
      <p>Προσχέδια μαθημάτων για παίκτες. Κάθε κείμενο περνά από ανθρώπινο έλεγχο πριν δημοσιευτεί.</p>
    </div>
    <button type="button" class="refresh" disabled={busy||dirty} onclick={()=>sync()}>Ανανέωση</button>
  </header>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if busy&&!board}<p role="status">Φόρτωση βοηθών…</p>
  {:else if board && current}
    <p class="service">
      {#if board.provider_enabled}
        <strong>Η υπηρεσία AI έχει ενεργοποιηθεί στις ρυθμίσεις.</strong> Η επεξεργασία εξαρτάται από τη διαθεσιμότητα της υπηρεσίας και τα ημερήσια όρια.
      {:else}
        <strong>Η υπηρεσία AI είναι ανενεργή.</strong> Τα αιτήματα μένουν στην ουρά μέχρι να ενεργοποιηθεί η υπηρεσία.
      {/if}
    </p>
    <div class="workspace">
      <div class="topics" role="group" aria-label="Επιλογή βοηθού">
        {#each board.agents as row (row.agent)}
          <button type="button" aria-pressed={row.agent===selected} disabled={busy} onclick={()=>choose(row)}>
            <span>{agentTopics[row.agent][0]}</span>
            <small>{pendingRun(row)?runLabels[row.runs[0].status]:row.enabled?'Ενεργός':'Σε παύση'}</small>
          </button>
        {/each}
      </div>
      <div class="details">
        <h3>{agentTopics[current.agent][0]}</h3>
        <p>{agentTopics[current.agent][1]}</p>
        <form onsubmit={event=>{event.preventDefault();void sync('settings');}}>
          <fieldset disabled={busy||!canWrite}>
            <legend>Ρυθμίσεις προσχεδίου</legend>
            <div class="fields">
              <label>Από ηλικία<input type="number" min="6" max="18" step="1" required bind:value={minimum}/></label>
              <label>Έως ηλικία<input type="number" min="6" max="18" step="1" required bind:value={maximum}/></label>
              <label>Γλώσσα<select bind:value={language}>
                <option value="el">Ελληνικά</option><option value="en">Αγγλικά</option>
              </select></label>
            </div>
            {#if !validAges(minimum,maximum)}<p role="alert">Επίλεξε ηλικίες από 6 έως 18 ετών σε αύξουσα σειρά.</p>{/if}
            <label class="allow"><input type="checkbox" bind:checked={enabled}/> Δέχεται νέα αιτήματα</label>
          </fieldset>
          <p>Η παύση σταματά μόνο τα νέα αιτήματα. Όσα έχουν ήδη υποβληθεί μπορούν να εκτελεστούν ακόμη και σε παύση.</p>
          {#if canWrite}
            <div class="actions">
              {#if dirty}
                <button type="submit" class="primary" disabled={busy||!validAges(minimum,maximum)}>Αποθήκευση ρυθμίσεων</button>
                <button type="button" disabled={busy} onclick={()=>{if(current)populate(current);}}>Ακύρωση</button>
              {:else}
                <button type="button" class="primary" disabled={busy||!current.enabled||pendingRun(current)}
                  onclick={()=>sync('run')}>{board.provider_enabled?'Αίτημα προσχεδίου':'Προσθήκη στην ουρά'}</button>
              {/if}
            </div>
          {/if}
          {#if notice}<p class="notice" role="status">{notice}</p>{/if}
        </form>
        <h4>Πρόσφατα αιτήματα</h4>
        {#if !current.runs.length}<p>Δεν υπάρχουν αιτήματα για αυτόν τον βοηθό.</p>
        {:else}
          <ol>
            {#each current.runs as run (run.run_id)}
              {@const href=draftHref(organizationId,run)}
              <li>
                <div>
                  <strong>{runLabels[run.status]}</strong>
                  <small><time datetime={run.requested_at}>{date.format(new Date(run.requested_at))}</time>
                    · {run.age_min}–{run.age_max} ετών · {run.language==='el'?'Ελληνικά':'Αγγλικά'}</small>
                </div>
                {#if href}<a {href}>Άνοιγμα για έλεγχο</a>{/if}
              </li>
            {/each}
          </ol>
        {/if}
      </div>
    </div>
  {/if}
</section>

<style>
  .agents{color:var(--admin-text);background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:clamp(16px,2.4vw,28px);min-width:0}
  header,.actions,li{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:12px}
  header>div{flex:1 1 270px;min-width:0}
  h2,h3,h4,ol,p{margin:0}
  h3{font-size:1.3rem}
  h4{font-size:1.05rem;margin-bottom:8px}
  p,small{color:var(--admin-muted);line-height:1.5;overflow-wrap:anywhere}
  small{display:block;font-size:.85rem}
  p{margin-top:6px}
  .service{padding:12px 16px;margin:18px 0;background:var(--admin-soft);border-inline-start:3px solid var(--admin-accent-border)}
  .service strong{color:var(--admin-text)}
  .workspace{display:grid;grid-template-columns:minmax(180px,1fr) minmax(0,2.4fr);gap:clamp(16px,2.5vw,36px)}
  .topics{display:flex;flex-direction:column;gap:6px}
  button,input,select{box-sizing:border-box;font:inherit;color:var(--admin-text);background:var(--admin-soft);border:1px solid var(--admin-border);border-radius:var(--admin-radius);min-height:44px;padding:8px 14px}
  button{font-weight:600;cursor:pointer}
  button:disabled{opacity:.6;cursor:default}
  .topics button{text-align:start;overflow-wrap:anywhere}
  .topics button[aria-pressed=true]{color:var(--admin-accent);background:var(--admin-tint);border-color:var(--admin-accent-border)}
  .topics small{font-weight:400}
  .details,fieldset,label{min-width:0}
  fieldset{margin:18px 0 0;padding:0;border:0}
  legend{font-weight:600;margin-bottom:8px}
  .fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr)) minmax(0,1.4fr);gap:12px}
  label{display:grid;gap:5px;font-weight:600;font-size:.95rem}
  input,select{width:100%;min-width:0}
  .allow{display:flex;align-items:center;gap:10px;min-height:44px;margin-top:8px}
  .allow input{width:20px;height:20px;min-height:0;accent-color:var(--admin-accent)}
  .actions{justify-content:flex-start;margin-top:12px}
  .primary{background:var(--admin-accent);border-color:var(--admin-accent);color:var(--playerx-black)}
  .notice,a{color:var(--admin-accent)}
  a{display:inline-flex;align-items:center;min-height:44px}
  form{padding-bottom:20px;margin-bottom:20px;border-bottom:1px solid var(--admin-line)}
  ol{list-style:none;padding:0}
  li{padding:10px 0;border-bottom:1px solid var(--admin-line)}
  li:last-child{border:0}
  @media(max-width:850px){
    .workspace{grid-template-columns:minmax(0,1fr)}
    .topics{display:grid;grid-template-columns:repeat(2,minmax(0,1fr))}
    .topics button{padding:9px}
  }
  @media(max-width:560px){
    .fields{grid-template-columns:repeat(2,minmax(0,1fr))}
    .fields label:last-child{grid-column:1/-1}
    .actions button,.refresh{width:100%}
  }
</style>
