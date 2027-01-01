<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {assistedAvailable,brainBoard,goals,knowledgeRow,knowledgeStates,planStates,planView,
    scopes,validKnowledgeCommand,type BrainBoard,type Knowledge,type KnowledgeCommand,type PlanCommand,type PlanView} from './zev-brain.ts';

  import {actionForGoal,type ActionSelection} from './zev-actions.ts';

  let {auth,onExecute}:{auth:AdminAuthController;onExecute:(selection:ActionSelection)=>void}=$props();
  let board=$state.raw<BrainBoard|null>(null),tab=$state<'plans'|'knowledge'>('plans');
  let goal=$state('platform_health'),priority=$state('balanced'),mode=$state('local');
  let pending=$state.raw<PlanCommand|null>(null),selected=$state.raw<PlanView|null>(null);
  let filterScope=$state(''),search=$state(''),appliedScope=$state(''),appliedSearch=$state('');
  let editing=$state<Knowledge|null>(null),editorOpen=$state(false);
  let noteId=$state(''),noteScope=$state('general'),kind=$state('note'),title=$state(''),body=$state(''),
      source=$state(''),noteState=$state('draft'),expires=$state('');
  let busy=$state(false),notice=$state(''),error=$state('');
  let active:AbortController|undefined;
  const dates=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const modelAvailable=$derived(!!board&&assistedAvailable(goal,priority,board));
  const command=$derived<KnowledgeCommand>({id:noteId,expected_revision:editing?.revision??0,scope:noteScope,
    kind,title:title.trim(),body:body.trim(),source_url:source.trim()||null,state:noteState,expires_on:expires||null});
  const ready=$derived(validKnowledgeCommand(command));
  const date=(v:string)=>dates.format(new Date(v));
  const goalName=(v:string)=>goals[v as keyof typeof goals]??'Μη επιβεβαιωμένος στόχος';
  const scopeName=(v:string)=>scopes[v as keyof typeof scopes]??'Άγνωστο';
  const knowledgeState=(v:string)=>knowledgeStates[v as keyof typeof knowledgeStates]??'Άγνωστο';
  const planState=(v:string)=>planStates[v as keyof typeof planStates]??'Άγνωστο';

  function edit(note:Knowledge|null){
    editing=note;editorOpen=true;noteId=note?.id??crypto.randomUUID();noteScope=note?.scope??'general';
    kind=note?.kind??'note';title=note?.title??'';body=note?.body??'';source=note?.source_url??'';
    noteState=note?.state==='archived'?'archived':'draft';expires=note?.expires_on??'';
  }
  function closeEditor(){editorOpen=false;editing=null;noteId='';title='';body='';source='';expires='';noteState='draft';}
  function clearPrivate(){board=null;selected=null;pending=null;closeEditor();search='';appliedSearch='';}
  function deny(status:number){
    clearPrivate();error='Η πρόσβαση στο ZEV χρειάζεται επαλήθευση.';
    if(status===401)auth.invalidateSession();else void auth.bootstrap();
  }

  type Action='read'|'plan'|'knowledge';
  async function sync(action:Action='read'){
    if(busy||action!=='read'&&!board||action==='knowledge'&&!ready)return;
    const controller=new AbortController();active=controller;busy=true;notice='';error='';
    const live=()=>active===controller&&!controller.signal.aborted;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([controller.signal,AbortSignal.timeout(25000)])};
    const mutation={...options,headers:{'X-Lefteria-Admin':'1'}};
    let committed=false;
    try{
      if(action==='plan'){
        if(!pending){
          pending={request_id:crypto.randomUUID(),goal,priority,mode:mode==='assisted'&&modelAvailable?'assisted':'local'};
        }
        const requested=pending;
        const r=await api.POST('/api/admin/zev/brain/plans',{...mutation,body:requested});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        const view=r.response.ok?planView(r.data):null;
        if(!view||view.plan.id!==requested.request_id||view.plan.goal!==requested.goal||
          view.plan.priority!==requested.priority||view.plan.requested_mode!==requested.mode)throw Error();
        selected=view;pending=null;committed=true;notice='Το σχέδιο αποθηκεύτηκε. Δεν εκτελέστηκε καμία εργασία.';
      }else if(action==='knowledge'){
        const request={...command};
        const r=await api.PUT('/api/admin/zev/brain/knowledge',{...mutation,body:request});
        if(!live())return;
        if(r.response.status===401||r.response.status===403){deny(r.response.status);return;}
        const saved=r.response.ok?knowledgeRow(r.data):null;
        if(!saved||saved.id!==request.id||saved.revision!==request.expected_revision+1||
          saved.title!==request.title||saved.body!==request.body||saved.state!==request.state||
          saved.scope!==request.scope||saved.kind!==request.kind||saved.source_url!==request.source_url||
          saved.expires_on!==request.expires_on)throw Error();
        closeEditor();committed=true;notice='Η αναθεώρηση της γνώσης αποθηκεύτηκε.';
      }
      const result=await api.GET('/api/admin/zev/brain',{...options,params:{query:{
        ...(appliedScope?{scope:appliedScope}:{}),...(appliedSearch?{search:appliedSearch}:{})}}});
      if(!live())return;
      if(result.response.status===401||result.response.status===403){deny(result.response.status);return;}
      const next=result.response.ok?brainBoard(result.data):null;
      if(!next)throw Error();
      board=next;
      if(pending){
        const recovered=next.plans.find(p=>p.plan.id===pending?.request_id);
        if(recovered&&recovered.plan.goal===pending.goal&&recovered.plan.priority===pending.priority&&
          recovered.plan.requested_mode===pending.mode){
          selected=recovered;pending=null;notice='Η προηγούμενη καταχώριση επιβεβαιώθηκε από το ιστορικό.';
        }
      }
      if(selected)selected=next.plans.find(p=>p.plan.id===selected?.plan.id)??null;
      if(mode==='assisted'&&!assistedAvailable(goal,priority,next)&&!pending)mode='local';
    }catch{
      if(!live())return;
      board=null;selected=null;
      error=committed?'Η αποθήκευση επιβεβαιώθηκε, αλλά το ιστορικό δεν ανανεώθηκε.':
        action==='plan'?'Δεν επιβεβαιώθηκε η καταχώριση. Ανανέωσε το ιστορικό και επανάλαβε το ίδιο αίτημα.':
        action==='knowledge'?'Δεν επιβεβαιώθηκε η αναθεώρηση. Ανανέωσε και έλεγξε την τελευταία έκδοση πριν συνεχίσεις.':
        'Δεν επιβεβαιώθηκε η σύνδεση με τη μόνιμη μνήμη του ZEV.';
    }finally{if(active===controller){active=undefined;busy=false;}}
  }
  export function refreshKnowledge(){if(!busy&&!editorOpen)void sync();}
  function filter(){appliedScope=filterScope;appliedSearch=search.trim();void sync();}
  onMount(()=>{void sync();return()=>{active?.abort();active=undefined;};});
