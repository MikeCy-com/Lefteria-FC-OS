<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import {onMount} from 'svelte';
  import {TRAINING_BANDS} from '../mobile/training-enrollment.ts';
  import {classroomLabels,classroomTopics,type PlayerClassroomTopic} from '../mobile/player-classrooms.ts';
  type Result=Record<string,unknown>;
  type Candidate={id:string;title:string;topic:PlayerClassroomTopic};
  type Question={sequence:number;prompt:string;choices:string[];correct_index:number;explanation:string};
  type Inspection={status:'inspection';version:number;content_id:string;revision_id:string;lesson_decision_version:number;
    title:string;body:string;topic:PlayerClassroomTopic;quiz_id:string;quiz_title:string;fingerprint:string;questions:Question[]};
  let {request}:{request:(body:Result)=>Promise<Result>}=$props();
  const positions=[['all','Γενική'],['goalkeeper','Τερματοφύλακας'],['defender','Αμυντικός'],['fullback','Πλάγιος αμυντικός'],
    ['midfielder','Μέσος'],['winger','Εξτρέμ'],['striker','Επιθετικός']];
  const uuid=(v:unknown):v is string=>typeof v==='string'&&/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
  const integer=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
  function candidates(v:unknown,max:number):v is Candidate[]{
    return Array.isArray(v)&&v.length<=max&&v.every(x=>x&&uuid(x.id)&&typeof x.title==='string'&&x.title.length<=180&&classroomTopics.includes(x.topic));
  }
  let expanded=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let policy=$state<number|undefined>(),band=$state('U10'),locale=$state('el'),position=$state('all'),number=$state<number|undefined>(1);
  let version=$state<number|null>(null),previous=$state<string|null>(null),currentApproval=$state(false);
  let lessons=$state<Candidate[]>([]),quizzes=$state<Candidate[]>([]),lesson=$state(''),quiz=$state('');
  let inspection=$state<Inspection|null>(null),objective=$state(''),minutes=$state<number|undefined>(10),reason=$state(''),attested=$state(false);
  let generation=0;
  const valid=$derived(integer(policy,1,2147483647)&&integer(number,1,520));
  const canApprove=$derived(!busy&&inspection!==null&&attested&&objective.trim().length>=8&&objective.trim().length<=500&&integer(minutes,1,30)&&reason.trim().length>=8&&reason.trim().length<=250);
  const canWithdraw=$derived(!busy&&version!==null&&previous==='approved'&&attested&&reason.trim().length>=8&&reason.trim().length<=250);
  const base=()=>({policy_version:policy,age_band:band,locale,position,unit_number:number});
  function clearInspection(){generation++;inspection=null;attested=false;reason='';error='';notice='';busy=false;}
  function clear(){clearInspection();version=null;previous=null;currentApproval=false;lessons=[];quizzes=[];lesson='';quiz='';objective='';minutes=10;}
  onMount(()=>()=>{generation++;});
  async function load(){
    if(!valid||busy)return;
    clear();const id=++generation;busy=true;
    try{
      const data=await request({operation:'unit_list',...base()});
      if(id!==generation)return;
      if(data.status!=='curriculum'||!integer(data.version,0,2147483646)||
        (data.previous_action!==null&&data.previous_action!=='approved'&&data.previous_action!=='withdrawn')||
        typeof data.current_approval!=='boolean'||!candidates(data.lessons,50)||!candidates(data.quizzes,20))throw new Error();
      version=data.version;previous=data.previous_action as string|null;currentApproval=data.current_approval;
      lessons=data.lessons;quizzes=data.quizzes;
      lesson=uuid(data.previous_lesson)?data.previous_lesson:'';
      quiz=uuid(data.previous_quiz)?data.previous_quiz:'';
      objective=typeof data.previous_objective==='string'?data.previous_objective:'';
      minutes=integer(data.previous_minutes,1,30)?data.previous_minutes:10;
    }catch{if(id===generation)error='Δεν φορτώθηκε η ενότητα. Ελέγξτε την πολιτική και την πρόσβαση.';}
    finally{if(id===generation)busy=false;}
  }
  async function inspect(){
    if(version===null||busy||!uuid(lesson)||!uuid(quiz))return;
    clearInspection();const id=++generation;busy=true;
    try{
      const data=await request({operation:'unit_inspect',...base(),content_id:lesson,quiz_id:quiz});
      if(id!==generation)return;
      if(data.status!=='inspection'||data.version!==version||data.content_id!==lesson.toLowerCase()||
        data.quiz_id!==quiz.toLowerCase()||!uuid(data.revision_id)||!integer(data.lesson_decision_version,1,2147483647)||
        typeof data.title!=='string'||data.title.length>180||typeof data.body!=='string'||data.body.length>20000||
        !classroomTopics.includes(data.topic as PlayerClassroomTopic)||typeof data.quiz_title!=='string'||
        typeof data.fingerprint!=='string'||! /^[a-f0-9]{64}$/.test(data.fingerprint)||
        !Array.isArray(data.questions)||data.questions.length<3||data.questions.length>20||
        !data.questions.every((q,i)=>q&&q.sequence===i+1&&typeof q.prompt==='string'&&q.prompt.length<=500&&
          Array.isArray(q.choices)&&q.choices.length===4&&q.choices.every((c:unknown)=>typeof c==='string'&&c.length<=500)&&
          integer(q.correct_index,0,3)&&typeof q.explanation==='string'&&q.explanation.length<=2000))throw new Error();
      inspection=data as unknown as Inspection;
    }catch{if(id===generation)error='Δεν επιβεβαιώθηκε το ζεύγος μαθήματος και αξιολόγησης. Ανανεώστε την ενότητα.';}
    finally{if(id===generation)busy=false;}
  }
  async function decide(action:'approve'|'withdraw'){
    if(version===null||(action==='approve'?!canApprove:!canWithdraw))return;
    if(!window.confirm(action==='approve'?'Έγκριση της ακριβούς ενότητας; Η προηγούμενη έκδοση παύει να είναι διαθέσιμη.':'Απόσυρση ενότητας; Το ιστορικό παραμένει.'))return;
    const id=++generation;busy=true;error='';notice='';
    const expected=version,selected=inspection;
    try{
      const data=await request({operation:'unit_'+action,...base(),unit_version:expected,reason:reason.trim(),attested:true,
        ...(action==='approve'&&selected?{content_id:selected.content_id,decision_version:selected.lesson_decision_version,
          quiz_id:selected.quiz_id,fingerprint:selected.fingerprint,objective:objective.trim(),estimated_minutes:minutes}:{})});
      if(id!==generation)return;
      if(data.status!==(action==='approve'?'approved':'withdrawn')||data.version!==expected+1||!uuid(data.unit_version_id))throw new Error();
      busy=false;await load();
      notice=action==='approve'?'Η έκδοση εγκρίθηκε. Δεν ενεργοποιήθηκε αυτόματα παράδοση.':'Η έκδοση αποσύρθηκε.';
    }catch(e){if(id===generation&&e instanceof Error&&e.message==='repeat_lesson'){
      clearInspection();lesson='';error='Το ίδιο μάθημα υπάρχει σε διπλανή ενότητα. Επιλέξτε μάθημα με διαφορετικό κείμενο.';
    }else if(id===generation){clear();error='Η απόφαση δεν επιβεβαιώθηκε. Φορτώστε ξανά πριν επαναλάβετε.';}}
    finally{if(id===generation)busy=false;}
  }
