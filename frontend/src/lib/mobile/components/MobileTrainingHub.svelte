<script lang="ts">
  import {onMount} from 'svelte';
  import {readingInterrupted} from '../../active-view';
  import type {MobileAuthController} from '../controller.ts';
  import type {AcademyYouthLessonAccess} from '../academy-youth-lesson.ts';
  import type {TrainingAutoReleasePreference} from '../training-delivery.ts';
  import type {TrainingRole,TrainingEnrollment} from '../training-enrollment.ts';
  import {classroomLabels} from '../player-classrooms.ts';
  import MobileTrainingJourney from './MobileTrainingJourney.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobileFootballIqProgress from './MobileFootballIqProgress.svelte';
  import MobileTrainingAchievements from './MobileTrainingAchievements.svelte';
  import MobileEducationalCelebration from './MobileEducationalCelebration.svelte';
  import MobileTrainingPushPreference from './MobileTrainingPushPreference.svelte';
  import MobileFanTrainingPushPreference from './MobileFanTrainingPushPreference.svelte';
  import type {EducationCode} from '../training-achievements.ts';
  import {confirmDiscardSchoolAnswers} from '../navigation.ts';
  import './mobile-theme.css';
  let {controller,role,schoolOnly=false,compact=false,learnerName='',onOpen,onTaskActive,youthLesson}:{
    controller:MobileAuthController;role:TrainingRole;schoolOnly?:boolean;compact?:boolean;learnerName?:string;youthLesson?:AcademyYouthLessonAccess;
    onOpen?:()=>void|Promise<void>;onTaskActive?:(active:boolean,hasAnswers:boolean)=>void;
  }=$props();
  let enrollment=$state<TrainingEnrollment|null>(null),busy=$state(true);
  let unavailable=$state(false),error=$state(false);
  let alive=false,epoch=0,checking=false;
  let progressOpen=$state(false),achievementsOpen=$state(false),achievementTarget=$state<EducationCode|undefined>(undefined);
  let playing=$state(false),lessonActive=$state(false);
  let lastRead=-Infinity;
  const interacting=()=>playing||lessonActive||autoBusy||readingInterrupted();
  let assessing=$state(false);
  let pendingAnswers=$state(false);
  function setPlaying(active:boolean){playing=active;}
  function setAssessing(active:boolean,hasAnswers:boolean){assessing=active;pendingAnswers=hasAnswers;}
  $effect(()=>{
    const notify=onTaskActive, active=playing||assessing;
    notify?.(active,pendingAnswers);
    return ()=>{if(active)notify?.(false,false);};
  });
  function openLearning(){playing=false;progressOpen=false;achievementsOpen=false;achievementTarget=undefined;}
  function openProgress(){playing=false;achievementsOpen=false;achievementTarget=undefined;progressOpen=true;}
  function openAchievements(code?:EducationCode){
    if(pendingAnswers&&!confirmDiscardSchoolAnswers())return;
    playing=false;progressOpen=false;achievementTarget=code;achievementsOpen=true;
  }
  let autoPreference=$state<TrainingAutoReleasePreference|null>(null),autoBusy=$state(false),autoError=$state(false);
  let preferenceEpoch=0;
  async function checkAutomaticRelease(wanted?:boolean){
    if((role!=='fan'&&role!=='player')||compact||!alive||autoBusy)return;
    const id=++preferenceEpoch;
    autoBusy=true;autoError=false;
    try{
      const data=await controller.trainingAutoRelease(wanted);
      if(!alive||id!==preferenceEpoch||document.visibilityState==='hidden')return;
      autoPreference=data;
      autoError=data===null&&wanted!==undefined;
    }catch{if(alive&&id===preferenceEpoch){autoPreference=null;autoError=wanted!==undefined;}}
    finally{if(alive&&id===preferenceEpoch)autoBusy=false;}
  }
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'long',year:'numeric'});
  async function refresh(start=false,quiet=false){
    if(quiet&&checking)return;
    const id=++epoch;checking=true;
    lastRead=performance.now();
    if(!quiet){enrollment=null;busy=true;}
    unavailable=false;error=false;
    try{
      let data=await controller.trainingEnrollment(start);
      if(start&&data.state==='available'&&data.enrollment.status==='enrolled'&&alive&&epoch===id)
        data=await controller.trainingEnrollment(false);
      if(!alive||epoch!==id||document.visibilityState==='hidden')return;
      // A revoked grant takes effect even during an activity. Defer a
      // classification or preference redraw until the learner is idle.
      if(data.state==='available'){
        if(quiet && enrollment?.status==='enrolled' && data.enrollment.status==='enrolled' && interacting())return;
        enrollment=data.enrollment;
        if(enrollment.status==='enrolled')void checkAutomaticRelease();
        else {preferenceEpoch++;autoPreference=null;autoBusy=false;}
      }else {preferenceEpoch++;enrollment=null;autoPreference=null;autoBusy=false;unavailable=true;}
    }catch{if(alive&&epoch===id){enrollment=null;error=true;}}
    finally{if(alive&&epoch===id){busy=false;checking=false;}}
  }
  function invalidate(){lastRead=-Infinity;lessonActive=false;playing=false;progressOpen=false;achievementsOpen=false;epoch++;preferenceEpoch++;autoPreference=null;autoBusy=false;autoError=false;checking=false;enrollment=null;busy=false;unavailable=false;error=false;}
  function visible(){if(document.visibilityState==='hidden')invalidate();else void refresh();}
  function focus(){
    if(document.visibilityState==='visible'&&navigator.onLine&&!busy&&!checking&&performance.now()-lastRead>=2500)
      void refresh(false,true);
  }
  function restore(event:PageTransitionEvent){if(event.persisted)focus();}
  onMount(()=>{
    alive=true;void refresh();
    document.addEventListener('visibilitychange',visible);
    window.addEventListener('focus',focus);
    window.addEventListener('online',focus);
    window.addEventListener('pagehide',invalidate);
    window.addEventListener('pageshow',restore);
    const timer=window.setInterval(focus,60000);
    return()=>{
      alive=false;invalidate();
      document.removeEventListener('visibilitychange',visible);
      window.removeEventListener('focus',focus);
      window.removeEventListener('online',focus);
      window.removeEventListener('pagehide',invalidate);
      window.removeEventListener('pageshow',restore);
      window.clearInterval(timer);
    };
  });
