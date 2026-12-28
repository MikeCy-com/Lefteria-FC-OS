<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import ReadingPitch from './ReadingPitch.svelte';
  import {themes,lessonState,readLessons,readFeedback,answerFor,afterAnswer,nextLesson,
    reviewDate,scanOrder,type Theme,type Feedback,type Lesson} from './reading.ts';

  let {session,onExpired}:{session:string;onExpired:()=>void}=$props();
  let lessons=$state.raw<Lesson[]>([]);
  let topic=$state(''),current=$derived(lessons.find(s=>s.topic===topic));
  let phase=$state<'look'|'choose'|'feedback'>('look'),choice=$state(''),focus=$state(0);
  let seen=$state<number[]>([]),reply=$state<Feedback|null>(null);
  let loading=$state(true),saving=$state(false),problem=$state(''),filter=$state<'all'|'due'|Theme>('all');
  let title=$state<HTMLElement>(),panel=$state<HTMLElement>(),collection=$state<HTMLElement>();
  let request:AbortController|undefined;
  const completed=$derived(lessons.filter(s=>s.attempts>0).length);
  const due=$derived(lessons.filter(s=>s.review_due).length);
  const visible=$derived(lessons.filter(s=>filter==='all'||(filter==='due'?s.review_due:s.category===filter)));
  const themesInUse=$derived((Object.keys(themes) as Theme[]).filter(k=>lessons.some(s=>s.category===k)));
  const following=$derived(nextLesson(lessons,current));
  const order=$derived(current?scanOrder(current):[]);
  const unvisited=$derived(order.find(m=>!seen.includes(m.number)));
  const steps=['Παρατήρησε','Αποφάσισε','Εξήγηση'];
  const step=$derived(phase==='look'?0:phase==='choose'?1:2);
  export function pending(){return saving||!!choice&&!reply;}
  export function mayLeave(){
    return !pending()||window.confirm(saving?'Η απάντηση υποβάλλεται. Να φύγεις πριν από την επιβεβαίωση;':
      'Η επιλογή σου δεν έχει υποβληθεί. Θέλεις να φύγεις από τη φάση;');
  }
  async function jump(element:HTMLElement|undefined){
    await tick();element?.focus({preventScroll:true});element?.scrollIntoView({block:'start'});
  }
  function look(number:number){
    focus=number;
    if(!seen.includes(number))seen=[...seen,number];
  }
  function open(lesson:Lesson,scroll=true){
    if(saving||!mayLeave())return;
    topic=lesson.topic;reply=null;phase='look';choice='';seen=[];
    look(scanOrder(lesson)[0].number);
    if(scroll)void jump(title);
  }
  function decide(){
    if(seen.length<3||saving)return;
    phase='choose';void jump(panel);
  }
  function clear(){
    request?.abort();lessons=[];choice='';seen=[];topic='';reply=null;phase='look';
    problem='';loading=true;saving=false;filter='all';
  }
  function begin(){
    request?.abort();
    request=new AbortController();
    return request;
  }
  function options(operation:AbortController){
    return {credentials:'omit' as const,redirect:'error' as const,headers:{Authorization:'Bearer '+session},
      signal:AbortSignal.any([operation.signal,AbortSignal.timeout(15000)])};
  }
  function denied(status:number){
    if(status!==401&&status!==403)return false;
    clear();loading=false;
    if(status===401)onExpired();
    else problem='Οι φάσεις δεν είναι διαθέσιμες για τον λογαριασμό σου αυτή τη στιγμή. Έλεγξε την πρόσβαση στη σχολή.';
    return true;
  }
  async function load(){
    if(!mayLeave())return;
    clear();
    const operation=begin();
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {response,data}=await api.GET('/api/playerx/reading',options(operation));
      if(operation.signal.aborted||denied(response.status))return;
      const list=response.ok?readLessons(data):null;
      if(!list)throw Error();
      lessons=list;
      const first=nextLesson(list);
      if(first)open(first,false);
    }catch{if(!operation.signal.aborted)problem='Δεν φορτώθηκαν οι φάσεις. Έλεγξε τη σύνδεσή σου.';}
    finally{if(!operation.signal.aborted)loading=false;}
  }
  async function submit(){
    const scene=current;
    if(!scene||phase!=='choose'||!choice||saving||reply)return;
    const operation=begin();
    saving=true;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {response,data}=await api.POST('/api/playerx/reading/answer',{
        ...options(operation),body:answerFor(scene,choice)
      });
      if(operation.signal.aborted||denied(response.status))return;
      if(response.status===409){
        clear();loading=false;problem='Η φάση ή η προσπάθειά σου άλλαξε. Φόρτωσε ξανά τη διαδρομή σου.';return;
      }
      const result=response.ok?readFeedback(data,scene):null;
      if(!result)throw Error();
      lessons=lessons.map(s=>s.topic===scene.topic?afterAnswer(s,result):s);
      reply=result;phase='feedback';look(result.target);void jump(panel);
    }catch{
      if(!operation.signal.aborted){
        clear();loading=false;
        problem='Δεν επιβεβαιώθηκε η απάντησή σου. Έλεγξε την πρόοδο πριν προσπαθήσεις ξανά.';
      }
    }finally{if(!operation.signal.aborted)saving=false;}
  }
  onMount(()=>{
    const visibility=()=>{
      if(document.hidden){clear();return;}
      if(loading)void load();
    };
    visibility();
    document.addEventListener('visibilitychange',visibility);
    return ()=>{request?.abort();document.removeEventListener('visibilitychange',visibility);};
  });
