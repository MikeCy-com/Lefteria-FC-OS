<script lang="ts">
  import {flushSync,onMount,tick} from 'svelte';
  import {readingInterrupted} from '../../active-view';
  import MobileAcademyReminderOptOut from './MobileAcademyReminderOptOut.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobileFootballIqJourney from './MobileFootballIqJourney.svelte';
  import MobileFootballIqRecommendation from './MobileFootballIqRecommendation.svelte';
  import {matchesPractice,samePractice,type OptionalPassingPractice} from '../football-iq-recommendation.ts';
  import type {MobileAuthController} from '../controller.ts';
  import type {TrainingDeliveryRequest,TrainingUnit,TrainingQuestion,TrainingHold,TrainingAssessmentFeedback,TrainingDelivery,TrainingGrade} from '../training-delivery.ts';
  import {sameYouthLesson,type AcademyYouthLessonAccess,type AcademyYouthLessonPair} from '../academy-youth-lesson.ts';
  let {controller,onClassificationApplied,youthLesson,onGameActive,onAssessmentActive,onActivity}:{
    onActivity?:(active:boolean)=>void;
    controller:MobileAuthController;onClassificationApplied:()=>void;youthLesson?:AcademyYouthLessonAccess;onGameActive?:(active:boolean)=>void;
    onAssessmentActive?:(active:boolean,hasAnswers:boolean)=>void;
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
  $effect(()=>{
    const active=gameOpen&&!!unit,notify=onGameActive;
    notify?.(active);
    return()=>{if(active)notify?.(false);};
  });
  $effect(()=>{
    // A background recheck temporarily clears the questions. Keep navigation
    // out of the way until the current assessment has actually ended.
    if(!busy)onAssessmentActive?.(questions.length>0,answered>0);
  });
  $effect(()=>{
    const notify=onActivity;
    const active=gameOpen || busy || questions.length>0;
    notify?.(active);
    return ()=>{if(active)notify?.(false);};
  });
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'});
  const dates=(value:string)=>date.format(new Date(value));
  const answered=$derived(questions.filter(q=>Object.hasOwn(answers,q.id)).length);
  const complete=$derived(questions.length>=3&&answered===questions.length);
  function focusUnanswered(){
    const index=questions.findIndex(q=>!Object.hasOwn(answers,q.id));
    if(index<0||busy||pageIsHidden())return;
    const groups=journey?.querySelectorAll<HTMLFieldSetElement>('fieldset.question');
    groups?.[index]?.querySelector<HTMLInputElement>('input[data-training-choice]')?.focus();
  }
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
    lastRead=performance.now();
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
    const assessmentRefreshSession=request.operation==='read'&&oldQuestions.length
      ?controller.passingGameSession():null;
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
          if(!assessmentRefreshSession?.isCurrent()){
            unit=null;reminderPreference=undefined;unavailable=true;return;
          }
          const assessment={operation:'assessment',assignment_id:result.assignment_id,unit_version_id:result.unit_version_id} as const;
          const q=access&&pending?await access.quietDelivery(assessment,pending.signal):await controller.trainingDelivery(assessment);
          if(!live())return;
          if(q===null||!assessmentRefreshSession.isCurrent()||radio&&!focusSession?.isCurrent()||
            q.status==='ready'&&(q.assignment_id!==result.assignment_id||q.unit_version_id!==result.unit_version_id)){
            unit=null;reminderPreference=undefined;unavailable=true;return;
          }
          if(q.status==='ready'&&JSON.stringify(q.questions)===JSON.stringify(oldQuestions)){
            questions=q.questions;answers=oldAnswers;
            if(radio)focusResult='option';
          }else if(q.status==='ready'){questions=q.questions;}
          else if(q.status==='assessed'){
            // Another authorized session may have submitted since the unit read.
            // A receipt alone never authorizes rendering a grade.
            unit=null;reminderPreference=undefined;
            if(q.assignment_id!==result.assignment_id||q.unit_version_id!==result.unit_version_id){
              unavailable=true;return;
            }
            const current=await read();
            if(!live())return;
            if(!assessmentRefreshSession.isCurrent()||radio&&!focusSession?.isCurrent()||
              !current||current.status!=='released'||
              current.assignment_id!==q.assignment_id||current.unit_version_id!==q.unit_version_id||
              current.locale!==result.locale||!current.lesson_completed_at||current.clock.quiz_ready||
              !sameGrade(q,current.assessment)){
              unavailable=!unstarted;return;
            }
            unit=current;reminderPreference=current.quiz_reminders_enabled;
          }else{
            unit=null;reminderPreference=undefined;
            if(q.status==='released')unavailable=true; // Invalid for an assessment operation.
            else status=q.status;
          }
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
  // The parent continues checking enrollment. A background lesson read
  // must never reopen an assessment, replace a game or submit an answer.
  let lastRead=-Infinity;
  function refreshLesson(){
    if(!alive||busy||gameOpen||questions.length||youthRequest||pageIsHidden()||
        readingInterrupted()||performance.now()-lastRead<2500)return;
    void perform({operation:'read'},undefined,true);
  }
  function visible(){if(pageIsHidden())clear();else if(!busy)void perform({operation:'read'});}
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
    window.addEventListener('focus',refreshLesson);
    const timer=window.setInterval(()=>{gameNow=Date.now();refreshLesson();},60000);
    return()=>{
      alive=false;clear();unsubscribe();onAssessmentActive?.(false,false);
      document.removeEventListener('focusin',focused);
      document.removeEventListener('visibilitychange',visible);
      window.removeEventListener('pagehide',pagehide);
      window.removeEventListener('pageshow',pageshow);
      window.removeEventListener('offline',connectionChanged);
      window.removeEventListener('online',connectionChanged);
      window.removeEventListener('focus',refreshLesson);
      window.clearInterval(timer);
    };
  });
