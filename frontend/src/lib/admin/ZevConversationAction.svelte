<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import type {WorkspaceLink} from './workspace-directory.ts';
  import {agentBoard,agentTopics,pendingRun,type AgentBoard,type AgentTopic} from './playerx-agents.ts';
  import {actionReceipt,receiptMatches,validActionCommand,type ActionCommand} from './zev-actions.ts';
  import {validDebtorMonth} from './zev-debtors.ts';
  import {conversationReceipt,type ZevConversationTool} from './zev-conversation.ts';
  import ZevDebtorsPanel from './ZevDebtorsPanel.svelte';
  import {financeContext,type FinanceContext} from './zev-conversation-context.ts';

  let {auth,tool,onDone,onDismiss,onDenied,onBusyChange,onFinanceObserved}:{
    auth:AdminAuthController;tool:ZevConversationTool;
    onDone:(message:string,changed:boolean,link?:WorkspaceLink)=>void;
    onDismiss:()=>void;onDenied:()=>void;onBusyChange:(value:boolean)=>void;
    onFinanceObserved:(context:FinanceContext)=>void
  }=$props();
  let month=$state(''),topic=$state<AgentTopic|''>(''),confirmed=$state(false);
  let agents=$state.raw<AgentBoard|null>(null),pending=$state.raw<ActionCommand|null>(null);
  let busy=$state(false),loading=$state(false),error=$state('');
  let active:AbortController|undefined;
  const eligible=$derived(agents?.agents.filter(a=>a.enabled&&a.revision>0&&a.revision<Number.MAX_SAFE_INTEGER&&!pendingRun(a))??[]);
  const selected=$derived(eligible.find(a=>a.agent===topic));
  const ageMismatch=$derived(tool.kind==='playerx'&&tool.age!==null&&!!selected&&
    (tool.age<selected.age_min||tool.age>selected.age_max));
  const ready=$derived(tool.kind==='fees'?validDebtorMonth(month):tool.kind==='safety'||tool.kind==='playerx'&&
    !!selected&&!ageMismatch&&confirmed);
  const options=(signal:AbortSignal)=>({credentials:'same-origin' as const,cache:'no-store' as const,
    redirect:'error' as const,signal:AbortSignal.any([signal,AbortSignal.timeout(15000)])});
  function deny(status:number){
    agents=null;pending=null;confirmed=false;error='';
    if(status===401)auth.invalidateSession();else void auth.bootstrap();
    onDenied();
  }
  async function loadAgents(){
    if(loading||busy)return;
    const c=new AbortController();active=c;loading=true;agents=null;error='';
    try{
      const api=createApiClient({baseUrl:location.origin});
      const r=await api.GET('/api/admin/playerx/agents',{...options(c.signal),params:{query:{organization_id:'lefteria_fc_academy'}}});
      if(active!==c||c.signal.aborted)return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      const next=r.response.ok?agentBoard(r.data,'lefteria_fc_academy'):null;
      if(!next)throw Error();
      agents=next;
    }catch{if(active===c&&!c.signal.aborted)error='Δεν επιβεβαιώθηκαν οι βοηθοί PlayerX.';}
    finally{if(active===c){active=undefined;loading=false;}}
  }
  async function run(){
    if(busy||loading||tool.kind==='debtors'||!pending&&!ready)return;
    if(!pending){
      const command:ActionCommand={request_id:crypto.randomUUID(),plan_id:null,
        action:tool.kind==='fees'?'academy_fee_report':tool.kind==='safety'?'footvers_safety_report':'playerx_draft',
        month:tool.kind==='fees'?month+'-01':null,agent:tool.kind==='playerx'?topic:null,
        expected_revision:tool.kind==='playerx'?selected?.revision??null:null,confirmed:tool.kind==='playerx'&&confirmed};
      if(!validActionCommand(command))return;
      pending=command;
    }
    const command=pending,c=new AbortController();active=c;busy=true;error='';onBusyChange(true);
    try{
      const api=createApiClient({baseUrl:location.origin});
      const r=await api.POST('/api/admin/zev/actions',{...options(c.signal),headers:{'X-Lefteria-Admin':'1'},body:command});
      if(active!==c||c.signal.aborted)return;
      if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
      if(r.response.status===409||r.response.status===422){
        pending=null;confirmed=false;agents=null;
        error='Το αίτημα απορρίφθηκε ή τα στοιχεία άλλαξαν. Έλεγξε το ιστορικό και τις τρέχουσες ρυθμίσεις.';
        return;
      }
      const receipt=r.response.ok?actionReceipt(r.data):null;
      if(!receipt||!receiptMatches(receipt,command))throw Error();
      pending=null;
      if(receipt.fees&&receipt.month){const context=financeContext(receipt.month.slice(0,7),'fees');if(context)onFinanceObserved(context);}
      onDone(conversationReceipt(receipt),true,{id:'zev-receipt',name:'Ιστορικό ενεργειών',href:'/admin/zev#zev-actions-title'});
    }catch{
      if(active===c&&!c.signal.aborted)
        error='Δεν επιβεβαιώθηκε το αποτέλεσμα. Μπορείς να επαναλάβεις μόνο το ίδιο αίτημα ή να ελέγξεις το ιστορικό.';
    }finally{if(active===c){active=undefined;busy=false;onBusyChange(false);}}
  }
  function dismiss(){
    if(busy)return;
    if(pending&&!window.confirm('Το αποτέλεσμα δεν έχει επιβεβαιωθεί. Έλεγξε το ιστορικό πριν δημιουργήσεις νέο αίτημα. Κλείσιμο;'))return;
    onDismiss();
  }
  onMount(()=>{
    if(tool.kind==='fees')month=tool.month??'';
    if(tool.kind==='playerx'){topic=tool.topic??'';void loadAgents();}
    else if(tool.kind==='safety'||tool.kind==='fees'&&tool.month)void run();
    return()=>{active?.abort();active=undefined;onBusyChange(false);};
  });
