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
  const dateLabel=(value:string)=>new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'short',timeStyle:'short'}).format(new Date(value));
  function resetRequest(){requestId=null;}
  function apply(value:Matchday){
    data=value;if(!value.own_player_ids.includes(player))player=value.own_player_ids[0]??'';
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
      if(command.action==='submit'){minutes=undefined;goals=0;assists=0;homeScore=undefined;awayScore=undefined;requestId=null;}
    }catch{if(marker===generation)error='Η αλλαγή δεν επιβεβαιώθηκε. Ελέγξτε την προθεσμία και ανανεώστε πριν προσπαθήσετε ξανά.';}
    finally{if(marker===generation)busy=false;}
  }
  function submit(){
    if(!data||!data.own_player_ids.includes(player)||!validMatchdayStats(minutes,goals,assists,data.duration_minutes)||!validMatchdayScore(homeScore,awayScore))return;
    requestId??=crypto.randomUUID();
    void send({action:'submit',player_id:player,request_id:requestId,minutes_played:minutes??null,goals:goals??null,assists:assists??null,home_score:homeScore??null,away_score:awayScore??null});
  }
  async function loadStaff(){
    if(!staff||busy)return;const marker=++generation;busy=true;error='';
    try{
      const value=await controller.getStaffMatchday(item);if(marker!==generation)return;
      staffData=value;if(value.finished_at&&value.closes_at)window={match_id:value.match_id,finished_at:value.finished_at,closes_at:value.closes_at};
    }catch{if(marker===generation){staffData=null;error='Απαιτείται επιβεβαιωμένος ολοκληρωμένος αγώνας και παρουσία.';}}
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
    if(!staff||busy||!confirmed||!finished)return;
    const date=new Date(finished);if(!Number.isFinite(date.valueOf())||date.valueOf()>Date.now()){error='Ελέγξτε την πραγματική ώρα λήξης.';return;}
    busy=true;error='';notice='';confirmed=false;
    try{window=await controller.openMatchday(item,date.toISOString());notice='Η ώρα λήξης καταχωρίστηκε.';}
    catch{error='Η ώρα λήξης δεν επιβεβαιώθηκε. Απαιτείται ολοκληρωμένος αγώνας, καταγεγραμμένη παρουσία και έγκυρη ώρα.';}
    finally{busy=false;}
  }
