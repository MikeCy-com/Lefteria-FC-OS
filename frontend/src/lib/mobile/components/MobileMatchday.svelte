<script lang="ts">
  import {onDestroy} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendarItem} from '../calendar.ts';
  import {validMatchdayScore,validMatchdayStats,type Matchday,type MatchdayCommand,type MatchdayWindow,type StaffMatchday,type MatchdayReview} from '../matchday.ts';
  let {controller,item,role}:{controller:MobileAuthController;item:MobileCalendarItem;role:'parent'|'player'|'coach'|'management'}=$props();
  let expanded=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let data=$state<Matchday|null>(null),window=$state<MatchdayWindow|null>(null);
  let player=$state(''),minutes=$state<number|undefined>(undefined),goals=$state<number|undefined>(0),assists=$state<number|undefined>(0);
  let homeScore=$state<number|undefined>(),awayScore=$state<number|undefined>();
  let requestId=$state<string|null>(null),finished=$state(''),confirmed=$state(false);
  let generation=0;
  onDestroy(()=>{generation++;});
  let staffData=$state<StaffMatchday|null>(null),reasons=$state<Record<string,string>>({});
  const staff=$derived(role==='coach'||role==='management');
  const labels={pending:'Προς έγκριση',approved:'Εγκρίθηκε',rejected:'Απορρίφθηκε'};
  let view=$state<'stats'|'vote'>('stats'),pendingOnly=$state(false),expired=$state(false);
  const pending=$derived(staffData?.reports.filter(report=>report.status==='pending')??[]);
  const submitted=$derived(data?.reports.find(report=>report.player_id===player&&report.status!=='rejected'));
  const dirty=$derived(minutes!=null||goals!==0||assists!==0||homeScore!=null||awayScore!=null||!!requestId);
  $effect(()=>{
    if(!expanded||!data?.open)return;
    const remaining=Date.parse(data.closes_at)-Date.now();
    expired=remaining<=0;
    if(remaining>0){
      const timer=setTimeout(()=>expired=true,Math.min(remaining,2147483647));
      return ()=>clearTimeout(timer);
    }
  });
  const dateLabel=(value:string)=>new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'short',timeStyle:'short'}).format(new Date(value));
  function resetRequest(){requestId=null;}
  function resetDraft(){
    minutes=undefined;goals=0;assists=0;homeScore=undefined;awayScore=undefined;resetRequest();
  }
  function changePlayer(select:HTMLSelectElement){
    const next=select.value;
    if(next===player)return;
    if(busy||!data?.own_player_ids.includes(next)||
      (dirty&&!confirm('Να διαγραφούν τα μη υποβληθέντα στατιστικά και να αλλάξει ο παίκτης;'))){
      select.value=player;
      return;
    }
    resetDraft();player=next;error='';notice='';
  }
  function apply(value:Matchday){
    if(!value.own_player_ids.includes(player)){resetDraft();player=value.own_player_ids[0]??'';}
    if(value.reports.some(r=>r.player_id===player&&r.status!=='rejected'))resetDraft();
    data=value;
    expired=Date.now()>=Date.parse(value.closes_at);
  }
  async function load(){
    if(busy||staff)return;const marker=++generation;busy=true;error='';notice='';
    try{const value=await controller.getMatchday(item);if(marker===generation)apply(value);}
    catch{if(marker===generation){data=null;error='Δεν υπάρχει διαθέσιμη αναφορά αγώνα για αυτόν τον λογαριασμό. Απαιτείται επιβεβαιωμένη παρουσία και ώρα λήξης.';}}
    finally{if(marker===generation)busy=false;}
  }
  async function toggle(){
    expanded=!expanded;if(expanded){if(staff)await loadStaff();else if(!data)await load();}
  }
  async function send(command:MatchdayCommand){
    if(busy||!data?.open||Date.now()>=Date.parse(data.closes_at))return;
    const marker=++generation;busy=true;error='';notice='';
    try{
      const value=await controller.getMatchday(item,command);if(marker!==generation)return;
      apply(value);notice=command.action==='vote'?'Η ψήφος αποθηκεύτηκε.':'Η αναφορά υποβλήθηκε προς έγκριση.';
      if(command.action==='submit')resetDraft();
    }catch{if(marker===generation)error='Η αλλαγή δεν επιβεβαιώθηκε. Ελέγξτε την προθεσμία και ανανεώστε πριν προσπαθήσετε ξανά.';}
    finally{if(marker===generation)busy=false;}
  }
  function submit(){
    if(busy||submitted||expired||!data?.open||!data.own_player_ids.includes(player)||!validMatchdayStats(minutes,goals,assists,data.duration_minutes)||!validMatchdayScore(homeScore,awayScore))return;
    requestId??=crypto.randomUUID();
    void send({action:'submit',player_id:player,request_id:requestId,minutes_played:minutes??null,goals:goals??null,assists:assists??null,home_score:homeScore??null,away_score:awayScore??null});
  }
  async function loadStaff(){
    if(!staff||busy)return;const marker=++generation;busy=true;error='';notice='';
    try{
      const value=await controller.getStaffMatchday(item);if(marker!==generation)return;
      staffData=value;
      window=value.finished_at&&value.closes_at?{match_id:value.match_id,finished_at:value.finished_at,closes_at:value.closes_at}:null;
    }catch{if(marker===generation){staffData=null;window=null;confirmed=false;error='Απαιτείται επιβεβαιωμένος ολοκληρωμένος αγώνας και παρουσία.';}}
    finally{if(marker===generation)busy=false;}
  }
  async function review(reportId:string,action:MatchdayReview['action']){
    if(!staff||busy||!staffData?.reports.some(r=>r.id===reportId&&r.status==='pending'))return;
    const reason=action==='reject'?(reasons[reportId]??'').trim():'';
    if(action==='reject'&&!reason)return;
    const marker=++generation;busy=true;error='';notice='';
    try{const value=await controller.getStaffMatchday(item,{report_id:reportId,action,reason});if(marker===generation){staffData=value;notice=action==='approve'?'Η αναφορά εγκρίθηκε.':'Η αναφορά απορρίφθηκε.';}}
    catch{if(marker===generation)error='Η έγκριση δεν επιβεβαιώθηκε. Ελέγξτε την ανάθεση, την παρουσία και τυχόν υπάρχοντα στατιστικά.';}
    finally{if(marker===generation)busy=false;}
  }
  async function openWindow(){
    if(!staff||!staffData||window||busy||!confirmed||!finished)return;
    const date=new Date(finished);if(!Number.isFinite(date.valueOf())||date.valueOf()>Date.now()){error='Ελέγξτε την πραγματική ώρα λήξης.';return;}
    const marker=++generation;busy=true;error='';notice='';confirmed=false;
    try{
      const value=await controller.openMatchday(item,date.toISOString());
      if(marker===generation){window=value;notice='Η ώρα λήξης καταχωρίστηκε.';}
    }
    catch{if(marker===generation)error='Η ώρα λήξης δεν επιβεβαιώθηκε. Απαιτείται ολοκληρωμένος αγώνας, καταγεγραμμένη παρουσία και έγκυρη ώρα.';}
    finally{if(marker===generation)busy=false;}
  }