</script>

<section class="conversation-tool" aria-label="Εργαλείο ZEV" aria-busy={busy||loading} data-testid="zev-conversation-tool">
  <header><strong>{tool.kind==='fees'?'Οικονομική αναφορά':tool.kind==='debtors'?'Ιδιωτική αναφορά':tool.kind==='safety'?'Ασφάλεια FootVers':'Προσχέδιο PlayerX'}</strong>
    <button class="admin-secondary" type="button" disabled={busy} onclick={dismiss}>Κλείσιμο</button></header>
  {#if error}<p role="alert" class="admin-error">{error}</p>{/if}
  {#if tool.kind==='debtors'}
    <ZevDebtorsPanel {auth} embedded initialMonth={tool.month??undefined} autoLoad={!!tool.month}
      onVerifiedMonth={value=>{const context=financeContext(value,'debtors');if(context)onFinanceObserved(context);}}
      onDenied={onDenied}/>
  {:else}
    {#if tool.kind==='fees'}
      <label>Μήνας<input type="month" min="2020-01" max="2100-12" bind:value={month} disabled={busy||!!pending}/></label>
    {:else if tool.kind==='playerx'}
      {#if loading}<p role="status">Ελέγχω τους βοηθούς…</p>
      {:else if !agents}<button class="admin-secondary" type="button" disabled={busy||!!pending} onclick={()=>void loadAgents()}>Ανανέωση βοηθών</button>
      {:else}
        <label>Θέμα<select bind:value={topic} disabled={busy||!!pending} onchange={()=>confirmed=false}>
          <option value="">Επίλεξε θέμα</option>
          {#each eligible as a (a.agent)}<option value={a.agent}>{agentTopics[a.agent][0]}</option>{/each}
        </select></label>
        {#if !eligible.length}<p>Δεν υπάρχει ενεργός βοηθός χωρίς εκκρεμή εργασία.</p>{/if}
        {#if tool.topic&&!eligible.some(a=>a.agent===tool.topic)}<p>Ο βοηθός του θέματος που ζήτησες δεν είναι διαθέσιμος. Δεν θα τον αντικαταστήσω αυτόματα.</p>{/if}
        {#if selected}<p>Ρυθμίσεις: ηλικίες {selected.age_min}–{selected.age_max} · {selected.language==='el'?'Ελληνικά':'English'} · αναθ. {selected.revision}.</p>{/if}
        {#if ageMismatch}<p role="alert">Η ζητούμενη ηλικία δεν καλύπτεται από τον επιλεγμένο βοηθό.</p>{/if}
        {#if !agents.provider_enabled}<p>Ο πάροχος AI είναι ανενεργός. Το προσχέδιο μπορεί να παραμείνει στην ουρά.</p>{/if}
        <label class="confirm"><input type="checkbox" bind:checked={confirmed} disabled={busy||!!pending||!selected||ageMismatch}/>
          Επιβεβαιώνω τη δημιουργία αιτήματος προσχεδίου, όχι τη δημοσίευση.</label>
      {/if}
    {/if}
    {#if busy}<p role="status">Ελέγχω και καταχωρίζω το αποτέλεσμα…</p>{/if}
    <button class="admin-primary" type="button" disabled={busy||loading||!pending&&!ready} onclick={()=>void run()}>
      {pending?'Επανάληψη ίδιου αιτήματος':tool.kind==='playerx'?'Καταχώριση προσχεδίου':'Δημιουργία αναφοράς'}
    </button>
    {#if pending&&!busy}<a href="/admin/zev#zev-actions-title">Έλεγχος ιστορικού</a>{/if}
  {/if}
</section>
<style>
  .conversation-tool{display:grid;gap:12px;padding:12px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);min-width:0}
  header{display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap}
  p{margin:0;color:var(--admin-muted);font-size:.875rem;line-height:1.55}
  label{display:grid;gap:5px;font-weight:600;font-size:.85rem;min-width:0}
  select,input[type=month]{width:100%;min-height:44px}
  .confirm{display:flex;align-items:center;gap:10px;font-weight:500;min-height:44px}
  .confirm input{width:20px;height:20px;flex:none;accent-color:var(--admin-gold)}
</style>
