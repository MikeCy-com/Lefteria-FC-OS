<script lang="ts">
  import {flushSync,onMount,tick} from 'svelte';
  import MobileAcademyReminderOptOut from './MobileAcademyReminderOptOut.svelte';
  import MobileFootballIqJourney from './MobileFootballIqJourney.svelte';
  import MobileFootballIqRecommendation from './MobileFootballIqRecommendation.svelte';
  import {matchesPractice,samePractice,type OptionalPassingPractice} from '../football-iq-recommendation.ts';
  import type {MobileAuthController} from '../controller.ts';
  import type {TrainingDeliveryRequest,TrainingUnit,TrainingQuestion,TrainingHold,TrainingAssessmentFeedback,TrainingDelivery,TrainingGrade} from '../training-delivery.ts';
  import {sameYouthLesson,type AcademyYouthLessonAccess,type AcademyYouthLessonPair} from '../academy-youth-lesson.ts';
  let {controller,onClassificationApplied,youthLesson}:{
    controller:MobileAuthController;onClassificationApplied:()=>void;youthLesson?:AcademyYouthLessonAccess;
  }=$props();
  let unstarted=$state<AcademyYouthLessonPair|null>(null);
  let lessonHeading=$state<HTMLHeadingElement>();
  let youthRequest:AbortController|null=null;
  let unit=$state<TrainingUnit|null>(null),status=$state<TrainingHold|null>(null);
  let busy=$state(true),unavailable=$state(false),error=$state(false),locale=$state<'el'|'en'>('el');
  let reminderPreference=$state<boolean|undefined>(undefined);
  let questions=$state<TrainingQuestion[]>([]),answers=$state<Record<string,number>>({});
  let feedback=$state<(TrainingAssessmentFeedback&{prompt:string})[]>([]);
  let feedbackSession:ReturnType<MobileAuthController['passingGameSession']>=null;
  let alive=false,suspended=false,epoch=0,focusEpoch=0;
  let offline=$state(false);
  let journey=$state<HTMLElement>();
  let assessmentHeading=$state<HTMLHeadingElement>(),gradeHeading=$state<HTMLHeadingElement>();
  let gameOpen=$state(false);
  let recommendedPractice=$state<OptionalPassingPractice|null>(null);
  let dismissedPractice=$state<OptionalPassingPractice|null>(null);
  let dismissalSession:ReturnType<MobileAuthController['passingGameSession']>=null;
  let gameNow=$state(Date.now());
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'});
  const dates=(value:string)=>date.format(new Date(value));
  const complete=$derived(questions.length>=3&&questions.every(q=>Object.hasOwn(answers,q.id)));
  const holds:Record<TrainingHold,string>={
    not_released:'Η πρώτη ενότητα είναι έτοιμη για έλεγχο διαθεσιμότητας.',
    no_approved_unit:'Δεν υπάρχει ακόμη εγκεκριμένη πρώτη ενότητα για την κατηγορία και γλώσσα σου.',
    legacy_transition_required:'Το προηγούμενο ιστορικό χρειάζεται ασφαλή μεταφορά. Δεν ξεκινά δεύτερη διαδρομή.',
    classification_review_required:'Η κατηγορία σου άλλαξε. Έλεγξε για εγκεκριμένη ενότητα στη γλώσσα του προηγούμενου μαθήματος.',
    unit_review_required:'Αυτό το υλικό δεν είναι πλέον διαθέσιμο. Έλεγξε πώς μπορείς να συνεχίσεις στην ίδια γλώσσα. Το ιστορικό σου παραμένει.',
    locked:'Η επόμενη ενέργεια δεν έχει ξεκλειδώσει ακόμη.',
    no_approved_next_unit:'Η επόμενη ενότητα δεν έχει εγκριθεί ακόμη. Η πρόοδός σου παραμένει.'
  };
  // A fresh visibility read is required after each await; the page may have changed.
  function pageIsHidden():boolean{
    return suspended||!navigator.onLine||document.visibilityState==='hidden'||!!youthLesson&&!youthLesson.isCurrent();
  }
  function youthPending(){
    youthRequest?.abort();
    return youthRequest=new AbortController();
  }
  async function youthRead(access:AcademyYouthLessonAccess,signal:AbortSignal,live:()=>boolean,
    afterStart?:AcademyYouthLessonPair):Promise<{delivery:TrainingDelivery;locked:AcademyYouthLessonPair|null}|null>{
    const state=await access.state(signal);
    if(!state||!live()||!access.isCurrent()||signal.aborted)return null;
    if(afterStart&&(state.status!=='released'||!state.started||!sameYouthLesson(state,afterStart)))return null;
    if(state.status==='released'&&state.started){
      // A separate metadata read never authorizes a generic notice claim.
      // The exact route revalidates this pair and its start under one lock.
      const exact=await access.reminders(state,signal);
      return exact&&live()&&access.isCurrent()&&!signal.aborted&&sameYouthLesson(state,exact)
        ?{delivery:exact,locked:null}:null;
    }
    const delivery=await access.quietDelivery({operation:'read'},signal);
    if(!delivery||!live()||!access.isCurrent()||signal.aborted)return null;
    if(delivery.status!=='released'){
      // The exact route can legitimately represent a held/not-yet-released
      // journey as no current unit. Never conflate a replacement race with it.
      return state.status==='no_current_unit'?{delivery,locked:null}:null;
    }
    if(state.status!=='released'||!sameYouthLesson(state,delivery))return null;
    if(delivery.lesson_completed_at)
      return {delivery,locked:null}; // Prior verified completion is history, not a start checkpoint.
    return {delivery,locked:{assignment_id:state.assignment_id,unit_version_id:state.unit_version_id}};
  }
  async function startYouthLesson(event:MouseEvent&{currentTarget:HTMLButtonElement}){
    const access=youthLesson,pair=unstarted,button=event.currentTarget;
    if(!access?.isCurrent()||!pair||busy||!alive||pageIsHidden())return;
    const id=++epoch,focus=focusEpoch,focusOwned=document.activeElement===button;
    const pending=youthPending();
    const live=()=>alive&&id===epoch&&!pageIsHidden()&&!pending.signal.aborted;
    busy=true;unstarted=null;error=false;unit=null;
    try{
      if(!(await access.start(pair,pending.signal))||!live()){
        if(live())error=true;
        return;
      }
      const result=await youthRead(access,pending.signal,live,pair);
      if(!live())return;
      if(!result||result.delivery.status!=='released'||result.locked){
        error=true;
        return;
      }
      unit=result.delivery;reminderPreference=result.delivery.quiz_reminders_enabled;
    }finally{
      if(youthRequest===pending)youthRequest=null;
      if(live())busy=false;
    }
    await tick();
    if(live()&&focusOwned&&focus===focusEpoch&&!button.isConnected&&document.activeElement===document.body&&
      unit&&sameYouthLesson(unit,pair))lessonHeading?.focus();
  }
  function clearDismissal(){dismissedPractice=null;dismissalSession=null;}
  function recommendationCurrent(assignment:string,version:string){
    return alive&&!pageIsHidden()&&!busy&&!gameOpen&&!questions.length&&!!unit?.lesson_completed_at&&
      unit.assignment_id===assignment&&unit.unit_version_id===version;
  }
  function dismissRecommendation(r:OptionalPassingPractice){
    if(!recommendationCurrent(r.assignment_id,r.unit_version_id))return false;
    const session=controller.passingGameSession();
    if(!session?.isCurrent())return false;
    dismissalSession=session;dismissedPractice=r;return true;
  }
  function clearRecommendationDismissal(r:OptionalPassingPractice){
    if(!recommendationCurrent(r.assignment_id,r.unit_version_id)||!dismissalSession?.isCurrent()||
      !dismissedPractice||!samePractice(dismissedPractice,r))return false;
    clearDismissal();return true;
  }
  function syncRecommendationUnit(current:TrainingUnit|null){
    if(dismissedPractice&&(!dismissalSession?.isCurrent()||!current||
      !matchesPractice(dismissedPractice,current.assignment_id,current.unit_version_id)))clearDismissal();
  }
  function clearFeedback(){feedback=[];feedbackSession=null;}
  function sameGrade(a:TrainingGrade,b:TrainingGrade|null){
    return !!b&&a.score===b.score&&a.total===b.total&&a.submitted_at===b.submitted_at;
  }
  function clear(){epoch++;youthRequest?.abort();youthRequest=null;unstarted=null;clearDismissal();clearFeedback();gameOpen=false;recommendedPractice=null;unit=null;reminderPreference=undefined;questions=[];answers={};status=null;error=false;unavailable=false;busy=false;}
  function target(operation:'complete'|'assessment'|'advance'):TrainingDeliveryRequest|null{
    return unit?{operation,assignment_id:unit.assignment_id,unit_version_id:unit.unit_version_id}:null;
  }
  async function perform(request:TrainingDeliveryRequest,trigger?:HTMLButtonElement,automaticRead=false){
    if(!alive||pageIsHidden()||gameOpen||busy&&request.operation!=='read')return;
    if(youthLesson&&(youthRequest||request.operation==='set_reminders'&&
      (!unit||reminderPreference===undefined||request.reminders_enabled===reminderPreference)))return;
    const id=++epoch;
    const access=youthLesson,pending=access?youthPending():null;
    const live=()=>alive&&id===epoch&&!pageIsHidden()&&!pending?.signal.aborted;
    async function read(){
      if(!access||!pending)return controller.trainingDelivery({operation:'read'});
      const result=await youthRead(access,pending.signal,live);
      if(!result||!live())return null;
      unstarted=result.locked;
      return result.locked?null:result.delivery;
    }
    const active=document.activeElement;
    const radio=request.operation==='read'&&active instanceof HTMLInputElement&&
      active.type==='radio'&&active.hasAttribute('data-training-choice')&&journey?.contains(active)?active:undefined;
    const origin=trigger===active?trigger:radio;
    const originFocusEpoch=focusEpoch;
    const focusSession=origin?controller.passingGameSession():null;
    const submitSession=request.operation==='submit'?(focusSession??controller.passingGameSession()):null;
    let focusResult:'assessment'|'grade'|'option'|undefined;
    const sameUnit=(response:{assignment_id:string;unit_version_id:string})=>'assignment_id' in request&&
      request.assignment_id===response.assignment_id&&request.unit_version_id===response.unit_version_id;
    let matchingGrade=false;
    let receipt:Extract<TrainingDelivery,{status:'assessed'}>|null=null;
    const prior=unit,oldQuestions=questions,oldAnswers=answers;
    const wasClassified=status==='classification_review_required'||status==='locked'||status==='no_approved_next_unit';
    busy=true;error=false;status=null;unavailable=false;
    // Do not display stale content while authorization is being checked.
    const oldPreference=reminderPreference;
    const previousFeedback=automaticRead&&feedback.length&&feedbackSession?.isCurrent()
      ?{items:feedback,session:feedbackSession}:null;
    clearFeedback();
    unit=null;unstarted=null;questions=[];answers={};reminderPreference=undefined;
    try{
      // Explicit core operations that can release a different unit never
      // use the generic claim-capable v3 projection. Only a fixed native
      // exact-start request may surface notices or toggle this preference.
      let result=request.operation==='read'?await read():
        access&&pending&&request.operation!=='submit'
          ?request.operation==='set_reminders'
            ?prior?await access.reminders(prior,pending.signal,request.reminders_enabled):null
            :await access.quietDelivery(request,pending.signal)
          :await controller.trainingDelivery(request);
      if(!alive||id!==epoch||pageIsHidden())return;
      if(result===null||radio&&!focusSession?.isCurrent()){unavailable=!unstarted;return;}
      if(result.status==='assessed'){
        matchingGrade=request.operation==='submit'&&sameUnit(result);
        if(matchingGrade&&result.feedback&&submitSession?.isCurrent())receipt=result;
        result=await read();
        if(!alive||id!==epoch||pageIsHidden())return;
        if(result===null){unavailable=!unstarted;return;}
      }
      if(access&&request.operation!=='read'&&request.operation!=='submit'&&request.operation!=='set_reminders'&&result.status==='released'){
        const original=result;
        result=await read();
        if(!live())return;
        if(!result||result.status!=='released'||!sameYouthLesson(original,result)){
          if(unstarted&&!sameYouthLesson(unstarted,original))unstarted=null;
          if(unstarted&&request.operation==='release'&&wasClassified)onClassificationApplied();
          unit=null;unavailable=!unstarted;return;
        }
      }
      if('quiz_reminders_enabled' in result)reminderPreference=result.quiz_reminders_enabled;
      if(result.status==='released'){
        unit=result;
        if(matchingGrade&&sameUnit(result)&&result.assessment){
          focusResult='grade';
          if(receipt?.feedback&&submitSession?.isCurrent()&&sameGrade(receipt,result.assessment)&&
            receipt.feedback.length===oldQuestions.length&&receipt.feedback.every((item,i)=>
              item.question_id===oldQuestions[i].id&&item.sequence===oldQuestions[i].sequence)){
            feedbackSession=submitSession;
            feedback=receipt.feedback.map((item,i)=>({...item,prompt:oldQuestions[i].prompt}));
          }
        }
        // A visible minute read still clears the DOM while checking access.
        // On exact reauthorization, keep the same in-session review readable.
        if(previousFeedback?.session.isCurrent()&&prior?.assessment&&prior.assignment_id===result.assignment_id&&
          prior.unit_version_id===result.unit_version_id&&prior.locale===result.locale&&sameGrade(prior.assessment,result.assessment)){
          feedbackSession=previousFeedback.session;
          feedback=previousFeedback.items;
        }
        if(request.operation==='release'&&wasClassified)onClassificationApplied();
        if(request.operation==='read'&&prior?.assignment_id===result.assignment_id&&prior.unit_version_id===result.unit_version_id&&
          oldQuestions.length&&result.clock.quiz_ready){
          const assessment={operation:'assessment',assignment_id:result.assignment_id,unit_version_id:result.unit_version_id} as const;
          const q=access&&pending?await access.quietDelivery(assessment,pending.signal):await controller.trainingDelivery(assessment);
          if(!alive||id!==epoch||pageIsHidden())return;
          if(q===null||radio&&!focusSession?.isCurrent()||
            q.status==='ready'&&(q.assignment_id!==result.assignment_id||q.unit_version_id!==result.unit_version_id)){
            unit=null;unavailable=true;return;
          }
          if(q.status==='ready'&&JSON.stringify(q.questions)===JSON.stringify(oldQuestions)){
            questions=q.questions;answers=oldAnswers;
            if(radio)focusResult='option';
          }else if(q.status==='ready'){questions=q.questions;}
          else if(q.status!=='assessed'){unit=null;status=q.status as TrainingHold;}
        }
      }else if(result.status==='ready'&&prior&&request.operation==='assessment'){
        unit=prior;questions=result.questions;reminderPreference=oldPreference;
        if(sameUnit(result)&&sameUnit(prior)&&questions.length)focusResult='assessment';
      }else{
        status=result.status as TrainingHold;
        // A locked action or unavailable successor never advances the clock.
        // Re-read before showing the current lesson again.
        if(result.status==='locked'||result.status==='no_approved_next_unit'){
          const current=await read();
          if(!alive||id!==epoch||pageIsHidden())return;
          if(current?.status==='released'){unit=current;reminderPreference=current.quiz_reminders_enabled;}
        }
      }
    }catch{if(alive&&id===epoch){unit=null;questions=[];answers={};error=true;}}
    finally{
      if(youthRequest===pending)youthRequest=null;
      if(alive&&id===epoch){syncRecommendationUnit(unit);busy=false;}
    }
    if(!focusResult||!origin||!focusSession)return;
    await tick();
    // Only continue an interaction whose focused control was removed by
    // the pending state. Never override focus moved by the learner.
    if(!alive||id!==epoch||busy||pageIsHidden()||!focusSession.isCurrent()||
      focusEpoch!==originFocusEpoch||origin.isConnected||document.activeElement!==document.body||!unit)return;
    if(focusResult==='option'){
      if(!document.hasFocus()||!radio||!prior||unit.assignment_id!==prior.assignment_id||
        unit.unit_version_id!==prior.unit_version_id)return;
      const options=journey?.querySelectorAll<HTMLInputElement>('input[type="radio"][data-training-choice]');
      const option=Array.from(options??[]).find(input=>input.name===radio.name&&input.dataset.trainingChoice===radio.dataset.trainingChoice);
      if(option?.isConnected)option.focus();
      return;
    }
    if(!sameUnit(unit))return;
    const heading=focusResult==='assessment'?assessmentHeading:gradeHeading;
    if(heading?.isConnected)heading.focus();
  }
  function action(operation:'complete'|'assessment'|'advance',trigger?:HTMLButtonElement){const r=target(operation);if(r)void perform(r,trigger);}
  function submit(event:MouseEvent&{currentTarget:HTMLButtonElement}){
    if(!unit||!complete||busy)return;
    void perform({operation:'submit',assignment_id:unit.assignment_id,unit_version_id:unit.unit_version_id,
      answers:questions.map(q=>({question_id:q.id,selected_index:answers[q.id]}))},event.currentTarget);
  }
  function startRecommended(r:OptionalPassingPractice){
    if(!alive||pageIsHidden()||busy||gameOpen||questions.length||!unit||!unit.lesson_completed_at||
      !matchesPractice(r,unit.assignment_id,unit.unit_version_id)||
      (dismissedPractice&&samePractice(dismissedPractice,r)))return;
    recommendedPractice=r;gameOpen=true;
  }
  function closeGame(){gameOpen=false;recommendedPractice=null;if(alive&&!pageIsHidden())void perform({operation:'read'});}
  function visible(){if(pageIsHidden())clear();else void perform({operation:'read'});}
  // Flush protected nodes before a browser can freeze and store this document.
  // Restored documents must not retain an old assessment, action or lesson.
  function pagehide(){suspended=true;flushSync(clear);}
  function pageshow(event:PageTransitionEvent){
    if(!event.persisted)return;
    suspended=false;
    flushSync(clear);
    connectionChanged();
  }
  function connectionChanged(){
    offline=!navigator.onLine;
    if(offline)flushSync(clear);
    else if(!pageIsHidden())void perform({operation:'read'});
  }
  onMount(()=>{
    alive=true;connectionChanged();
    const unsubscribe=controller.subscribe(()=>{
      if(dismissalSession&&!dismissalSession.isCurrent())clearDismissal();
      if(feedbackSession&&!feedbackSession.isCurrent())clearFeedback();
    });
    const focused=(event:FocusEvent)=>{if(event.target!==document.body)focusEpoch++;};
    document.addEventListener('focusin',focused);
    document.addEventListener('visibilitychange',visible);
    window.addEventListener('pagehide',pagehide);
    window.addEventListener('pageshow',pageshow);
    window.addEventListener('offline',connectionChanged);
    window.addEventListener('online',connectionChanged);
    const timer=window.setInterval(()=>{gameNow=Date.now();if(!busy&&!gameOpen&&document.visibilityState==='visible')void perform({operation:'read'},undefined,true);},60000);
    return()=>{
      alive=false;clear();unsubscribe();
      document.removeEventListener('focusin',focused);
      document.removeEventListener('visibilitychange',visible);
      window.removeEventListener('pagehide',pagehide);
      window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('offline',connectionChanged);
      window.removeEventListener('online',connectionChanged);
      window.clearInterval(timer);
    };
  });