</script>
<section class="matchday" data-testid="mobile-matchday">
  <button type="button" class="toggle" aria-expanded={expanded} onclick={()=>void toggle()}>
    Μετά τον αγώνα · Στατιστικά & MVP <span aria-hidden="true">{expanded?'−':'+'}</span>
  </button>
  {#if expanded}
    {@const score=staff?staffData?.approved_score:data?.approved_score}
    {@const deadline=staff?window?.closes_at:data?.closes_at}
    <div class="toolbar">
      {#if deadline}
        <p><small>{staff?'Λήξη υποβολών':data?.open?'Υποβολές έως':'Η προθεσμία έληξε'} · Κύπρος</small>
          <strong>{dateLabel(deadline)}</strong></p>
      {/if}
      <button type="button" class="refresh" disabled={busy} onclick={()=>void (staff?loadStaff():load())}>Ανανέωση</button>
    </div>
    {#if busy}<p role="status">Επεξεργασία…</p>{/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if score}<p class="final"><strong>Εγκεκριμένο τελικό σκορ</strong> {score.home_score} – {score.away_score}<small>Γηπεδούχος – Φιλοξενούμενος</small></p>{/if}
    {#if staff}
      {#if staffData}
        {#if !window}
          <h4>Ενεργοποίηση 48 ωρών</h4>
          <label>Πραγματική ώρα λήξης (ώρα συσκευής)<input type="datetime-local" bind:value={finished} oninput={()=>confirmed=false} disabled={busy}/></label>
        <label class="confirm"><input type="checkbox" bind:checked={confirmed} disabled={busy}/> Επιβεβαιώνω την πραγματική ώρα λήξης και την καταγεγραμμένη παρουσία.</label>
        <button type="button" disabled={busy||!confirmed||!finished} onclick={()=>void openWindow()}>Ενεργοποίηση</button>
        {/if}
        <h4>Αναφορές παικτών και γονέων</h4>
        <div class="options" role="group" aria-label="Φίλτρα αναφορών">
          <button type="button" aria-pressed={!pendingOnly} onclick={()=>pendingOnly=false}>Όλες · {staffData.reports.length}</button>
          <button type="button" aria-pressed={pendingOnly} onclick={()=>pendingOnly=true}>Σε εκκρεμότητα · {pending.length}</button>
        </div>
        {#each pendingOnly?pending:staffData.reports as report (report.id)}
          <div class="report">
            <div class="heading"><strong>{report.name}</strong><span>{labels[report.status]}</span></div>
            <p>{report.minutes_played}′ · {report.goals} γκολ · {report.assists} ασίστ</p>
            {#if report.home_score!=null}<small>Πρόταση · {report.home_score} – {report.away_score} (γηπεδούχος – φιλοξενούμενος)</small>{/if}
            {#if report.status==='pending'}
              <label>Αιτιολογία απόρριψης<input value={reasons[report.id]??''} maxlength="500" disabled={busy} oninput={event=>reasons={...reasons,[report.id]:event.currentTarget.value}}/></label>
              <div class="options">
                <button type="button" class="approve" disabled={busy} onclick={()=>void review(report.id,'approve')}>Έγκριση</button>
                <button type="button" disabled={busy||!(reasons[report.id]??'').trim()} onclick={()=>void review(report.id,'reject')}>Απόρριψη</button>
              </div>
            {:else if report.review_reason}<p>{report.review_reason}</p>{/if}
          </div>
        {:else}<p role="status">{pendingOnly?'Δεν εκκρεμεί καμία αναφορά.':'Δεν υπάρχουν αναφορές.'}</p>{/each}
        <small>Τα εγκεκριμένα στοιχεία μεταφέρονται στην αναφορά αποστολής πριν την τελική έγκριση της ομάδας.</small>
      {/if}
    {:else if data}
      {#if data.open&&!expired}
        <div class="options" role="group" aria-label="Μετά τον αγώνα">
          <button type="button" aria-pressed={view==='stats'} onclick={()=>view='stats'}>Στατιστικά</button>
          <button type="button" aria-pressed={view==='vote'} onclick={()=>view='vote'}>Ψήφος MVP</button>
        </div>
        {#if view==='stats'}
          <form onsubmit={event=>{event.preventDefault();submit();}}>
            <label>Παίκτης<select value={player} onchange={event=>changePlayer(event.currentTarget)} disabled={busy}>
              {#each data.candidates.filter(p=>data?.own_player_ids.includes(p.id)) as p (p.id)}<option value={p.id}>{p.name}</option>{/each}
            </select></label>
            {#if submitted}
              <p role="status">{labels[submitted.status]} · Δες την αναφορά παρακάτω.</p>
            {:else}
              <div class="stats">
                <label>Λεπτά<input type="number" inputmode="numeric" min="0" max={data.duration_minutes} step="1" required bind:value={minutes} oninput={resetRequest} disabled={busy}/></label>
                <label>Γκολ<input type="number" inputmode="numeric" min="0" max="50" step="1" required bind:value={goals} oninput={resetRequest} disabled={busy}/></label>
                <label>Ασίστ<input type="number" inputmode="numeric" min="0" max="50" step="1" required bind:value={assists} oninput={resetRequest} disabled={busy}/></label>
              </div>
              <fieldset class="score-fields"><legend>Τελικό σκορ αγώνα (προαιρετικό)</legend>
                <label>Γηπεδούχος<input type="number" inputmode="numeric" min="0" max="99" step="1" bind:value={homeScore} oninput={resetRequest} disabled={busy}/></label>
                <label>Φιλοξενούμενος<input type="number" inputmode="numeric" min="0" max="99" step="1" bind:value={awayScore} oninput={resetRequest} disabled={busy}/></label>
              </fieldset>
              <small>Έως {data.duration_minutes} λεπτά. Για μηδενική συμμετοχή συμπλήρωσε μηδέν στα γκολ και τις ασίστ.</small>
              {#if !validMatchdayScore(homeScore,awayScore)}<small>Συμπλήρωσε και τα δύο σκορ ή άφησέ τα κενά.</small>{/if}
              <button type="submit" disabled={busy||!player||!validMatchdayScore(homeScore,awayScore)||!validMatchdayStats(minutes,goals,assists,data.duration_minutes)}>Υποβολή για έγκριση</button>
            {/if}
          </form>
        {:else}
          <h4>Παίκτης του αγώνα</h4>
          <small>Επίλεξε όνομα για άμεση καταχώριση. Μία ψήφος ανά λογαριασμό με δυνατότητα αλλαγής έως τη λήξη.</small>
          <div class="candidates">
            {#each data.candidates as p (p.id)}
              <button type="button" aria-pressed={data.my_vote_player_id===p.id} disabled={busy} onclick={()=>void send({action:'vote',player_id:p.id,request_id:null,minutes_played:null,goals:null,assists:null})}>{data.my_vote_player_id===p.id?'✓ ':''}{p.name}</button>
            {/each}
          </div>
        {/if}
      {:else if data.open}
        <p role="status">Η προθεσμία έφτασε. Πάτησε «Ανανέωση» για τα αποτελέσματα.</p>
      {:else}
        <h4>Παίκτης του αγώνα</h4>
        {#each data.winners as winner (winner.player_id)}<p>{data.candidates.find(p=>p.id===winner.player_id)?.name} · {winner.votes} ψήφοι</p>{:else}<p>Δεν καταγράφηκαν ψήφοι.</p>{/each}
      {/if}
      {#if data.reports.length&&(!data.open||expired||view==='stats')}
        <h4>Υποβληθείσες αναφορές · {data.reports.length}</h4>
        {#each data.reports as report (report.id)}
          <div class="report">
            <div class="heading"><strong>{data.candidates.find(p=>p.id===report.player_id)?.name}</strong><span>{labels[report.status]}</span></div>
            <p>{report.minutes_played}′ · {report.goals} γκολ · {report.assists} ασίστ</p>
            {#if report.home_score!=null}<small>Προτεινόμενο σκορ · {report.home_score} – {report.away_score}</small>{/if}
          </div>
        {/each}
      {/if}
    {/if}
  {/if}
</section>
<style>
  .matchday,.report,form,label{display:grid;grid-template-columns:minmax(0,1fr);gap:10px;overflow-wrap:anywhere}
  .matchday{container-type:inline-size;background:#090909;border:1px solid var(--lf-line);border-top:2px solid var(--lf-accent);padding:10px;font-size:14px}
  .matchday :is(h4,p,fieldset){margin:0}
  .matchday :is(input,select,button){min-width:0;min-height:44px;border:1px solid #444;border-radius:4px;padding:8px;background:var(--lf-surface);color:#fff;font:inherit;box-sizing:border-box}
  .matchday :is(input,select){width:100%;font-size:16px}
  .matchday input[type=checkbox]{width:20px;flex-shrink:0;accent-color:var(--lf-accent)}
  .matchday :is(button,input,select):focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  .matchday button{cursor:pointer;overflow-wrap:anywhere;font-weight:700}
  .matchday button:disabled{opacity:.55;cursor:default}
  .matchday .toggle,.toolbar,.heading,.confirm{display:flex;align-items:center;justify-content:space-between;gap:8px}
  .heading,.toolbar{flex-wrap:wrap}
  .matchday .toggle{border:0;padding:0 2px;background:transparent;text-align:left;font-size:17px;line-height:1.2}
  .toggle span{font-size:23px}
  .matchday .refresh,.heading span,.toggle span,[role=status],.final{color:var(--lf-accent)}
  .matchday h4,.heading strong{font-size:16px}
  .matchday small,label,.heading span{font-size:13px;color:var(--lf-muted);line-height:1.4}
  .toolbar strong,.final small{display:block}
  .matchday .approve{border-color:var(--lf-accent);color:var(--lf-accent)}
  .options,.stats,.score-fields,.candidates{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:7px}
  .stats{grid-template-columns:repeat(3,minmax(0,1fr))}
  .score-fields{min-width:0;border:0;padding:0;align-items:end}
  .score-fields legend{font-weight:bold;padding:6px 0}
  .matchday button[aria-pressed=true],.matchday button[type=submit]{background:var(--lf-accent);border-color:var(--lf-accent);color:#111}
  .report,.final{background:#171717;padding:12px;border-left:2px solid #71562a}
  .report input{background:#090909}
  .matchday [role=alert]{color:#ffb6ad}
  @container (max-width:245px){.score-fields,.candidates{grid-template-columns:minmax(0,1fr)}}
  @container (min-width:500px){
    .candidates{grid-template-columns:repeat(3,minmax(0,1fr))}
    .report{grid-template-columns:1fr 1fr;align-items:end}
    .report :is(.heading,small,p){grid-column:1/-1}
  }
</style>
