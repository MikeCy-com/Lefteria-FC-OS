<script lang="ts">
  import ContextHint from '../../../../lib/ui/ContextHint.svelte';
  import {getContext,tick} from 'svelte';
  import {browser} from '$app/env';
  import {beforeNavigate,goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../../lib/admin/permissions.ts';
  import {validAdminQuizList,validAdminQuizDetail,validAdminQuizTransition,
    validAdminQuizDraft,validAdminQuizQuestion,newQuizQuestion,QUIZ_TOPICS,QUIZ_POSITIONS,
    type QuizOrg,type AdminQuizSummary,type AdminQuizDetail,
    type AdminQuizQuestionDraft,type AdminQuizDraft} from '../../../../lib/admin/player-quiz-editorial.ts';
  import AdminFrame from '../../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../../lib/admin/AdminSessionStatus.svelte';
  import AdminVerifiedLearningPosition from '../../../../lib/admin/AdminVerifiedLearningPosition.svelte';
  import {page} from '$app/state';
  import {hubEditorialOrganizations,hubReturnHref,hubRouteOrganization} from '../../../../lib/admin/hub-workspace-access.ts';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const user=$derived($auth.status==='authenticated'?$auth.session?.user??null:null);
  const permitted=$derived(hubEditorialOrganizations(user));
  const organization=$derived<QuizOrg|null>(hubRouteOrganization(page.url.searchParams,permitted));
  const dedicated=$derived(user?.role==='school_manager'||page.url.pathname==='/admin/playerx/quizzes');
  const hubHref=$derived(hubReturnHref(user,organization,
    page.url.searchParams.get('from')==='hub-settings'?'hub-settings':'hub-library'));
  const returnHref=$derived(dedicated&&hubHref?hubHref.replace('/admin/hub','/admin/playerx'):hubHref);
  const schoolWriter=$derived(user?.role==='school_manager'&&user.permissions.includes('playerx:write'));
  const manager=$derived($auth.status==='authenticated'&&
    (schoolWriter||$auth.session?.user.role==='manager'||$auth.session?.user.role==='super_admin'));
  const canWrite=$derived(organization!==null&&
    (schoolWriter||hasAdminPermission($auth.session?.user.permissions??[],'news:write')));
  let items=$state<AdminQuizSummary[]>([]);
  let detail=$state<AdminQuizDetail|null>(null);
  let loading=$state(false),busy=$state(false),reload=$state(0);
  let error=$state<string|null>(null),success=$state<string|null>(null);
  let activeDetailRequest=0;
  let listError=$state(false);
  let selectedId=$state<string|null>(null);
  let view=$state<'list'|'create'|'positions'>('list');
  let positionsOpened=$state(false);
  let query=$state(''),status=$state('');
  let currentQuestion=$state(0);
  const states:Record<AdminQuizSummary['status'],string>={
    review_required:'Για έλεγχο',approved:'Εγκεκριμένο',published:'Δημοσιευμένο',
    draft:'Πρόχειρο',withdrawn:'Αποσυρμένο'
  };
  const topics:Record<string,string>={
    general:'Γενικά',positioning:'Τοποθέτηση',defending:'Άμυνα',attacking:'Επίθεση',
    transition:'Μετάβαση',passing:'Πάσα',movement:'Κίνηση',teamwork:'Συνεργασία',
    rules:'Κανονισμοί',decision_making:'Λήψη αποφάσεων',goalkeeping:'Τερματοφύλακες'
  };
  const positions:Record<string,string>={
    all:'Όλες οι θέσεις',goalkeeper:'Τερματοφύλακας',defender:'Αμυντικός',
    fullback:'Πλάγιος αμυντικός',winger:'Εξτρέμ',midfielder:'Μέσος',striker:'Επιθετικός'
  };
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{M}/gu,'').toUpperCase().trim();
  const results=$derived(items.filter(item=>(!status||item.status===status)&&
    normalize([item.title,topics[item.topic],positions[item.position],item.week_number].join(' ')).includes(normalize(query))));

  let weekNumber=$state(1);
  let topic=$state<string>('general');
  let position=$state<string>('all');
  let title=$state('');
  let questions=$state<AdminQuizQuestionDraft[]>([
    newQuizQuestion(),newQuizQuestion(),newQuizQuestion()]);
  const draft=$derived<AdminQuizDraft>({
    week_number:weekNumber,topic,position,title,
    questions:questions.map(q=>({prompt:q.prompt,choices:[...q.choices] as
      [string,string,string,string],correct_index:q.correct_index,explanation:q.explanation}))
  });
  const draftValid=$derived(validAdminQuizDraft(draft));
  const complete=$derived(questions.map(validAdminQuizQuestion));
  function started(q:AdminQuizQuestionDraft){
    return !!(q.prompt||q.choices.some(Boolean)||q.correct_index||q.explanation);
  }
  const dirty=$derived(!!title||weekNumber!==1||topic!=='general'||position!=='all'||
    questions.length!==3||questions.some(started));
  const mayLeaveQuiz=()=>!canWrite||!dirty||(!busy&&confirm('Να φύγεις και να απορρίψεις το μη αποθηκευμένο κουίζ;'));
  beforeNavigate(navigation=>{
    if(!browser||!canWrite||!dirty)return;
    if(navigation.type==='leave'){navigation.cancel();return;}
    const target=navigation.to?.url;
    if(!navigation.willUnload&&target?.pathname===page.url.pathname&&
      hubRouteOrganization(target.searchParams,permitted)===organization)return;
    if(!mayLeaveQuiz())navigation.cancel();
  });
  function show(next:typeof view){
    if(busy)return;
    view=next;
    if(next==='positions')positionsOpened=true;
    activeDetailRequest++;selectedId=null;detail=null;error=null;success=null;
  }
  async function backToList(){
    const id=selectedId;
    show('list');
    await tick();
    document.getElementById('quiz-'+id)?.focus();
  }
  function resetDraft(){
    title='';weekNumber=1;position='all';topic='general';currentQuestion=0;
    questions=[newQuizQuestion(),newQuizQuestion(),newQuizQuestion()];
  }

  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  const scope=$derived([$auth.session?.user.id,$auth.session?.user.role,organization,canWrite].join(':'));
  $effect(()=>{
    void scope;
    view='list';positionsOpened=false;query='';status='';success=null;
    resetDraft();
  });
  $effect(()=>{
    const owner=organization,actor=$auth.session?.user.id,generation=reload;
    void actor;void generation;
    items=[];detail=null;selectedId=null;error=null;listError=false;loading=false;activeDetailRequest++;
    if(!browser||!owner||!permitted.includes(owner))return;
    const abort=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const response=await fetch('/api/admin/hub/player-quizzes?organization_id='+owner,{
          credentials:'same-origin',cache:'no-store',signal:abort.signal});
        if(abort.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){void auth.bootstrap();return;}
        if(!response.ok)throw new Error();
        const value:unknown=await response.json();
        if(!validAdminQuizList(value,owner))throw new Error();
        if(!abort.signal.aborted)items=value.items;
      }catch{
        if(!abort.signal.aborted)listError=true;
      }finally{if(!abort.signal.aborted)loading=false;}
    })();
    return()=>abort.abort();
  });

  async function createDraft(){
    const owner=organization,actor=$auth.session?.user.id;
    if(!owner||!permitted.includes(owner)||!canWrite||busy||!draftValid){
      error='Συμπλήρωσε τουλάχιστον τρεις ερωτήσεις με τέσσερις διαφορετικές απαντήσεις.';return;
    }
    busy=true;error=null;success=null;
    try{
      const response=await fetch('/api/admin/hub/player-quizzes?organization_id='+owner,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(draft)});
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();return;}
      if(!response.ok)throw new Error();
      const v:unknown=await response.json();
      if(!v||typeof v!=='object'||Array.isArray(v)||
        (v as Record<string,unknown>).organization_id!==owner||
        (v as Record<string,unknown>).status!=='review_required'||
        (v as Record<string,unknown>).question_count!==questions.length)throw new Error();
      if(organization!==owner||$auth.session?.user.id!==actor)return;
      success='Το κουίζ καταχωρίστηκε για ανεξάρτητο ανθρώπινο έλεγχο. Δεν έχει δημοσιευθεί.';
      resetDraft();view='list';query='';status='';
      reload++;
    }catch{error='Το πρόχειρο κουίζ δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';}
    finally{busy=false;}
  }
  async function selectQuiz(item:AdminQuizSummary){
    const owner=organization,actor=$auth.session?.user.id;
    if(!owner||!permitted.includes(owner)||!manager||busy)return;
    selectedId=item.id;
    const current=++activeDetailRequest;detail=null;error=null;success=null;
    await tick();
    document.getElementById('quiz-review')?.focus();
    try{
      const response=await fetch('/api/admin/hub/player-quizzes/'+
        encodeURIComponent(item.id)+'?organization_id='+owner,{
          credentials:'same-origin',cache:'no-store'});
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();return;}
      if(!response.ok)throw new Error();
      const v:unknown=await response.json();
      if(!validAdminQuizDetail(v,owner,item.id))throw new Error();
      if(current===activeDetailRequest&&organization===owner&&
        $auth.session?.user.id===actor)detail=v;
    }catch{
      if(current===activeDetailRequest){selectedId=null;error='Δεν επαληθεύτηκαν τα στοιχεία του κουίζ.';}
    }
  }
  async function transition(action:'approve'|'publish'|'withdraw'){
    const selected=detail,owner=organization,actor=$auth.session?.user.id;
    if(!selected||!owner||!manager||busy||
      (action==='approve'&&selected.status!=='review_required')||
      (action==='publish'&&selected.status!=='approved')||
      (action==='withdraw'&&!['review_required','approved','published'].includes(selected.status)))return;
    if(action==='publish'&&!confirm('Να δημοσιευθεί αυτό το εγκεκριμένο κουίζ για τους αθλητές;'))return;
    if(action==='withdraw'&&!confirm('Να αποσυρθεί το κουίζ από όλους τους αθλητές; Οι προηγούμενες βαθμολογίες διατηρούνται.'))return;
    busy=true;error=null;success=null;
    try{
      const response=await fetch('/api/admin/hub/player-quizzes/'+
        encodeURIComponent(selected.id)+'/'+action+'?organization_id='+owner,{
          method:'POST',credentials:'same-origin',cache:'no-store',
          headers:{'X-Lefteria-Admin':'1'}});
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();return;}
      if(response.status===409&&action==='publish'&&(await response.json()).code==='repeat_quiz'){
        if(organization===owner&&$auth.session?.user.id===actor)
          error='Το ίδιο σύνολο ερωτήσεων υπάρχει σε διπλανή εβδομάδα. Αποσύρετε το κουίζ και αλλάξτε τουλάχιστον μία ερώτηση.';
        return;
      }
      if(!response.ok)throw new Error();
      const v:unknown=await response.json();
      if(!validAdminQuizTransition(v,owner,selected.id,
        action==='approve'?'approved':action==='publish'?'published':'withdrawn'))throw new Error();
      if(organization!==owner||$auth.session?.user.id!==actor)return;
      success=action==='approve'
        ?'Ο ανθρώπινος έλεγχος ολοκληρώθηκε. Απαιτείται ξεχωριστή δημοσίευση.'
        :action==='publish'?'Το κουίζ δημοσιεύθηκε για την κατάλληλη προσωπική εβδομάδα.'
        :'Το κουίζ αποσύρθηκε από την εφαρμογή χωρίς διαγραφή βαθμολογιών.';
      detail=null;activeDetailRequest++;reload++;
    }catch{error='Η ενέργεια δεν επιβεβαιώθηκε. Ίσως απαιτείται διαφορετικός υπεύθυνος ή νέα ανάκτηση.';}
    finally{busy=false;}
  }
  function removeQuestion(index:number){
    if(busy||questions.length<=3||(started(questions[index])&&!confirm('Να αφαιρεθεί η ερώτηση;')))return;
    questions=questions.filter((_,i)=>i!==index);
    currentQuestion=Math.min(index,questions.length-1);
  }
  function resetQuestions(){
    if(busy||(questions.some(started)&&!confirm('Να διαγραφούν όλες οι ερωτήσεις;')))return;
    questions=[newQuizQuestion(),newQuizQuestion(),newQuizQuestion()];currentQuestion=0;
  }