</script>

<section class="unit-panel" data-testid="training-curriculum-editor">
  <h3>Εβδομαδιαίες ενότητες Training Hub</h3>
  <button type="button" disabled={busy} aria-expanded={expanded} onclick={()=>{expanded=!expanded;if(!expanded)clear();}}>{expanded?'Απόκρυψη':'Διαχείριση ύλης'}</button>
  {#if expanded}
    <fieldset disabled={busy}>
      <legend>Πρόγραμμα μάθησης</legend>
      <p>Συνδέστε ένα εγκεκριμένο μάθημα με δημοσιευμένο κουίζ για την ίδια ενότητα, θέση και θεματική. Αλλάξτε το κείμενο και τις ερωτήσεις μεταξύ διαδοχικών ενοτήτων.</p>
      <label>Έκδοση ηλικιακής πολιτικής<input type="number" min="1" step="1" bind:value={policy} oninput={clear}/></label>
      <label>Κατηγορία<select bind:value={band} onchange={clear}>{#each TRAINING_BANDS as value}<option value={value}>{value}</option>{/each}</select></label>
      <label>Γλώσσα<select bind:value={locale} onchange={clear}><option value="el">Ελληνικά</option><option value="en">English</option></select></label>
      <label>Θέση<select bind:value={position} onchange={clear}>{#each positions as item}<option value={item[0]}>{item[1]}</option>{/each}</select></label>
      <label>Αριθμός ενότητας<input type="number" min="1" max="520" step="1" bind:value={number} oninput={clear}/></label>
      <button type="button" disabled={!valid||busy} onclick={()=>void load()}>Φόρτωση ενότητας</button>
    </fieldset>
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if version!==null}
      <p>Έκδοση #{version} · {currentApproval?'Ενεργή έγκριση':previous==='approved'?'Απαιτείται επανέλεγχος':previous==='withdrawn'?'Αποσυρμένη':'Χωρίς έγκριση'}</p>
      <fieldset disabled={busy}>
        <legend>Εγκεκριμένο μάθημα και αξιολόγηση</legend>
        <ChoiceSearch title="Μάθημα">
          <label>Μάθημα<select value={lesson} onchange={e=>{lesson=e.currentTarget.value;clearInspection();}}>
            <option value="">Επιλογή</option>{#each lessons as item}<option value={item.id}>{item.title} · {classroomLabels[item.topic].name}</option>{/each}
          </select></label>
        </ChoiceSearch>
        <label>Ακριβής κωδικός μαθήματος<input bind:value={lesson} oninput={clearInspection} maxlength="36"/></label>
        <ChoiceSearch title="Αξιολόγηση">
          <label>Αξιολόγηση<select value={quiz} onchange={e=>{quiz=e.currentTarget.value;clearInspection();}}>
            <option value="">Επιλογή</option>{#each quizzes as item}<option value={item.id}>{item.title} · {classroomLabels[item.topic].name}</option>{/each}
          </select></label>
        </ChoiceSearch>
        <label>Ακριβής κωδικός αξιολόγησης<input bind:value={quiz} oninput={clearInspection} maxlength="36"/></label>
        <button type="button" disabled={!uuid(lesson)||!uuid(quiz)||busy} onclick={()=>void inspect()}>Επιθεώρηση υλικού</button>
      </fieldset>
      {#if inspection}
        <h4>{inspection.title}</h4>
        <div class="review-body" tabindex="0">{inspection.body}</div>
        <h4>{inspection.quiz_title} · {inspection.questions.length} ερωτήσεις</h4>
        <p>Οι σωστές απαντήσεις εμφανίζονται μόνο στον εξουσιοδοτημένο διαχειριστή.</p>
        <div class="review-body" tabindex="0">
          {#each inspection.questions as question}
            <p><strong>{question.sequence}. {question.prompt}</strong></p>
            {#each question.choices as choice,i}<p>{i===question.correct_index?'✓ Σωστή: ':''}{choice}</p>{/each}
            <p>{question.explanation}</p>
          {/each}
        </div>
      {/if}
      <fieldset disabled={busy}>
        <legend>Απόφαση</legend>
        <label>Μαθησιακός στόχος<textarea bind:value={objective} maxlength="500" rows="3" oninput={()=>attested=false}></textarea></label>
        <label>Εκτιμώμενα λεπτά<input type="number" min="1" max="30" bind:value={minutes} oninput={()=>attested=false}/></label>
        <label>Αιτιολόγηση<textarea bind:value={reason} maxlength="250" rows="3" oninput={()=>attested=false}></textarea></label>
        <label class="attest"><input type="checkbox" bind:checked={attested}/> Επιβεβαιώνω την καταλληλότητα του ακριβούς υλικού, της ηλικίας, της γλώσσας, της θέσης και του στόχου ή την απόσυρση της έκδοσης.</label>
        <button type="button" disabled={!canApprove} onclick={()=>void decide('approve')}>Έγκριση ενότητας</button>
        {#if previous==='approved'}<button type="button" disabled={!canWithdraw} onclick={()=>void decide('withdraw')}>Απόσυρση ενότητας</button>{/if}
      </fieldset>
    {/if}
  {/if}
</section>
<style>
  .unit-panel{border:1px solid var(--admin-border,var(--admin-line));padding:12px;margin-block:12px;min-width:0}
  h3{margin:0 0 10px;font-size:16px}p{overflow-wrap:anywhere;line-height:1.5;font-size:14px}
  fieldset{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:10px;border:0;padding:12px 0;margin:0;min-width:0}
  label{display:grid;gap:5px;min-width:0;font-size:14px}legend{font-weight:700}
  input,select,button,textarea{box-sizing:border-box;min-width:0;min-height:44px;font:inherit;padding:8px;border:1px solid var(--admin-border);background:var(--admin-surface,var(--admin-surface));color:inherit}
  button{font-weight:700;cursor:pointer}button:disabled{opacity:.5;cursor:default}
  .attest{grid-column:1/-1;display:flex;align-items:center;gap:8px}.attest input{width:20px;flex-shrink:0}
  .review-body{max-height:300px;overflow:auto;white-space:pre-wrap;overflow-wrap:anywhere;border:1px solid var(--admin-border);padding:12px}
</style>