</script>

<section class="study" aria-labelledby="read-title" aria-busy={loading||saving}>
  <header>
    <div><p class="kicker">PlayerX · Τακτική</p><h1 id="read-title">Διάβασε το παιχνίδι</h1></div>
    {#if lessons.length}
      <div class="summary">
        <strong>{completed} / {lessons.length} φάσεις</strong>
        <span>{due?due+' για επανάληψη':'Προσωπική εξάσκηση'}</span>
        <progress value={completed} max={lessons.length} aria-label="Φάσεις που δοκίμασες"></progress>
      </div>
      <button class="outline" onclick={()=>jump(collection)}><PublicIcon name="academy" size={18}/> Όλες οι φάσεις</button>
    {/if}
  </header>
  {#if loading}<p role="status">Φόρτωση της διαδρομής σου…</p>
  {:else if problem}
    <p role="alert">{problem}</p><button class="outline" onclick={load}>Έλεγχος προόδου</button>
  {:else if !current}
    <h2>Δεν υπάρχουν διαθέσιμες φάσεις ακόμη</h2>
    <p>Οι φάσεις θα εμφανιστούν εδώ μόλις τις ενεργοποιήσει η σχολή σου.</p>
    <button class="outline" onclick={load}>Ανανέωση</button>
  {:else}
    {@const s=current}
    <div class="exercise">
      <div class="visual">
        <div class="meta"><span>{themes[s.category]}</span><span>{s.position}</span></div>
        <h2 tabindex="-1" bind:this={title}>{s.title}</h2>
        <p class="scene">{s.scene}</p>
        <ReadingPitch scene={s} {focus} target={reply?.target??0} onLook={look}/>
        <details>
          <summary>Η φάση με λόγια</summary>
          <ol>{#each order as m}
            <li><b>{m.number} · {m.label}{m.number===s.ball?' · Με την μπάλα':''}</b> {m.cue}</li>
          {/each}</ol>
        </details>
      </div>
      <div class="task" tabindex="-1" bind:this={panel}>
        <ol class="steps" aria-label="Βήματα φάσης">
          {#each steps as label,i}
            <li class:past={step>i} aria-current={step===i?'step':undefined}><span>0{i+1}</span> {label}</li>
          {/each}
        </ol>
        {#if phase==='look'}
          <div class="prompt">
            <p class="kicker">{s.review_due?'Ώρα για επανάληψη':s.attempts?'Νέα προσπάθεια':'Στόχος της φάσης'}</p>
            <h3>{s.objective}</h3>
            <p>Επίλεξε αριθμούς στο γήπεδο ή χρησιμοποίησε το επόμενο σημείο. Δες τουλάχιστον τρία σημεία πριν αποφασίσεις.</p>
          </div>
          <div class="actions">
            {#if unvisited}
              <button class="outline" onclick={()=>{if(unvisited)look(unvisited.number);}}>
                <PublicIcon name="eye" size={20}/> Επόμενο σημείο <span>{seen.length} / {order.length}</span>
              </button>
            {/if}
            <button class="primary" disabled={seen.length<3} onclick={decide}>
              Πάρε απόφαση <PublicIcon name="arrow" size={20}/>
            </button>
          </div>
          <aside><b>{s.term}</b><p>{s.definition}</p></aside>
          {#if s.reminder}
            <details><summary>Τι κρατώ από την προηγούμενη φορά</summary><p>{s.reminder}</p></details>
          {/if}
        {:else if phase==='choose'}
          <fieldset disabled={saving}>
            <legend>{s.question}</legend>
            {#each s.choices as c,i}
              <label class:chosen={choice===c.id}><input type="radio" name="reading-choice" value={c.id} bind:group={choice}/>
                <span aria-hidden="true">{'ΑΒΓ'[i]}</span>{c.label}</label>
            {/each}
          </fieldset>
          <div class="actions">
            <button class="primary" onclick={submit} disabled={!choice||saving}>{saving?'Έλεγχος επιλογής…':'Έλεγξε την επιλογή σου'}</button>
            <button class="link" disabled={saving} onclick={()=>{phase='look';void jump(title);}}>Δες ξανά τη φάση</button>
          </div>
        {:else if reply}
          <div class="result" role="status">
            <p class="kicker">{reply.correct?'Σωστή επιλογή':'Κοίτα ξανά τη φάση'}</p>
            <h3>{reply.reminder}</h3>
            <p>{reply.explanation}</p>
            <button class="link" onclick={()=>{if(reply)look(reply.target);void jump(title);}}>
              <PublicIcon name="target" size={18}/> Δες το σημείο {reply.target} στο γήπεδο
            </button>
          </div>
          <aside><b>Στον επόμενο αγώνα</b><p>{reply.reflection}</p></aside>
          <p>Επανάληψη στις <time datetime={reply.review_at}>{reviewDate(reply.review_at)}</time> · Ώρα Κύπρου</p>
          <div class="actions">
            {#if following}<button class="primary" onclick={()=>{if(following)open(following);}}>Επόμενη φάση <PublicIcon name="arrow" size={20}/></button>{/if}
            <button class="outline" onclick={()=>open(s)}>Δοκίμασε ξανά</button>
          </div>
        {/if}
      </div>
    </div>
    <section class="library" aria-label="Όλες οι φάσεις">
      <h2 tabindex="-1" bind:this={collection}>Οι φάσεις μου</h2>
      <p>Η εξάσκηση δεν αλλάζει τον βαθμό σου. Η επανάληψη εμφανίζεται εδώ σε μία ημέρα αν δυσκολεύτηκες ή σε τρεις αν απάντησες σωστά.</p>
      <div class="filters" role="group" aria-label="Φίλτρα φάσεων">
        <button aria-pressed={filter==='all'} onclick={()=>filter='all'}>Όλες</button>
        <button aria-pressed={filter==='due'} onclick={()=>filter='due'}>Για επανάληψη · {due}</button>
        {#each themesInUse as id}
          <button aria-pressed={filter===id} onclick={()=>filter=id}>{themes[id]}</button>
        {/each}
      </div>
      <div class="lessons">
        {#each visible as item (item.topic)}
          <button class="lesson" aria-current={s.topic===item.topic?'true':undefined}
            disabled={saving} onclick={()=>{if(s.topic===item.topic)void jump(title);else open(item);}}>
            <span class="overline">{themes[item.category]} · {item.position}</span>
            <strong>{item.title}</strong>
            <span class="state" class:due={item.review_due}>{lessonState(item)}
              {#if item.attempts} · {item.attempts===1?'1 προσπάθεια':item.attempts+' προσπάθειες'}{/if}
            </span>
            {#if item.review_at&&!item.review_due}<small>Επανάληψη · {reviewDate(item.review_at)}</small>{/if}
          </button>
        {:else}<p role="status">Δεν υπάρχει επανάληψη για τώρα.</p>{/each}
      </div>
    </section>
  {/if}
</section>

<style>
  .study{color:var(--lf-text);font-family:var(--lf-body);line-height:1.55;overflow-wrap:anywhere}
  header,.meta,.steps,.filters{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
  header{gap:20px;margin-block:32px 22px}
  header>div:first-child{margin-right:auto}
  .summary{display:grid;grid-template-columns:1fr auto;align-items:center;column-gap:18px;font-size:.88rem}
  progress{grid-column:1/-1;width:100%;height:7px;accent-color:var(--lf-accent);margin-top:8px}
  h1,h2,h3,legend{margin:0;color:var(--lf-text);font-family:var(--lf-heading);font-weight:800;line-height:1.12;text-wrap:balance}
  h1{font-size:clamp(1.95rem,4vw,3.8rem);letter-spacing:-.03em}
  h2{font-size:clamp(1.5rem,2.4vw,2.15rem);margin-block:12px;scroll-margin:20px}
  h3,legend{font-size:clamp(1.3rem,2vw,1.9rem)}
  p,.summary span,.overline,small{color:var(--lf-muted)}
  p{margin-block:8px 15px}
  .kicker,.meta span:first-child,.due,aside b,time{color:var(--lf-accent)}
  .kicker,.meta{font-size:.875rem;font-weight:700;letter-spacing:.025em;margin:0 0 10px}
  .meta span+span{border-left:1px solid var(--lf-line);padding-left:12px}
  button{font:650 1rem var(--lf-body);color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);
    min-height:46px;padding:12px 16px;cursor:pointer;display:flex;align-items:center;justify-content:center;gap:9px;line-height:1.3}
  .primary,.filters [aria-pressed=true]{color:var(--lf-on-accent);background:var(--lf-accent);border-color:var(--lf-accent)}
  button:hover:not(:disabled),.lesson[aria-current]{border-color:var(--lf-accent)}
  .link{border-color:transparent;background:transparent;color:var(--lf-accent);padding-inline:0;text-align:left}
  button:disabled{opacity:.55;cursor:not-allowed}
  :is(button,summary):focus-visible,label:focus-within{outline:2px solid white;outline-offset:3px}
  .exercise{display:grid;grid-template-columns:minmax(0,1.24fr) minmax(0,1fr);background:var(--lf-surface);
    border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);border-radius:var(--lf-radius)}
  .visual,.task{padding:clamp(18px,2.3vw,34px);min-width:0}
  .scene{font-size:1.03rem;max-width:62ch}
  .task{background:linear-gradient(145deg,var(--lf-accent-wash) -75%,var(--lf-surface) 52%);border-left:1px solid var(--lf-line);scroll-margin-top:12px}
  :is(.task,h2):focus{outline:none}
  .steps{list-style:none;padding:0;gap:8px;align-items:stretch;margin:0 0 28px}
  .steps li{border-top:2px solid var(--lf-line);flex:1;padding-top:10px;font-size:.84rem;font-weight:650;color:var(--lf-muted)}
  .steps li span{display:block;font-variant-numeric:tabular-nums}
  li[aria-current=step],li.past{border-color:var(--lf-accent);color:var(--lf-accent)}
  .actions{display:grid;gap:10px;margin-top:22px}
  .actions span{font-variant-numeric:tabular-nums}
  .actions button{min-height:50px}
  aside{border-left:3px solid var(--lf-accent);background:var(--lf-accent-wash);padding:16px 18px;margin-block:24px 12px}
  aside p{color:var(--lf-text);margin:5px 0 0}
  summary{cursor:pointer;min-height:44px;padding-block:10px;font-weight:650}
  details li{margin-bottom:10px}
  fieldset{margin:0;min-width:0;border:0;padding:0}
  legend{margin-bottom:22px}
  label{display:flex;align-items:center;position:relative;cursor:pointer;gap:12px;padding:16px 14px;background:var(--lf-elevated);border:1px solid var(--lf-line);margin-bottom:10px}
  label input{position:absolute;opacity:0;width:1px;height:1px}
  label span{width:31px;height:31px;display:grid;place-items:center;flex-shrink:0;border:1px solid var(--lf-muted);font-weight:800}
  label:hover,label.chosen{border-color:var(--lf-accent)}
  label.chosen span{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  .library{margin-top:42px}
  .filters{gap:8px;margin-block:18px}
  .filters button{font-size:.875rem;padding:10px 12px}
  .lessons{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,290px),1fr));gap:12px}
  .lesson{display:flex;flex-direction:column;align-items:flex-start;text-align:left;justify-content:flex-start;padding:20px;gap:8px}
  .lesson strong{font:750 1.22rem/1.2 var(--lf-heading);margin-bottom:15px}
  .lesson span,.lesson small{font-size:.85rem;font-weight:500}
  .state{margin-top:auto}
  .lesson[aria-current]{background:var(--lf-accent-wash)}
  @media(max-width:900px){
    .exercise{grid-template-columns:1fr}.task{border-left:0;border-top:1px solid var(--lf-line)}
    header{margin-top:20px;gap:14px}.summary{flex:1 1 270px}.steps{margin-bottom:18px}
    .visual,.task{padding:clamp(12px,3vw,22px)}
  }
  @media(max-width:480px){
    header>div,.summary,header>button{width:100%}.steps li{font-size:.76rem}
    .meta{gap:7px;font-size:.78rem}.meta span+span{padding-left:7px}
    .scene{font-size:.95rem}.steps{gap:5px}.actions{margin-top:12px}
  }
</style>
