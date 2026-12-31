<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import {onDestroy,untrack} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import {academyCoachWeek} from './academy-schedule.ts';
  import type {AdminOrganizationId} from './admin-organization.ts';
  import type {WorkspaceLink} from './workspace-directory.ts';
  import type {TrainingPlanDraft} from './academy-training-plans.ts';
  import {matchTypeLabels} from './match-seasons.ts';
  import {
    ScheduleError,scheduleKey,scheduleHints,promptChoice,promptGroup,scheduleGroups,matchCatalog,
    cancellationChoices,scheduleReview,scheduleCheckLink,executeSchedule,
    type AssistantScheduleIntent,type ScheduleUser,type ScheduleGroup,type ScheduleCatalog,type ScheduleReview
  } from './assistant-schedule.ts';

  let {user,intent,prompt,owner,onDone,onDismiss,onDenied,onBusyChange}:{
    user:ScheduleUser;intent:AssistantScheduleIntent;prompt:string;owner?:AdminOrganizationId;
    onDone:(message:string,changed:boolean,link?:WorkspaceLink)=>void;onDismiss:()=>void;onDenied:()=>void;
    onBusyChange?:(busy:boolean)=>void;
  }=$props();

  const titles={match:'Νέος αγώνας',training:'Νέα προπόνηση',cancel:'Ακύρωση προπόνησης'};
  const ownerName={lefteria_fc:'Πρώτη ομάδα',lefteria_fc_academy:'Ακαδημία'};
  const dateLabel=new Intl.DateTimeFormat('el-GR',{day:'numeric',month:'long',year:'numeric',timeZone:'UTC'});
  const hints=$derived(scheduleHints(prompt));
  const week=academyCoachWeek();
  const lastDay=$derived(user.role==='coach'?week.end:undefined);
  const scope=$derived(JSON.stringify([scheduleKey(user),intent,prompt,owner]));
  const key=(group:ScheduleGroup)=>group.owner+':'+group.id;
  let groups=$state.raw<ScheduleGroup[]>([]),target=$state('');
  const group=$derived(groups.find(item=>key(item)===target));
  let day=$state(''),time=$state(''),home=$state(true),type=$state('friendly');
  let opponent=$state(''),field=$state(''),catalog=$state.raw<ScheduleCatalog>();
  let title=$state('Προπόνηση'),minutes=$state(60),location=$state('');
  let plans=$state.raw<TrainingPlanDraft[]>([]),selected=$state<string[]>([]),reason=$state('');
  let loadingGroups=$state(true),loadingDetails=$state(false),busy=$state(false);
  let groupError=$state(''),error=$state(''),retry=$state(0);
  let review=$state.raw<ScheduleReview>(),ack=$state(false);
  let action:AbortController|undefined;
  const loading=$derived(loadingGroups||loadingDetails);
  const reviewReady=$derived(!loading&&!!group&&!!day&&day>=week.start&&(!lastDay||day<=lastDay)&&
    (intent==='match'?!!catalog&&!!opponent&&!!field&&!!time:
      intent==='cancel'?selected.length>0&&reason.trim().length>=8:!!time&&!!title.trim()));

  beforeNavigate(navigation=>{if(busy)navigation.cancel();});
  onDestroy(()=>action?.abort());
  function message(cause:unknown){
    if(cause instanceof ScheduleError){
      if(cause.denied)onDenied();
      return cause.message;
    }
    return 'Η ενέργεια δεν ολοκληρώθηκε. Έλεγξε το πρόγραμμα.';
  }

  $effect(()=>{
    const current=scope;
    void retry;
    const controller=new AbortController();
    const {signal}=controller;
    groups=[];target='';review=undefined;ack=false;
    loadingGroups=true;groupError='';error='';reason='';location='';title='Προπόνηση';
    day=hints.day;time=hints.time;minutes=hints.duration;home=!hints.away;type='friendly';
    untrack(()=>void scheduleGroups(user,intent,signal,owner).then(list=>{
      if(signal.aborted||scope!==current)return;
      groups=list;
      const match=promptGroup(prompt,list);
      if(match)target=key(match);
    }).catch(cause=>{
      if(!signal.aborted&&scope===current)groupError=message(cause);
    }).finally(()=>{if(!signal.aborted)loadingGroups=false;}));
    return ()=>{controller.abort();action?.abort();};
  });

  // A new day only invalidates a cancellation list; the match catalog belongs to the group.
  $effect(()=>{
    const host=group,mode=intent,date=mode==='cancel'?day:'',current=scope;
    plans=[];selected=[];reason='';catalog=undefined;opponent='';field='';error='';loadingDetails=false;
    if(!host||mode==='training'||(mode==='cancel'&&(!date||date<academyCoachWeek().start)))return;
    const controller=new AbortController();
    const {signal}=controller;
    loadingDetails=true;
    void (async()=>{
      try{
        if(mode==='match'){
          const data=await matchCatalog(host,signal);
          if(signal.aborted||scope!==current)return;
          catalog=data;
          opponent=promptChoice(prompt,data.opponents)?.id??'';
          field=promptChoice(prompt,data.fields)?.id??'';
        }else{
          const data=await cancellationChoices(host,date,signal);
          if(signal.aborted||scope!==current)return;
          plans=data;
          const matches=hints.time?data.filter(row=>row.start_time===hints.time):data;
          if(matches.length===1)selected=[matches[0].id];
        }
      }catch(cause){if(!signal.aborted&&scope===current)error=message(cause);}
      finally{if(!signal.aborted)loadingDetails=false;}
    })();
    return ()=>controller.abort();
  });

  function preview(){
    if(!group||!reviewReady||busy||review)return;
    error='';ack=false;
    try{
      if(intent==='match'&&catalog)
        review=scheduleReview(user,group,day,{intent,catalog,opponent,field,type,home,time},owner);
      if(intent==='training')review=scheduleReview(user,group,day,{intent,title,minutes,location,time},owner);
      if(intent==='cancel')review=scheduleReview(user,group,day,{intent,plans:plans.filter(p=>selected.includes(p.id)),reason},owner);
    }catch(cause){error=message(cause);}
  }
  async function confirm(){
    const snapshot=review,current=scope;
    if(!snapshot||busy||!ack||snapshot.actor!==scheduleKey(user))return;
    busy=true;error='';onBusyChange?.(true);
    const controller=new AbortController();
    action=controller;
    let result:string|undefined,changed=false,link:WorkspaceLink|undefined;
    try{
      result=await executeSchedule(snapshot,controller.signal);
      changed=true;
    }catch(cause){
      if(controller.signal.aborted||scope!==current)return;
      const detail=message(cause);
      if(cause instanceof ScheduleError&&(cause.completed||cause.uncertain)){
        // A lost response can follow a committed change. Refresh the calendar
        // without retrying the write or claiming an unverified success.
        result=detail;changed=true;link=scheduleCheckLink(snapshot);
      }else{
        error=detail;
        // Never allow resubmitting a stale review. The next attempt must reload its sources.
        groupError=detail;
      }
    }finally{
      if(action===controller){
        busy=false;action=undefined;onBusyChange?.(false);
        review=undefined;ack=false;
      }
    }
    if(!controller.signal.aborted&&scope===current&&result)onDone(result,changed,link);
  }