</script>

<section class="admin-panel brain" aria-labelledby="zev-brain-title" aria-busy={busy} data-testid="zev-brain-panel">
  <header class="heading">
    <div><p class="eyebrow">ZEV INTELLIGENCE</p><h2 id="zev-brain-title">Εγκέφαλος & μόνιμη γνώση</h2>
      <p>Δημιούργησε σχέδια εργασίας και οργάνωσε επαληθευμένες γνώσεις για τα τρία projects.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void sync()}>Ανανέωση</button>
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if !board}
    <p role="status">{busy?'Έλεγχος εγκεφάλου και μνήμης…':'Δεν υπάρχει επιβεβαιωμένη σύνδεση με το ZEV Brain.'}</p>
  {:else}
    <div class="metrics">
      <div><small>Σχέδια εργασιών</small><strong>{board.plan_total} / 5.000</strong></div>
      <div><small>Γνώσεις που ταιριάζουν στο φίλτρο</small><strong>{board.knowledge_total}</strong></div>
      <div><small>AI Economy / Advanced</small><strong>{board.economy_available?'Ρυθμισμένο':'—'} / {board.advanced_available?'Ρυθμισμένο':'—'}</strong></div>
    </div>
    <nav class="tabs" aria-label="Ενότητες ZEV Brain">
      <button type="button" class="admin-secondary" aria-pressed={tab==='plans'} onclick={()=>tab='plans'}>Σχεδιασμός εργασιών</button>
      <button type="button" class="admin-secondary" aria-pressed={tab==='knowledge'} onclick={()=>tab='knowledge'}>Βιβλιοθήκη γνώσεων</button>
    </nav>
    {#if tab==='plans'}
      <form class="editor" onsubmit={event=>{event.preventDefault();void sync('plan');}}>
        <div class="fields">
          <label>Στόχος<select bind:value={goal} disabled={busy||!!pending} onchange={()=>{if(!modelAvailable)mode='local';}}>
            {#each Object.entries(goals) as [value,label]}<option {value}>{label}</option>{/each}
          </select></label>
          <label>Προτεραιότητα<select bind:value={priority} disabled={busy||!!pending} onchange={()=>{if(!modelAvailable)mode='local';}}>
            <option value="fast">Ταχύτητα</option><option value="balanced">Ισορροπία</option><option value="quality">Ποιότητα</option>
          </select></label>
          <label>Μέθοδος<select bind:value={mode} disabled={busy||!!pending}>
            <option value="local">Τοπικά · χωρίς χρέωση AI</option>
            <option value="assisted" disabled={!modelAvailable}>Προαιρετική συνδρομή AI</option>
          </select></label>
        </div>
        <p>Το μοντέλο, αν έχει ρυθμιστεί και το επιλέξεις, λαμβάνει μόνο τον τύπο στόχου και προτεραιότητα. Όχι προσωπικά δεδομένα ή σημειώσεις. Όριο: 20 κλήσεις ανά ημέρα, 8 ανά διαχειριστή. Η χρέωση εξαρτάται από τον πάροχο.</p>
        <div class="actions">
          <button type="submit" class="admin-primary" disabled={busy||board.plan_total>=5000&&!pending}>{pending?'Επανάληψη ίδιου αιτήματος':'Δημιουργία σχεδίου'}</button>
          {#if pending}<button type="button" class="admin-secondary" disabled={busy} onclick={()=>pending=null}>Νέο αίτημα</button>{/if}
        </div>
      </form>
      {#snippet planCard(view:PlanView)}
        <article class="plan">
          <header class="heading"><div><h3>{goalName(view.plan.goal)}</h3><p>{date(view.plan.created_at)} · {planState(view.plan.model_state)} · {view.plan.approach==='thorough'?'Αναλυτικό':'Εστιασμένο'}</p></div></header>
          <ol class="steps">
            {#each view.steps as step (step.code)}
              <li><div><strong>{step.title}</strong><p>{step.detail}</p></div>
                {#if step.href}<a class="admin-secondary" href={step.href}>Άνοιγμα</a>
                {:else}<small>{step.authority==='planned'?'Εκκρεμεί αυτοματοποίηση':'Απαιτεί έλεγχο'}</small>{/if}
              </li>
            {/each}
          </ol>
          {#if view.plan.knowledge_refs.length}
            <div class="refs"><strong>Σχετικές γνώσεις</strong>
              {#each view.plan.knowledge_refs as ref (ref.id)}<p>{ref.current?ref.title:'Παρωχημένη αναφορά · απαιτεί νέο έλεγχο'}</p>{/each}
            </div>
          {/if}
          {#if actionForGoal(view.plan.goal)||view.plan.goal==='club_match'}<div class="actions"><a class="admin-primary" href={view.plan.goal==='club_match'?'#zev-schedule-title':'#zev-actions-title'} onclick={()=>onExecute({goal:view.plan.goal,planId:view.plan.id})}>Άνοιγμα εργαλείου εκτέλεσης</a></div>{/if}
          <p>Το σχέδιο είναι πρόταση· δεν εκτελεί ενέργειες μόνο του.</p>
        </article>
      {/snippet}
      {#if selected}{@render planCard(selected)}{/if}
      <h3>Πρόσφατα σχέδια</h3>
      {#if !board.plans.length}<p>Δεν υπάρχουν ακόμη σχέδια εργασιών.</p>{/if}
      {#each board.plans.filter(p=>p.plan.id!==selected?.plan.id) as view (view.plan.id)}
        <details><summary>{goalName(view.plan.goal)} · {date(view.plan.created_at)}</summary>{@render planCard(view)}</details>
      {/each}
    {:else}
      <form class="filters" onsubmit={event=>{event.preventDefault();filter();}}>
        <label>Πεδίο<select bind:value={filterScope} disabled={busy}><option value="">Όλα</option>
          {#each Object.entries(scopes) as [value,label]}<option {value}>{label}</option>{/each}</select></label>
        <label class="search">Αναζήτηση<input type="search" bind:value={search} maxlength="80" placeholder="Τίτλος ή περιεχόμενο" disabled={busy}/></label>
        <button type="submit" class="admin-secondary" disabled={busy}>Αναζήτηση</button>
        <button type="button" class="admin-primary" disabled={busy||editorOpen} onclick={()=>edit(null)}>Νέα γνώση</button>
      </form>
      {#if editorOpen}
        <form class="editor" onsubmit={event=>{event.preventDefault();void sync('knowledge');}}>
          <h3>{editing?'Επεξεργασία γνώσης · αναθ. '+editing.revision:'Καταχώριση γνώσης'}</h3>
          <p>Καταχώρισε μόνο γενικές, μη ευαίσθητες γνώσεις. Μην προσθέτεις κωδικούς, στοιχεία παιδιών, οφειλές ή προσωπικά δεδομένα. Η πηγή δεν ανακτάται αυτόματα.</p>
          <div class="fields">
            <label>Πεδίο<select bind:value={noteScope} disabled={busy}>{#each Object.entries(scopes) as [value,label]}<option {value}>{label}</option>{/each}</select></label>
            <label>Προέλευση<select bind:value={kind} disabled={busy}><option value="note">Σημείωση</option><option value="research">Έρευνα με πηγή</option></select></label>
            <label>Κατάσταση<select bind:value={noteState} disabled={busy}>{#each Object.entries(knowledgeStates) as [value,label]}<option {value}>{label}</option>{/each}</select></label>
          </div>
          <label>Τίτλος<input bind:value={title} maxlength="100" required disabled={busy}/></label>
          <label>Περιεχόμενο<textarea rows="5" bind:value={body} maxlength="1200" required disabled={busy}></textarea></label>
          <div class="fields">
            <label class="wide">Δημόσια πηγή HTTPS<input type="url" bind:value={source} maxlength="500" required={kind==='research'} disabled={busy} placeholder="https://…"/></label>
            <label>Ισχύει έως (προαιρετικό)<input type="date" bind:value={expires} min="2000-01-01" max="2100-12-31" disabled={busy}/></label>
          </div>
          <div class="actions">
            <button type="submit" class="admin-primary" disabled={busy||!ready}>Αποθήκευση γνώσης</button>
            <button type="button" class="admin-secondary" disabled={busy} onclick={closeEditor}>Κλείσιμο</button>
          </div>
        </form>
      {/if}
      <p>Εμφανίζονται έως 50 εγγραφές. Μόνο ελεγμένες, ενεργές γνώσεις συνδέονται με νέα σχέδια. Η αρχειοθέτηση δεν διαγράφει την εγγραφή.</p>
      {#if !board.knowledge.length}<p>Δεν βρέθηκε γνώση για το επιλεγμένο φίλτρο.</p>{/if}
      {#each board.knowledge as note (note.id)}
        <article class="note">
          <div class="heading"><div><h3>{note.title}</h3><p>{scopeName(note.scope)} · {knowledgeState(note.state)} · Αναθ. {note.revision}</p></div>
            <button class="admin-secondary" type="button" disabled={busy||editorOpen||note.revision>=1000} onclick={()=>edit(note)}>Επεξεργασία</button></div>
          <p class="body">{note.body}</p>
          {#if note.source_url}<p class="source">Πηγή: {note.source_url}</p>{/if}
          <p>{date(note.updated_at)}{note.expires_on?' · Ισχύει έως '+note.expires_on:''}</p>
        </article>
      {/each}
    {/if}
  {/if}
</section>
<style>
  .brain{display:grid;gap:14px;min-width:0}
  .heading,.actions,.filters,.tabs{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;flex-wrap:wrap}
  .eyebrow{font-size:.7rem;letter-spacing:.13em;color:var(--admin-gold);font-weight:650}
  h2,h3,p{margin:0}h2{font:650 1.15rem/1.35 var(--admin-type)}h3{font:650 1rem/1.35 var(--admin-type)}
  p,small{color:var(--admin-muted);font-size:.875rem;line-height:1.55}
  .metrics,.fields{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:10px}
  .metrics>div,.editor,.plan,.note{display:grid;gap:10px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:14px;min-width:0}
  .metrics strong{font-size:.95rem;overflow-wrap:anywhere}
  .tabs{justify-content:flex-start}.tabs [aria-pressed=true]{border-color:var(--admin-gold);color:var(--admin-gold)}
  label{display:grid;gap:5px;font-size:.85rem;font-weight:600;min-width:0}
  input,select,textarea{width:100%;min-height:44px}
  textarea{resize:vertical}.wide{grid-column:span 2}.search{flex:1;min-width:140px}
  .filters{align-items:end;justify-content:flex-start}.actions{justify-content:flex-start;align-items:center}
  .notice{color:var(--admin-success-ink)}
  .steps{padding-inline-start:24px;margin:0;display:grid;gap:10px}
  .steps li{padding:10px 0;border-top:1px solid var(--admin-line)}
  .steps li div{margin-bottom:6px}.steps a{display:inline-flex;min-height:40px;align-items:center}
  .refs{display:grid;gap:4px;padding-top:10px;border-top:1px solid var(--admin-line)}
  details{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px}summary{cursor:pointer;min-height:32px}
  .body{white-space:pre-wrap;overflow-wrap:anywhere}.source{overflow-wrap:anywhere}
  @media(max-width:850px){.metrics,.fields{grid-template-columns:repeat(2,minmax(0,1fr))}}
  @media(max-width:520px){.metrics,.fields{grid-template-columns:minmax(0,1fr)}.wide{grid-column:auto}}
</style>