</script>
<section bind:this={journey} class="journey" data-testid="training-weekly-learning" aria-busy={busy}>
  <h2>Η εβδομαδιαία μου διαδρομή</h2>
  {#if gameOpen&&unit}
    {#key unit.assignment_id+':'+unit.unit_version_id}
      <MobileFootballIqJourney {controller} assignmentId={unit.assignment_id} unitVersionId={unit.unit_version_id} {recommendedPractice} onClose={closeGame}/>
    {/key}
  {:else if offline}<p role="status">Είσαι εκτός σύνδεσης. Η διαδρομή θα ελεγχθεί ξανά μόλις συνδεθείς.</p>
  {:else if busy}<p role="status">Έλεγχος διαδρομής…</p>
  {:else if unstarted}
    <p>Το μάθημα είναι διαθέσιμο. Ξεκίνησέ το μόνο όταν είσαι έτοιμος.</p>
    <button class="primary" data-testid="academy-youth-start-lesson" type="button" onclick={startYouthLesson}>Ξεκινώ το μάθημα</button>
    {#if youthLesson}<MobileAcademyReminderOptOut access={youthLesson}/>{/if}
  {:else if unavailable}<p role="status">Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.</p>
  {:else if error}<p role="alert">Δεν επιβεβαιώθηκε η ενέργεια. Ανανέωσε τη διαδρομή πριν δοκιμάσεις ξανά.</p>
  {:else}
    {#if status}<p role="status">{holds[status]}</p>{/if}
    {#if status==='not_released'||status==='no_approved_unit'}
      <label>Γλώσσα μαθήματος <select bind:value={locale}><option value="el">Ελληνικά</option><option value="en">English</option></select></label>
      <button class="primary" type="button" onclick={()=>void perform({operation:'release',locale})}>Έναρξη πρώτης ενότητας</button>
    {/if}
    {#if !unit&&(status==='classification_review_required'||status==='locked'||status==='no_approved_next_unit'||status==='unit_review_required')}
      <fieldset>
        <legend>Συνέχεια στη γλώσσα του προηγούμενου μαθήματος</legend>
        <p>Διάλεξε την αρχική γλώσσα για να ελέγξεις αν υπάρχει εγκεκριμένο υλικό.</p>
        <button type="button" onclick={()=>void perform({operation:'release',locale:'el'})}>Ελληνικά</button>
        <button type="button" onclick={()=>void perform({operation:'release',locale:'en'})}><span lang="en">English</span></button>
      </fieldset>
    {/if}
    {#if reminderPreference!==undefined&&!questions.length}
      <button type="button" aria-pressed={reminderPreference} data-testid="training-reminder-preference"
        onclick={()=>void perform({operation:'set_reminders',reminders_enabled:!reminderPreference})}>
        Υπενθυμίσεις αξιολόγησης <span aria-hidden="true">· {reminderPreference ? 'Ενεργές' : 'Ανενεργές'}</span>
      </button>
      <p data-testid="training-reminder-timing">{unit?'Προαιρετική υπενθύμιση μέσα στην εφαρμογή, από 48 ώρες μετά την παρακάτω ημερομηνία ανοίγματος αξιολόγησης, αν παραμένει σε εκκρεμότητα.':'Προαιρετική υπενθύμιση μέσα στην εφαρμογή, όταν υπάρχει εκκρεμής αξιολόγηση.'}</p>
    {:else if youthLesson&&(unit||status)&&!questions.length}
      <MobileAcademyReminderOptOut access={youthLesson}/>
    {/if}
    {#if unit}
      {#if unit.quiz_reminder}<p role="status" class="notice" data-testid="training-quiz-reminder">Μπορείς να συνεχίσεις το μάθημα ή την αξιολόγηση όποτε σε βολεύει.</p>
      {:else if unit.quiz_ready_notice}<p role="status" class="notice" data-testid="training-quiz-ready">Η αξιολόγησή σου είναι διαθέσιμη.</p>{/if}
      {#if unit.lesson_ready_notice}<p role="status" class="notice" data-testid="training-lesson-ready">Το μάθημά σου είναι διαθέσιμο.</p>{/if}
      <p class="kicker">ΕΝΟΤΗΤΑ {unit.unit_number} · {unit.estimated_minutes} ΛΕΠΤΑ</p>
      {#if youthLesson}<h3 bind:this={lessonHeading} tabindex="-1" lang={unit.locale}>{unit.lesson.title}</h3>
      {:else}<h3 lang={unit.locale}>{unit.lesson.title}</h3>{/if}
      <p><strong>Στόχος:</strong> <span lang={unit.locale}>{unit.objective}</span></p>
      <div class="lesson-body" lang={unit.locale}>{unit.lesson.body}</div>
      {#if unit.lesson_completed_at}<p role="status">✓ Μάθημα ολοκληρωμένο</p>
      {:else}<button class="primary" type="button" onclick={()=>action('complete')}>Ολοκλήρωσα το μάθημα</button>{/if}
      {#if gameNow>=Date.parse(unit.clock.practice_at)&&!questions.length}
        <div class="game-entry">
          <h3>Football IQ</h3>
          <p>Δοκίμασε τις αποφάσεις σου στο γήπεδο με την εγκεκριμένη άσκηση της ενότητάς σου.</p>
          <button class="primary" type="button" data-testid="training-football-iq-start" onclick={()=>{recommendedPractice=null;gameOpen=true;}}>Άνοιγμα άσκησης</button>
        </div>
        {#if unit.lesson_completed_at}
          {#key unit.assignment_id+':'+unit.unit_version_id}
            <MobileFootballIqRecommendation {controller} assignmentId={unit.assignment_id} unitVersionId={unit.unit_version_id} onPractice={startRecommended}
              {dismissedPractice} onDismiss={dismissRecommendation} onClearDismissal={clearRecommendationDismissal}
              scopeCurrent={recommendationCurrent}/>
          {/key}
        {/if}
      {/if}
      <div class="steps">
        <div><strong>Football IQ · όχι πριν από</strong><span>{dates(unit.clock.practice_at)}</span></div>
        <div data-testid="training-assessment-opening"><strong>Αξιολόγηση · όχι πριν από</strong><span>{dates(unit.clock.quiz_at)}</span></div>
        <div><strong>Επόμενη ενότητα · όχι πριν από</strong><span>{dates(unit.clock.next_at)}</span></div>
      </div>
      <p>Η επόμενη ενότητα απαιτεί ολοκληρωμένη αξιολόγηση και εγκεκριμένο διαθέσιμο μάθημα.</p>
      {#if unit.assessment}
        <h3 bind:this={gradeHeading} tabindex="-1">Αποτέλεσμα: {unit.assessment.score}/{unit.assessment.total}</h3>
        <p>Συνέχισε την προσπάθεια. Η βαθμολογία σε βοηθά να βελτιώνεσαι, δεν εμποδίζει την πρόοδό σου.</p>
        {#if feedback.length}
          <h4>Τι να κρατήσεις από την αξιολόγηση</h4>
          <ol class="assessment-feedback">
            {#each feedback as item (item.question_id)}
              <li>
                <strong lang={unit.locale}>{item.prompt}</strong>
                <p>{item.correct?'Σωστή απάντηση':'Λανθασμένη απάντηση'}</p>
                {#if item.explanation.trim()}<p class="reviewed-explanation" lang={unit.locale}>{item.explanation}</p>{/if}
              </li>
            {/each}
          </ol>
        {/if}
      {:else if unit.clock.quiz_ready&&!questions.length}
        <button class="primary" type="button" onclick={event=>action('assessment',event.currentTarget)}>Άνοιγμα αξιολόγησης</button>
      {:else if !unit.clock.quiz_ready}<p data-testid="training-assessment-locked">Η αξιολόγηση ανοίγει μετά την ολοκλήρωση του μαθήματος, όχι πριν από {dates(unit.clock.quiz_at)}.</p>{/if}
      {#if questions.length}
        <h3 bind:this={assessmentHeading} tabindex="-1">Αξιολόγηση</h3>
        {#each questions as question (question.id)}
          <fieldset lang={unit.locale}>
            <legend>{question.sequence}. {question.prompt}</legend>
            {#each question.choices as choice,i}
              <label class="choice"><input type="radio" data-training-choice={i} name={'training-'+question.id} checked={answers[question.id]===i} onchange={()=>{answers={...answers,[question.id]:i};}}/>{choice}</label>
            {/each}
          </fieldset>
        {/each}
        <button class="primary" type="button" disabled={!complete} onclick={submit}>Υποβολή αξιολόγησης</button>
        <p>Μία αξιολογημένη υποβολή ανά ενότητα.</p>
      {/if}
      {#if unit.clock.next_ready}<button class="primary" type="button" onclick={()=>action('advance')}>Επόμενη ενότητα</button>{/if}
    {/if}
  {/if}
  {#if !gameOpen&&!offline}<button type="button" disabled={busy} onclick={()=>void perform({operation:'read'})}>Ανανέωση διαδρομής</button>{/if}
</section>
<style>
  .journey{border-top:1px solid var(--lf-brand-edge);padding-top:16px;min-width:0;margin-top:18px}
  h2{font-size:20px}h3{font-size:18px}p,label{font-size:14px;line-height:1.55;overflow-wrap:anywhere}
  .kicker{color:var(--lf-accent);font-size:12px;letter-spacing:.08em;font-weight:700}
  .notice{border-inline-start:3px solid var(--lf-accent);padding-inline-start:10px;font-weight:600}
  .assessment-feedback{padding-inline-start:24px}
  .assessment-feedback li{margin-block:12px;overflow-wrap:anywhere}
  .assessment-feedback p{margin-block:4px}
  .reviewed-explanation{white-space:pre-wrap}
  .lesson-body{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.65;padding:14px;border:1px solid #555;border-radius:10px}
  .game-entry{margin-block:14px;padding:12px;border:1px solid var(--lf-brand-edge);border-radius:10px}
  .steps{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr));gap:10px;margin-block:14px}
  .steps div{padding:10px;border:1px solid #555;border-radius:8px}.steps span,.steps strong{display:block;font-size:13px}
  button,select{font:inherit;min-height:44px;max-width:100%;margin:6px 6px 6px 0;padding:10px 14px;border:1px solid #777;border-radius:8px;background:var(--lf-elevated);color:inherit;cursor:pointer}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700;border-color:var(--lf-accent)}
  button:disabled{opacity:.5;cursor:default}
  fieldset{margin:12px 0;padding:12px;border:1px solid #777;border-radius:8px;min-width:0}legend{font-weight:700;overflow-wrap:anywhere}
  .choice{display:flex;align-items:center;gap:12px;min-height:44px;padding:4px 0}.choice input{flex-shrink:0;width:20px;height:20px}
</style>
