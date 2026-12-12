<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {AcademyYouthLessonAccess} from '../academy-youth-lesson.ts';
  import type {TrainingAutoReleasePreference} from '../training-delivery.ts';
  import type {TrainingRole,TrainingEnrollment} from '../training-enrollment.ts';
  import {classroomLabels} from '../player-classrooms.ts';
  import MobileTrainingJourney from './MobileTrainingJourney.svelte';
  import MobileFootballIqProgress from './MobileFootballIqProgress.svelte';
  import MobileTrainingAchievements from './MobileTrainingAchievements.svelte';
  import MobileEducationalCelebration from './MobileEducationalCelebration.svelte';
  import MobileTrainingPushPreference from './MobileTrainingPushPreference.svelte';
  import MobileFanTrainingPushPreference from './MobileFanTrainingPushPreference.svelte';
  import type {EducationCode} from '../training-achievements.ts';
  import './mobile-theme.css';
  let {controller,role,compact=false,learnerName='',onOpen,onLegacy,youthLesson}:{
    controller:MobileAuthController;role:TrainingRole;compact?:boolean;learnerName?:string;youthLesson?:AcademyYouthLessonAccess;
    onOpen:()=>void|Promise<void>;onLegacy:()=>void|Promise<void>;
  }=$props();
  let enrollment=$state<TrainingEnrollment|null>(null),busy=$state(true);
  let unavailable=$state(false),error=$state(false);
  let alive=false,epoch=0,checking=false;
  let progressOpen=$state(false),achievementsOpen=$state(false),achievementTarget=$state<EducationCode|undefined>(undefined);
  function openAchievements(code?:EducationCode){progressOpen=false;achievementTarget=code;achievementsOpen=true;}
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
    if(!quiet){enrollment=null;busy=true;}
    unavailable=false;error=false;
    try{
      let data=await controller.trainingEnrollment(start);
      if(start&&data.state==='available'&&data.enrollment.status==='enrolled'&&alive&&epoch===id)
        data=await controller.trainingEnrollment(false);
      if(!alive||epoch!==id||document.visibilityState==='hidden')return;
      if(data.state==='available'){
        enrollment=data.enrollment;
        if(enrollment.status==='enrolled')void checkAutomaticRelease();
      }else {enrollment=null;autoPreference=null;unavailable=true;}
    }catch{if(alive&&epoch===id){enrollment=null;error=true;}}
    finally{if(alive&&epoch===id){busy=false;checking=false;}}
  }
  function invalidate(){progressOpen=false;achievementsOpen=false;epoch++;preferenceEpoch++;autoPreference=null;autoBusy=false;autoError=false;checking=false;enrollment=null;busy=false;unavailable=false;error=false;}
  function visible(){if(document.visibilityState==='hidden')invalidate();else void refresh();}
  function focus(){if(document.visibilityState==='visible'&&!busy)void refresh(false,true);}
  onMount(()=>{
    alive=true;void refresh();
    document.addEventListener('visibilitychange',visible);
    window.addEventListener('focus',focus);
    const timer=window.setInterval(()=>{if(document.visibilityState==='visible'&&!busy)void refresh(false,true);},60000);
    return()=>{alive=false;invalidate();document.removeEventListener('visibilitychange',visible);window.removeEventListener('focus',focus);window.clearInterval(timer);};
  });
</script>

