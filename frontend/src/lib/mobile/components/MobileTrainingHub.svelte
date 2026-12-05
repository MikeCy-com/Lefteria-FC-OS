<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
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
  let {controller,role,compact=false,learnerName='',onOpen,onLegacy}:{
    controller:MobileAuthController;role:TrainingRole;compact?:boolean;learnerName?:string;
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
    <section class="training-card" data-testid="training-hub-entry">
      <p class="kicker">LEFTERIA FC ACADEMY</p>
      <h2>Training Hub</h2>
      <p>{enrollment.status==='enrolled'?'Η προσωπική σου ποδοσφαιρική εκπαίδευση.':'Ξεκίνα τη δική σου διαδρομή μάθησης.'}</p>
      <button class="primary" type="button" disabled={busy} onclick={()=>void onOpen()}>Άνοιγμα Training Hub</button>
    </section>
  {/if}
{:else}
  <section class="training-card" data-testid="training-hub-workspace" aria-busy={busy}>
    <p class="kicker">LEFTERIA FC ACADEMY · {role==='player'?'ΑΘΛΗΤΗΣ':'ΣΥΝΔΡΟΜΗΤΗΣ'}</p>
    <h1>Training Hub</h1>
    {#if busy}
      <p role="status">Επαλήθευση πρόσβασης…</p>
    {:else if unavailable}
      <p role="status">Η προσωπική διαδρομή δεν είναι διαθέσιμη για τον τρέχοντα λογαριασμό.</p>
      <button type="button" onclick={()=>void refresh()}>Έλεγχος πρόσβασης</button>
    {:else if error}
      <p role="alert">Δεν επιβεβαιώθηκε η κατάσταση. Δοκίμασε ξανά.</p>
      <button type="button" onclick={()=>void refresh()}>Ανανέωση</button>
    {:else if enrollment?.status==='not_started'}
      <h2>Η δική σου διαδρομή</h2>
      <p>Η έναρξη γίνεται μόνο όταν το επιλέξεις. Η ηλικιακή κατηγορία καθορίζεται από την εγκεκριμένη πολιτική.</p>
      <button class="primary" type="button" onclick={()=>void refresh(true)}>Έναρξη μάθησης</button>
    {:else if enrollment?.status==='legacy_review_required'}
      <h2>Προστασία του ιστορικού σου</h2>
      <p>Η προηγούμενη εκπαιδευτική διαδρομή χρειάζεται επαλήθευση πριν από τη μεταφορά. Οι ολοκληρώσεις και οι βαθμοί σου δεν διαγράφονται.</p>
      <button class="primary" type="button" onclick={()=>void refresh(true)}>Έλεγχος εγκεκριμένης μεταφοράς</button>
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
      <button type="button" class="primary" data-testid="training-progress-open" onclick={()=>{progressOpen=true;}}>Η πρόοδός μου · Football IQ</button>
      <button type="button" class="primary" data-testid="training-achievements-open" onclick={()=>openAchievements()}>Τα εκπαιδευτικά μου επιτεύγματα</button>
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
      {#key enrollment.classification_changed}
        <MobileTrainingJourney {controller} onClassificationApplied={()=>void refresh(false,true)}/>
      {/key}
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
      {/if}
    {/if}
    <button class="legacy" type="button" disabled={busy} onclick={()=>void onLegacy()}>Προηγούμενο HUB</button>
    <p class="note">Η παλαιά εκπαιδευτική διαδρομή παραμένει ξεχωριστή. Η εγγραφή δεν αποτελεί συμμετοχή σε αγώνα, βαθμολογία ή αυτόματη ολοκλήρωση μαθήματος.</p>
  </section>
{/if}
<style>
  .training-card{min-width:0;margin:16px 0;padding:20px;border:1px solid #665e43;border-radius:14px;background:#1a1b1b;color:#f4f4f1}
  h1{font-size:clamp(25px,6vw,36px);margin:8px 0 16px}h2{font-size:20px;margin:12px 0}
  .kicker{font-size:11px;letter-spacing:.13em;font-weight:700;color:#e4bd67}
  p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}
  button{font:inherit;min-height:44px;max-width:100%;margin:6px 6px 6px 0;padding:10px 14px;border:1px solid #777;border-radius:8px;background:#252525;color:inherit;cursor:pointer}
  .primary{background:#e4bd67;color:#171717;font-weight:700;border-color:#e4bd67}
  .legacy{display:block;margin-top:18px}.note{font-size:12px;color:#b9b9b9}
  .summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr));gap:10px}
  .summary div{border:1px solid #555;padding:12px;border-radius:9px;min-width:0}
  .summary span,.summary strong{display:block;overflow-wrap:anywhere}.summary span{font-size:12px;color:#bbb}.summary strong{margin-top:5px;font-size:18px}
</style>
