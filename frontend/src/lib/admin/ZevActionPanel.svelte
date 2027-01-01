<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {agentBoard,agentTopics,pendingRun,type AgentBoard,type AgentTopic} from './playerx-agents.ts';
  import {actionBoard,actionForGoal,actionLabels,actionReceipt,receiptMatches,validActionCommand,
    type ActionBoard,type ActionCommand,type ActionName,type ActionReceipt,type ActionSelection} from './zev-actions.ts';

  let {auth,selection}:{auth:AdminAuthController;selection:ActionSelection|null}=$props();
  let board=$state.raw<ActionBoard|null>(null),agents=$state.raw<AgentBoard|null>(null);
  let action=$state<ActionName>('academy_fee_report'),planId=$state<string|null>(null);
  let month=$state(''),agent=$state<AgentTopic>('confidence'),confirmed=$state(false);
  let pending=$state.raw<ActionCommand|null>(null),selected=$state.raw<ActionReceipt|null>(null);
  let busy=$state(false),notice=$state(''),error=$state(''),agentError=$state('');
  let active:AbortController|undefined;
  let previousSelection:ActionSelection|null=null;
  const availableAgents=$derived(agents?.agents.filter(a=>a.enabled&&a.revision>0&&
    a.revision<Number.MAX_SAFE_INTEGER&&!pendingRun(a))??[]);
  const current=$derived(availableAgents.find(a=>a.agent===agent));
  const ready=$derived(action==='academy_fee_report'?/^(20[2-9][0-9]|2100)-(0[1-9]|1[0-2])$/.test(month):
    action==='footvers_safety_report'||!!current&&confirmed);
  const date=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const euros=new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'});
  const money=(cents:number)=>euros.format(cents/100);
  const title=(a:string)=>actionLabels[a as ActionName]??'Μη επιβεβαιωμένη εργασία';

  $effect(()=>{
    const next=selection;
    if(next===previousSelection)return;
    previousSelection=next;
    if(!next)return;
    const mapped=actionForGoal(next.goal);
    if(!mapped)return;
    if(pending||busy){notice='Ολοκλήρωσε ή έλεγξε πρώτα το προηγούμενο αίτημα.';return;}
    action=mapped;planId=next.planId;confirmed=false;selected=null;
  });

  function deny(status:number){
    board=null;agents=null;selected=null;pending=null;planId=null;confirmed=false;
    error='Η πρόσβαση στις ενέργειες του ZEV χρειάζεται επαλήθευση.';
    if(status===401)auth.invalidateSession();else void auth.bootstrap();
  }
  function changeAction(){planId=null;confirmed=false;selected=null;}

  async function sync(run=false){
    if(busy||run&&(!board||!pending&&!ready))return;
    if(run&&!pending){
      const command:ActionCommand={request_id:crypto.randomUUID(),plan_id:planId,action,
        month:action==='academy_fee_report'?month+'-01':null,
        agent:action==='playerx_draft'?agent:null,expected_revision:action==='playerx_draft'?current?.revision??null:null,
        confirmed:action==='playerx_draft'&&confirmed};
      if(!validActionCommand(command))return;
      pending=command;
    }
    const controller=new AbortController();active=controller;busy=true;notice='';error='';agentError='';
    const live=()=>active===controller&&!controller.signal.aborted;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([controller.signal,AbortSignal.timeout(25000)])};
    let committed=false;
    try{
      if(run&&pending){
        const command=pending;
        const r=await api.POST('/api/admin/zev/actions',{...options,headers:{'X-Lefteria-Admin':'1'},body:command});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        const receipt=r.response.ok?actionReceipt(r.data):null;
        if(!receipt||!receiptMatches(receipt,command))throw Error();
        selected=receipt;pending=null;confirmed=false;committed=true;
        notice=receipt.action==='playerx_draft'?'Το αίτημα προσχεδίου καταχωρίστηκε στην ουρά.':'Η αναφορά υπολογίστηκε και αποθηκεύτηκε.';
      }
      const result=await api.GET('/api/admin/zev/actions',options);
      if(!live())return;
      if(result.response.status===401||result.response.status===403){deny(result.response.status);return;}
      const next=result.response.ok?actionBoard(result.data):null;
      if(!next)throw Error();
      board=next;
      if(pending){
        const recovered=next.receipts.find(r=>r.id===pending?.request_id);
        if(recovered&&receiptMatches(recovered,pending)){
          selected=recovered;pending=null;confirmed=false;notice='Το προηγούμενο αποτέλεσμα επιβεβαιώθηκε από το ιστορικό.';
        }
      }
      try{
        const r=await api.GET('/api/admin/playerx/agents',{...options,params:{query:{organization_id:'lefteria_fc_academy'}}});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        agents=r.response.ok?agentBoard(r.data,'lefteria_fc_academy'):null;
      }catch{if(live())agents=null;}
      if(!live())return;
      if(!agents)agentError='Δεν επιβεβαιώθηκε η κατάσταση των βοηθών PlayerX. Οι αναφορές παραμένουν διαθέσιμες.';
      if(!pending){
        const eligible=agents?.agents.filter(a=>a.enabled&&a.revision>0&&a.revision<Number.MAX_SAFE_INTEGER&&!pendingRun(a))??[];
        if(!eligible.some(a=>a.agent===agent)&&eligible[0])agent=eligible[0].agent;
      }
    }catch{
      if(!live())return;
      board=null;agents=null;
      error=committed?'Η ενέργεια επιβεβαιώθηκε, αλλά το ιστορικό δεν ανανεώθηκε.':
        run?'Δεν επιβεβαιώθηκε η εκτέλεση. Ανανέωσε το ιστορικό πριν επαναλάβεις το ίδιο αίτημα.':
        'Δεν επιβεβαιώθηκε η σύνδεση με τα εργαλεία του ZEV.';
    }finally{if(active===controller){active=undefined;busy=false;}}
  }
  onMount(()=>{
    const parts=new Intl.DateTimeFormat('en-CA',{year:'numeric',month:'2-digit',timeZone:'Asia/Nicosia'}).formatToParts(new Date());
    month=(parts.find(p=>p.type==='year')?.value??'')+'-'+(parts.find(p=>p.type==='month')?.value??'');
    void sync();return()=>{active?.abort();active=undefined;};
  });