</script>
<section class="matchday" data-testid="mobile-matchday">
  <button type="button" class="toggle" aria-expanded={expanded} onclick={()=>void toggle()}>Μετά τον αγώνα · Στατιστικά & MVP {expanded?'−':'+'}</button>
  {#if expanded}
    {@const score=staff?staffData?.approved_score:data?.approved_score}
    {#if score}<p><strong>Εγκεκριμένο τελικό σκορ:</strong> {score.home_score} – {score.away_score} (γηπεδούχος – φιλοξενούμενος)</p>{/if}
    {#if staff}
      <h4>Ενεργοποίηση 48 ωρών</h4>
      <button type="button" disabled={busy} onclick={()=>void loadStaff()}>Ανανέωση αναφορών</button>
      {#if window}<p>Λήξη υποβολών: {dateLabel(window.closes_at)}</p>
      {:else}
        <label>Πραγματική ώρα λήξης (ώρα συσκευής)<input type="datetime-local" bind:value={finished} oninput={()=>confirmed=false} disabled={busy}/></label>
        <label class="confirm"><input type="checkbox" bind:checked={confirmed} disabled={busy}/> Επιβεβαιώνω την πραγματική ώρα λήξης και την καταγεγραμμένη παρουσία.</label>
        <button type="button" disabled={busy||!confirmed||!finished} onclick={()=>void openWindow()}>Ενεργοποίηση</button>
      {/if}
      {#if staffData}
        <h4>Αναφορές παικτών και γονέων</h4>
        {#each staffData.reports as report (report.id)}
          <div class="report">
            <strong>{report.name} · {labels[report.status]}</strong>
            <p>{report.minutes_played}′ · {report.goals} γκολ · {report.assists} ασίστ</p>
            {#if report.home_score!=null}<p>Προτεινόμενο σκορ: {report.home_score} – {report.away_score} (γηπεδούχος – φιλοξενούμενος)</p>{/if}
            {#if report.status==='pending'}
              <button type="button" disabled={busy} onclick={()=>void review(report.id,'approve')}>Έγκριση</button>
              <label>Αιτιολογία απόρριψης<input value={reasons[report.id]??''} maxlength="500" disabled={busy} oninput={event=>reasons={...reasons,[report.id]:event.currentTarget.value}}/></label>
              <button type="button" disabled={busy||!(reasons[report.id]??'').trim()} onclick={()=>void review(report.id,'reject')}>Απόρριψη</button>
            {:else if report.review_reason}<p>{report.review_reason}</p>{/if}
          </div>
        {:else}<p>Δεν υπάρχουν αναφορές.</p>{/each}
        <small>Τα εγκεκριμένα στοιχεία μεταφέρονται στην αναφορά αποστολής πριν την τελική έγκριση της ομάδας.</small>
      {/if}
    {:else}
      <button type="button" disabled={busy} onclick={()=>void load()}>Ανανέωση</button>
      {#if data}
        <p>{data.open?'Υποβολές έως':'Η προθεσμία έληξε'} {dateLabel(data.closes_at)}</p>
        {#if data.open}
          <form onsubmit={event=>{event.preventDefault();submit();}}>
            <h4>Τα στατιστικά μου / του παιδιού μου</h4>
            <label>Παίκτης<select bind:value={player} onchange={resetRequest} disabled={busy}>
              {#each data.candidates.filter(p=>data?.own_player_ids.includes(p.id)) as p (p.id)}<option value={p.id}>{p.name}</option>{/each}
            </select></label>
            <div class="stats">
              <label>Λεπτά<input type="number" min="0" max={data.duration_minutes} step="1" required bind:value={minutes} oninput={resetRequest} disabled={busy}/></label>
              <label>Γκολ<input type="number" min="0" max="50" step="1" required bind:value={goals} oninput={resetRequest} disabled={busy}/></label>
              <label>Ασίστ<input type="number" min="0" max="50" step="1" required bind:value={assists} oninput={resetRequest} disabled={busy}/></label>
            </div>
            <fieldset class="score-fields"><legend>Τελικό σκορ αγώνα (προαιρετικό)</legend>
              <label>Γηπεδούχος<input type="number" min="0" max="99" step="1" bind:value={homeScore} oninput={resetRequest} disabled={busy}/></label>
              <label>Φιλοξενούμενος<input type="number" min="0" max="99" step="1" bind:value={awayScore} oninput={resetRequest} disabled={busy}/></label>
            </fieldset>
            <button type="submit" disabled={busy||!player||!validMatchdayScore(homeScore,awayScore)||!validMatchdayStats(minutes,goals,assists,data.duration_minutes)||data.reports.some(r=>r.player_id===player&&(r.status==='pending'||r.status==='approved'))}>Υποβολή για έγκριση</button>
          </form>
          <h4>Παίκτης του αγώνα</h4>
          <p>Μία ψήφος ανά λογαριασμό. Μπορείς να την αλλάξεις έως τη λήξη.</p>
          <div class="candidates">
            {#each data.candidates as p (p.id)}
              <button type="button" aria-pressed={data.my_vote_player_id===p.id} disabled={busy} onclick={()=>void send({action:'vote',player_id:p.id,request_id:null,minutes_played:null,goals:null,assists:null})}>{p.name}</button>
            {/each}
          </div>
        {:else}
          <h4>Παίκτης του αγώνα</h4>
          {#each data.winners as winner (winner.player_id)}<p>{data.candidates.find(p=>p.id===winner.player_id)?.name} · {winner.votes} ψήφοι</p>{:else}<p>Δεν καταγράφηκαν ψήφοι.</p>{/each}
        {/if}
        {#each data.reports as report (report.id)}
          <div class="report">{data.candidates.find(p=>p.id===report.player_id)?.name} · {report.minutes_played}′ · {report.goals} γκολ · {report.assists} ασίστ {#if report.home_score!=null}· Σκορ: {report.home_score} – {report.away_score}{/if} <strong>{labels[report.status]}</strong></div>
        {/each}
      {/if}
    {/if}
    {#if busy}<p role="status">Επεξεργασία…</p>{/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
  {/if}
</section>
<style>
  .matchday{display:grid;gap:10px;border:1px solid #6c5735;border-radius:10px;padding:12px}
  .matchday h4,.matchday p{margin:0}.matchday form,.matchday label{display:grid;gap:8px}.stats{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:8px}
  .matchday :is(input,select,button){min-width:0;min-height:44px;border:1px solid #746344;border-radius:6px;padding:8px;background:var(--lf-surface);color:#fff}
  .matchday button[aria-pressed=true],.matchday button[type=submit]{background:var(--lf-accent);color:#111;font-weight:700}
  .score-fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;min-width:0}
  .matchday button:disabled{opacity:.5}.candidates{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}.confirm{display:flex!important;align-items:center}
  .report{padding:8px;border-top:1px solid #444;font-size:13px}.report strong{display:block;color:var(--lf-accent)}.matchday [role=alert]{color:#ffb6ad}
</style>