</script>
<section bind:this={journey} class="journey" class:game-active={gameOpen&&!!unit} data-testid="training-weekly-learning" aria-busy={busy}>
  {#if !gameOpen}
    <header class="journey-heading">
      <h2><MobileIcon name="book" size={21}/> Η εβδομαδιαία μου διαδρομή</h2>
      {#if unit}<span class="duration"><MobileIcon name="clock" size={15}/>{unit.estimated_minutes} λεπτά</span>{/if}
    </header>
  {/if}
  {#if gameOpen&&unit}
    {#key unit.assignment_id+':'+unit.unit_version_id}
      <MobileFootballIqJourney {controller} assignmentId={unit.assignment_id} unitVersionId={unit.unit_version_id} {recommendedPractice} onClose={closeGame}/>
    {/key}
  {:else if offline}
    <div class="journey-state"><MobileIcon name="refresh" size={28}/><p role="status">Είσαι εκτός σύνδεσης. Η διαδρομή θα ελεγχθεί ξανά μόλις συνδεθείς.</p></div>
  {:else if busy}
    <div class="journey-state loading"><p role="status">Έλεγχος διαδρομής…</p><div class="loading-lines" aria-hidden="true"><span></span><span></span><span></span></div></div>
  {:else if unstarted}
    <div class="journey-state ready-to-start">
      <span class="state-icon" aria-hidden="true"><MobileIcon name="book" size={30}/></span>
      <p class="kicker">ΤΟ ΕΠΟΜΕΝΟ ΒΗΜΑ ΣΟΥ</p>
      <h3>Το μάθημά σου σε περιμένει</h3>
      <p>Το μάθημα είναι διαθέσιμο. Ξεκίνησέ το μόνο όταν είσαι έτοιμος.</p>
      <button class="primary" data-testid="academy-youth-start-lesson" type="button" onclick={startYouthLesson}>Ξεκινώ το μάθημα <MobileIcon name="arrow" size={18}/></button>
      {#if youthLesson}<MobileAcademyReminderOptOut access={youthLesson}/>{/if}
    </div>
  {:else if unavailable}
    <div class="journey-state"><MobileIcon name="book" size={28}/><p role="status">Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.</p></div>
  {:else if error}
    <div class="journey-state"><p role="alert">Δεν επιβεβαιώθηκε η ενέργεια. Ανανέωσε τη διαδρομή πριν δοκιμάσεις ξανά.</p></div>
  {:else}
    {#if status}<p role="status" class="notice">{holds[status]}</p>{/if}
    {#if status==='not_released'||status==='no_approved_unit'}
      <div class="journey-state first-unit">
        <p class="kicker">Η ΔΙΑΔΡΟΜΗ ΑΡΧΙΖΕΙ ΕΔΩ</p>
        <h3>Ένα μάθημα. Μια νέα ιδέα για το παιχνίδι σου.</h3>
        <label>Γλώσσα μαθήματος <select bind:value={locale}><option value="el">Ελληνικά</option><option value="en">English</option></select></label>
        <button class="primary" type="button" onclick={()=>void perform({operation:'release',locale})}>Έναρξη πρώτης ενότητας <MobileIcon name="arrow" size={18}/></button>
      </div>
    {/if}
    {#if !unit&&(status==='classification_review_required'||status==='locked'||status==='no_approved_next_unit'||status==='unit_review_required')}
      <fieldset class="recovery">
        <legend>Συνέχεια στη γλώσσα του προηγούμενου μαθήματος</legend>
        <p>Διάλεξε την αρχική γλώσσα για να ελέγξεις αν υπάρχει εγκεκριμένο υλικό.</p>
        <button type="button" onclick={()=>void perform({operation:'release',locale:'el'})}>Ελληνικά</button>
        <button type="button" onclick={()=>void perform({operation:'release',locale:'en'})}><span lang="en">English</span></button>
      </fieldset>
    {/if}
    {#if unit}
      {#if unit.quiz_reminder}<p role="status" class="notice" data-testid="training-quiz-reminder">Μπορείς να συνεχίσεις το μάθημα ή την αξιολόγηση όποτε σε βολεύει.</p>
      {:else if unit.quiz_ready_notice}<p role="status" class="notice" data-testid="training-quiz-ready">Η αξιολόγησή σου είναι διαθέσιμη.</p>{/if}
      {#if unit.lesson_ready_notice}<p role="status" class="notice" data-testid="training-lesson-ready">Το μάθημά σου είναι διαθέσιμο.</p>{/if}
      <header class="unit-heading">
        <p class="kicker">ΕΝΟΤΗΤΑ {unit.unit_number} · {unit.estimated_minutes} ΛΕΠΤΑ</p>
        <h3 bind:this={lessonHeading} tabindex="-1" lang={unit.locale}>{unit.lesson.title}</h3>
        <p class="objective"><MobileIcon name="target" size={19}/><span><strong>Στόχος:</strong> <span lang={unit.locale}>{unit.objective}</span></span></p>
      </header>
      {#if !questions.length}
        <ol class="learning-path" aria-label="Βήματα τρέχουσας ενότητας" data-testid="training-learning-path">
          <li class:done={!!unit.lesson_completed_at} aria-current={!unit.lesson_completed_at?'step':undefined}>
            <span class="step-icon" aria-hidden="true"><MobileIcon name={unit.lesson_completed_at?'check':'book'} size={19}/></span>
            <span><strong>Μάθε</strong><small>{unit.lesson_completed_at?'Ολοκληρώθηκε':'Το μάθημά σου'}</small></span>
          </li>
          <li class:available={gameNow>=Date.parse(unit.clock.practice_at)}>
            {#if gameNow>=Date.parse(unit.clock.practice_at)}
              <button type="button" class="play-shortcut" data-testid="training-football-iq-shortcut" onclick={()=>{recommendedPractice=null;gameOpen=true;}}>
                <span class="step-icon" aria-hidden="true"><MobileIcon name="gamepad" size={20}/></span>
                <span><strong>Παίξε <span aria-hidden="true"><MobileIcon name="arrow" size={13}/></span></strong><small>Football IQ</small></span>
              </button>
            {:else}
              <span class="step-icon" aria-hidden="true"><MobileIcon name="gamepad" size={20}/></span>
              <span><strong>Παίξε</strong><small>Προγραμματισμένο</small></span>
            {/if}
          </li>
          <li class:done={!!unit.assessment} class:available={unit.clock.quiz_ready} aria-current={unit.lesson_completed_at&&!unit.assessment&&unit.clock.quiz_ready?'step':undefined}>
            <span class="step-icon" aria-hidden="true"><MobileIcon name={unit.assessment?'check':unit.clock.quiz_ready?'target':'clock'} size={19}/></span>
            <span><strong>Δοκίμασε</strong><small>{unit.assessment?'Ολοκληρώθηκε':unit.clock.quiz_ready?'Αξιολόγηση':'Ανοίγει αργότερα'}</small></span>
          </li>
        </ol>
        <div class="learning-layout">
          <article class="lesson-panel">
            <div class="panel-label"><MobileIcon name="book" size={20}/><h4>Το μάθημά σου</h4></div>
            <div class="lesson-body" lang={unit.locale}>{unit.lesson.body}</div>
            {#if unit.lesson_completed_at}<p role="status" class="completed">✓ Μάθημα ολοκληρωμένο</p>
            {:else}<button class="primary" type="button" onclick={()=>action('complete')}>Ολοκλήρωσα το μάθημα <MobileIcon name="check" size={19}/></button>{/if}
          </article>
          {#if gameNow>=Date.parse(unit.clock.practice_at)}
            <section class="game-entry" aria-label="Άσκηση Football IQ">
              <div class="arena-art" aria-hidden="true">
                <svg viewBox="0 0 320 144" fill="none" focusable="false">
                  <path d="M52 121 130 29h145l-56 92H52Z"/><path d="M90 116 147 47h98l-42 69H90Z"/><path d="m135 116 50-69m-47 34h85"/>
                  <path d="m150 78 7-11h23l-7 11h-23ZM102 103l15-18h31l-13 18h-33Zm100-34 9-14h26l-8 14h-27Z"/>
                  <path d="M131 29V11h60v18m-60-18-8 9v18m68-27-8 9v16m-60-16h60M138 12v17m10-17v17m10-17v17m10-17v17m10-17v17"/>
                </svg>
                <span>3D</span>
              </div>
              <p class="kicker">FOOTBALL IQ</p>
              <h3>Μπες στο γήπεδο</h3>
              <p>Δες τον χώρο. Πάρε την απόφαση. Δοκίμασε την πάσα.</p>
              <button class="primary" type="button" data-testid="training-football-iq-start" onclick={()=>{recommendedPractice=null;gameOpen=true;}}>Άνοιγμα άσκησης <MobileIcon name="arrow" size={19}/></button>
              <p class="game-input-note">Άγγιγμα ή κλικ · 3 οπτικές γηπέδου</p>
            </section>
          {/if}
        </div>
        {#if gameNow>=Date.parse(unit.clock.practice_at)&&unit.lesson_completed_at}
          {#key unit.assignment_id+':'+unit.unit_version_id}
            <MobileFootballIqRecommendation {controller} assignmentId={unit.assignment_id} unitVersionId={unit.unit_version_id} onPractice={startRecommended}
              {dismissedPractice} onDismiss={dismissRecommendation} onClearDismissal={clearRecommendationDismissal}
              scopeCurrent={recommendationCurrent}/>
          {/key}
        {/if}
      {/if}
      <section class="assessment-panel" class:quiz-open={questions.length>0} aria-label="Αξιολόγηση ενότητας">
        {#if unit.assessment}
          <div class="assessment-result">
            <span class="result-icon" aria-hidden="true"><MobileIcon name="trophy" size={32}/></span>
            <div><p class="kicker">ΤΟ ΒΗΜΑ ΣΟΥ ΟΛΟΚΛΗΡΩΘΗΚΕ</p><h3 bind:this={gradeHeading} tabindex="-1">Αποτέλεσμα: {unit.assessment.score}/{unit.assessment.total}</h3></div>
          </div>
          <p>Συνέχισε την προσπάθεια. Η βαθμολογία σε βοηθά να βελτιώνεσαι, δεν εμποδίζει την πρόοδό σου.</p>
          {#if feedback.length}
            <h4>Τι να κρατήσεις από την αξιολόγηση</h4>
            <ol class="assessment-feedback">
              {#each feedback as item (item.question_id)}
                <li class:correct={item.correct}>
                  <strong lang={unit.locale}>{item.prompt}</strong>
                  <p class="answer-result">{item.correct?'Σωστή απάντηση':'Λανθασμένη απάντηση'}</p>
                  {#if item.explanation.trim()}<p class="reviewed-explanation" lang={unit.locale}>{item.explanation}</p>{/if}
                </li>
              {/each}
            </ol>
          {/if}
        {:else if unit.clock.quiz_ready&&!questions.length}
          <div class="panel-label"><MobileIcon name="target" size={22}/><p class="kicker">ΤΟ ΕΠΟΜΕΝΟ ΒΗΜΑ</p></div>
          <h3>Δοκίμασε όσα έμαθες</h3>
          <p>Πάρε τον χρόνο σου και διάλεξε τις απαντήσεις σου.</p>
          <button class="primary" type="button" onclick={event=>action('assessment',event.currentTarget)}>Άνοιγμα αξιολόγησης <MobileIcon name="arrow" size={19}/></button>
        {:else if !unit.clock.quiz_ready}
          <div class="panel-label"><MobileIcon name="clock" size={22}/><h3>Η αξιολόγηση ακολουθεί</h3></div>
          <p data-testid="training-assessment-locked">Η αξιολόγηση ανοίγει μετά την ολοκλήρωση του μαθήματος, όχι πριν από {dates(unit.clock.quiz_at)}.</p>
        {/if}
        {#if questions.length}
          <header class="assessment-heading"><div><p class="kicker">ΔΕΙΞΕ ΤΙ ΕΜΑΘΕΣ</p><h3 bind:this={assessmentHeading} tabindex="-1">Αξιολόγηση</h3></div>
            <span class="question-progress" role="status">{answered} / {questions.length} απαντήσεις</span></header>
          <progress value={answered} max={questions.length} aria-label="Απαντημένες ερωτήσεις"></progress>
          {#each questions as question (question.id)}
            <fieldset lang={unit.locale} class="question">
              <legend>{question.sequence}. {question.prompt}</legend>
              {#each question.choices as choice,i}
                <label class="choice"><input type="radio" data-training-choice={i} name={'training-'+question.id} checked={answers[question.id]===i} onchange={()=>{answers={...answers,[question.id]:i};}}/><span class="choice-letter" aria-hidden="true">{String.fromCharCode(65+i)}</span><span>{choice}</span></label>
              {/each}
            </fieldset>
          {/each}
          {#if !complete}
            <button type="button" onclick={focusUnanswered}>Επόμενη αναπάντητη ερώτηση</button>
          {/if}
          <button class="primary submit-assessment" type="button" disabled={!complete} onclick={submit}>Υποβολή αξιολόγησης <MobileIcon name="check" size={19}/></button>
          <p class="note">Μία αξιολογημένη υποβολή ανά ενότητα.</p>
        {/if}
      </section>
      {#if unit.clock.next_ready}<button class="primary next-unit" type="button" onclick={()=>action('advance')}>Επόμενη ενότητα <MobileIcon name="arrow" size={19}/></button>{/if}
    {/if}
    {#if reminderPreference!==undefined&&!questions.length}
      <div class="reminder-settings">
        <button type="button" aria-pressed={reminderPreference} data-testid="training-reminder-preference"
          onclick={()=>void perform({operation:'set_reminders',reminders_enabled:!reminderPreference})}>
          <MobileIcon name="bell" size={18}/> Υπενθυμίσεις αξιολόγησης <span aria-hidden="true">· {reminderPreference ? 'Ενεργές' : 'Ανενεργές'}</span>
        </button>
        <p class="note" data-testid="training-reminder-timing">{unit?'Προαιρετική υπενθύμιση μέσα στην εφαρμογή, από 48 ώρες μετά την παρακάτω ημερομηνία ανοίγματος αξιολόγησης, αν παραμένει σε εκκρεμότητα.':'Προαιρετική υπενθύμιση μέσα στην εφαρμογή, όταν υπάρχει εκκρεμής αξιολόγηση.'}</p>
      </div>
    {:else if youthLesson&&(unit||status)&&!questions.length}
      <MobileAcademyReminderOptOut access={youthLesson}/>
    {/if}
    {#if unit&&!questions.length}
      <section class="timing" aria-label="Χρονοδιάγραμμα ενότητας">
        <h4>Το πρόγραμμά σου</h4>
        <div class="steps">
          <div><span class="timing-icon" aria-hidden="true"><MobileIcon name="gamepad" size={18}/></span><div><strong>Football IQ · όχι πριν από</strong><span>{dates(unit.clock.practice_at)}</span></div></div>
          <div data-testid="training-assessment-opening"><span class="timing-icon" aria-hidden="true"><MobileIcon name="target" size={18}/></span><div><strong>Αξιολόγηση · όχι πριν από</strong><span>{dates(unit.clock.quiz_at)}</span></div></div>
          <div><span class="timing-icon" aria-hidden="true"><MobileIcon name="arrow" size={18}/></span><div><strong>Επόμενη ενότητα · όχι πριν από</strong><span>{dates(unit.clock.next_at)}</span></div></div>
        </div>
        <p class="note">Η επόμενη ενότητα απαιτεί ολοκληρωμένη αξιολόγηση και εγκεκριμένο διαθέσιμο μάθημα.</p>
      </section>
    {/if}
  {/if}
  {#if !gameOpen&&!offline}<button type="button" class="refresh-journey" disabled={busy} onclick={()=>void perform({operation:'read'})}><MobileIcon name="refresh" size={16}/> Ανανέωση διαδρομής</button>{/if}
</section>

<style>
  .journey{min-width:0;margin:0;padding:0}.game-active{border:0}
  .journey-heading{display:flex;justify-content:space-between;align-items:center;gap:14px;margin-bottom:16px}.journey-heading h2{font-size:22px;margin:0;line-height:1.15;overflow-wrap:anywhere}.duration{display:inline-flex;align-items:center;gap:6px;flex-shrink:0;font-size:12px;color:var(--lf-muted)}
  h3{font-size:24px;line-height:1.12;margin:8px 0 12px;overflow-wrap:anywhere}h4{font-size:15px;line-height:1.4;margin:0 0 12px;overflow-wrap:anywhere}p,label{font-size:14px;line-height:1.6;overflow-wrap:anywhere}p{margin:10px 0}
  .kicker{color:var(--lf-accent);font-size:10px;letter-spacing:.1em;font-weight:700;margin:0 0 8px;line-height:1.4}.note{font-size:12px;line-height:1.55;color:var(--lf-muted)}
  .unit-heading{padding:24px 24px 20px;background:linear-gradient(112deg,var(--lf-elevated),var(--lf-surface));border:1px solid var(--lf-line);border-bottom:0;border-radius:var(--lf-radius) var(--lf-radius) 0 0}.unit-heading h3{font-size:clamp(28px,3vw,40px);margin:8px 0 14px;max-width:28ch;letter-spacing:-.02em}.objective{display:flex;gap:8px;align-items:flex-start;color:var(--lf-muted);font-size:13px;margin:0}.objective :global(svg){flex-shrink:0;color:var(--lf-accent);margin-top:2px}.objective strong{color:var(--lf-text);font-weight:600}
  .learning-path{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:0;list-style:none;padding:0;margin:0 0 18px;border:1px solid var(--lf-line);border-radius:0 0 var(--lf-radius) var(--lf-radius);overflow:hidden;background:var(--lf-surface)}
  .learning-path li{display:flex;align-items:center;gap:10px;padding:14px;min-width:0;color:var(--lf-muted)}.learning-path li+li{border-inline-start:1px solid var(--lf-line)}.step-icon{display:inline-flex;justify-content:center;align-items:center;flex-shrink:0;width:34px;height:34px;border:1px solid var(--lf-line);border-radius:50%;background:var(--lf-elevated)}.learning-path strong,.learning-path small{display:block;overflow-wrap:anywhere}.learning-path strong{font-size:13px;color:var(--lf-text)}.learning-path small{font-size:11px;line-height:1.4;margin-top:3px}.learning-path li[aria-current='step']{background:color-mix(in srgb,var(--lf-accent) 8%,var(--lf-surface))}.learning-path li[aria-current='step'] .step-icon,.learning-path li.done .step-icon{color:var(--lf-on-accent);background:var(--lf-accent);border-color:var(--lf-accent)}.learning-path li.available .step-icon{border-color:var(--lf-brand-edge);color:var(--lf-accent)}
  .learning-path li:has(>.play-shortcut){padding:0}.learning-path .play-shortcut{width:100%;height:100%;margin:0;padding:14px;border:0;border-radius:0;background:transparent;justify-content:flex-start;gap:10px;text-align:start}.play-shortcut:hover{background:var(--lf-accent-wash)}.play-shortcut strong{display:flex;align-items:center;gap:5px;color:var(--lf-accent)}.play-shortcut strong>span{display:inline-flex;transform:rotate(-45deg)}.play-shortcut small{color:var(--lf-muted)}
  .learning-layout{display:grid;gap:16px;align-items:stretch;margin-bottom:18px}.lesson-panel{min-width:0;padding:22px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface)}.panel-label{display:flex;align-items:center;gap:9px;color:var(--lf-accent);margin-bottom:14px}.panel-label h4,.panel-label h3,.panel-label p{margin:0}.panel-label h4,.panel-label h3{color:var(--lf-text)}
  .lesson-body{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.8;font-size:15px;margin-bottom:20px;max-width:74ch}.completed{color:var(--lf-accent);font-size:13px;font-weight:600;padding-top:12px;border-top:1px solid var(--lf-line);margin-top:18px}
  .game-entry{position:relative;isolation:isolate;overflow:hidden;min-width:0;padding:24px;display:flex;flex-direction:column;align-items:flex-start;justify-content:flex-end;min-height:290px;background:linear-gradient(135deg,var(--lf-elevated),var(--lf-bg));border:1px solid var(--lf-brand-edge);border-radius:var(--lf-radius)}.game-entry::after{position:absolute;inset:auto -12% -50% auto;width:75%;aspect-ratio:1;border:1px solid color-mix(in srgb,var(--lf-accent) 18%,transparent);transform:rotate(-30deg);content:'';z-index:-1;pointer-events:none}.game-entry h3{font-size:31px;margin:6px 0 10px}.game-entry>p:not(.kicker){color:var(--lf-muted);max-width:34ch;font-size:13px;margin:0 0 16px}.game-entry .primary{margin-top:0}.game-entry .game-input-note{font-size:11px;margin:8px 0 0;color:var(--lf-muted)}
  .arena-art{display:flex;width:100%;height:100px;align-items:center;justify-content:space-between;position:relative;color:var(--lf-accent);margin:-10px 0 8px}.arena-art svg{width:75%;height:100%;stroke:currentColor;stroke-width:1.2;opacity:.5}.arena-art>span{font:800 54px/1 var(--lf-heading);letter-spacing:-.04em;opacity:.3;position:absolute;right:4px;top:20px;transform:skewY(-7deg)}
  .assessment-panel{padding:22px;margin-top:18px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface)}.assessment-panel>p{color:var(--lf-muted);max-width:72ch}.assessment-panel h3{font-size:25px}.assessment-panel.quiz-open{border-color:var(--lf-brand-edge)}.assessment-heading{display:flex;align-items:flex-end;justify-content:space-between;gap:16px;margin-bottom:20px}.assessment-heading h3{margin-bottom:0;font-size:30px}.question-progress{font-size:12px;line-height:1.5;color:var(--lf-muted);text-align:end;flex-shrink:0}.assessment-result{display:flex;align-items:center;gap:16px}.result-icon{width:62px;height:62px;display:inline-flex;justify-content:center;align-items:center;border:1px solid var(--lf-brand-edge);background:var(--lf-accent-wash);color:var(--lf-accent);border-radius:12px;flex-shrink:0}.assessment-result h3{font-size:30px;margin:0}
  .assessment-feedback{padding-inline-start:0;list-style:none;display:grid;gap:12px}.assessment-feedback li{padding:16px;border:1px solid var(--lf-line);border-inline-start:3px solid var(--lf-muted);border-radius:var(--lf-radius);background:var(--lf-bg);overflow-wrap:anywhere}.assessment-feedback li.correct{border-inline-start-color:var(--lf-accent)}.assessment-feedback strong{font-size:14px}.assessment-feedback p{margin-block:6px}.answer-result{font-size:12px;font-weight:600;color:var(--lf-muted)}.correct .answer-result{color:var(--lf-accent)}.reviewed-explanation{white-space:pre-wrap}
  .notice{border-inline-start:3px solid var(--lf-accent);padding:10px 14px;background:var(--lf-surface);font-size:13px;font-weight:600;margin:0 0 14px}
  .reminder-settings{margin-top:20px;padding-top:8px;border-top:1px solid var(--lf-line)}.reminder-settings button{font-size:12px}.reminder-settings .note{max-width:80ch}
  .timing{margin-top:20px;padding-top:18px;border-top:1px solid var(--lf-line)}.timing h4{font-size:13px;color:var(--lf-muted);margin-bottom:14px}.steps{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,180px),1fr));gap:14px}.steps>div{display:flex;align-items:flex-start;gap:9px;min-width:0}.steps strong,.steps div>span{display:block;font-size:12px;line-height:1.55;overflow-wrap:anywhere}.steps div>span{color:var(--lf-muted);margin-top:3px}.timing-icon{display:inline-flex!important;flex-shrink:0;color:var(--lf-accent)!important;padding-top:1px}.timing>.note{margin-top:16px}
  button,select{font:inherit;min-height:44px;max-width:100%;margin:6px 6px 6px 0;padding:10px 14px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-elevated);color:inherit;cursor:pointer}button{display:inline-flex;align-items:center;justify-content:center;gap:9px}button :global(svg){flex-shrink:0}.primary{background:var(--lf-accent);color:var(--lf-on-accent);font-size:14px;font-weight:700;border-color:var(--lf-accent)}.primary:hover:not(:disabled){background:var(--lf-accent-bright)}button:disabled{opacity:.5;cursor:default}.refresh-journey{background:transparent;border-color:transparent;padding-inline:0;color:var(--lf-muted);font-size:12px;margin-top:16px}.next-unit{margin-top:20px}
  fieldset{margin:16px 0;padding:16px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);min-width:0}legend{font-size:15px;font-weight:600;line-height:1.5;overflow-wrap:anywhere;padding-inline:6px;max-width:100%}.question{padding:10px 0 0;border:0;border-top:1px solid var(--lf-line);margin:22px 0}.question legend{padding-inline:0 8px;margin-bottom:4px}.choice{display:flex;align-items:center;gap:10px;min-height:48px;padding:11px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-bg);margin:8px 0;cursor:pointer;font-size:14px}.choice:has(input:checked){border-color:var(--lf-accent);background:color-mix(in srgb,var(--lf-accent) 9%,var(--lf-bg))}.choice input{flex-shrink:0;width:18px;height:18px;margin:0;accent-color:var(--lf-accent)}.choice-letter{color:var(--lf-muted);font-size:11px;font-weight:700;flex-shrink:0}.choice>span:last-child{min-width:0}.submit-assessment{margin-top:16px}
  .journey-state{padding:24px;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius)}.journey-state>:global(svg){color:var(--lf-accent)}.journey-state p{color:var(--lf-muted)}.journey-state .kicker{color:var(--lf-accent)}.journey-state .state-icon{display:inline-flex;width:56px;height:56px;justify-content:center;align-items:center;background:var(--lf-accent-wash);border-radius:12px;color:var(--lf-accent);margin-bottom:18px}.ready-to-start{border-color:var(--lf-brand-edge)}.first-unit label{display:block;margin:16px 0}.first-unit select{margin-inline-start:8px}.loading-lines{display:grid;gap:12px;margin-top:20px}.loading-lines span{height:12px;background:var(--lf-elevated);width:92%;border-radius:4px}.loading-lines span:nth-child(2){width:75%}.loading-lines span:nth-child(3){width:55%}
  @media(min-width:780px) and (max-width:1023px), (min-width:1180px){.learning-layout{grid-template-columns:minmax(0,1.3fr) minmax(270px,.8fr)}.learning-layout:has(>.lesson-panel:only-child){grid-template-columns:minmax(0,1fr)}}
  @media(max-width:767px){.journey-heading h2{font-size:18px}.duration{font-size:11px;gap:4px}.journey-heading{gap:10px;margin-bottom:12px}.unit-heading{padding:18px 18px 16px}.unit-heading h3{font-size:29px;max-width:24ch}.objective{font-size:12px}.learning-path{margin-bottom:14px}.learning-path li{flex-direction:column;align-items:flex-start;gap:8px;padding:12px 10px}.learning-path strong{font-size:12px}.learning-path .play-shortcut{flex-direction:column;align-items:flex-start;gap:8px;padding:12px 10px}.learning-path small{font-size:10px}.step-icon{width:30px;height:30px}.lesson-panel,.assessment-panel{padding:18px}.lesson-body{font-size:14px;line-height:1.75}.game-entry{min-height:264px;padding:20px}.arena-art{height:78px;margin-bottom:4px}.arena-art>span{font-size:48px;top:12px}.game-entry h3{font-size:29px}.assessment-panel h3{font-size:24px}.assessment-heading{align-items:flex-start;gap:10px}.assessment-heading h3{font-size:28px}.question-progress{font-size:11px;max-width:82px}.assessment-result{gap:12px}.assessment-result h3{font-size:27px}.result-icon{width:50px;height:50px}.steps{grid-template-columns:1fr;gap:12px}.steps>div{padding-bottom:10px;border-bottom:1px solid var(--lf-line)}.steps>div:last-child{border-bottom:0}.refresh-journey{margin-top:12px}}
  h3,button,input,select{scroll-margin-block:96px}
  h3:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  progress{display:block;width:100%;margin-bottom:12px;accent-color:var(--lf-accent)}
</style>