</script>

{#if compact}
  {#if enrollment}
    <section class="training-card school-entry app-surface" data-testid="training-hub-entry">
      <span class="entry-icon" aria-hidden="true"><MobileIcon name="book" size={28}/></span>
      <div>
        <h2>Η ποδοσφαιρική σου σχολή</h2>
        <button class="primary" type="button" disabled={busy} onclick={()=>void onOpen?.()}>Άνοιγμα Training Hub <MobileIcon name="arrow" size={18}/></button>
      </div>
    </section>
  {/if}
{:else}
  <section class="training-main app-destination" class:playing data-testid="training-hub-workspace" aria-busy={busy}>
    {#if !playing}
      <header class="school-heading" data-testid="training-school-welcome">
        <div class="school-heading-copy">
          <h1>{learnerName.trim()?'Πάμε, '+learnerName.trim()+'!':'Η σχολή σου'}</h1>
          <p>Μαθήματα και ασκήσεις στο γήπεδο</p>
        </div>
        <div class="school-identity">
          <img src="/mobile/club-logo.png" alt="" width="48" height="60"/>
          {#if enrollment?.status==='enrolled'}<span class="age-band">{enrollment.age_band}</span>{/if}
        </div>
      </header>
    {/if}
    {#if busy}
      <div class="training-card school-state" role="status">
        <span class="state-icon" aria-hidden="true"><MobileIcon name="book" size={28}/></span>
        <p>Επαλήθευση πρόσβασης…</p>
        <div class="loading-lines" aria-hidden="true"><span></span><span></span></div>
      </div>
    {:else if unavailable}
      <div class="training-card school-state">
        <span class="state-icon" aria-hidden="true"><MobileIcon name="shield" size={28}/></span>
        <h2>Η σχολή σου</h2>
        <p role="status">Η προσωπική διαδρομή δεν είναι διαθέσιμη για τον τρέχοντα λογαριασμό.</p>
        <button type="button" onclick={()=>void refresh()}>Έλεγχος πρόσβασης <MobileIcon name="refresh" size={18}/></button>
      </div>
    {:else if error}
      <div class="training-card school-state">
        <h2>Ας δοκιμάσουμε ξανά</h2>
        <p role="alert">Δεν επιβεβαιώθηκε η κατάσταση. Δοκίμασε ξανά.</p>
        <button type="button" onclick={()=>void refresh()}>Ανανέωση <MobileIcon name="refresh" size={18}/></button>
      </div>
    {:else if enrollment?.status==='not_started'}
      <div class="training-card school-state onboarding">
        <span class="state-icon" aria-hidden="true"><MobileIcon name="book" size={32}/></span>
        <p class="eyebrow">ΤΟ ΠΡΩΤΟ ΣΟΥ ΒΗΜΑ</p>
        <h2>Μαθαίνεις. Δοκιμάζεις. Προχωράς.</h2>
        <p>Μαθήματα για την ηλικία σου, ασκήσεις αποφάσεων στο γήπεδο και η δική σου συλλογή επιτευγμάτων.</p>
        <button class="primary" type="button" onclick={()=>void refresh(true)}>Έναρξη μάθησης <MobileIcon name="arrow" size={18}/></button>
        <p class="note">Ξεκίνα όταν είσαι έτοιμος. Το υλικό ακολουθεί την ηλικιακή σου κατηγορία.</p>
      </div>
    {:else if enrollment?.status==='legacy_review_required'}
      <div class="training-card school-state">
        <span class="state-icon" aria-hidden="true"><MobileIcon name="shield" size={28}/></span>
        <h2>Προστασία του ιστορικού σου</h2>
        <p>Η προηγούμενη εκπαιδευτική διαδρομή χρειάζεται επαλήθευση πριν από τη μεταφορά. Οι ολοκληρώσεις και οι βαθμοί σου δεν διαγράφονται.</p>
        <button class="primary" type="button" onclick={()=>void refresh(true)}>Έλεγχος εγκεκριμένης μεταφοράς</button>
      </div>
    {:else if enrollment?.status==='enrolled'}
      {#if !playing&&!assessing}
        <nav class="school-nav" aria-label="Ενότητες σχολής">
          <button type="button" class:active={!progressOpen&&!achievementsOpen} aria-pressed={!progressOpen&&!achievementsOpen}
            data-testid="training-learning-open" onclick={openLearning}><MobileIcon name="book" size={21}/><span>Μάθηση</span></button>
          <button type="button" class:active={progressOpen} aria-pressed={progressOpen}
            data-testid="training-progress-open" onclick={openProgress}><MobileIcon name="chart" size={21}/><span>Πρόοδος</span></button>
          <button type="button" class:active={achievementsOpen} aria-pressed={achievementsOpen}
            data-testid="training-achievements-open" onclick={()=>openAchievements()}><MobileIcon name="trophy" size={21}/><span>Επιτεύγματα</span></button>
        </nav>
        {#if enrollment.classification_changed}
          <p class="classification-note" role="status">Η τρέχουσα ταξινόμηση έχει αλλάξει. Το ιστορικό παραμένει στην αρχική εγκεκριμένη έκδοση.</p>
        {/if}
      {/if}
      <MobileEducationalCelebration {controller} {learnerName} onAchievements={openAchievements}/>
      {#if achievementsOpen}
        {#key achievementTarget}<MobileTrainingAchievements {controller} initialCode={achievementTarget} onClose={()=>{achievementsOpen=false;achievementTarget=undefined;}}/>{/key}
      {:else if progressOpen}
        <MobileFootballIqProgress {controller} onClose={()=>{progressOpen=false;}}/>
      {:else}
        <div class="training-workspace" class:game-workspace={playing}>
          <div class="current-lesson">
            {#key enrollment.classification_changed}
              <MobileTrainingJourney {controller} {youthLesson} onGameActive={setPlaying} onActivity={active=>lessonActive=active} onAssessmentActive={setAssessing} onClassificationApplied={()=>void refresh(false,true)}/>
            {/key}
          </div>
          {#if !playing}
            <div class="school-secondary">
              <aside class="school-panel training-classroom" aria-label="Ποδοσφαιρική τάξη">
                <header class="panel-heading"><MobileIcon name="book" size={22}/><h2>Η τάξη σου</h2></header>
                {#if enrollment.classification_changed}
                  <p>Η νέα ταξινόμηση θα εφαρμοστεί σε επόμενη εγκεκριμένη ενότητα.</p>
                {:else if enrollment.classrooms?.length}
                  <div class="classroom-list" data-testid="training-reviewed-classrooms">
                    {#each enrollment.classrooms as room (room.topic+':'+room.locale)}
                      <div class="classroom-row">
                        <span class="topic-icon" aria-hidden="true"><MobileIcon name="target" size={21}/></span>
                        <div><strong>{classroomLabels[room.topic].name}</strong><span>{room.locale==='el'?'Ελληνικά':'English'} · {room.reviewed_lessons} εγκεκριμένα μαθήματα</span></div>
                      </div>
                    {/each}
                  </div>
                  <p class="note">Το εγκεκριμένο υλικό εντάσσεται στη σειρά μάθησης. Η έγκριση περιεχομένου δεν ξεκλειδώνει αυτόματα μελλοντικές ενότητες.</p>
                {:else}
                  <p>Δεν έχει διατεθεί ακόμη εγκεκριμένο υλικό για την κατηγορία σου.</p>
                {/if}
              </aside>
              <section class="school-panel training-preferences" aria-label="Ρυθμίσεις μάθησης">
                <header class="panel-heading"><MobileIcon name="settings" size={22}/><h2>Ρυθμίσεις μάθησης</h2></header>
                {#if !schoolOnly&&role==='player'}<MobileTrainingPushPreference {controller}/>{:else if !schoolOnly&&role==='fan'}<MobileFanTrainingPushPreference {controller}/>{/if}
                {#if autoPreference?.available||autoPreference?.enabled}
                  <button type="button" aria-pressed={autoPreference.enabled} disabled={autoBusy} data-testid="training-auto-release"
                    onclick={()=>void checkAutomaticRelease(!autoPreference?.enabled)}>Αυτόματη διάθεση επόμενης ενότητας
                    <span aria-hidden="true">· {autoPreference.enabled?'Ενεργή':'Ανενεργή'}</span>
                  </button>
                  <p class="note">Η επόμενη εγκεκριμένη ενότητα εμφανίζεται μετά την Ημέρα 7, αν έχεις ολοκληρώσει το μάθημα και την αξιολόγηση.</p>
                {/if}
                {#if autoError}<p role="alert">Δεν επιβεβαιώθηκε η ρύθμιση της αυτόματης διάθεσης.</p>{/if}
                <p class="enrollment-date"><MobileIcon name="calendar" size={17}/><span>Η διαδρομή σου από {date.format(new Date(enrollment.started_at))}</span></p>
                <button type="button" class="quiet" disabled={assessing} onclick={()=>void refresh()}><MobileIcon name="refresh" size={17}/> Ανανέωση</button>
              </section>
            </div>
          {/if}
        </div>
      {/if}
    {/if}
  </section>
{/if}
<style>
  .training-main{width:100%;gap:18px}
  .training-main.playing{gap:0}
  .school-heading{display:flex;align-items:center;justify-content:space-between;gap:12px;min-width:0;padding:14px;border:1px solid var(--lf-line);border-inline-start:var(--lf-title-mark) solid var(--lf-accent);border-radius:var(--lf-radius);background:linear-gradient(112deg,var(--lf-elevated),var(--lf-surface) 66%);position:relative;overflow:hidden}

  .school-heading-copy{position:relative;z-index:1;min-width:0}.school-heading h1{font-size:var(--lf-workspace-title);line-height:1.04;margin:0 0 6px;overflow-wrap:anywhere;letter-spacing:-.02em}
  .school-heading-copy>p:last-child{margin:0;color:var(--lf-muted)}
  .eyebrow{font-size:10px;font-weight:700;letter-spacing:.11em;line-height:1.4;color:var(--lf-accent);margin:0}
  .school-identity{position:relative;z-index:1;flex-shrink:0;display:grid;justify-items:center;gap:8px}.school-identity img{width:48px;height:60px;object-fit:contain}.age-band{font:700 13px/1.2 var(--lf-body);background:var(--lf-accent);color:var(--lf-on-accent);padding:4px 10px;border-radius:20px}
  .school-nav{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:4px;padding:4px;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius)}
  .school-nav button{display:flex;justify-content:center;align-items:center;gap:8px;min-width:0;min-height:48px;border-color:transparent;background:transparent;color:var(--lf-muted);font-size:13px;font-weight:600;padding:10px 6px;border-radius:4px}
  .school-nav button.active{background:var(--lf-accent);color:var(--lf-on-accent)}.school-nav button:not(.active):hover{color:var(--lf-text);background:var(--lf-elevated)}
  .training-card{color:var(--lf-text)}.school-entry{display:grid;grid-template-columns:auto minmax(0,1fr);gap:10px;margin-block:10px;border-inline-start:var(--lf-title-mark) solid var(--lf-accent)}.school-entry h2{margin:0 0 8px;font-size:var(--lf-workspace-section)}
  .entry-icon,.state-icon{display:inline-flex;align-items:center;justify-content:center;width:52px;height:52px;background:var(--lf-accent-wash);color:var(--lf-accent);border:1px solid var(--lf-brand-edge);border-radius:12px;flex-shrink:0}
  .school-state{padding:16px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface)}.school-state h2{font-size:var(--lf-workspace-section);margin:10px 0 8px}.school-state>p{max-width:62ch}.school-state.onboarding{border-color:var(--lf-brand-edge);background:linear-gradient(120deg,var(--lf-elevated),var(--lf-surface))}.onboarding .eyebrow{margin-top:20px}
  .loading-lines{display:grid;gap:10px;margin-top:20px}.loading-lines span{display:block;width:85%;height:12px;border-radius:4px;background:var(--lf-elevated)}.loading-lines span:last-child{width:60%}
  h2{font-size:23px;margin:0}p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}
  button{display:inline-flex;justify-content:center;align-items:center;gap:9px;font:inherit;min-height:44px;max-width:100%;padding:10px 14px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-elevated);color:var(--lf-text);cursor:pointer}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700;border-color:var(--lf-accent)}.primary:hover:not(:disabled){background:var(--lf-accent-bright)}
  .note{font-size:12px;color:var(--lf-muted)}.quiet{padding-inline:0;border-color:transparent;background:transparent;color:var(--lf-muted);font-size:13px}.quiet:hover{color:var(--lf-text)}
  .training-workspace{display:grid;gap:24px;min-width:0}.game-workspace{gap:0}.current-lesson{min-width:0}
  .school-secondary{display:grid;gap:16px;align-items:start}.school-panel{min-width:0;padding:20px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface)}
  .panel-heading{display:flex;align-items:center;gap:10px;margin-bottom:16px;color:var(--lf-accent)}.panel-heading h2{color:var(--lf-text);font-size:23px}
  .classroom-list{display:grid;gap:0}.classroom-row{display:flex;gap:12px;align-items:center;padding:13px 0;border-bottom:1px solid var(--lf-line);min-width:0}.classroom-row:first-child{padding-top:0}.classroom-row:last-child{border-bottom:0}.classroom-row>div{min-width:0}.classroom-row strong,.classroom-row span{display:block;overflow-wrap:anywhere}.classroom-row strong{font-size:14px}.classroom-row div>span{font-size:12px;color:var(--lf-muted);margin-top:3px}.topic-icon{display:inline-flex!important;align-items:center;justify-content:center;flex-shrink:0;width:38px;height:38px;border-radius:8px;background:var(--lf-elevated);color:var(--lf-accent)}
  .enrollment-date{display:flex;gap:8px;align-items:flex-start;color:var(--lf-muted);font-size:12px;border-top:1px solid var(--lf-line);padding-top:14px;margin-top:18px}.enrollment-date :global(svg){flex-shrink:0;margin-top:1px}
  .classification-note{margin:0;border-inline-start:3px solid var(--lf-accent);padding:10px 14px;background:var(--lf-surface)}
  @media(min-width:780px) and (max-width:1023px), (min-width:1180px){.school-secondary{grid-template-columns:repeat(2,minmax(0,1fr))}.school-nav{max-width:600px}}
  @media(max-width:767px){.training-main{gap:10px}.school-heading{padding:10px;gap:10px}.school-heading h1{font-size:var(--lf-workspace-title)}.school-heading-copy>p:last-child{font-size:13px}.school-identity img{width:38px;height:48px}.school-nav button{flex-direction:column;gap:5px;min-height:58px;font-size:12px}.school-nav :global(svg){width:20px;height:20px}.school-panel{padding:16px}.school-state{padding:12px}.eyebrow{font-size:9px}.entry-icon{width:44px;height:44px}}
</style>
