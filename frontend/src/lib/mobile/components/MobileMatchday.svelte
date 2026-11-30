<script lang="ts">
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendarItem} from '../calendar.ts';
  import {validMatchdayStats,type Matchday,type MatchdayCommand,type MatchdayWindow} from '../matchday.ts';
  let {controller,item,role}:{controller:MobileAuthController;item:MobileCalendarItem;role:'parent'|'player'|'coach'|'management'}=$props();
  let expanded=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let data=$state<Matchday|null>(null),window=$state<MatchdayWindow|null>(null);
  let player=$state(''),minutes=$state<number|undefined>(undefined),goals=$state<number|undefined>(0),assists=$state<number|undefined>(0);
  let requestId=$state<string|null>(null),finished=$state(''),confirmed=$state(false);
  let generation=0;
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
    expanded=!expanded;if(expanded&&!staff&&!data)await load();
  }
  async function send(command:MatchdayCommand){
    if(busy||!data?.open||Date.now()>=Date.parse(data.closes_at))return;
    const marker=++generation;busy=true;error='';notice='';
    try{
      const value=await controller.getMatchday(item,command);if(marker!==generation)return;
      apply(value);notice=command.action==='vote'?'Η ψήφος αποθηκεύτηκε.':'Η αναφορά υποβλήθηκε προς έγκριση.';
      if(command.action==='submit'){minutes=undefined;goals=0;assists=0;requestId=null;}
    }catch{if(marker===generation)error='Η αλλαγή δεν επιβεβαιώθηκε. Ελέγξτε την προθεσμία και ανανεώστε πριν προσπαθήσετε ξανά.';}
    finally{if(marker===generation)busy=false;}
  }
  function submit(){
    if(!data||!data.own_player_ids.includes(player)||!validMatchdayStats(minutes,goals,assists,data.duration_minutes))return;
    requestId??=crypto.randomUUID();
    void send({action:'submit',player_id:player,request_id:requestId,minutes_played:minutes??null,goals:goals??null,assists:assists??null});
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
    {#if staff}
      <h4>Ενεργοποίηση 48 ωρών</h4>
      {#if window}<p>Λήξη υποβολών: {dateLabel(window.closes_at)}</p>
      {:else}
        <label>Πραγματική ώρα λήξης (ώρα συσκευής)<input type="datetime-local" bind:value={finished} oninput={()=>confirmed=false} disabled={busy}/></label>
        <label class="confirm"><input type="checkbox" bind:checked={confirmed} disabled={busy}/> Επιβεβαιώνω την πραγματική ώρα λήξης και την καταγεγραμμένη παρουσία.</label>
        <button type="button" disabled={busy||!confirmed||!finished} onclick={()=>void openWindow()}>Ενεργοποίηση</button>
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
            <button type="submit" disabled={busy||!player||!validMatchdayStats(minutes,goals,assists,data.duration_minutes)||data.reports.some(r=>r.player_id===player&&r.status==='pending')}>Υποβολή για έγκριση</button>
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
          <div class="report">{data.candidates.find(p=>p.id===report.player_id)?.name} · {report.minutes_played}′ · {report.goals} γκολ · {report.assists} ασίστ <strong>{labels[report.status]}</strong></div>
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
  .matchday :is(input,select,button){min-width:0;min-height:44px;border:1px solid #746344;border-radius:6px;padding:8px;background:#171717;color:#fff}
  .matchday button[aria-pressed=true],.matchday button[type=submit]{background:#e8bc54;color:#111;font-weight:700}
  .matchday button:disabled{opacity:.5}.candidates{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}.confirm{display:flex!important;align-items:center}
  .report{padding:8px;border-top:1px solid #444;font-size:13px}.report strong{display:block;color:#e8bc54}.matchday [role=alert]{color:#ffb6ad}
</style>
