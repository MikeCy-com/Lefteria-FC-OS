<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import {positions,roles,type Position} from '../playerx/studio-positions.ts';
  import {calendarDay,range} from './playerx-reading-weeks.ts';
  import {arrange,blankPack,board,emptyQuestion,formats,labels,problem,topics,type Material,type Board,type Slot} from './playerx-studio.ts';
  import StudioPitch from './StudioPitch.svelte';
  import type {HubOrganization} from './hub-editorial.ts';

  let {organization,canWrite,onExpired,onRevoked,openAgents,openLibrary,quizPath}:{
    organization:HubOrganization;canWrite:boolean;onExpired:()=>void;onRevoked:()=>void;
    openAgents:()=>void;openLibrary:()=>void;quizPath:string;
  }=$props();
  const controller=new AbortController();
  let week=$state.raw<Board|null>(null),busy=$state(false),notice=$state(''),error=$state('');
  let chosen=$state<Position|null>(null),draft=$state<Material|null>(null),making=$state(false);
  let all=$state('all'),weeks=$state(1),size=$state(7),unit=$state(1),topic=$state('decision_making');
  let top=$state<HTMLHeadingElement>(),part=$state(0),editingForm=$state(false);
  let row=$derived(week?.items.find(s=>s.position===chosen)),past=$derived(!!week&&week.week_start<week.current_week);
  let total=$derived(week?.items.filter(s=>s.available).length??0);
  let pending=$derived(week?.items.some(s=>s.status==='queued'||s.status==='working'));
  let invalid=$derived(draft&&chosen?problem(draft,chosen):'');
  export function editing(){return editingForm||busy;}
  const go=()=>void tick().then(()=>{top?.focus({preventScroll:true});top?.scrollIntoView({block:'start'});});
  function back(){
    if(busy||editingForm&&!window.confirm('Να φύγετε χωρίς να αποθηκεύσετε τις αλλαγές;'))return;
    chosen=null;draft=null;making=false;editingForm=false;error='';notice='';go();
  }
  function select(role:Position,slot?:Slot){
    if(busy)return;
    chosen=role;part=0;notice='';error='';
    draft=slot?.material?structuredClone(slot.material):slot&&slot.status!=='withdrawn'?null:arrange(role,size);
    editingForm=canWrite&&!past&&(!slot||slot.status==='withdrawn');
    if(editingForm&&draft&&slot?.status==='withdrawn')draft.pack=null;
    go();
  }
  function resize(n:number){
    if(!chosen||!draft||n===draft.size||!window.confirm('Να αλλάξει το μέγεθος γηπέδου; Θα επανέλθουν οι αρχικές θέσεις των παικτών.'))return;
    draft={...arrange(chosen,n),title:draft.title,objective:draft.objective,pack:draft.pack};
  }
  const questions=['Γήπεδο','Μάθημα','Κουίζ'];
  type Action='read'|'queue'|'retry'|'save'|'submit'|'approve'|'publish'|'withdraw';
  const ask:Partial<Record<Action,string>>={
    submit:'Να σταλεί η έκδοση για ανεξάρτητο έλεγχο; Η ύλη που συνοδεύει τη φάση θα σταλεί στη Βιβλιοθήκη και στα Κουίζ για χωριστή έγκριση.',
    approve:'Ελέγξατε τη θέση, τη διάταξη και τον στόχο; Να εγκριθεί αυτή η φάση;',
    publish:'Να προγραμματιστεί η εγκεκριμένη φάση για τη συγκεκριμένη θέση και εβδομάδα;',
    withdraw:'Να αποσυρθεί η φάση; Το μάθημα και το κουίζ ελέγχονται χωριστά και δεν διαγράφονται.',
    retry:'Να ζητηθεί νέα παραγωγή για τη συγκεκριμένη θέση; Θα χρησιμοποιηθεί μία εντολή AI.'
  };
  async function send(action:Action='read',date:string|null=week?.week_start??null,quiet=false){
    if(busy||controller.signal.aborted||action!=='read'&&!canWrite)return;
    if(action==='save'&&(!chosen||!draft||invalid)){error=invalid;return;}
    if(ask[action]&&!window.confirm(ask[action]))return;
    const owner=organization,requested=chosen;
    busy=true;error='';if(!quiet)notice='';
    const live=()=>!controller.signal.aborted&&organization===owner;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {response,data,error:failure}=await api.POST('/api/admin/playerx/reading/studio',{
        credentials:'same-origin',cache:'no-store',redirect:'error',headers:{'X-Lefteria-Admin':'1'},
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(22000)]),
        body:{organization_id:owner,action,week_start:date,position:action==='read'?null:action==='queue'?all:chosen,
          version:action==='read'||action==='queue'?null:row?.version??0,material:action==='save'?draft:null,
          batch:action==='queue'?{weeks,unit,size,topic}:null}
      });
      if(!live())return;
      if(response.status===401||response.status===403){week=null;draft=null;editingForm=false;response.status===401?onExpired():onRevoked();return;}
      if(response.status===409){
        const issues:Record<string,string>={studio_limit:'Οι διαθέσιμες εντολές AI δεν επαρκούν. Επιλέξτε λιγότερες θέσεις ή εβδομάδες.',
          studio_disabled:'Η παραγωγή AI δεν είναι ενεργή. Ελέγξτε τον βοηθό «Μάθηση» και τις ρυθμίσεις διακομιστή.',
          studio_repeat:'Σε διπλανή εβδομάδα υπάρχει η ίδια διάταξη, το ίδιο μάθημα ή το ίδιο σύνολο ερωτήσεων. Επεξεργαστείτε το πρόχειρο.',
          studio_conflict:'Υπάρχει ήδη κουίζ για αυτή την ενότητα και θέση. Ελέγξτε την ενότητα.'};
        error=issues[failure?.code??'']??'Η έκδοση ή η πρόσβαση άλλαξε. Επιστρέψτε στην εβδομάδα και πατήστε Ανανέωση.';go();return;
      }
      if(response.status===400){error='Ελέγξτε τις ηλικίες, τις ερωτήσεις και τις θέσεις των παικτών.';go();return;}
      if(!response.ok)throw Error();
      const next=board(data,owner,date);
      week=next;making=false;editingForm=false;
      if(action==='queue'){
        notice=Number(next.added)?'Προστέθηκαν '+next.added+' εντολές. Το AI ετοιμάζει ιδιωτικά πρόχειρα.':'Οι θέσεις έχουν ήδη υλικό. Δεν προστέθηκαν εντολές.';
      }else if(action!=='read'){
        const updated=next.items.find(s=>s.position===requested);
        if(!updated)throw Error();
        draft=updated.material?structuredClone(updated.material):null;
        notice={save:'Το πρόχειρο αποθηκεύτηκε.',submit:'Η φάση περιμένει έλεγχο από δεύτερο υπεύθυνο.',
          approve:'Η φάση εγκρίθηκε. Ακολουθεί η δημοσίευση.',publish:'Η φάση προγραμματίστηκε.',
          retry:'Το AI θα δοκιμάσει ξανά.',withdraw:'Η φάση αποσύρθηκε.'}[action];
        if(action==='withdraw'||action==='retry'){draft=null;chosen=null;}
      }else if(!quiet){chosen=null;draft=null;}
      if(!quiet)go();
    }catch{if(live())error='Η ενημέρωση δεν επιβεβαιώθηκε. Ελέγξτε την εβδομάδα πριν επαναλάβετε την ενέργεια.';}
    finally{if(live())busy=false;}
  }
  onMount(()=>{
    void send();
    const timer=setInterval(()=>{if(!document.hidden&&!chosen&&!making&&!busy&&pending&&!error)void send('read',week?.week_start,true);},12000);
    return ()=>{clearInterval(timer);controller.abort();};
  });
