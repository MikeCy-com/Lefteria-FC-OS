<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import {onMount} from 'svelte';
  import {normalizeSearch} from '../../public/navigation.ts';
  import MobileIcon from './MobileIcon.svelte';
  import MobileRotationClock from './MobileRotationClock.svelte';
  import MatchAnalysisStudio from '../../football/MatchAnalysisStudio.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendarItem} from '../calendar.ts';
  import {planGrassrootsRotation,rotationClock} from '../match-timing.ts';
  import {recommendGrassrootsStarters,repeatedGrassrootsReserve,statisticFromInputs,
    type Assignment,type MatchAction,type MatchCommand,type MatchWorkspace,type SquadPlayer,type MatchStatistic} from '../match-workspace.ts';
  let {controller,item,role}:{controller:MobileAuthController;item:MobileCalendarItem;role:'coach'|'management'}=$props();
  type StatInput={minutes:string;goals:string;assists:string};
  let workspace=$state<MatchWorkspace|null>(null),squad=$state<SquadPlayer[]>([]);
  let statDraft=$state<Record<string,StatInput>>({});
  let attendanceDraft=$state<string[]>([]),clockStarted=$state(false),automaticLineup=$state(true);
  let rotationNote=$state(''),reviewReason=$state(''),search=$state(''),startingCount=$state(0);
  let busy=$state(true),error=$state(''),notice=$state(''),reviewConfirmed=$state(false);
  let clockWriting=$state(false),onlySelected=$state(false);
  let searchBox=$state<HTMLInputElement>();
  let alive=false,request=0;
  let analysisOpen=$state(false);
  $effect(()=>{void item.id;void item.organization_id;void role;analysisOpen=false;});
  const grassroots=$derived(workspace?.mode==='grassroots');
  const canEdit=$derived(role==='coach'&&workspace&&!workspace.completed&&['draft','selected'].includes(workspace.state)&&workspace.timing.attendance_ids===null);
  const canStats=$derived(role==='coach'&&workspace?.completed&&!workspace.roster_stale&&['selected','rejected'].includes(workspace.state));
  const canReview=$derived(role==='management'&&workspace?.completed&&!workspace.roster_stale&&workspace.state==='submitted');
  const configuredFormat=$derived(workspace?.timing.players_on_field??null);
  const targetStarters=$derived(configuredFormat===null?startingCount:Math.min(configuredFormat,squad.length));
  const gameDay=$derived(item.date===new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date()));
  const canAttendance=$derived(!clockStarted&&role==='coach'&&grassroots&&gameDay&&workspace?.state==='selected'&&!workspace.completed&&
    !workspace.roster_stale&&workspace.timing.duration_minutes!==null&&configuredFormat!==null&&
    JSON.stringify(squad)===JSON.stringify(workspace.squad));
  const attendancePending=$derived(canAttendance&&workspace?.timing.attendance_ids!==null&&
    JSON.stringify(attendanceDraft)!==JSON.stringify(workspace?.timing.attendance_ids));
  const plan=$derived.by(()=>{
    if(!workspace||!grassroots||workspace.roster_stale)return null;
    const {attendance_ids,duration_minutes,players_on_field}=workspace.timing;
    if(!attendance_ids||duration_minutes===null||players_on_field===null)return null;
    return planGrassrootsRotation(duration_minutes,players_on_field,attendance_ids);
  });
  const starters=$derived(squad.filter(p=>p.assignment==='starter').length);
  const reserves=$derived(squad.length-starters);
  const repeatReserve=$derived(grassroots&&workspace&&repeatedGrassrootsReserve(workspace.roster,squad));
  const term=$derived(normalizeSearch(search));
  const selectedIds=$derived(new Set(squad.map(row=>row.player_id)));
  const visible=$derived((workspace?.roster??[]).filter(p=>
    (!onlySelected||selectedIds.has(p.player_id))&&(!term||normalizeSearch(p.name).includes(term)||
      (p.number>0&&String(p.number)===term.replace(/^#/,'')))));
  function resetSearch(){
    search='';onlySelected=false;
    searchBox?.focus();
  }
  const states:Record<string,string>={draft:'Πρόχειρο',selected:'Επιβεβαιωμένη αποστολή',submitted:'Προς έλεγχο',approved:'Εγκρίθηκε',rejected:'Επιστροφή για διόρθωση'};

  function clear(){
    analysisOpen=false;workspace=null;squad=[];statDraft={};rotationNote='';reviewReason='';reviewConfirmed=false;startingCount=0;search='';attendanceDraft=[];onlySelected=false;clockStarted=false;
  }
  function apply(value:MatchWorkspace){
    workspace=value;squad=value.squad.map(row=>({...row}));rotationNote=value.rotation_note;
    // A saved squad may contain an intentional coach override.
    automaticLineup=value.mode==='grassroots'&&value.timing.players_on_field!==null&&squad.length===0;
    startingCount=value.squad.filter(row=>row.assignment==='starter').length;
    attendanceDraft=[...(value.timing.attendance_ids??[])];
    reviewReason='';reviewConfirmed=false;
    statDraft=Object.fromEntries(value.squad.map(row=>{
      const s=value.statistics.find(stat=>stat.player_id===row.player_id);
      return [row.player_id,{minutes:s?String(s.minutes_played):'',goals:s?String(s.goals):'',assists:s?String(s.assists):''}];
    }));
  }
  async function load(){
    if(!alive||clockWriting||busy&&workspace)return;
    const marker=++request;clear();busy=true;error='';notice='';
    try{
      const data=await controller.getMatchWorkspace(item);
      if(!alive||marker!==request)return;
      apply(data);
    }catch{if(alive&&marker===request){clear();error='Δεν ήταν δυνατή η επαλήθευση της αποστολής. Ελέγξτε την ανάθεση και δοκιμάστε ξανά.';}}
    finally{if(alive&&marker===request)busy=false;}
  }
  onMount(()=>{
    alive=true;void load();
    return()=>{alive=false;request++;clear();};
  });
  function choose(playerId:string,value:string){
    if(!canEdit||busy||!workspace)return;
    const player=workspace.roster.find(p=>p.player_id===playerId);
    if(!player)return;
    if(value==='none'){squad=squad.filter(p=>p.player_id!==playerId);return;}
    if(value!=='starter'&&value!=='reserve')return;
    const prior=squad.find(p=>p.player_id===playerId);
    if(!prior&&squad.length>=60){error='Η αποστολή επιτρέπει έως 60 παίκτες.';return;}
    if(value==='starter'&&prior?.assignment!=='starter'&&starters>=(configuredFormat??11)){error='Η αρχική ομάδα δεν μπορεί να ξεπερνά τη μορφή αγώνα.';return;}
    const position=grassroots?null:prior?.position??(player.position?.trim().slice(0,40)||null);
    const row:SquadPlayer={player_id:playerId,assignment:value,position};
    squad=prior?squad.map(p=>p.player_id===playerId?row:p):[...squad,row];error='';notice='';
  }
  function selectParticipant(id:string,included:boolean){
    if(!canEdit||busy||!workspace||!configuredFormat)return;
    if(included&&squad.length>=60){error='Η αποστολή επιτρέπει έως 60 παίκτες.';return;}
    const participants=squad.filter(p=>p.player_id!==id);
    if(included)participants.push({player_id:id,assignment:'reserve',position:null});
    squad=participants.length?recommendGrassrootsStarters(workspace.roster,participants,Math.min(configuredFormat,participants.length)):[];
    error='';notice='';
  }
  function setAutomatic(enabled:boolean){
    automaticLineup=enabled;
    if(enabled&&squad.length)suggest();
  }
  function position(playerId:string,value:string){
    if(!canEdit||busy||grassroots)return;
    squad=squad.map(p=>p.player_id===playerId?{...p,position:value.trim()||null}:p);
  }
  function suggest(){
    if(!canEdit||busy||!workspace||!grassroots)return;
    try{
      squad=recommendGrassrootsStarters(workspace.roster,squad,targetStarters);
      error='';notice='Η πρόταση εναλλαγής είναι έτοιμη. Ελέγξτε και επιβεβαιώστε την αρχική ομάδα.';
    }catch{error='Επίλεξε πρώτα την αποστολή και τον αριθμό παικτών που ξεκινούν (1–11).';}
  }
  function toggleAttendance(id:string,checked:boolean){
    if(!canAttendance||busy||clockWriting||!workspace?.squad.some(p=>p.player_id===id))return;
    attendanceDraft=checked?[...new Set([...attendanceDraft,id])]:attendanceDraft.filter(value=>value!==id);
  }
  async function applyApprovedMemberStats(){
    if(!canStats||busy||!workspace)return;
    const marker=++request;busy=true;error='';notice='';
    try{
      const data=await controller.getStaffMatchday(item);
      if(!alive||marker!==request)return;
      const approved=data.reports.filter(r=>r.status==='approved'&&workspace?.squad.some(p=>p.player_id===r.player_id));
      if(!approved.length){notice='Δεν υπάρχουν εγκεκριμένες ατομικές αναφορές.';return;}
      statDraft={...statDraft,...Object.fromEntries(approved.map(r=>[r.player_id,{minutes:String(r.minutes_played),goals:String(r.goals),assists:String(r.assists)}]))};
      notice='Μεταφέρθηκαν οι εγκεκριμένες ατομικές αναφορές. Ελέγξτε τα υπόλοιπα στοιχεία.';
    }catch{if(alive&&marker===request)error='Δεν επαληθεύτηκαν οι εγκεκριμένες αναφορές.';}
    finally{if(alive&&marker===request)busy=false;}
  }
  function stat(playerId:string,field:keyof StatInput,value:string){
    if(!canStats||busy||!statDraft[playerId])return;
    statDraft={...statDraft,[playerId]:{...statDraft[playerId],[field]:value}};
  }
  function build(action:MatchAction):MatchCommand|null{
    if(!workspace)return null;
    const command:MatchCommand={action,expected_version:workspace.version,squad:null,statistics:null,rotation_note:null,review_reason:null};
    if(action==='confirm_attendance'){
      if(!canAttendance||!attendanceDraft.length){error='Επιβεβαίωσε τους παρόντες παίκτες την ημέρα του αγώνα.';return null;}
      command.attendance_ids=attendanceDraft;
    }else if(action==='save_squad'||action==='select_squad'){
      if(!canEdit)return null;
      if(action==='select_squad'&&(!starters||starters>11||(!grassroots&&(starters!==11||
        squad.some(p=>p.assignment==='starter'&&!p.position))))){
        error=grassroots?'Επίλεξε τουλάχιστον έναν παίκτη στην αρχική ομάδα.':'Η Πρώτη Ομάδα απαιτεί 11 αρχικούς παίκτες και θέση για καθέναν.';return null;
      }
      if(action==='select_squad'&&grassroots&&configuredFormat!==null&&starters!==targetStarters){
        error='Η αρχική ομάδα πρέπει να αντιστοιχεί στη μορφή του τμήματος και το μέγεθος αποστολής.';return null;
      }
      if(action==='select_squad'&&repeatReserve&&!rotationNote.trim()){
        error='Καταχώρισε αιτιολογία για την επανάληψη της εναλλαγής ή άλλαξε την αρχική ομάδα.';return null;
      }
      command.squad=squad.map(p=>({...p,position:grassroots?null:p.position}));
      command.rotation_note=grassroots?rotationNote.trim():null;
    }else if(action==='submit_statistics'){
      if(!canStats)return null;
      const rows:MatchStatistic[]=[];
      for(const player of workspace.squad){
        const draft=statDraft[player.player_id];
        const row=draft&&statisticFromInputs(player.player_id,draft.minutes,draft.goals,draft.assists);
        if(row&&workspace.timing.attendance_ids&&(row.minutes_played>(workspace.timing.duration_minutes??180)||
          (row.minutes_played>0&&!workspace.timing.attendance_ids.includes(player.player_id)))){
          error='Τα λεπτά πρέπει να συμφωνούν με την επιβεβαιωμένη παρουσία και διάρκεια αγώνα.';return null;
        }
        if(!row){error='Συμπλήρωσε ρητά λεπτά, γκολ και ασίστ για κάθε παίκτη της αποστολής.';return null;}
        rows.push(row);
      }
      command.statistics=rows;
    }else{
      if(!canReview||!reviewConfirmed)return null;
      if(action==='reject'&&!reviewReason.trim()){error='Απαιτείται αιτιολογία διόρθωσης.';return null;}
      command.review_reason=reviewReason.trim()||null;
    }
    return command;
  }
  async function save(action:MatchAction){
    if(busy||clockWriting||!alive)return;
    const command=build(action);if(!command)return;
    const marker=++request;busy=true;error='';notice='';
    try{
      const data=await controller.getMatchWorkspace(item,command);
      if(!alive||marker!==request)return;
      apply(data);notice='Η ενέργεια αποθηκεύτηκε και επιβεβαιώθηκε από τον διακομιστή.';
    }catch{
      if(alive&&marker===request){
        clear();error='Η ενέργεια δεν επιβεβαιώθηκε. Ανανέωσε για να ελέγξεις την πραγματική αποθηκευμένη κατάσταση.';
      }
    }finally{if(alive&&marker===request)busy=false;}
  }
  function name(id:string){return workspace?.roster.find(p=>p.player_id===id)?.name??'Μη διαθέσιμος παίκτης';}
  function assignmentLabel(a:Assignment|null){return a==='starter'?(grassroots?'Αρχική ομάδα':'Βασικός'):
    a==='reserve'?(grassroots?'Επόμενη εναλλαγή':'Αναπληρωματικός'):'—';}
</script>
<section class="workspace" aria-label="Αποστολή και στατιστικά αγώνα" data-testid="mobile-match-workspace">
  <header><div><h4>{grassroots?'Αποστολή & εναλλαγή παικτών':'Αποστολή & στατιστικά αγώνα'}</h4>
    {#if workspace}<p>{states[workspace.state]} · Έκδοση {workspace.version}</p>{/if}</div>
    <button type="button" disabled={busy||clockWriting} onclick={()=>void load()}><MobileIcon name="refresh" size={16}/> Ανανέωση</button></header>
  {#if busy&&!workspace}<p role="status">Φόρτωση επαληθευμένης αποστολής…</p>{/if}
  {#if error}<p class="error" role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if workspace}
    {#if !workspace.roster_stale&&(role==='coach'||role==='management')}
      <button type="button" aria-expanded={analysisOpen} data-testid="mobile-match-analysis-open" onclick={()=>analysisOpen=!analysisOpen}>Ανάλυση βίντεο · Match Analysis</button>
      {#if analysisOpen}{#key item.organization_id+':'+item.id+':'+role}<MatchAnalysisStudio onClose={()=>analysisOpen=false}/>{/key}{/if}
    {/if}
    {#if workspace.timing.duration_minutes!==null&&configuredFormat!==null}
      <p class="hint">Ρυθμίσεις τμήματος: <strong>{configuredFormat} vs {configuredFormat}</strong> · {workspace.timing.duration_minutes} λεπτά
        · {workspace.timing.frozen?'Οριστικοποιημένες για τον αγώνα':'Αυτόματα από το τμήμα'}</p>
    {:else}
      <p role="status" class="hint">{workspace.timing.frozen?'Δεν υπάρχει ιστορική ρύθμιση διάρκειας για αυτόν τον αγώνα.':'Δεν έχουν οριστεί διάρκεια και μορφή στις ρυθμίσεις τμήματος.'}</p>
    {/if}
    {#if plan&&role==='coach'}
      {#key workspace.version}
        <MobileRotationClock {controller} {item} canStart={gameDay&&!workspace.completed}
          shortHanded={plan.short_handed} attendancePending={attendancePending||busy}
          onStarted={value=>clockStarted=value} onWriting={value=>clockWriting=value}/>
      {/key}
    {/if}
    {#if !grassroots}<p class="hint">Πρώτη Ομάδα · 11 βασικοί, αγωνιστικές θέσεις και αναπληρωματικοί.</p>{/if}
    {#if workspace.roster_stale}<p class="error" role="alert">Η προηγούμενη αποστολή περιέχει παίκτες εκτός του τρέχοντος καταλόγου. {canEdit?'Δημιούργησε νέα αποστολή από τους διαθέσιμους παίκτες.':'Απαιτείται ελεγχόμενη διόρθωση από τον σύλλογο.'}</p>{/if}
    {#if canEdit}
      <div class="totals"><span>Αποστολή <strong>{squad.length}</strong></span><span>{grassroots?'Αρχική ομάδα':'Βασικοί'} <strong>{starters}</strong></span><span>{grassroots?'Εναλλαγή':'Αναπληρωματικοί'} <strong>{reserves}</strong></span></div>
      {#if grassroots}
        <div class="rotation">
          <div class="selection-help"><strong>Αρχική ομάδα</strong>
            <ContextHint label="Πώς επιλέγεται η αρχική ομάδα" context={item.organization_id+':'+item.id+':'+role+':'+targetStarters}>
              <span>Στην Ακαδημία δεν υπάρχουν μόνιμες θέσεις. Προηγούνται τα παιδιά που ξεκίνησαν στην εναλλαγή στους προηγούμενους αγώνες. Όπου υπάρχουν παρουσίες, μετρούν οι παρόντες και η τότε αρχική ομάδα.</span>
              {#if configuredFormat!==null}<br/>Με την τωρινή επιλογή ξεκινούν {targetStarters} παίκτες.{/if}
            </ContextHint>
          </div>
          {#if configuredFormat===null}
            <label>Παιδιά στην αρχική ομάδα (χωρίς ρυθμίσεις τμήματος)
              <input type="number" min="1" max="11" step="1" value={startingCount||''} disabled={busy}
                oninput={e=>startingCount=Number(e.currentTarget.value)}/></label>
          {/if}
            {#if configuredFormat!==null}
            <label class="confirm"><input type="checkbox" checked={automaticLineup} disabled={busy}
              onchange={e=>setAutomatic(e.currentTarget.checked)}/> Αυτόματη επιλογή αρχικής ομάδας</label>
          {/if}
          {#if configuredFormat!==null&&automaticLineup}
            <p class="hint">Επίλεξε τα παιδιά της αποστολής. Η αρχική ομάδα και η σειρά εναλλαγής υπολογίζονται σε κάθε επιλογή.</p>
          {:else}
            <button type="button" disabled={busy||!squad.length} onclick={suggest}>Πρότεινε δίκαιη εναλλαγή</button>
          {/if}
        </div>
      {/if}
      <div class="filters">
        <label>Αναζήτηση παικτών
          <input type="search" bind:this={searchBox} bind:value={search} maxlength="120" placeholder="Όνομα ή αριθμός φανέλας"/>
        </label>
        <div class="filter-row">
          <button type="button" aria-pressed={onlySelected} onclick={()=>onlySelected=!onlySelected}>Μόνο αποστολή · {squad.length}</button>
          {#if search||onlySelected}
            <button type="button" aria-label="Καθαρισμός αναζήτησης" onclick={resetSearch}>Καθαρισμός</button>
          {/if}
        </div>
        <p role="status" class="hint">{!workspace.roster.length?'Δεν υπάρχουν διαθέσιμοι παίκτες.':
          !visible.length?'Δεν βρέθηκαν παίκτες.':visible.length+' από '+workspace.roster.length+' παίκτες'}</p>
      </div>
      <ul class="roster selection">
        {#each visible as player (player.player_id)}
          {@const selected=squad.find(p=>p.player_id===player.player_id)}
          <li class:chosen={!!selected}>
            <div class="player"><strong>{#if player.number>0}<span class="shirt">#{player.number}</span> {/if}{player.name}</strong>
              {#if grassroots}<small>Προηγούμενη επιλογή: {assignmentLabel(player.last_assignment)} · Βασικός {player.starts} · Εναλλαγή {player.reserves}</small>
              {:else}<small>{player.position??'Χωρίς θέση'}</small>{/if}</div>
            {#if grassroots&&configuredFormat!==null&&automaticLineup}
              <label class="confirm"><input type="checkbox" checked={!!selected} disabled={busy}
                aria-label={'Στην αποστολή · '+player.name+(player.number>0?' · #'+player.number:'')+(selected?' · '+assignmentLabel(selected.assignment):'')}
                onchange={e=>selectParticipant(player.player_id,e.currentTarget.checked)}/>
                {selected?assignmentLabel(selected.assignment):'Στην αποστολή'}</label>
            {:else}
            <label class="sr">Επιλογή για {player.name}
              <select aria-label={'Επιλογή για '+player.name} value={selected?.assignment??'none'} disabled={busy}
                onchange={e=>choose(player.player_id,e.currentTarget.value)}>
                <option value="none">Εκτός αποστολής</option>
                <option value="starter">{grassroots?'Αρχική ομάδα':'Βασικός'}</option>
                <option value="reserve">{grassroots?'Εναλλαγή':'Αναπληρωματικός'}</option>
              </select>
            </label>
            {/if}
            {#if !grassroots&&selected}
              <label>Θέση αγώνα <input value={selected.position??''} maxlength="40" disabled={busy}
                oninput={e=>position(player.player_id,e.currentTarget.value)}/></label>
            {/if}
          </li>
        {/each}
      </ul>
      {#if grassroots}
        {#if repeatReserve}<p class="error" role="status">Παιδί της προηγούμενης εναλλαγής παραμένει εκτός αρχικής ομάδας ενώ υπάρχει προηγούμενος βασικός που ξεκινά ξανά. Άλλαξε την πρόταση ή αιτιολόγησε την εξαίρεση.</p>{/if}
        <label>Σημείωση εναλλαγής / αιτιολογία εξαίρεσης
          <textarea maxlength="500" rows="3" bind:value={rotationNote} disabled={busy}></textarea></label>
      {/if}
      <div class="actions">
        <button type="button" disabled={busy} onclick={()=>void save('save_squad')}>Αποθήκευση προχείρου</button>
        <button type="button" class="primary" disabled={busy||!starters} onclick={()=>void save('select_squad')}>Επιβεβαίωση αποστολής</button>
      </div>
    {:else if workspace.squad.length}
      <details class="saved">
        <summary>Αποστολή · {workspace.squad.length} παίκτες</summary>
        <ul class="roster">{#each workspace.squad as row (row.player_id)}
        <li><div class="player"><strong>{name(row.player_id)}</strong><small>{assignmentLabel(row.assignment)}{!grassroots&&row.position?' · '+row.position:''}</small></div></li>
      {/each}</ul>
      </details>
      {#if workspace.rotation_note}<p class="hint">Σημείωση εναλλαγής: {workspace.rotation_note}</p>{/if}
    {/if}
    {#if grassroots&&workspace.state==='selected'&&!workspace.completed&&!workspace.roster_stale&&!clockStarted}
      <section class="rotation" aria-label="Παρουσίες αγώνα">
        <h5>Παρουσίες ημέρας αγώνα</h5>
        {#if canAttendance}
          <p class="hint">Σημείωσε μόνο τα παιδιά που είναι πραγματικά παρόντα. Οι δηλώσεις συμμετοχής δεν αποτελούν παρουσία.</p>
          <div class="attendance">
          {#each workspace.squad as row (row.player_id)}
            <label class="confirm"><input type="checkbox" checked={attendanceDraft.includes(row.player_id)} disabled={busy||clockWriting}
              onchange={e=>toggleAttendance(row.player_id,e.currentTarget.checked)}/> {name(row.player_id)}</label>
          {/each}
          </div>
          <div class="filter-row"><p>Παρόντες: {attendanceDraft.length} / {workspace.squad.length}</p>
            {#if attendancePending}
              <button type="button" disabled={busy||clockWriting}
                onclick={()=>attendanceDraft=[...(workspace?.timing.attendance_ids??[])]}>Επαναφορά παρουσιών</button>
            {/if}
          </div>
          <button type="button" class="primary" disabled={busy||clockWriting||!attendanceDraft.length} onclick={()=>void save('confirm_attendance')}>Επιβεβαίωση παρουσιών & υπολογισμός εναλλαγών</button>
        {:else if !workspace.timing.attendance_ids}
          <p class="hint">Ο υπολογισμός ενεργοποιείται για τον ανατεθειμένο προπονητή την ημέρα του αγώνα, αφού επιβεβαιωθούν η αποστολή και οι ρυθμίσεις τμήματος.</p>
        {/if}
      </section>
    {/if}
    {#if plan}
      <section class="rotation" aria-label="Πλάνο εναλλαγών" data-testid="grassroots-attendance-rotation-plan">
        <h5>Αυτόματο πλάνο εναλλαγών</h5>
        {#if plan.short_handed&&role==='management'}<p class="hint">Οι παρουσίες ήταν λιγότερες από τη μορφή αγώνα.</p>{/if}
        <p>Παρόντες: {workspace.timing.attendance_ids?.length} · Στόχος ανά παιδί: {rotationClock(plan.target_seconds)}</p>
        <p class="hint">{plan.periods.length===1?'Δεν χρειάζεται προγραμματισμένη εναλλαγή.':'Διάστημα: '+rotationClock(plan.min_interval_seconds)+(plan.min_interval_seconds===plan.max_interval_seconds?'':'–'+rotationClock(plan.max_interval_seconds))}</p>
        <ol class="roster plan">{#each plan.periods as period (period.start_seconds)}
          <li><strong>{rotationClock(period.start_seconds)} – {rotationClock(period.end_seconds)}</strong>
            <span>Στο γήπεδο: {period.on_field.map(name).join(', ')}</span>
            {#if period.start_seconds>0}<small>Μπαίνουν: {period.enter.map(name).join(', ')||'—'} · Βγαίνουν: {period.leave.map(name).join(', ')||'—'}</small>{/if}
          </li>
        {/each}</ol>
        <p class="hint">Προτεινόμενος χρόνος, όχι πραγματικά λεπτά συμμετοχής. Ο προπονητής επιβεβαιώνει τις πραγματικές αλλαγές και τα στατιστικά χωριστά.</p>
      </section>
    {/if}
    {#if workspace.review_reason}<p>Αιτιολογία ελέγχου: {workspace.review_reason}</p>{/if}
    {#if canStats}
      <h5>Πραγματικά λεπτά & στατιστικά</h5>
      <p class="hint">Συμπλήρωσε όλα τα πεδία για κάθε παίκτη. Μηδέν μόνο όταν επιβεβαιώνεται. Οι δηλώσεις συμμετοχής δεν συμπληρώνουν τα στατιστικά.</p>
      {#each workspace.squad as player (player.player_id)}
        <fieldset><legend>{name(player.player_id)}</legend>
          <div class="stat-grid">
            <label>Λεπτά <input type="number" min="0" max="180" step="1" disabled={busy}
              value={statDraft[player.player_id]?.minutes??''} oninput={e=>stat(player.player_id,'minutes',e.currentTarget.value)}/></label>
            <label>Γκολ <input type="number" min="0" max="50" step="1" disabled={busy}
              value={statDraft[player.player_id]?.goals??''} oninput={e=>stat(player.player_id,'goals',e.currentTarget.value)}/></label>
            <label>Ασίστ <input type="number" min="0" max="50" step="1" disabled={busy}
              value={statDraft[player.player_id]?.assists??''} oninput={e=>stat(player.player_id,'assists',e.currentTarget.value)}/></label>
          </div>
        </fieldset>
      {/each}
      <button type="button" disabled={busy} onclick={()=>void applyApprovedMemberStats()}>Μεταφορά εγκεκριμένων αναφορών</button>
      <button type="button" class="primary" disabled={busy} onclick={()=>void save('submit_statistics')}>Υποβολή στατιστικών προς έλεγχο</button>
    {:else if workspace.statistics.length}
      <h5>Υποβληθέντα στατιστικά</h5>
      <div class="stats-scroll"><table><thead><tr><th>Παίκτης</th><th>Λεπτά</th><th>Γκολ</th><th>Ασίστ</th></tr></thead>
        <tbody>{#each workspace.statistics as row (row.player_id)}
          <tr><th scope="row">{name(row.player_id)}</th><td>{row.minutes_played}</td><td>{row.goals}</td><td>{row.assists}</td></tr>
        {/each}</tbody></table></div>
    {/if}
    {#if canReview}
      <label>Σχόλιο / αιτιολογία επιστροφής <textarea bind:value={reviewReason} maxlength="500" rows="3" disabled={busy}></textarea></label>
      <label class="confirm"><input type="checkbox" bind:checked={reviewConfirmed} disabled={busy}/> Επιβεβαιώνω ότι έλεγξα την αποστολή και τα στατιστικά.</label>
      <div class="actions"><button type="button" disabled={busy||!reviewConfirmed||!reviewReason.trim()} onclick={()=>void save('reject')}>Επιστροφή για διόρθωση</button>
        <button type="button" class="primary" disabled={busy||!reviewConfirmed} onclick={()=>void save('approve')}>Έγκριση στατιστικών</button></div>
    {/if}
    {#if workspace.state==='approved'}<p role="status">Τα στατιστικά εγκρίθηκαν εσωτερικά. Δεν έχουν δημοσιευθεί αυτόματα.</p>{/if}
  {/if}
</section>
<style>
  .workspace{container-type:inline-size;display:grid;grid-template-columns:minmax(0,1fr);gap:12px;min-width:0;margin-top:12px;padding:clamp(8px,2vw,16px);border:1px solid var(--lf-line);border-radius:var(--lf-radius);font-size:15px;color:var(--lf-text);background:var(--lf-surface);overflow-wrap:anywhere}
  header,.actions,.filter-row{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap}
  header{padding-bottom:10px;border-bottom:1px solid var(--lf-line)}
  header>div{flex:1 1 175px}
  header button{display:inline-flex;align-items:center;gap:6px}
  h4,h5{font:700 var(--lf-workspace-section)/1.15 var(--lf-heading);margin:0}
  h5{margin-top:6px}
  p{margin:0;line-height:1.45}
  .hint,small,header p{font-size:14px;color:var(--lf-muted)}
  header p{color:var(--lf-accent);margin-top:4px}
  button,input,select,textarea{min-width:0;min-height:44px;box-sizing:border-box;font:inherit;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-bg);color:var(--lf-text);padding:8px}
  button{font:700 16px/1.2 var(--lf-heading);cursor:pointer;padding-inline:12px}
  button:disabled{opacity:.55;cursor:default}
  .primary,button[aria-pressed=true]{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  button:hover:enabled,summary:hover{border-color:var(--lf-brand-edge)}
  .actions button,.filters button{flex:1 1 110px}
  :is(button,input,select,textarea,summary):focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  label{display:grid;gap:5px;min-width:0}
  label input,label select,label textarea{width:100%;min-width:0;font-size:16px}
  input::placeholder{color:var(--lf-muted);opacity:1}
  textarea{resize:vertical}
  .totals{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:2px}
  .totals span{display:flex;flex-direction:column-reverse;justify-content:end;align-items:center;background:var(--lf-bg);padding:10px 4px;color:var(--lf-muted);font-size:14px;text-align:center;line-height:1.2}
  .totals strong{color:var(--lf-accent);font:800 30px/1.15 var(--lf-heading);font-variant-numeric:tabular-nums}
  .filters,.rotation{display:grid;gap:8px}
  .filters{padding-block:10px;border-block:1px solid var(--lf-line)}
  .roster,.attendance{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,260px),1fr));align-items:start;gap:8px;list-style:none;padding:0;margin:0}
  .roster li{display:grid;gap:6px;padding:10px 0;border-bottom:1px solid var(--lf-line);min-width:0}
  .selection li,.plan li{padding:10px;background:var(--lf-bg);border:1px solid var(--lf-line)}
  .selection li.chosen{border-color:var(--lf-brand-edge)}
  .plan li{height:100%;box-sizing:border-box;align-content:start}
  .plan strong,.shirt{color:var(--lf-accent);font-variant-numeric:tabular-nums}
  .shirt{padding-inline-end:6px}
  .player{display:grid;gap:4px}
  .player strong{font:700 18px/1.2 var(--lf-heading)}
  .sr{color:var(--lf-muted)}
  .error{border-inline-start:3px solid var(--lf-accent);padding:10px;background:var(--lf-accent-wash)}
  .stat-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:6px}
  fieldset{min-width:0;margin:0;padding:8px;border:1px solid var(--lf-line);border-radius:var(--lf-radius)}
  legend{overflow-wrap:anywhere;max-width:100%}
  .confirm{display:flex;align-items:center;gap:10px;min-height:44px;cursor:pointer}
  .confirm input{width:20px;min-height:20px;flex:none;accent-color:var(--lf-accent)}
  .attendance .confirm,.chosen .confirm{background:var(--lf-elevated);padding:4px 10px}
  .confirm:has(input:checked){color:var(--lf-accent-bright)}
  .stats-scroll{overflow-x:auto}
  table{width:100%;border-collapse:collapse;font-size:14px;text-align:left;font-variant-numeric:tabular-nums}
  td,th{padding:8px 4px;border-bottom:1px solid var(--lf-line)}
  .selection-help{display:flex;align-items:center;gap:6px}
  summary{cursor:pointer;min-height:44px;align-content:center;font-weight:600}
  summary::marker{color:var(--lf-accent)}
  .saved{padding:4px 10px;background:var(--lf-bg)}
  @container (max-width:360px){
    header button{padding-inline:6px}
    .totals span{font-size:13px}
    .actions button{flex-basis:100%}
  }
</style>