</script>

<section class="admin-panel execution" aria-labelledby="zev-actions-title" aria-busy={busy} data-testid="zev-actions-panel">
  <header class="heading">
    <div><p class="eyebrow">ZEV EXECUTION</p><h2 id="zev-actions-title">Πραγματικές ενέργειες & αποτελέσματα</h2>
      <p>Εκτέλεση συγκεκριμένων εργαλείων των τριών projects με τα τρέχοντα δικαιώματά σου.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void sync()}>Ανανέωση</button>
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if !board}<p role="status">{busy?'Έλεγχος εργασιών…':'Δεν υπάρχει επιβεβαιωμένο ιστορικό.'}</p>{/if}
  {#if board}
    <form class="editor" onsubmit={event=>{event.preventDefault();void sync(true);}}>
      <label>Εργαλείο<select bind:value={action} onchange={changeAction} disabled={busy||!!pending}>
        {#each Object.entries(actionLabels) as [value,label]}<option {value}>{label}</option>{/each}
      </select></label>
      {#if planId}<div class="linked"><small>Συνδεδεμένο με σχέδιο · {planId.slice(0,8)}</small>
        <button type="button" class="admin-secondary" disabled={busy||!!pending} onclick={()=>planId=null}>Αποσύνδεση σχεδίου</button></div>{/if}
      {#if action==='academy_fee_report'}
        <label>Μήνας<input type="month" min="2020-01" max="2100-12" bind:value={month} disabled={busy||!!pending} required/></label>
        <p>Αναφορά του επίσημου οικονομικού πίνακα. Δίδακτρα και λοιπές χρεώσεις εμφανίζονται χωριστά, χωρίς προσωπικά στοιχεία.</p>
      {:else if action==='footvers_safety_report'}
        <p>Λήψη των πραγματικών συγκεντρωτικών στοιχείων του κέντρου ασφάλειας. Δεν αλλάζει καμία υπόθεση ή δημοσίευση.</p>
      {:else}
        {#if agentError}<p class="admin-error">{agentError}</p>{/if}
        {#if !availableAgents.length}<p>Δεν υπάρχει επιβεβαιωμένος ενεργός βοηθός χωρίς εκκρεμή εργασία. <a href="/admin/playerx?organization_id=lefteria_fc_academy">Ρυθμίσεις PlayerX</a></p>
        {:else}
          <label>Ενεργός βοηθός<select bind:value={agent} disabled={busy||!!pending} onchange={()=>confirmed=false}>
            {#each availableAgents as item (item.agent)}<option value={item.agent}>{agentTopics[item.agent][0]}</option>{/each}
          </select></label>
          {#if current}<p>Ηλικίες {current.age_min}–{current.age_max} · {current.language==='el'?'Ελληνικά':'English'} · Αναθεώρηση {current.revision}</p>{/if}
        {/if}
        {#if agents&&!agents.provider_enabled}<p>Ο πάροχος εκπαιδευτικού AI είναι ανενεργός. Η εργασία μπορεί να παραμείνει στην ουρά μέχρι εγκεκριμένη ενεργοποίηση.</p>{/if}
        <label class="confirm"><input type="checkbox" bind:checked={confirmed} disabled={busy||!!pending||!current}/>
          Επιβεβαιώνω την καταχώριση προσχεδίου. Δεν εγκρίνω αυτόματη δημοσίευση.</label>
      {/if}
      <div class="actions">
        <button class="admin-primary" type="submit" disabled={busy||!pending&&!ready}>{pending?'Επανάληψη ίδιου αιτήματος':action==='playerx_draft'?'Καταχώριση προσχεδίου':'Δημιουργία αναφοράς'}</button>
        {#if pending}<button type="button" class="admin-secondary" disabled={busy} onclick={()=>{pending=null;confirmed=false;}}>Νέο αίτημα</button>{/if}
      </div>
    </form>
  {/if}
  {#snippet receiptCard(r:ActionReceipt)}
    <article class="receipt">
      <header class="heading"><div><h3>{title(r.action)}</h3><p>{date.format(new Date(r.created_at))}{r.month?' · '+r.month.slice(0,7):''}</p></div>
        <small>{r.draft?'Καταχωρίστηκε στην ουρά':'Αποθηκευμένη αναφορά'}</small></header>
      {#if r.fees}
        <h4>Δίδακτρα Ακαδημίας</h4>
        <dl class="metrics">
          <div><dt>Εκδοθέντα</dt><dd>{money(r.fees.training.issued_cents)}</dd></div>
          <div><dt>Εξοφλημένα</dt><dd>{money(r.fees.training.paid_cents)}</dd></div>
          <div><dt>Ανοικτά</dt><dd>{money(r.fees.training.open_cents)}</dd></div>
          <div><dt>Προς έλεγχο</dt><dd>{money(r.fees.training.review_cents)}</dd></div>
        </dl>
        <p>{r.fees.training.issued_count} εκδοθείσες χρεώσεις · {r.fees.training.cancelled_count} ακυρώσεις ({money(r.fees.training.cancelled_cents)}).</p>
        <h4>Λοιπές χρεώσεις</h4>
        <dl class="metrics">
          <div><dt>Εκδοθέντα</dt><dd>{money(r.fees.general.issued_cents)}</dd></div>
          <div><dt>Εισπράξεις</dt><dd>{money(r.fees.general.collected_cents)}</dd></div>
          <div><dt>Υπόλοιπο</dt><dd>{money(r.fees.general.outstanding_cents)}</dd></div>
          <div><dt>Ληξιπρόθεσμες χρεώσεις</dt><dd>{r.fees.general.overdue_count}</dd></div>
        </dl>
        <p>Ιστορική παρατήρηση, όχι τρέχον υπόλοιπο ή κατάλογος οφειλετών. Τα ποσά προς έλεγχο δεν προστίθενται στα ανοικτά.</p>
        <a href="#zev-debtors-title">Ιδιωτική αναφορά ανά παίκτη</a>
        <a href="/admin/finance?organization_id=lefteria_fc_academy#academy-fees">Αναλυτικές χρεώσεις</a>
      {:else if r.safety}
        <dl class="metrics">
          <div><dt>Υποθέσεις</dt><dd>{r.safety.total}</dd></div>
          <div><dt>Επείγουσες</dt><dd>{r.safety.urgent}</dd></div>
          <div><dt>Μη ανατεθειμένες</dt><dd>{r.safety.unassigned}</dd></div>
        </dl>
        <p>Συγκεντρωτική εικόνα κατά την εκτέλεση της αναφοράς. Οι κατηγορίες μπορεί να επικαλύπτονται.</p>
        <a href="/footvers-admin?section=reports">Άνοιγμα κέντρου αναφορών</a>
      {:else if r.draft}
        <p>Βοηθός: {r.agent&&Object.hasOwn(agentTopics,r.agent)?agentTopics[r.agent as AgentTopic][0]:r.agent} · Ηλικίες {r.draft.age_min}–{r.draft.age_max} · {r.draft.language==='el'?'Ελληνικά':'English'}</p>
        <p>Το αίτημα έγινε δεκτό ως εκκρεμές. Δεν αποτελεί επιβεβαίωση ολοκλήρωσης, έγκρισης ή δημοσίευσης του μαθήματος.</p>
        <a href="/admin/playerx?organization_id=lefteria_fc_academy">Έλεγχος προόδου στο PlayerX</a>
      {/if}
      <small>Αναγνωριστικό {r.id.slice(0,8)}{r.plan_id?' · Σχέδιο '+r.plan_id.slice(0,8):''}</small>
    </article>
  {/snippet}
  {#if selected}{@render receiptCard(selected)}{/if}
  {#if board}
    <h3>Ιστορικό ενεργειών · {board.total}</h3>
    {#if !board.receipts.length}<p>Δεν υπάρχουν ακόμη καταγεγραμμένες ενέργειες.</p>{/if}
    {#each board.receipts.filter(r=>r.id!==selected?.id) as r (r.id)}
      <details><summary>{title(r.action)} · {date.format(new Date(r.created_at))}</summary>{@render receiptCard(r)}</details>
    {/each}
    <p>Εμφανίζονται έως 30 πρόσφατα αποτελέσματα του λογαριασμού σου. Η δημιουργία αποτελέσματος δεν ολοκληρώνει ολόκληρο το σχέδιο.</p>
  {/if}
</section>
<style>
  .execution{display:grid;gap:14px;min-width:0}
  .heading,.actions,.linked{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;flex-wrap:wrap}
  .eyebrow{font-size:.7rem;letter-spacing:.13em;color:var(--admin-gold);font-weight:650}
  h2,h3,h4,p{margin:0}h2{font:650 1.15rem/1.35 var(--admin-type)}h3{font:650 1rem/1.35 var(--admin-type)}
  h4{font-size:.9rem}p,small,dt{color:var(--admin-muted);font-size:.875rem;line-height:1.55}
  .editor,.receipt{display:grid;gap:12px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:14px;min-width:0}
  label{display:grid;gap:5px;font-size:.85rem;font-weight:600;min-width:0}
  select,input[type=month]{width:100%;min-height:44px}
  .confirm{display:flex;gap:10px;align-items:center;font-weight:500;min-height:44px}
  .confirm input{width:20px;height:20px;flex:none;accent-color:var(--admin-gold)}
  .actions{justify-content:flex-start}.notice{color:var(--admin-success-ink)}
  .metrics{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:8px;margin:0}
  .metrics>div{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px;min-width:0}
  dd{margin:4px 0 0;font-weight:650;font-size:1.05rem;overflow-wrap:anywhere}
  details{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px}
  summary{cursor:pointer;min-height:32px}
  @media(max-width:850px){.metrics{grid-template-columns:repeat(2,minmax(0,1fr))}}
  @media(max-width:420px){.metrics{grid-template-columns:minmax(0,1fr)}}
</style>