</script>

<section class="studio" aria-label="Σχεδιασμός για Unity" aria-busy={busy}>
  <header>
    <div><small>PLAYERX SIMULATOR{week?'  /  '+range(week.week_start):''}</small>
      <h2 tabindex="-1" bind:this={top}>{chosen?positions[chosen]:making?'Πλάνο με AI':'Πρόγραμμα ανά θέση'}</h2></div>
    {#if chosen||making}<button onclick={back} disabled={busy}>← Στην εβδομάδα</button>
    {:else if week}
      <div class="row">
        <button aria-label="Προηγούμενη εβδομάδα" disabled={busy||week.week_start<=calendarDay(week.current_week,-364)}
          onclick={()=>send('read',calendarDay(week!.week_start,-7))}>←</button>
        <button onclick={()=>send('read',null)} disabled={busy}>Αυτή την εβδομάδα</button>
        <button aria-label="Επόμενη εβδομάδα" disabled={busy||week.week_start>=calendarDay(week.current_week,728)}
          onclick={()=>send('read',calendarDay(week!.week_start,7))}>→</button>
      </div>
    {/if}
  </header>
  {#if busy}<p role="status">Ενημέρωση εβδομάδας…</p>{/if}
  {#if notice}<p class="success" role="status">{notice}</p>{/if}
  {#if error}<p class="alert" role="alert">{error}</p>{#if !week}<button onclick={()=>send()}>Δοκιμή ξανά</button>{/if}{/if}
  {#if week}
    {#if making}
      <section class="card">
        <h3>Ετοίμασε μάθημα, κουίζ και άσκηση 3D</h3>
        <p>Το AI συμπληρώνει μόνο κενές θέσεις. Κάθε πρόχειρο περιέχει ένα μάθημα, τρεις ερωτήσεις με εξηγήσεις και τη διάταξη του αγώνα. Οι ηλικίες και η γλώσσα ακολουθούν τον βοηθό μάθησης της σχολής.</p>
        {#if !week.ai_enabled||!week.agent_enabled}
          <div class="warn">
            {#if !week.ai_enabled}<p>Η υπηρεσία AI για τον προσομοιωτή είναι κλειστή στον διακομιστή.</p>{/if}
            {#if !week.agent_enabled}<p>Ενεργοποιήστε τον βοηθό μάθησης και ορίστε ηλικίες και γλώσσα.</p><button onclick={openAgents}>Βοηθοί AI →</button>{/if}
          </div>
        {/if}
        <fieldset disabled={busy}>
          <div class="pair">
            <label>Θέσεις<select bind:value={all}><option value="all">Όλες οι θέσεις</option>{#each roles as r}<option value={r}>{positions[r]}</option>{/each}</select></label>
            <label>Διάρκεια<select bind:value={weeks}>{#each [1,2,4] as w}<option value={w}>{w} {w===1?'εβδομάδα':'εβδομάδες'}</option>{/each}</select></label>
            <label>Θέμα<select bind:value={topic}>{#each Object.entries(topics) as [key,name]}<option value={key}>{name}</option>{/each}</select></label>
            <label>Μορφή παιχνιδιού<select bind:value={size}>{#each formats as n}<option value={n}>{n}v{n}</option>{/each}</select></label>
            <label>Πρώτη ενότητα μαθητή<input type="number" bind:value={unit} min="1" max={521-weeks}/></label>
          </div>
          <p>Η πρώτη ενότητα ορίζει τη σειρά του κουίζ στην πορεία του μαθητή. Οι ασκήσεις Unity ακολουθούν τις ημερομηνίες της σχολής.</p>
          <div class="row">
            <strong>Έως {weeks*(all==='all'?6:1)} εντολές · {week.remaining} διαθέσιμες</strong>
            <button class="primary" disabled={!canWrite||!week.ai_enabled||!week.agent_enabled||!Number.isInteger(unit)||unit<1||unit>521-weeks||
              calendarDay(week.week_start,7*(weeks-1))>calendarDay(week.current_week,728)||!Number(week.remaining)}
              onclick={()=>send('queue')}>Δημιουργία προχείρων</button>
          </div>
        </fieldset>
      </section>
    {:else if !chosen}
      <div class="tools">
        <div><strong>{total} / 6 θέσεις δημοσιευμένες</strong><p>Δευτέρα έως Κυριακή · Ώρα Κύπρου</p></div>
        <div class="row">
          <button onclick={()=>send()} disabled={busy}>Ανανέωση</button>
          {#if canWrite&&!past}<button class="primary" disabled={busy} onclick={()=>{making=true;error='';notice='';go();}}>Πλάνο με AI</button>{/if}
        </div>
      </div>
      {#if pending}<p role="status">Το AI δουλεύει στο παρασκήνιο. Μπορείτε να φύγετε και να επιστρέψετε αργότερα.</p>{/if}
      <div class="grid">
        {#each roles as r,i}
          {@const s=week.items.find(x=>x.position===r)}
          <button class="tile" class:ready={s?.available} disabled={busy||(!s&&(past||!canWrite))} onclick={()=>select(r,s)}>
            <span class="status"><span>0{i+1} / {s?.origin==='ai'?'AI':'UNITY'}</span><b>{s?.status==='published'&&!s.available?'Σε παύση':s?labels[s.status]:'Κενή θέση'}</b></span>
            <strong>{positions[r]}</strong>
            {#if s?.material&&s.status!=='withdrawn'}
              <span>{s.material.title}</span><span class="tag">{s.material.size}v{s.material.size} · {s.material.pack?'Μάθημα και '+s.material.pack.questions.length+' ερωτήσεις':'Άσκηση 3D'} →</span>
            {:else if s&&s.status!=='withdrawn'}
              <span>{s.status==='failed'?'Ελέγξτε την εντολή →':'Προετοιμασία προχείρου…'}</span>
            {:else}<span class="tag">{canWrite&&!past?'+ Νέα άσκηση':'Χωρίς άσκηση'}</span>{/if}
          </button>
        {/each}
      </div>
      <p>Αν μια θέση μείνει κενή, δεν επαναλαμβάνεται η άσκηση της προηγούμενης εβδομάδας.</p>

    {:else}
      {#if row&&row.status!=='withdrawn'}
        <div class="tools">
          <strong>{labels[row.status]} · Έκδοση {row.version}{row.origin==='ai'?' · AI':''}</strong>
          {#if canWrite&&!past&&!editingForm}
            <div class="row">
              {#if row.status==='draft'}
                <button disabled={busy} onclick={()=>editingForm=true}>Επεξεργασία</button>
                <button class="primary" disabled={busy} onclick={()=>send('submit')}>Υποβολή για έλεγχο</button>
              {:else if row.can_approve}<button class="primary" disabled={busy} onclick={()=>send('approve')}>Έγκριση φάσης</button>
              {:else if row.status==='approved'}<button class="primary" disabled={busy} onclick={()=>send('publish')}>Δημοσίευση στο Unity</button>
              {:else if row.status==='failed'}
                <button onclick={()=>{draft=arrange(chosen!,size);editingForm=true;}} disabled={busy}>Χειροκίνητη δημιουργία</button>
                <button disabled={busy||!week.ai_enabled||!week.agent_enabled} onclick={()=>send('retry')}>Νέα προσπάθεια AI</button>
              {/if}
              <button disabled={busy} onclick={()=>send('withdraw')}>Απόσυρση</button>
            </div>
          {/if}
        </div>
        {#if row.status==='failed'}
          <p role="alert" class="alert">{row.error==='settings_changed'?'Άλλαξαν οι ρυθμίσεις ή η πρόσβαση στη σχολή.':row.error==='moderation_blocked'?'Το υλικό απορρίφθηκε στον έλεγχο ασφάλειας.':row.error==='invalid_output'?'Η απάντηση δεν πληρούσε τις προδιαγραφές.':'Η υπηρεσία AI δεν ολοκλήρωσε το πρόχειρο.'}</p>
        {:else if row.status==='submitted'&&!row.can_approve}
          <p>Την έγκριση αναλαμβάνει δεύτερος υπεύθυνος, που δεν συνέταξε το πρόχειρο.</p>
        {/if}
        {#if row.lesson_id&&row.quiz_id}
          <div class="row review"><p>Η έγκριση της φάσης αφορά μόνο το Unity. Ελέγξτε ξεχωριστά το μάθημα και το κουίζ.</p>
            <button onclick={openLibrary}>Βιβλιοθήκη →</button><a href={quizPath+'?organization_id='+organization}>Κουίζ →</a></div>
        {/if}
      {/if}
      {#if draft}
        <div class="layout">
          <div class="card pitch">
            <StudioPitch bind:value={draft} role={chosen} editable={editingForm&&!busy} {resize}/>
          </div>
          <div class="card">
            <div class="row parts">
              {#each questions as title,i}
                <button aria-pressed={part===i} disabled={busy||i>0&&!draft.pack&&!editingForm}
                  onclick={()=>{part=i;error='';}}>{title}</button>
              {/each}
            </div>
            <fieldset disabled={busy||!editingForm}>
              {#if part===0}
                <label>Τίτλος<input maxlength="96" placeholder="Πρώτη πάσα υπό πίεση" bind:value={draft.title}/></label>
                <label>Στόχος στο Unity<textarea maxlength="240" rows="3" placeholder="Τι θέλεις να δοκιμάσει ο παίκτης;" bind:value={draft.objective}></textarea></label>
                {#if draft.pack}
                  <div class="summary"><small>ΕΝΟΤΗΤΑ {draft.pack.unit}</small>
                    <h3>{topics[draft.pack.topic]}</h3>
                    <p>{draft.pack.age_min}–{draft.pack.age_max} ετών · {draft.pack.questions.length} ερωτήσεις</p>
                    {#if editingForm}<button onclick={()=>{if(window.confirm('Να αφαιρεθούν το μάθημα και οι ερωτήσεις από το πρόχειρο;'))draft!.pack=null;}}>Αφαίρεση ύλης</button>{/if}
                  </div>
                {:else if editingForm}
                  <button onclick={()=>{draft!.pack=blankPack();part=1;}}>+ Μάθημα και κουίζ</button>
                {/if}
              {:else if !draft.pack}
                <p>Η άσκηση μπορεί να δημοσιευτεί μόνη της ή να συνοδεύεται από διδακτικό υλικό.</p>
                <button onclick={()=>{draft!.pack=blankPack();part=1;}}>Προσθήκη ύλης</button>
              {:else if part===1}
                {@const p=draft.pack}
                <div class="pair">
                  <label>Ενότητα μαθητή<input type="number" min="1" max="520" bind:value={p.unit}/></label>
                  <label>Θέμα<select bind:value={p.topic}>{#each Object.entries(topics) as [key,name]}<option value={key}>{name}</option>{/each}</select></label>
                  <label>Από ηλικία<input type="number" min="6" max="18" bind:value={p.age_min}/></label>
                  <label>Έως ηλικία<input type="number" min={p.age_min} max="18" bind:value={p.age_max}/></label>
                </div>
                <label>Κείμενο μαθήματος<textarea rows="9" maxlength="6000" bind:value={p.lesson}></textarea></label>
                <small>{p.lesson.length} / 6.000 χαρακτήρες</small>
                <p>Το μάθημα και το κουίζ ακολουθούν την πορεία του μαθητή και τους χρόνους αξιολόγησης.</p>
              {:else}
                {@const p=draft.pack}
                {#each p.questions as q,i}
                  <section class="question">
                    <label>Ερώτηση {i+1}<textarea rows="2" maxlength="500" bind:value={q.prompt}></textarea></label>
                    {#each q.choices as answer,j}
                      <div class="answer">
                        <input type="radio" name={'correct-'+i} value={j} bind:group={q.correct_index} aria-label={'Σωστή απάντηση '+(j+1)+' στην ερώτηση '+(i+1)}/>
                        <input aria-label={'Απάντηση '+(j+1)+' στην ερώτηση '+(i+1)} maxlength="500" value={answer} oninput={e=>q.choices[j]=e.currentTarget.value}/>
                      </div>
                    {/each}
                    <label>Εξήγηση<textarea rows="2" maxlength="500" bind:value={q.explanation}></textarea></label>
                    {#if editingForm&&p.questions.length>3}<button onclick={()=>p.questions.splice(i,1)}>Αφαίρεση ερώτησης</button>{/if}
                  </section>
                {/each}
                {#if editingForm&&p.questions.length<20}<button onclick={()=>p.questions.push(emptyQuestion())}>+ Ερώτηση</button>{/if}
              {/if}
            </fieldset>
            {#if editingForm}
              <div class="save">
                {#if invalid}<p>{invalid}</p>{/if}
                <button class="primary" disabled={busy||!!invalid} onclick={()=>send('save')}>Αποθήκευση προχείρου</button>
              </div>
              <p>Η αποθήκευση καλύπτει το γήπεδο, το μάθημα και το κουίζ.</p>
            {/if}
          </div>
        </div>
      {/if}
    {/if}
  {/if}
</section>
<style>
  .studio{padding:clamp(10px,1.3vw,20px);background:#080b09;border:1px solid #222b25;border-radius:20px;font:400 1rem/1.48 var(--club-font-body,system-ui);min-width:0;color:#f4f7f5;overflow-wrap:anywhere;--green:var(--playerx-green,#4bff17)}
  .studio :global(*){box-sizing:border-box;min-width:0}
  header,.tools,.row,.status{display:flex;flex-wrap:wrap;align-items:center;gap:10px}
  header,.tools,.status{justify-content:space-between}header{margin-bottom:20px}
  .studio header h2{font-weight:800;letter-spacing:-.02em;color:white;font-size:clamp(1.6rem,3vw,2.1rem);margin:.25rem 0 0;line-height:1.15;scroll-margin-top:100px}
  .studio .card h3{font-weight:750;margin:.25rem 0 .45rem;font-size:1.2rem}p{color:#bdc9c4;margin:.65rem 0;font-size:.94rem}
  small,.success,.tag{color:var(--green)}small,.status{font-size:.77rem;letter-spacing:.045em;font-weight:750}
  .studio :global(button),a{cursor:pointer;min-height:44px;background:#1a201d;color:white;border:1px solid #404940;
    border-radius:11px;padding:.62rem .95rem;font:inherit;font-weight:700;line-height:1.18}
  .studio :global(button[aria-pressed=true]:not(.player)),.studio :global(button:not(.player):hover:enabled){border-color:var(--green);color:var(--green)}
  .studio :global(button:disabled){opacity:.55;cursor:default}
  .studio button.primary,.studio button.primary:hover:enabled{color:#081604;background:var(--green);border-color:transparent}
  .studio :global(:focus-visible){outline:2px solid var(--green);outline-offset:3px}
  .grid,.layout,.pair,.studio :global(fieldset){display:grid;gap:14px;align-items:start}
  .grid{grid-template-columns:repeat(auto-fit,minmax(min(252px,100%),1fr))}
  .layout{grid-template-columns:minmax(0,1.26fr) minmax(0,1fr)}
  .pair{grid-template-columns:repeat(auto-fit,minmax(min(164px,100%),1fr))}
  .studio :global(fieldset){padding:0;border:0;margin:18px 0}
  .studio :global(label){display:grid;gap:6px;color:#dfe8df;font-weight:650;font-size:.92rem}
  .studio :global(input),.studio :global(textarea),.studio :global(select){
    background:#090e0b;border-radius:9px;color:white;font:400 1rem/1.42 var(--club-font-body,system-ui);
    padding:10px 12px;border:1px solid #465148;accent-color:var(--green);min-height:46px;width:100%}
  .studio :global(input[type=range]){padding:0;cursor:pointer}
  .studio :global(:disabled:not(button)){opacity:1;color:#eef6ef;-webkit-text-fill-color:#eef6ef}
  .studio :global(textarea){resize:vertical}
  .studio button.tile,.card,.tools,.review,.warn,.alert{padding:clamp(14px,1.55vw,24px);background:#101612;border:1px solid #2b352e;border-radius:18px}
  .studio button.tile{display:grid;gap:9px;min-height:178px;align-content:space-between;text-align:left;width:100%;height:100%;font-size:1rem}
  .studio button.tile strong{font-size:1.28rem}.studio button.tile.ready{background:linear-gradient(125deg,#142813,#111812);border-color:#3e7426}
  .status{color:#b4beb7}.status b,.ready .status{color:#a7f68e}.tag{font-size:.87rem}
  .tools,.review,.warn,.alert{margin-bottom:14px}.tools p{margin:0}.warn,.alert{border-color:#98804d;color:#ffe4a0}
  .parts{gap:6px}.parts button{flex:1;padding:.6rem;font-size:.95rem}
  .summary,.question{padding:14px 0;border-top:1px solid #3b473c}.answer{display:grid;grid-template-columns:28px 1fr;align-items:center;gap:6px;margin:9px 0}
  .answer input[type=radio]{width:21px;height:21px;min-height:21px;margin:0}
  .save{border-top:1px solid #37443a;padding-top:12px}.save button{width:100%}
  @media(min-width:1051px){.pitch{position:sticky;top:24px}}
  @media(max-width:1050px){.layout{grid-template-columns:1fr}}
</style>