</script>

<section class="tool" aria-label={titles[intent]} data-testid="assistant-schedule" aria-busy={loading||busy}>
  <header>
    <h3>{titles[intent]}</h3>
    <button class="dismiss" type="button" disabled={busy} onclick={onDismiss} data-testid="assistant-dismiss">Κλείσιμο</button>
  </header>
  {#if groupError}
    <p role="alert">{groupError}</p>
    <button type="button" onclick={()=>retry++}>Επαναφόρτωση</button>
  {:else if loadingGroups}
    <p role="status">Αναζήτηση ομάδων…</p>
  {:else if !groups.length}
    <p role="status">Δεν υπάρχει διαθέσιμη ομάδα για αυτή την ενέργεια.</p>
  {:else if review}
    <div class="summary" data-testid="assistant-summary">
      <strong>{review.group.name} · {ownerName[review.group.owner]}</strong>
      <time datetime={review.day}>{dateLabel.format(new Date(review.day))}</time>
      {#if review.intent==='match'}
        <p>{review.row.kickoff_local} · {matchTypeLabels[review.row.match_type??'friendly']} · {review.row.home_game?'Εντός':'Εκτός'}</p>
        <p>Αντίπαλος {review.opponent.name} · Γήπεδο {review.field.name}</p>
      {:else if review.intent==='training'}
        <p>{review.form.start_time} · {review.form.title} · {review.form.duration_minutes} λεπτά{review.form.location?' · '+review.form.location:''}</p>
      {:else}
        {#each review.plans as plan (plan.id)}
          <p>{plan.start_time} · {plan.title} · {plan.duration_minutes} λεπτά{plan.location?' · '+plan.location:''}</p>
        {/each}
        <p>Λόγος ακύρωσης · {review.reason}</p>
      {/if}
    </div>
    {#if review.intent==='cancel'}
      <small>Η ακύρωση θα εμφανιστεί στο ημερολόγιο με τον λόγο που έγραψες. Δεν θα σταλούν ειδοποιήσεις.</small>
      <label class="choice"><input type="checkbox" disabled={busy} bind:checked={ack} data-testid="assistant-ack"/>
        Επιβεβαιώνω την ακύρωση για τις επιλεγμένες προπονήσεις ({review.plans.length}).</label>
    {:else}
      <small>Θα αποθηκευτεί ιδιωτικό πρόχειρο. Η δημοσίευση γίνεται χωριστά.</small>
    {/if}
    <div class="actions">
      <button type="button" disabled={busy} onclick={()=>{review=undefined;ack=false;}}>Επεξεργασία</button>
      <button type="button" class="admin-primary" data-testid="assistant-confirm"
        disabled={busy||(intent==='cancel'&&!ack)}
        onclick={()=>{if(intent!=='cancel')ack=true;void confirm();}}>
        {busy?'Αποθήκευση…':intent==='cancel'?'Ακύρωση προπονήσεων':'Αποθήκευση προχείρου'}
      </button>
    </div>
  {:else}
    <ChoiceSearch title="Ομάδα">
      <label>Ομάδα
        <select bind:value={target} data-testid="assistant-group">
          <option value="">Επίλεξε ομάδα</option>
          {#each groups as item (key(item))}<option value={key(item)}>{item.name} · {ownerName[item.owner]}</option>{/each}
        </select>
      </label>
    </ChoiceSearch>
    <div class="fields">
      <label>Ημερομηνία<input type="date" min={week.start} max={lastDay} bind:value={day} data-testid="assistant-day"/></label>
      {#if intent!=='cancel'}<label>Ώρα Κύπρου<input type="time" bind:value={time} data-testid="assistant-time"/></label>{/if}
    </div>
    {#if lastDay}
      <small>Διαθέσιμες ημέρες από σήμερα έως {dateLabel.format(new Date(lastDay))}.</small>
    {/if}
    {#if loadingDetails}
      <p role="status">Έλεγχος στοιχείων…</p>
    {:else if intent==='training'}
      <label>Τίτλος<input type="text" maxlength="180" bind:value={title} data-testid="assistant-title"/></label>
      <div class="fields">
        <label>Διάρκεια σε λεπτά<input type="number" min="20" max="240" bind:value={minutes}/></label>
        <label>Τοποθεσία<input type="text" maxlength="200" bind:value={location}/></label>
      </div>
    {:else if intent==='match'&&catalog}
      {#if catalog.opponents.length&&catalog.fields.length}
        <ChoiceSearch title="Αντίπαλος">
          <label>Αντίπαλος<select bind:value={opponent} data-testid="assistant-opponent">
            <option value="">Επίλεξε αντίπαλο</option>
            {#each catalog.opponents as row (row.id)}<option value={row.id}>{row.name}</option>{/each}
          </select></label>
        </ChoiceSearch>
        <ChoiceSearch title="Γήπεδο">
          <label>Γήπεδο<select bind:value={field} data-testid="assistant-field">
            <option value="">Επίλεξε γήπεδο</option>
            {#each catalog.fields as row (row.id)}<option value={row.id}>{row.name}</option>{/each}
          </select></label>
        </ChoiceSearch>
        <div class="fields">
          <label>Έδρα<select bind:value={home}><option value={true}>Εντός</option><option value={false}>Εκτός</option></select></label>
          <label>Τύπος αγώνα<select bind:value={type}>
            {#each Object.entries(matchTypeLabels) as [id,label]}<option value={id}>{label}</option>{/each}
          </select></label>
        </div>
      {:else}<p>Δεν βρέθηκε διαθέσιμος αντίπαλος ή γήπεδο για αυτή την ομάδα.</p>{/if}
    {:else if intent==='cancel'&&group&&day}
      {#if day<academyCoachWeek().start}<p>Η ημερομηνία έχει περάσει.</p>
      {:else if plans.length}
        <fieldset>
          <legend>Δημοσιευμένες προπονήσεις προς ακύρωση</legend>
          {#each plans as plan (plan.id)}
            <label class="choice">
              <input type="checkbox" value={plan.id} bind:group={selected} data-testid="assistant-session"/>
              {plan.start_time} · {plan.title}{plan.location?' · '+plan.location:''}
            </label>
          {/each}
        </fieldset>
        <label>Λόγος που θα εμφανιστεί στο ημερολόγιο
          <input type="text" minlength="8" maxlength="500" bind:value={reason} placeholder="8–500 χαρακτήρες" data-testid="assistant-reason"/>
        </label>
      {:else if !error}<p>Δεν βρέθηκε ενεργή δημοσιευμένη προπόνηση για ακύρωση. Οι εισαγόμενες προπονήσεις εξαιρούνται.</p>{/if}
    {/if}
    {#if error}<p role="alert">{error}</p>{/if}
    <button class="admin-primary" type="button" data-testid="assistant-review" disabled={!reviewReady} onclick={preview}>Έλεγχος στοιχείων</button>
  {/if}
</section>

<style>
  .tool { display:grid; min-width:0; gap:10px; padding-top:8px; border-top:1px solid var(--admin-line); font-size:.875rem; overflow-wrap:anywhere; }
  header,.actions { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:6px; }
  .tool h3,p { margin:0; }
  .dismiss { color:var(--admin-muted); background:transparent; border:0; }
  label,.summary { display:grid; min-width:0; gap:5px; }
  .summary { border-left:3px solid var(--admin-gold); padding:4px 10px; }
  .fields { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,145px),1fr)); gap:8px; }
  fieldset { border:0; margin:0; padding:0; min-width:0; }
  .choice { display:flex; align-items:center; min-height:44px; gap:9px; }
  .choice input { width:20px; height:20px; flex:none; accent-color:var(--admin-gold); }
  small,p,legend { font-size:.8125rem; color:var(--admin-muted); line-height:1.45; }
  p[role="alert"] { color:var(--admin-error-ink); }
  .actions button { flex:auto; }
  @media(max-width:600px){ .tool :is(input,select) { font-size:1rem; } }
</style>