</script>

<svelte:head><title>Εβδομαδιαία κουίζ · Σχολή Ποδοσφαίρου | ΛΕΥΤΕΡΙΑ FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="hub" busy={$auth.busy||busy} onLogout={()=>{if(mayLeaveQuiz())void auth.logout();}}>
    <div class="editor" data-testid="weekly-quiz-admin">
      <header class="admin-workspace-intro">
        <h1>Εβδομαδιαία ποδοσφαιρικά κουίζ</h1>
        <p>Άλλος υπεύθυνος εγκρίνει το κουίζ πριν από τη δημοσίευση.</p>
        {#if returnHref}<a href={returnHref}>Επιστροφή στη Σχολή Ποδοσφαίρου</a>{/if}
      </header>
      {#if permitted.length&&!organization}
        <p class="error" role="alert">Ο οργανισμός στον σύνδεσμο δεν είναι διαθέσιμος για τον λογαριασμό σας.</p>
        <a href={dedicated?'/admin/playerx/quizzes':'/admin/hub/player-quizzes'}>Άνοιγμα διαθέσιμου οργανισμού</a>
      {:else if organization}
        <div class="toolbar">
          <span class="admin-organization-context-label" data-testid="quiz-admin-organization">{organization==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC · Πρώτη ομάδα':'ΛΕΥΤΕΡΙΑ FC Academy'}</span>
          {#if view==='list'&&!selectedId}
            <button type="button" disabled={loading||busy} onclick={()=>reload++}>Ανανέωση</button>
          {/if}
        </div>
        <div class="admin-workspace-tabs" role="group" aria-label="Εργασίες κουίζ">
          <button type="button" disabled={busy} aria-pressed={view==='list'} onclick={()=>show('list')}>Κουίζ</button>
          {#if canWrite}
            <button type="button" disabled={busy} aria-pressed={view==='create'} onclick={()=>show('create')}>
              {dirty?'Συνέχεια πρόχειρου':'Νέο κουίζ'}
            </button>
          {/if}
          {#if $auth.session.user.role==='super_admin'&&organization}
            <button type="button" disabled={busy} aria-pressed={view==='positions'} onclick={()=>show('positions')}>Θέσεις αθλητών</button>
          {/if}
        </div>
        {#if error}<p role="alert" class="error">{error}</p>{/if}
        {#if success}<p role="status" class="success">{success}</p>{/if}
        {#if view==='create'&&canWrite}
          <section class="panel" aria-labelledby="quiz-create">
            <h2 id="quiz-create">Νέο κουίζ για έλεγχο</h2>
            <p>Η εβδομάδα μετρά από την έναρξη κάθε παίκτη. Ετοιμάστε διαφορετικές ερωτήσεις για κάθε διαδοχική εβδομάδα. Η αλλαγή σειράς δεν αρκεί.</p>
            <p>Το πρόχειρο παραμένει σε αυτή τη σελίδα μέχρι να το υποβάλεις. Η υποβολή δεν το δημοσιεύει.</p>
            <label>Τίτλος κουίζ · 5–180 χαρακτήρες
              <input type="text" disabled={busy} maxlength="180" bind:value={title}
                placeholder="Εβδομάδα 1 · Θέσεις και ρόλοι"/>
            </label>
            <div class="fields">
              <label>Εβδομάδα · 1–520
                <input type="number" disabled={busy} min="1" max="520" bind:value={weekNumber}/>
              </label>
              <label>Θέμα
                <select disabled={busy} bind:value={topic}>
                  {#each QUIZ_TOPICS as t}<option value={t}>{topics[t]}</option>{/each}
                </select>
              </label>
              <label>Θέση
                <select disabled={busy} bind:value={position}>
                  {#each QUIZ_POSITIONS as p}<option value={p}>{positions[p]}</option>{/each}
                </select>
              </label>
            </div>
            <p role="status">Ολοκληρωμένες ερωτήσεις · {complete.filter(Boolean).length} από {questions.length}</p>
            <div class="actions steps" role="group" aria-label="Επιλογή ερώτησης">
              {#each complete as done,index}
                <button type="button" disabled={busy} aria-pressed={currentQuestion===index}
                  aria-label={'Ερώτηση '+(index+1)+(done?' ολοκληρωμένη':' ημιτελής')}
                  onclick={()=>currentQuestion=index}>{index+1}{done?' ✓':''}</button>
              {/each}
            </div>
            {#each questions as question,index (index)}
              <fieldset hidden={index!==currentQuestion} disabled={busy}>
                <legend>
                  <span class="admin-hint-row">Ερώτηση {index+1} από {questions.length}
                    <ContextHint label="Μορφή απαντήσεων" context={[$auth.session?.user.id,organization,currentQuestion].join(':')}
                      text="Γράψε τέσσερις διαφορετικές απαντήσεις. Χρησιμοποίησε μία γραμμή ανά πεδίο, χωρίς κενά στην αρχή ή στο τέλος."/>
                  </span>
                </legend>
                <label>Ερώτηση · 10–500 χαρακτήρες
                  <textarea rows="3" maxlength="500" bind:value={question.prompt}></textarea>
                </label>
                <strong>4 διαφορετικές απαντήσεις</strong>
                <div class="answers">
                  {#each [0,1,2,3] as optionIndex}
                    <label>Απάντηση {optionIndex+1}
                      <input type="text" maxlength="500"
                        bind:value={question.choices[optionIndex]}/>
                    </label>
                  {/each}
                </div>
                <label>Σωστή απάντηση
                  <select bind:value={question.correct_index}>
                    <option value={0}>1</option><option value={1}>2</option>
                    <option value={2}>3</option><option value={3}>4</option>
                  </select>
                </label>
                <label>Σημείωση για τον ανθρώπινο έλεγχο
                  <textarea rows="2" maxlength="2000" bind:value={question.explanation}></textarea>
                </label>
                {#if questions.length>3}
                  <button type="button" disabled={busy}
                    onclick={()=>removeQuestion(index)}>Αφαίρεση ερώτησης</button>
                {/if}
              </fieldset>
            {/each}
            <div class="actions">
              <button type="button" disabled={busy||questions.length>=20}
                onclick={()=>{questions=[...questions,newQuizQuestion()];currentQuestion=questions.length-1}}>
                Προσθήκη ερώτησης ({questions.length}/20)</button>
              <button type="button" disabled={busy} onclick={resetQuestions}>Καθαρισμός ερωτήσεων</button>
              <button type="button" class="primary" disabled={busy||!draftValid}
                onclick={()=>void createDraft()}>{busy?'Υποβολή…':'Υποβολή για ανθρώπινο έλεγχο'}</button>
            </div>
          </section>
        {:else if view==='list'&&!selectedId}
          <section aria-label="Καταχωρισμένα κουίζ">
            {#if loading}<p role="status">Φόρτωση…</p>
            {:else if listError}<p role="alert" class="error">Δεν φορτώθηκαν με ασφάλεια τα κουίζ. Πάτησε «Ανανέωση».</p>
            {:else if !items.length}<p>Δεν έχουν υποβληθεί κουίζ.</p>
            {:else}
              <div class="filters">
                <label>Αναζήτηση
                  <input type="search" bind:value={query} placeholder="Τίτλος, θέμα, θέση ή εβδομάδα"/>
                </label>
                <label>Κατάσταση
                  <select bind:value={status}>
                    <option value="">Όλες</option>
                    {#each Object.entries(states) as [value,name]}<option {value}>{name}</option>{/each}
                  </select>
                </label>
              </div>
              <div class="toolbar">
                <span role="status">{results.length} από {items.length} κουίζ στη λίστα</span>
                {#if query||status}<button type="button" onclick={()=>{query='';status=''}}>Καθαρισμός</button>{/if}
              </div>
              {#snippet summary(item:AdminQuizSummary)}
                <span class="tag" class:review={item.status==='review_required'}>{states[item.status]}</span>
                <strong>{item.title}</strong>
                <span>Εβδομάδα {item.week_number} · {topics[item.topic]} · {positions[item.position]}</span>
                <span>{item.question_count} ερωτήσεις</span>
              {/snippet}
              <ul class="list">
                {#each results as item (item.id)}
                  <li>
                    {#if manager}
                      <button id={'quiz-'+item.id} class="row" type="button" disabled={busy} onclick={()=>void selectQuiz(item)}>
                        {@render summary(item)}<span aria-hidden="true" class="arrow">→</span>
                      </button>
                    {:else}<div class="row">{@render summary(item)}</div>{/if}
                  </li>
                {:else}
                  <li>Δεν βρέθηκε κουίζ με αυτά τα φίλτρα.</li>
                {/each}
              </ul>
            {/if}
          </section>
        {:else if view==='list'&&manager}
            <button type="button" disabled={busy} onclick={backToList}>← Πίσω στη λίστα</button>
            <section class="panel">
              <h2 id="quiz-review" tabindex="-1">{detail?.title??'Έλεγχος κουίζ'}</h2>
              {#if detail}
                <p>Εβδομάδα {detail.week_number} · {topics[detail.topic]} · {positions[detail.position]}</p>
                <strong class="tag">{states[detail.status]}</strong>
                {#each detail.questions as question (question.id)}
                  <div class="review-question">
                    <strong>{question.sequence}. {question.prompt}</strong>
                    <ol>
                      {#each question.choices as choice,index}
                        <li class:correct={index===question.correct_index}>
                          {choice}{index===question.correct_index?' ✓':''}
                        </li>
                      {/each}
                    </ol>
                    {#if question.explanation}<p>{question.explanation}</p>{/if}
                  </div>
                {/each}
                {#if detail.status==='review_required'}
                  <button type="button" class="primary" disabled={busy}
                    onclick={()=>void transition('approve')}>Έγκριση κουίζ</button>
                {:else if detail.status==='approved'}
                  <button type="button" class="primary" disabled={busy}
                    onclick={()=>void transition('publish')}>Δημοσίευση για αθλητές</button>
                {/if}
                {#if ['review_required','approved','published'].includes(detail.status)}
                  <button type="button" disabled={busy}
                    onclick={()=>void transition('withdraw')}>Απόσυρση κουίζ</button>
                {/if}
              {:else}
                <p role="status">Φόρτωση ερωτήσεων…</p>
              {/if}
            </section>
        {/if}
        {#if $auth.session.user.role==='super_admin' && organization && positionsOpened}
          <div hidden={view!=='positions'}>
          {#key $auth.session.user.id+':'+organization}
            <AdminVerifiedLearningPosition {organization} actorId={$auth.session.user.id}/>
          {/key}
          </div>
        {/if}
      {:else}
        <p role="alert">Δεν έχετε πρόσβαση στη διαχείριση κουίζ.</p>
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  .editor{min-width:0;overflow-wrap:anywhere}
  h2{margin:0 0 8px;scroll-margin-top:100px}
  .panel p,.toolbar,.row{color:var(--admin-muted);font-size:14px;line-height:1.55}
  a{display:inline-flex;align-items:center;min-height:44px;color:var(--admin-accent)}
  .toolbar,.actions{display:flex;flex-wrap:wrap;align-items:center;gap:8px;margin:12px 0}
  .toolbar{justify-content:space-between}
  .panel,.row,fieldset{min-width:0;border:1px solid var(--admin-line);padding:12px;background:var(--admin-soft)}
  .panel,fieldset{margin:14px 0}
  .filters,.fields,.answers,.list{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}
  .fields{grid-template-columns:repeat(3,minmax(0,1fr))}
  .filters{grid-template-columns:2fr minmax(165px,1fr)}
  label{display:grid;gap:6px;font-size:14px;font-weight:600;min-width:0;margin:8px 0}
  input,select,textarea,button{box-sizing:border-box;min-width:0;min-height:44px;background:var(--admin-surface);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:10px;font:inherit}
  input,select,textarea{width:100%}
  legend{font-weight:700;font-size:16px;padding:0 6px;color:var(--admin-accent)}
  button{font-weight:600;color:var(--admin-accent);cursor:pointer}
  button:disabled{opacity:.55;cursor:default}
  button:enabled:hover{border-color:var(--admin-accent)}
  .steps button{min-width:44px}
  .primary,.steps [aria-pressed=true]{background:var(--admin-gold);color:var(--admin-ink);font-weight:700}
  .list{list-style:none;padding:0}
  .row{position:relative;width:100%;height:100%;display:grid;align-content:start;justify-items:start;gap:4px;text-align:left;font-weight:400}
  .row strong{font:700 20px/1.3 var(--admin-display);color:var(--admin-text);margin:6px 0}
  .tag{font-size:13px;font-weight:700;color:var(--admin-text);padding:4px 8px;background:var(--admin-surface)}
  .tag.review{color:var(--admin-accent);background:var(--admin-tint);border-inline-start:3px solid currentColor}
  .arrow{position:absolute;right:16px;top:10px;color:var(--admin-accent);font-size:21px}
  .review-question{padding:13px 0;margin-top:12px;border-top:1px solid var(--admin-line);font-size:15px;line-height:1.7}
  .review-question li.correct,.success{color:var(--admin-success-ink);font-weight:700}
  .error{color:var(--admin-error-ink)}
  @media(max-width:680px){
    .filters,.fields,.answers,.list{grid-template-columns:minmax(0,1fr);gap:6px}
    .admin-workspace-tabs button{flex:auto}
    .panel{padding:12px}
    label{margin:4px 0}
  }
</style>