{#if compact}
  {#if enrollment}
    <section class="training-card app-surface" data-testid="training-hub-entry">
      <h2>Training Hub</h2>
      <p>{enrollment.status==='enrolled'?'Η προσωπική σου ποδοσφαιρική εκπαίδευση.':'Ξεκίνα τη δική σου διαδρομή μάθησης.'}</p>
      <button class="primary" type="button" disabled={busy} onclick={()=>void onOpen()}>Άνοιγμα Training Hub</button>
    </section>
  {/if}
{:else}
  <section class="training-main app-destination" data-testid="training-hub-workspace" aria-busy={busy}>
    <header class="app-workspace-heading">
      <h1>Training Hub</h1>
      <p>Μαθήματα, ασκήσεις Football IQ και η πρόοδός σου.</p>
    </header>
    {#if busy}
      <p class="app-surface" role="status">Επαλήθευση πρόσβασης…</p>
    {:else if unavailable}
      <div class="app-surface training-card">
      <p role="status">Η προσωπική διαδρομή δεν είναι διαθέσιμη για τον τρέχοντα λογαριασμό.</p>
      <button type="button" onclick={()=>void refresh()}>Έλεγχος πρόσβασης</button>
      </div>
    {:else if error}
      <div class="app-surface training-card">
      <p role="alert">Δεν επιβεβαιώθηκε η κατάσταση. Δοκίμασε ξανά.</p>
      <button type="button" onclick={()=>void refresh()}>Ανανέωση</button>
      </div>
    {:else if enrollment?.status==='not_started'}
      <div class="app-surface training-card">
      <h2>Η δική σου διαδρομή</h2>
      <p>Η έναρξη γίνεται μόνο όταν το επιλέξεις. Η ηλικιακή κατηγορία καθορίζεται από την εγκεκριμένη πολιτική.</p>
      <button class="primary" type="button" onclick={()=>void refresh(true)}>Έναρξη μάθησης</button>
      </div>
    {:else if enrollment?.status==='legacy_review_required'}
      <div class="app-surface training-card">
      <h2>Προστασία του ιστορικού σου</h2>
      <p>Η προηγούμενη εκπαιδευτική διαδρομή χρειάζεται επαλήθευση πριν από τη μεταφορά. Οι ολοκληρώσεις και οι βαθμοί σου δεν διαγράφονται.</p>
      <button class="primary" type="button" onclick={()=>void refresh(true)}>Έλεγχος εγκεκριμένης μεταφοράς</button>
      </div>
    {:else if enrollment?.status==='enrolled'}
      <div class="summary">
        <div><span>Ηλικιακή κατηγορία</span><strong>{enrollment.age_band}</strong></div>
        <div><span>Έναρξη διαδρομής</span><strong>{date.format(new Date(enrollment.started_at))}</strong></div>
      </div>
      {#if enrollment.classification_changed}
        <p role="status">Η τρέχουσα ταξινόμηση έχει αλλάξει. Το ιστορικό παραμένει στην αρχική εγκεκριμένη έκδοση.</p>
      {/if}
      <MobileEducationalCelebration {controller} {learnerName} onAchievements={openAchievements}/>
      {#if achievementsOpen}
        {#key achievementTarget}<MobileTrainingAchievements {controller} initialCode={achievementTarget} onClose={()=>{achievementsOpen=false;achievementTarget=undefined;}}/>{/key}
      {:else if progressOpen}
        <MobileFootballIqProgress {controller} onClose={()=>{progressOpen=false;}}/>
      {:else}
      <div class="training-workspace">
        <div class="training-tools">
          <button type="button" data-testid="training-progress-open" onclick={()=>{progressOpen=true;}}>Η πρόοδός μου · Football IQ</button>
          <button type="button" data-testid="training-achievements-open" onclick={()=>openAchievements()}>Τα εκπαιδευτικά μου επιτεύγματα</button>
        </div>
        <div class="current-lesson">
          {#key enrollment.classification_changed}
            <MobileTrainingJourney {controller} {youthLesson} onClassificationApplied={()=>void refresh(false,true)}/>
          {/key}
        </div>
        <aside class="app-surface training-classroom" aria-label="Ποδοσφαιρική τάξη">
      <h2>Ποδοσφαιρική τάξη</h2>
      {#if enrollment.classification_changed}
        <p>Η νέα ταξινόμηση θα εφαρμοστεί σε επόμενη εγκεκριμένη ενότητα.</p>
      {:else if enrollment.classrooms?.length}
        <div class="summary" data-testid="training-reviewed-classrooms">
          {#each enrollment.classrooms as room (room.topic+':'+room.locale)}
            <div><strong>{classroomLabels[room.topic].name}</strong>
              <span>{room.locale==='el'?'Ελληνικά':'English'} · {room.reviewed_lessons} εγκεκριμένα μαθήματα</span>
            </div>
          {/each}
        </div>
        <p class="note">Το εγκεκριμένο υλικό εντάσσεται στη σειρά μάθησης. Η έγκριση περιεχομένου δεν ξεκλειδώνει αυτόματα μελλοντικές ενότητες.</p>
      {:else}
        <p>Δεν έχει διατεθεί ακόμη εγκεκριμένο υλικό για την κατηγορία σου.</p>
      {/if}
        </aside>
        <section class="app-surface training-preferences" aria-label="Ρυθμίσεις μάθησης">
          <h2>Ρυθμίσεις μάθησης</h2>
      {#if role==='player'}<MobileTrainingPushPreference {controller}/>{:else if role==='fan'}<MobileFanTrainingPushPreference {controller}/>{/if}
      {#if autoPreference?.available||autoPreference?.enabled}
        <button type="button" aria-pressed={autoPreference.enabled} disabled={autoBusy} data-testid="training-auto-release"
          onclick={()=>void checkAutomaticRelease(!autoPreference?.enabled)}>Αυτόματη διάθεση επόμενης ενότητας
          <span aria-hidden="true">· {autoPreference.enabled?'Ενεργή':'Ανενεργή'}</span>
        </button>
        <p class="note">Η επόμενη εγκεκριμένη ενότητα εμφανίζεται μετά την Ημέρα 7, αν έχεις ολοκληρώσει το μάθημα και την αξιολόγηση.</p>
      {/if}
      {#if autoError}<p role="alert">Δεν επιβεβαιώθηκε η ρύθμιση της αυτόματης διάθεσης.</p>{/if}
      <button type="button" onclick={()=>void refresh()}>Ανανέωση</button>
        </section>
      </div>
      {/if}
    {/if}
    <footer class="training-footer">
      <button class="legacy" type="button" disabled={busy} onclick={()=>void onLegacy()}>Προηγούμενο HUB</button>
    </footer>
  </section>
{/if}
<style>
  .training-card{margin-block:14px;color:var(--lf-text);border-inline-start:3px solid var(--lf-accent)}
  .training-main .training-card{margin:0}
  h2{font-size:var(--lf-workspace-section);line-height:1.2;margin:0 0 10px}
  p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}
  button{font:inherit;min-height:44px;max-width:100%;padding:8px 13px;border:1px solid var(--lf-line);border-radius:8px;background:var(--lf-elevated);color:var(--lf-text);cursor:pointer}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700;border-color:var(--lf-accent)}
  .legacy{display:block}.note{font-size:13px;color:var(--lf-muted)}
  .summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr));gap:10px}
  .summary div{border:1px solid var(--lf-line);background:var(--lf-surface);padding:12px;border-radius:9px;min-width:0}
  .summary span,.summary strong{display:block;overflow-wrap:anywhere}.summary span{font-size:13px;color:var(--lf-muted)}.summary strong{margin-top:5px;font-size:18px}
  .training-workspace{display:grid;align-items:start;gap:14px;min-width:0}
  .training-tools{display:flex;flex-wrap:wrap;gap:8px}
  .current-lesson,.training-preferences,.training-tools{min-width:0}
  .training-footer{padding-top:12px;border-top:1px solid var(--lf-line)}
  @media(min-width:780px) and (max-width:1023px), (min-width:1180px){
    .training-workspace{grid-template-columns:minmax(0,1.4fr) minmax(240px,.75fr)}
    .training-tools{grid-column:1/-1}
    .training-preferences{grid-column:1/-1}
  }
</style>
