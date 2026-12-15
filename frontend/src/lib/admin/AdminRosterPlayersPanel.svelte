<script lang="ts">
  import {getContext,onMount} from 'svelte';
  import {mayLeaveProfile,player360ReturnHref,verifiedPlayer360ReturnGroup,PLAYER360_WORKSPACE_GUARDS,type Player360WorkspaceGuards,type ProfileEditState} from './player360-edit-guard.ts';
  import {player360GroupChoices,player360ActiveGroup} from './player360-group-context.ts';
  import { browser } from '$app/env';
  import {beforeNavigate} from '$app/navigation';
  import AdminPlayerPrivateRecordsPanel from './AdminPlayerPrivateRecordsPanel.svelte';
  import AdminPlayerTrainingProgress from './AdminPlayerTrainingProgress.svelte';
  import AdminTrainingSchoolPlayerCalendar from './AdminTrainingSchoolPlayerCalendar.svelte';
  import AdminScopedTrainingProgress from './AdminScopedTrainingProgress.svelte';
  import AdminPlayerDevelopmentGoals from './AdminPlayerDevelopmentGoals.svelte';
  import AdminPlayerPrivateProfilePanel from './AdminPlayerPrivateProfilePanel.svelte';
  import AdminGroupAttendancePanel from './AdminGroupAttendancePanel.svelte';
  import AdminPlayerAttendanceHistory from './AdminPlayerAttendanceHistory.svelte';
  import AdminPlayerFinanceWorkspace from './AdminPlayerFinanceWorkspace.svelte';
  import {assignmentDelta,readGroupPlacements,assignmentReviewKey,type GroupPlacement} from './player-transfer-review.ts';

  type Owner = 'lefteria_fc' | 'lefteria_fc_academy';
  type Audience = {id: string;name: string;kind: 'team'|'academy_group';active_players: number};
  type Player = {id:string;name:string;team_id:string|null;academy_group_ids:string[]};
  type Page = {organization_id:Owner;group_id?:string;ready:true;offset:number;limit:number;total:number;players:Player[]};

  let {owner,actorId,groups,focusGroupId=null,returnGroupId=null,requestedPlayerId=null,requestedSection=null,allowPrivate,allowEvaluationWrite,allowFinance=false,allowFinanceWrite=false,allowGuardianReview=false,allowAssignments=true,allowGoalManagement=false,allowGoalRead=false,allowTrainingProgress=false,allowScopedTrainingProgress=false,canReadAttendance=false,canWriteAttendance=false,allowAttendanceHistory=false,onExpired,onRevoked,onChanged}: {
    owner:Owner;actorId:string;groups:Audience[];focusGroupId?:string|null;returnGroupId?:string|null;requestedPlayerId?:string|null;requestedSection?:string|null;
    allowPrivate:boolean;allowEvaluationWrite:boolean;allowFinance?:boolean;allowFinanceWrite?:boolean;allowGuardianReview?:boolean;allowAssignments?:boolean;allowGoalManagement?:boolean;
    allowGoalRead?:boolean;allowTrainingProgress?:boolean;allowScopedTrainingProgress?:boolean;
    canReadAttendance?:boolean;canWriteAttendance?:boolean;allowAttendanceHistory?:boolean;
    onExpired:()=>void;onRevoked:()=>void;onChanged:()=>void;
  } = $props();

  const pageSize = 20;
  let offset = $state(0);
  let rosterMode=$state<'group'|'assign'>('group');
  const currentGroup=$derived(focusGroupId&&(rosterMode==='group'||!allowAssignments)?focusGroupId:null);
  let refresh = $state(0);
  let playerSearch=$state('');
  let playerGroupFilter=$state('');
  let appliedSearch=$state(''),appliedGroupFilter=$state('');
  const searchActive=$derived(!!appliedSearch||(!currentGroup&&!!appliedGroupFilter));
  function applySearch(){
    if(saving||editing!==null)return;
    appliedSearch=playerSearch.trim().slice(0,100);
    appliedGroupFilter=currentGroup?'':playerGroupFilter;
    offset=0;
  }
  function clearSearch(){
    if(saving||editing!==null)return;
    playerSearch='';playerGroupFilter='';appliedSearch='';appliedGroupFilter='';offset=0;
  }
  function changeRosterMode(next:'group'|'assign'){
    if(saving||editing!==null)return;
    clearSearch();rosterMode=next;
  }
  let page = $state<Page|null>(null);
  // Server applies both filters before paging. Do not filter an authorized
  // page a second time using browser locale rules.
  const visiblePlayers=$derived((page?.players??[]));

  let loading = $state(false);
  let failed = $state(false);
  let editing = $state<string|null>(null);
  let selectedGroups = $state<string[]>([]);
  let transferSearch=$state(''),transferConfirmed=$state('');
  let placements=$state<Record<string,GroupPlacement>>({});
  let placementLoading=$state(false),placementReady=$state(false);
  const editingPlayer=$derived(page?.players.find(p=>p.id===editing)??null);
  const transferDelta=$derived(assignmentDelta(editingPlayer?currentGroups(editingPlayer):[],selectedGroups));
  const transferKey=$derived(assignmentReviewKey(owner,actorId,editing??'',transferDelta));
  const assignmentChanged=$derived(transferDelta.added.length>0||transferDelta.removed.length>0);
  const candidateGroups=$derived(groups.filter(g=>selectedGroups.includes(g.id)||!transferSearch.trim()||
    (g.name+' '+(placements[g.id]?.cityName??'')+' '+(placements[g.id]?.locationName??'')).toLocaleLowerCase('el-CY').includes(transferSearch.trim().toLocaleLowerCase('el-CY'))));
  function describeGroup(id:string){
    const group=groups.find(g=>g.id===id),place=placements[id];
    return (group?.name??'Μη διαθέσιμο τμήμα')+(place?' · '+place.cityName+' / '+place.locationName:' · Μη επαληθευμένη τοποθεσία');
  }
  $effect(()=>{
    const target=editing,actor=actorId,currentOwner=owner,visible=groups.map(g=>g.id);
    placements={};placementLoading=false;placementReady=false;
    if(!browser||!target||currentOwner!=='lefteria_fc_academy')return;
    const controller=new AbortController();placementLoading=true;
    void(async()=>{
      try{
        const response=await fetch('/api/admin/football/territories?organization_id=lefteria_fc_academy',{
          credentials:'same-origin',cache:'no-store',signal:controller.signal});
        if(controller.signal.aborted||actorId!==actor||owner!==currentOwner||editing!==target)return;
        if(response.status===401){sessionExpired();return;}
        if(response.status===403){accessRevoked();return;}
        if(!response.ok)return;
        const raw:unknown=await response.json();
        if(controller.signal.aborted||actorId!==actor||owner!==currentOwner||editing!==target)return;
        const verified=readGroupPlacements(raw,visible);
        if(verified){placements=verified;placementReady=true;}
      }catch{/* Unknown territory is displayed as unknown, never guessed. */}
      finally{if(!controller.signal.aborted&&actorId===actor&&owner===currentOwner&&editing===target)placementLoading=false;}
    })();
    return()=>controller.abort();
  });
  let inspectedPlayer = $state<string|null>(null);
  let inspectedGoals = $state<string|null>(null);
  let inspectedProfile = $state<string|null>(null);
  let selectedPlayer360=$state<string|null>(null);
  const focusedPlayer360=$derived(page?.players.find(player=>player.id===selectedPlayer360)??null);
  type Player360Tab='overview'|'profile'|'guardians'|'registration'|'documents'|'development'|'goals'|'attendance'|'finance'|'training';
  const player360SectionLabels:Record<Player360Tab,string>={
    overview:'Επισκόπηση',profile:'Προφίλ',guardians:'Γονείς & κηδεμόνες',registration:'Εγγραφή',
    documents:'Έγγραφα',development:'Ανάπτυξη & αξιολογήσεις',goals:'Ατομικοί στόχοι',
    attendance:'Παρουσίες',finance:'Οικονομικά',training:'Training Hub'
  };
  let player360Tab=$state<Player360Tab>('overview');
  let attendanceGroupSelection=$state<string|null>(null);
  let attendanceHistoryRefresh=$state(0);
  const attendanceGroupChoices=$derived(focusedPlayer360?player360GroupChoices(currentGroups(focusedPlayer360),groups.map(g=>g.id),currentGroup):[]);
  const attendanceGroup=$derived(player360ActiveGroup(attendanceGroupChoices,attendanceGroupSelection));
  let pendingProfileEdits=$state<ProfileEditState>('clean');
  function mayCloseProfile(){return !allowPrivate||mayLeaveProfile(pendingProfileEdits,()=>window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές του παίκτη;'));}
  function closePlayer360ByUser(){if(mayCloseProfile())closePlayer360();}
  const returnHref=$derived(player360ReturnHref(owner,verifiedPlayer360ReturnGroup(owner,returnGroupId,
    groups.map(group=>group.id),focusedPlayer360?.academy_group_ids??[])));
  const workspaceGuards=getContext<Player360WorkspaceGuards|undefined>(PLAYER360_WORKSPACE_GUARDS);
  onMount(()=>{
    workspaceGuards?.add(leaveProfileInPlace);
    return ()=>{workspaceGuards?.delete(leaveProfileInPlace);};
  });
  function leaveProfileInPlace(){
    if(!mayCloseProfile())return false;
    pendingProfileEdits='clean';
    return true;
  }
  function clearPrivateDetails(){
    closePlayer360();
    page=null;failed=true;
  }
  function sessionExpired(){clearPrivateDetails();onExpired();}
  function accessRevoked(){clearPrivateDetails();onRevoked();}
  function returnToDirectory(event:MouseEvent){
    // Modified clicks open a separate context and do not discard edits.
    if(event.button!==0||event.ctrlKey||event.metaKey||event.shiftKey||event.altKey)return;
    if(!leaveProfileInPlace())event.preventDefault();
  }
  // The enclosing workspace owns the guard; its embedded editor reports
  // edit state instead of registering a second competing prompt.
  beforeNavigate(navigation=>{
    if(!browser)return;
    if(navigation.to?.url.pathname==='/admin/login'){clearPrivateDetails();return;}
    if(navigation.willUnload)return;
    if(!mayCloseProfile())navigation.cancel();
  });
  function protectPageExit(event:BeforeUnloadEvent){
    if(pendingProfileEdits==='clean')return;
    event.preventDefault();event.returnValue='';
  }
  function closePlayer360(){
    pendingProfileEdits='clean';
    selectedPlayer360=null;player360Tab='overview';attendanceGroupSelection=null;
    inspectedProfile=null;inspectedPlayer=null;inspectedGoals=null;
  }
  function selectPlayer360Tab(player:Player,tab:Player360Tab){
    if(selectedPlayer360!==player.id)return;
    if(tab==='profile'&&!(allowPrivate&&owner==='lefteria_fc_academy'))return;
    if((tab==='guardians'||tab==='registration')&&!(allowPrivate&&owner==='lefteria_fc_academy'))return;
    if(tab==='training'&&!(owner==='lefteria_fc_academy'&&(allowTrainingProgress||(allowScopedTrainingProgress&&currentGroup&&currentGroups(player).includes(currentGroup)))))return;
    if(tab==='finance'&&!(allowFinance && owner === 'lefteria_fc_academy'))return;
    if((tab==='documents'||tab==='development')&&!(allowPrivate&&currentGroups(player).length>0))return;
    if(tab==='goals'&&!(allowGoalRead&&currentGroup&&currentGroups(player).includes(currentGroup)))return;
    if(tab==='attendance'&&!(allowPrivate&&owner==='lefteria_fc_academy'&&(allowAttendanceHistory||(canReadAttendance&&player360GroupChoices(currentGroups(player),groups.map(g=>g.id),currentGroup).length>0))))return;
    if(tab===player360Tab||!mayCloseProfile())return;
    pendingProfileEdits='clean';player360Tab=tab;
    inspectedProfile=tab==='profile'||tab==='guardians'||tab==='registration'?player.id:null;
    inspectedPlayer=tab==='documents'||tab==='development'?player.id:null;
    inspectedGoals=tab==='goals'?player.id:null;
  }
  let saving = $state(false);
  let saveError = $state<string|null>(null);
  let saveSuccess = $state<string|null>(null);

  function currentGroups(player:Player):string[] {
    return owner==='lefteria_fc'
      ? (player.team_id ? [player.team_id] : []) : [...player.academy_group_ids];
  }
  function startEditing(player:Player) {
    // Exact-group rows redact all other group memberships. Editing from
    // that minimized view could silently remove a child's other groups.
    // Open explicit organization-wide assignment mode before any PUT.
    if (requestedPlayerId!==null || !allowAssignments || saving || loading || !groups.length || currentGroup) return;
    closePlayer360();
    editing=player.id;
    selectedGroups=currentGroups(player);
    transferSearch='';transferConfirmed='';
    saveError=null;
    saveSuccess=null;
  }
  function cancelEditing() {
    if (saving) return;
    editing=null;
    selectedGroups=[];transferConfirmed='';transferSearch='';
    saveError=null;
  }
  function toggleGroup(id:string,checked:boolean) {
    if(saving) return;
    transferConfirmed='';
    selectedGroups=checked
      ? [...new Set([...selectedGroups,id])].sort()
      : selectedGroups.filter(group=>group!==id);
  }
  async function saveAssignment(player:Player) {
    if (!browser || !allowAssignments || saving || loading || editing!==player.id || !page || currentGroup || requestedPlayerId!==null) return;
    const selectedOwner=owner;
    const selectedActor=actorId;
    const previous=currentGroups(player);
    const desired=selectedGroups.slice().sort();
    const submittedDelta=assignmentDelta(previous,desired);
    if(!submittedDelta.added.length&&!submittedDelta.removed.length)return;
    if(selectedOwner==='lefteria_fc_academy'&&(placementLoading||transferConfirmed!==assignmentReviewKey(selectedOwner,selectedActor,player.id,submittedDelta)))return;
    if(desired.length>20 || (selectedOwner==='lefteria_fc' && desired.length>1) ||
      desired.some(id=>!groups.some(g=>g.id===id))) {
      saveError='Μη έγκυρη επιλογή τμήματος.';
      return;
    }
    saving=true;
    saveError=null;
    saveSuccess=null;
    try {
      const query=new URLSearchParams({organization_id:selectedOwner});
      const response=await fetch('/api/admin/football/assignments?'+query.toString(),{
        method:'PUT',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({player_id:player.id,expected_group_ids:previous,group_ids:desired})
      });
      if (owner!==selectedOwner || actorId!==selectedActor) return;
      if(response.status===401){sessionExpired();throw new Error('Η σύνδεση έληξε.');}
      if(response.status===403){accessRevoked();throw new Error('Η πρόσβαση άλλαξε.');}
      if(response.status===409){
        editing=null;
        refresh++;
        onChanged();
        throw new Error('Το ρόστερ ενημερώθηκε από άλλον διαχειριστή. Ελέγξτε τα νέα στοιχεία.');
      }
      if(!response.ok)throw new Error('Η ανάθεση δεν αποθηκεύτηκε.');
      const raw:unknown=await response.json();
      if(owner!==selectedOwner||actorId!==selectedActor||editing!==player.id)return;
      if(!raw || typeof raw!=='object' || Array.isArray(raw))
        throw new Error('Μη επαληθευμένη απάντηση.');
      const saved=raw as Record<string,unknown>;
      const returnedGroups=saved.academy_group_ids;
      if(saved.organization_id!==selectedOwner || saved.player_id!==player.id ||
        !Array.isArray(returnedGroups) ||
        (selectedOwner==='lefteria_fc' &&
          (saved.team_id!==(desired[0]??null) || returnedGroups.length!==0)) ||
        (selectedOwner==='lefteria_fc_academy' &&
          (saved.team_id!==null ||
           returnedGroups.length!==desired.length ||
           !desired.every(id=>returnedGroups.includes(id)))))
        throw new Error('Μη επαληθευμένη ανάθεση.');
      editing=null;
      selectedGroups=[];
      transferConfirmed='';transferSearch='';
      saveSuccess='Η ανάθεση αποθηκεύτηκε. Ο κατάλογος ανανεώνεται.';
      refresh++;
      onChanged();
    } catch(error) {
      if(owner===selectedOwner && actorId===selectedActor)
        saveError=error instanceof Error?error.message:'Η αποθήκευση απέτυχε.';
    } finally { saving=false; }
  }

  function verified(raw:unknown,expected:Owner,wantedOffset:number,group:string|null):raw is Page {
    if(!raw || typeof raw!=='object' || Array.isArray(raw))return false;
    const response=raw as Record<string,unknown>;
    if(response.organization_id!==expected ||
      (group!==null && response.group_id!==group) ||
      (group===null && response.group_id!=null) || response.ready!==true ||
      response.offset!==wantedOffset || response.limit!==pageSize ||
      !Number.isSafeInteger(response.total) || (response.total as number)<0 ||
      (response.total as number)>25000 || !Array.isArray(response.players) ||
      response.players.length>pageSize || response.players.length>(response.total as number))return false;
    const ids=new Set<string>();
    return response.players.every((value:unknown)=>{
      if(!value || typeof value!=='object' || Array.isArray(value))return false;
      const p=value as Record<string,unknown>;
      if(typeof p.id!=='string' || p.id.length<1 || p.id.length>128 ||
        ids.has(p.id) || typeof p.name!=='string' || p.name.length<1 || p.name.length>200 ||
        !(p.team_id===null || (typeof p.team_id==='string' && p.team_id.length<=128)) ||
        !Array.isArray(p.academy_group_ids) || p.academy_group_ids.length>150 ||
        !p.academy_group_ids.every((id:unknown)=>typeof id==='string' && id.length>0 && id.length<=128) ||
        (expected==='lefteria_fc' && p.academy_group_ids.length>0) ||
        (expected==='lefteria_fc_academy' && p.team_id!==null) ||
        (group!==null && (expected==='lefteria_fc' ? p.team_id!==group :
          !(p.academy_group_ids as string[]).includes(group))))return false;
      ids.add(p.id);
      return true;
    });
  }

  function groupLabels(player:Player):string {
    const assigned=owner==='lefteria_fc'
      ? (player.team_id ? [player.team_id] : []) : player.academy_group_ids;
    return assigned.length
      ? assigned.map(id => groups.find(group=>group.id===id)?.name ?? 'Μη διαθέσιμο τμήμα').join(' · ')
      : 'Χωρίς ανάθεση';
  }

  $effect(()=>{
    const currentOwner=owner;
    const actor=actorId;
    const currentOffset=offset;
    const group=currentGroup;
    const generation=refresh,requested=requestedPlayerId,section=requestedSection;
    const search=appliedSearch,filterGroup=group?null:appliedGroupFilter||null;
    void actor;void generation;

    page=null;loading=false;failed=false;editing=null;closePlayer360();
    selectedGroups=[];transferConfirmed='';transferSearch='';saveError=null;
    if(!browser)return;
    const controller=new AbortController();
    loading=true;
    void (async()=>{
      try{
        if(requested!==null){
          if(currentOwner!=='lefteria_fc_academy'||!allowPrivate||requested.length<1||requested.length>128||/[\x00-\x1f\x7f]/.test(requested))throw Error('Invalid player reference');
          const response=await fetch('/api/admin/football/players/'+encodeURIComponent(requested)+'/private-profile?organization_id=lefteria_fc_academy',{credentials:'same-origin',cache:'no-store',signal:controller.signal});
          if(controller.signal.aborted)return;
          if(response.status===401){sessionExpired();return;}
          if(response.status===403){accessRevoked();return;}
          if(!response.ok)throw Error('Player profile unavailable');
          const raw:unknown=await response.json();
          if(!raw||typeof raw!=='object'||Array.isArray(raw))throw Error('Invalid player response');
          const record=raw as Record<string,unknown>;
          if(record.organization_id!==currentOwner||record.player_id!==requested||!Array.isArray(record.academy_group_ids))throw Error('Unverified player identity');
          const single={organization_id:currentOwner,ready:true,offset:0,limit:pageSize,total:1,players:[{id:requested,name:record.official_name,team_id:null,academy_group_ids:record.academy_group_ids}]};
          if(!verified(single,currentOwner,0,null))throw Error('Invalid player roster response');
          if(!controller.signal.aborted&&owner===currentOwner&&actorId===actor&&requestedPlayerId===requested){
            page=single;selectedPlayer360=requested;
            const player=single.players[0] as Player;
            selectPlayer360Tab(player,'profile');
            if(section==='profile'||section==='guardians'||section==='registration'||section==='documents'||section==='development'||section==='overview'||section==='goals'||section==='attendance'||section==='finance'||section==='training')selectPlayer360Tab(player,section);
          }
          return;
        }
        const params=new URLSearchParams({
          organization_id:currentOwner,offset:String(currentOffset),limit:String(pageSize)
        });
        if(group)params.set('group_id',group);
        const source=group?'/api/admin/football/group-players?':'/api/admin/football/players?';
        const response=search||filterGroup
          ?await fetch('/api/admin/football/players/search',{
              method:'POST',credentials:'same-origin',cache:'no-store',signal:controller.signal,
              headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
              body:JSON.stringify({organizationId:currentOwner,offset:currentOffset,limit:pageSize,
                search,exactGroupId:group,filterGroupId:filterGroup})
            })
          :await fetch(source+params.toString(),{
              method:'GET',credentials:'same-origin',cache:'no-store',signal:controller.signal
            });
        if(controller.signal.aborted)return;
        if(response.status===401){sessionExpired();return;}
        if(response.status===403){accessRevoked();return;}
        if(!response.ok)throw new Error('Roster directory unavailable.');
        const json:unknown=await response.json();
        if(!verified(json,currentOwner,currentOffset,group))throw new Error('Invalid roster response.');
        if(!controller.signal.aborted)page=json;
      }catch{
        if(!controller.signal.aborted)failed=true;
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return ()=>controller.abort();
  });
</script>

<svelte:window onbeforeunload={protectPageExit}/>

<section class="admin-panel admin-player-directory" class:admin-player-directory-focused={focusedPlayer360!==null} data-testid="admin-private-player-directory"
  aria-labelledby="admin-private-player-heading">
  {#if !focusedPlayer360 && requestedPlayerId===null}
  <div class="admin-player-heading">
    <div>
      <p class="admin-eyebrow">ΕΞΟΥΣΙΟΔΟΤΗΜΕΝΟ ΡΟΣΤΕΡ · ΜΟΝΟ ΔΙΑΧΕΙΡΙΣΤΕΣ</p>
      <h2 id="admin-private-player-heading">Παίκτες & αναθέσεις τμημάτων</h2>
      <p class="admin-muted">Προβολή ενεργών παικτών για επαλήθευση ανάθεσης. Επιλέξτε παίκτη και αναθέστε τον σε επαληθευμένη ομάδα. Κάθε αλλαγή ελέγχεται και καταγράφεται.</p>
    </div>
    <button type="button" class="admin-secondary" onclick={()=>refresh++} disabled={loading}>
      Ανανέωση παικτών
    </button>
  </div>
  {#if focusGroupId && allowAssignments}
    <div class="admin-player-group-scope" role="group" aria-label="Επιλογή ρόστερ" data-testid="group-player-scope">
      <button type="button" aria-pressed={rosterMode==='group'} disabled={saving}
        onclick={()=>changeRosterMode('group')} data-testid="group-current-player-filter">
        Αθλητές τμήματος</button>
      <button type="button" aria-pressed={rosterMode==='assign'} disabled={saving}
        onclick={()=>changeRosterMode('assign')} data-testid="group-assign-player-filter">
        Εύρεση αθλητή για ανάθεση</button>
    </div>
    {#if rosterMode==='assign'}
      <p class="admin-muted">Η εύρεση χρησιμοποιεί τον εξουσιοδοτημένο κατάλογο του οργανισμού
        για να προσθέσετε αθλητή στο τμήμα. Η ανάθεση ελέγχεται από το API.</p>
    {/if}
  {/if}
  <form class="admin-player-filters" role="search" aria-label="Αναζήτηση αθλητών" onsubmit={event=>{event.preventDefault();applySearch();}}>
    <label for="admin-player-search">Αναζήτηση σε όλο το εξουσιοδοτημένο ρόστερ
      <input id="admin-player-search" type="search" bind:value={playerSearch}
        data-testid="admin-player-search" placeholder="Όνομα ή αναγνωριστικό…" maxlength="100" disabled={saving||editing!==null} autocomplete="off"/>
    </label>
    {#if !currentGroup}
      <label for="admin-player-group-filter">Ομάδα / τμήμα
        <select id="admin-player-group-filter" bind:value={playerGroupFilter}
          data-testid="admin-player-group-filter" disabled={saving||editing!==null}>
          <option value="">Όλα τα εξουσιοδοτημένα τμήματα</option>
          {#each groups as group (group.id)}
            <option value={group.id}>{group.name}</option>
          {/each}
        </select>
      </label>
    {/if}
    <div class="roster-search-actions">
      <button type="submit" class="admin-primary" disabled={saving||editing!==null}>Αναζήτηση</button>
      {#if searchActive}<button type="button" class="admin-secondary" disabled={saving||editing!==null} onclick={clearSearch}>Καθαρισμός</button>{/if}
    </div>
    <p class="admin-muted">Η αναζήτηση και το φίλτρο εφαρμόζονται σε όλες τις εξουσιοδοτημένες εγγραφές πριν από τη σελιδοποίηση.</p>
  </form>
  {/if}
  {#if loading}
    <p role="status" data-testid="admin-players-loading">Ανάκτηση επαληθευμένου ρόστερ…</p>
  {:else if failed || !page}
    <div role="alert" data-testid="admin-players-error">
      <p>Τα στοιχεία του ρόστερ δεν είναι διαθέσιμα.</p>
      <button type="button" class="admin-secondary" onclick={()=>refresh++}>Επανάληψη</button>
      {#if requestedPlayerId}<a data-sveltekit-reload href={returnHref} onclick={returnToDirectory}>Επιστροφή στον κατάλογο</a>{/if}
    </div>
  {:else}
    {#if !focusedPlayer360}<div class="admin-player-total" role="status">
      <strong>{page.total}</strong><span>{searchActive?'αποτελέσματα αναζήτησης':currentGroup?'ενεργοί αθλητές στο επιλεγμένο τμήμα':'ενεργοί παίκτες στον επιλεγμένο οργανισμό'}</span>
      <span class="admin-player-filter-count">Εμφανίζονται {visiblePlayers.length} / {page.players.length} στη σελίδα</span>
    </div>{/if}
    {#if saveError}<p role="alert" class="admin-player-error" data-testid="admin-assignment-error">{saveError}</p>{/if}
    {#if saveSuccess}<p role="status" data-testid="admin-assignment-success">{saveSuccess}</p>{/if}
    {#if page.players.length===0}
      <p class="admin-muted" data-testid="admin-players-empty">{searchActive?'Δεν βρέθηκαν αθλητές για τα επιλεγμένα φίλτρα.':currentGroup?'Δεν υπάρχουν ακόμη αθλητές σε αυτό το τμήμα. Επιλέξτε «Εύρεση αθλητή για ανάθεση».':'Δεν υπάρχουν παίκτες σε αυτή τη σελίδα.'}</p>
    {:else}
      {#if !focusedPlayer360}<div class="admin-player-columns" aria-hidden="true">
        <span>ΠΑΙΚΤΗΣ</span><span>ΟΜΑΔΑ / ΤΜΗΜΑ · ΕΝΕΡΓΕΙΕΣ</span>
      </div>{/if}
      <ul class="admin-player-list" data-testid="admin-players-list">
        {#each (focusedPlayer360?[focusedPlayer360]:visiblePlayers) as player (player.id)}
          <li class:admin-player-focused={focusedPlayer360!==null}>
            {#if !focusedPlayer360}<div class="admin-player-identity">
              <span class="admin-player-avatar" aria-hidden="true">{player.name.slice(0,1).toLocaleUpperCase('el-GR')}</span>
              <div>{#if allowPrivate || allowGoalRead || allowFinance || !allowAssignments}
                <button type="button" class="admin-player-name-link" disabled={saving||loading||editing!==null}
                  onclick={()=>{closePlayer360();selectedPlayer360=player.id;}}>{player.name}</button>
              {:else}<strong>{player.name}</strong>{/if}</div>
            </div>
            <div class="admin-player-actions">
              <span class="admin-player-team-label">{groupLabels(player)}</span>
              {#if allowPrivate || allowGoalRead || allowFinance || !allowAssignments}
                <button type="button" class="admin-primary admin-player360-open" disabled={saving||loading||editing!==null}
                  data-testid="admin-open-player-360"
                  aria-expanded={selectedPlayer360===player.id}
                  onclick={()=>{if(selectedPlayer360===player.id)closePlayer360();else{closePlayer360();selectedPlayer360=player.id;}}}>
                  {selectedPlayer360===player.id?'Κλείσιμο φακέλου':'Player 360 · Προφίλ'} <span aria-hidden="true">›</span>
                </button>
              {/if}
              {#if editing===player.id}
                <div class="admin-player-editor" data-testid="admin-player-assignment-editor">
                  {#if owner==='lefteria_fc'}
                    <label for={'admin-player-team-'+player.id}>Ομάδα</label>
                    <select id={'admin-player-team-'+player.id} value={selectedGroups[0]??''}
                      disabled={saving} onchange={event=>selectedGroups=event.currentTarget.value?[event.currentTarget.value]:[]}>
                      <option value="">Χωρίς ανάθεση</option>
                      {#each groups as group (group.id)}
                        <option value={group.id}>{group.name}</option>
                      {/each}
                    </select>
                  {:else}
                    <label>Αναζήτηση τμήματος / πόλης / εγκατάστασης
                      <input type="search" bind:value={transferSearch} maxlength="100" disabled={saving}/>
                    </label>
                    {#if placementLoading}<p role="status">Έλεγχος τοποθεσιών…</p>
                    {:else if !placementReady}<p class="admin-muted">Οι τοποθεσίες δεν επαληθεύτηκαν. Εμφανίζονται μόνο τα εξουσιοδοτημένα τμήματα.</p>{/if}
                    <fieldset disabled={saving}>
                      <legend>Τμήματα Ακαδημίας (έως 20)</legend>
                      {#each candidateGroups as group (group.id)}
                        <label class="admin-player-group-choice">
                          <input type="checkbox" checked={selectedGroups.includes(group.id)}
                            disabled={saving || (!selectedGroups.includes(group.id) && selectedGroups.length>=20)}
                            onchange={event=>toggleGroup(group.id,event.currentTarget.checked)} />
                          {describeGroup(group.id)}
                        </label>
                      {/each}
                    </fieldset>
                    {#if assignmentChanged}
                      <div class="admin-player-transfer-review" data-testid="admin-player-transfer-review">
                        <strong>Έλεγχος αλλαγής τμήματος · {player.name}</strong>
                        {#each [{label:'Αφαιρούνται',ids:transferDelta.removed},{label:'Παραμένουν',ids:transferDelta.retained},{label:'Προστίθενται',ids:transferDelta.added}] as item (item.label)}
                          <div><small>{item.label}</small><p>{item.ids.map(describeGroup).join(' · ')||'—'}</p></div>
                        {/each}
                        {#if !selectedGroups.length}<p role="alert">Ο αθλητής θα μείνει χωρίς ανάθεση τμήματος.</p>{/if}
                        <p class="admin-muted">Αλλάζουν μόνο οι αναθέσεις. Δεν διαγράφονται οικονομικά ή ιστορικά στοιχεία. Η πρόσβαση προσωπικού ακολουθεί τις νέες αναθέσεις.</p>
                        <label class="admin-player-group-choice"><input type="checkbox" checked={transferConfirmed===transferKey} disabled={saving||placementLoading}
                          onchange={event=>transferConfirmed=event.currentTarget.checked?transferKey:''}/> Επιβεβαιώνω τις παραπάνω αλλαγές για τον συγκεκριμένο αθλητή.</label>
                      </div>
                    {/if}
                  {/if}
                  <div class="admin-player-editor-buttons">
                    <button type="button" class="admin-secondary" disabled={saving||!assignmentChanged||(owner==='lefteria_fc_academy'&&(placementLoading||transferConfirmed!==transferKey))}
                      onclick={()=>void saveAssignment(player)}>{saving?'Αποθήκευση…':'Αποθήκευση'}</button>
                    <button type="button" class="admin-secondary" disabled={saving} onclick={cancelEditing}>Ακύρωση</button>
                  </div>
                </div>
              {:else if !currentGroup && allowAssignments}
                <button type="button" class="admin-secondary" disabled={saving || loading || groups.length===0}
                  onclick={()=>startEditing(player)}>Αλλαγή ανάθεσης</button>
              {:else if allowAssignments}
                <span class="admin-group-minimal-roster-note">Οι αναθέσεις σε περισσότερα τμήματα
                  εμφανίζονται μόνο στη λειτουργία «Εύρεση αθλητή για ανάθεση».</span>
              {/if}
            </div>
            {/if}
            {#if selectedPlayer360===player.id && (allowPrivate||allowGoalRead||allowFinance||!allowAssignments)}
              {#key owner+':'+actorId+':'+player.id}
              <section class="admin-player360 admin-player-individual-workspace" aria-label={'Player 360 · '+player.name}
                data-testid="admin-player-360-workspace">
                <header class="admin-player360-head">
                  <div class="admin-player360-identity">
                    <span class="admin-player-avatar admin-player360-avatar" aria-hidden="true">{player.name.slice(0,1).toLocaleUpperCase('el-GR')}</span>
                    <div><p class="admin-eyebrow">PLAYER 360 · {owner==='lefteria_fc_academy'?'ΑΚΑΔΗΜΙΑ':'ΠΡΩΤΗ ΟΜΑΔΑ'}</p>
                      <h3>{player.name}</h3><p class="admin-muted">{groupLabels(player)}</p>
                      <span class="admin-player360-roster-status">Ενεργός παίκτης</span></div>
                  </div>
                  {#if requestedPlayerId}<a class="admin-secondary" data-sveltekit-reload href={returnHref} onclick={returnToDirectory} aria-disabled={pendingProfileEdits==='saving'} data-testid="admin-player360-return">Πίσω στους παίκτες</a>{:else}<button type="button" class="admin-secondary" disabled={pendingProfileEdits==='saving'} onclick={closePlayer360ByUser}>Πίσω στους παίκτες</button>{/if}
                </header>
                {#if pendingProfileEdits!=='clean'}<p role="status" data-testid="player360-unsaved-status">{pendingProfileEdits==='saving'?'Αποθήκευση σε εξέλιξη…':'Υπάρχουν μη αποθηκευμένες αλλαγές.'}</p>{/if}
                <div class="admin-player360-layout">
                  <nav class="admin-player360-tabs admin-workspace-tabs" aria-label="Ενότητες αθλητή" data-testid="admin-player-context-navigation">
                    <button type="button" class="admin-player360-overview-link" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='overview'} onclick={()=>selectPlayer360Tab(player,'overview')}>Επισκόπηση</button>
                    {#if allowPrivate && (owner==='lefteria_fc_academy'||currentGroups(player).length>0)}
                      <div class="admin-player360-nav-group" role="group" aria-label="Φάκελος αθλητή">
                        <p class="admin-player360-nav-heading">Φάκελος αθλητή</p>
                        {#if allowPrivate && owner==='lefteria_fc_academy'}
                          <button type="button" data-testid="admin-open-player-private-profile" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='profile'} onclick={()=>selectPlayer360Tab(player,'profile')}>Προφίλ</button>
                          <button type="button" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='guardians'} onclick={()=>selectPlayer360Tab(player,'guardians')}>Γονείς & κηδεμόνες</button>
                          <button type="button" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='registration'} onclick={()=>selectPlayer360Tab(player,'registration')}>Εγγραφή</button>
                        {/if}
                        {#if allowPrivate && currentGroups(player).length>0}
                          <button type="button" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='documents'} onclick={()=>selectPlayer360Tab(player,'documents')}>Έγγραφα</button>
                        {/if}
                      </div>
                    {/if}
                    {#if (allowPrivate&&currentGroups(player).length>0)||(owner==='lefteria_fc_academy'&&(allowTrainingProgress||(allowScopedTrainingProgress&&currentGroup&&currentGroups(player).includes(currentGroup))))||(allowGoalRead&&currentGroup&&currentGroups(player).includes(currentGroup))||(allowPrivate&&owner==='lefteria_fc_academy'&&(allowAttendanceHistory||(canReadAttendance&&attendanceGroupChoices.length>0)))}
                      <div class="admin-player360-nav-group" role="group" aria-label="Ποδοσφαιρική εξέλιξη">
                        <p class="admin-player360-nav-heading">Ποδοσφαιρική εξέλιξη</p>
                        {#if allowPrivate && currentGroups(player).length>0}
                          <button type="button" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='development'} onclick={()=>selectPlayer360Tab(player,'development')}>Ανάπτυξη & αξιολογήσεις</button>
                        {/if}
                        {#if allowGoalRead && currentGroup && currentGroups(player).includes(currentGroup)}
                          <button type="button" data-testid="admin-manager-goal-reader-toggle" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='goals'} onclick={()=>selectPlayer360Tab(player,'goals')}>Ατομικοί στόχοι</button>
                        {/if}
                        {#if allowPrivate && owner==='lefteria_fc_academy' && (allowAttendanceHistory||(canReadAttendance&&attendanceGroupChoices.length>0))}
                          <button type="button" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='attendance'} onclick={()=>selectPlayer360Tab(player,'attendance')}>Παρουσίες</button>
                        {/if}
                        {#if owner==='lefteria_fc_academy'&&(allowTrainingProgress||(allowScopedTrainingProgress&&currentGroup&&currentGroups(player).includes(currentGroup)))}
                          <button type="button" data-testid="admin-player360-training-tab" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='training'} onclick={()=>selectPlayer360Tab(player,'training')}>Training Hub</button>
                        {/if}
                      </div>
                    {/if}
                    {#if allowFinance && owner === 'lefteria_fc_academy'}
                      <div class="admin-player360-nav-group" role="group" aria-label="Διαχείριση">
                        <p class="admin-player360-nav-heading">Διαχείριση</p>
                        <button type="button" disabled={pendingProfileEdits==='saving'} aria-pressed={player360Tab==='finance'} onclick={()=>selectPlayer360Tab(player,'finance')}>Οικονομικά</button>
                      </div>
                    {/if}
                  </nav>
                  <div class="admin-player360-content" data-testid="admin-player360-section-content">
                    <h4 class="admin-player360-section-heading">{player360SectionLabels[player360Tab]}</h4>
                {#if player360Tab==='overview'}
                  <div class="admin-player360-summary" data-testid="admin-player-360-overview">
                    <div><span>Οργανισμός</span><strong>{owner==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα'}</strong></div>
                    <div><span>Ομάδα / τμήμα</span><strong>{groupLabels(player)}</strong>
                      {#each groups.filter(group=>currentGroups(player).includes(group.id)) as membership (membership.id)}
                        <a data-sveltekit-reload href={'/admin/groups?'+new URLSearchParams({organization_id:owner,group_id:membership.id}).toString()}>{membership.name} ›</a>
                      {/each}
                    </div>
                    <div><span>Εγγραφή ρόστερ</span><strong>Ενεργός παίκτης</strong></div>
                  </div>
                  {#if owner==='lefteria_fc_academy'&&allowAssignments&&!currentGroup&&requestedPlayerId===null&&groups.length}
                    <div class="admin-player-departure-link">
                      <strong>Αλλαγή τμήματος / μετακίνηση</strong>
                      <button type="button" class="admin-secondary" data-testid="admin-player360-transfer" disabled={saving||loading} onclick={()=>startEditing(player)}>Αλλαγή ανάθεσης ›</button>
                    </div>
                  {/if}
                  {#if allowFinance&&owner==='lefteria_fc_academy'}
                    <div class="admin-player-departure-link">
                      <strong>Αποχώρηση / αλλαγή κατάστασης</strong>
                      <p class="admin-muted">Ελέγξτε πρώτα το πλήρες οικονομικό ιστορικό και τις μελλοντικές χρεώσεις. Η αποχώρηση δεν εκτελείται από αυτή την οθόνη.</p>
                      <a class="admin-secondary" data-testid="admin-player-departure-review-link" href={'/admin/finance?'+new URLSearchParams({organization_id:owner,player_id:player.id}).toString()+'#academy-departure-review'}>Οικονομικός έλεγχος αποχώρησης ›</a>
                    </div>
                  {/if}
                  <details><summary>Κωδικός αναφοράς αθλητή</summary><small>{player.id}</small></details>
                {:else}
                  <p class="admin-muted admin-player360-save-note">Αποθηκεύστε τις αλλαγές πριν μεταβείτε σε άλλη ενότητα.</p>
                {/if}
                {#if inspectedProfile===player.id && allowPrivate && owner==='lefteria_fc_academy'}
                  <div data-testid="admin-player-private-profile-workspace">
                    <AdminPlayerPrivateProfilePanel playerId={player.id} playerName={player.name}
                      {actorId} allowWrite={allowEvaluationWrite} {allowGuardianReview}
                      section={player360Tab==='guardians'?'guardians':player360Tab==='registration'?'registration':'profile'}
                      manageNavigationGuard={false}
                      onEditState={state=>{if(selectedPlayer360===player.id)pendingProfileEdits=state;}}
                      onNameChanged={name=>{if(page&&selectedPlayer360===player.id)page={...page,players:page.players.map(p=>p.id===player.id?{...p,name}:p)};}}
                      onExpired={sessionExpired} onRevoked={accessRevoked}/>
                  </div>
                {/if}
                {#if player360Tab==='training'&&allowTrainingProgress&&owner==='lefteria_fc_academy'}
                  <AdminTrainingSchoolPlayerCalendar playerId={player.id} playerName={player.name} {actorId} canEdit={allowTrainingProgress}
                    onEditState={state=>{if(selectedPlayer360===player.id&&player360Tab==='training')pendingProfileEdits=state;}}
                    onExpired={sessionExpired} onRevoked={accessRevoked}/>
                  <AdminPlayerTrainingProgress playerId={player.id} {actorId} onExpired={sessionExpired}/>
                {:else if player360Tab==='training'&&allowScopedTrainingProgress&&owner==='lefteria_fc_academy'&&currentGroup&&currentGroups(player).includes(currentGroup)}
                  {#key currentGroup+':'+actorId+':'+player.id}
                    <AdminScopedTrainingProgress playerId={player.id} groupId={currentGroup} {actorId} scope="location" onExpired={sessionExpired}/>
                  {/key}
                {/if}
                {#if player360Tab==='finance' && allowFinance && owner === 'lefteria_fc_academy'}
                  <div data-testid="admin-player-finance-workspace">
                    <a href={`/admin/finance?organization_id=lefteria_fc_academy&player_id=${encodeURIComponent(player.id)}#academy-fees`}
                      class="admin-secondary admin-player-finance-link" data-testid="admin-player-billing-link">Διαχείριση χρεώσεων & πληρωμών ›</a>
                    <AdminPlayerFinanceWorkspace playerId={player.id} {actorId} canWrite={allowFinanceWrite} onExpired={sessionExpired} onRevoked={accessRevoked}/>
                  </div>
                {/if}
                {#if inspectedGoals===player.id && allowGoalRead && currentGroup &&
                  currentGroups(player).includes(currentGroup)}
                  <div data-testid="admin-manager-player-goals-workspace">
                    <AdminPlayerDevelopmentGoals {owner} playerId={player.id}
                      playerName={player.name} {actorId} readOnly onExpired={sessionExpired} onRevoked={accessRevoked}/>
                  </div>
                {/if}
                {#if inspectedPlayer===player.id && allowPrivate && currentGroups(player).length>0}
                  <div data-testid="admin-player-individual-workspace">
                    {#key JSON.stringify([owner,actorId,player.id,allowEvaluationWrite])}
                      <AdminPlayerPrivateRecordsPanel {owner} playerId={player.id}
                        playerName={player.name} {actorId} allowCreate={allowEvaluationWrite} {allowGoalManagement}
                        section={player360Tab==='documents'?'documents':'development'}
                        onEditState={state=>{if(selectedPlayer360===player.id)pendingProfileEdits=state;}}
                        onExpired={sessionExpired} onRevoked={accessRevoked}/>
                    {/key}
                  </div>
                {/if}
                {#if player360Tab==='attendance' && allowPrivate && owner==='lefteria_fc_academy' && (allowAttendanceHistory||(canReadAttendance&&attendanceGroupChoices.length>0))}
                  <div class="admin-player-attendance-details" data-testid="admin-player-attendance-history">
                    {#if allowAttendanceHistory}
                      <AdminPlayerAttendanceHistory playerId={player.id} {actorId} refreshToken={attendanceHistoryRefresh}
                        onExpired={sessionExpired} onRevoked={accessRevoked}/>
                    {/if}
                    {#if canReadAttendance && attendanceGroupChoices.length>0}
                    {#if attendanceGroupChoices.length>1}
                      <label class="admin-player-attendance-group">Τμήμα παρουσιών
                        <select data-testid="player360-attendance-group" value={attendanceGroup??''} onchange={event=>{const id=event.currentTarget.value;attendanceGroupSelection=attendanceGroupChoices.includes(id)?id:null;}}>
                          <option value="">Επιλέξτε τμήμα</option>
                          {#each groups.filter(g=>attendanceGroupChoices.includes(g.id)) as g (g.id)}<option value={g.id}>{g.name}</option>{/each}
                        </select>
                      </label>
                    {/if}
                    {#if attendanceGroup}
                      {#key owner+':'+actorId+':'+player.id+':'+attendanceGroup}
                        <AdminGroupAttendancePanel groupId={attendanceGroup} {actorId}
                          canRead={canReadAttendance} canWrite={canWriteAttendance}
                          playerId={player.id} playerName={player.name} onAttendanceChanged={()=>attendanceHistoryRefresh++}/>
                      {/key}
                    {:else}<p class="admin-muted" role="status">Επιλέξτε τμήμα για να εμφανιστούν οι παρουσίες του παίκτη.</p>{/if}
                    {/if}
                  </div>
                {/if}
                  </div>
                </div>
              </section>
              {/key}
            {/if}
          </li>
        {/each}
      </ul>
      {#if !focusedPlayer360 && visiblePlayers.length===0}
        <p class="admin-muted" role="status" data-testid="admin-player-search-empty">Δεν υπάρχουν αποτελέσματα σε αυτή τη σελίδα.</p>
      {/if}
    {/if}
    {#if !focusedPlayer360}<nav class="admin-player-paging" aria-label="Σελίδες ρόστερ">
      <span>{page.total===0 ? 0 : offset+1}–{Math.min(offset+pageSize,page.total)} / {page.total}</span>
      <button type="button" class="admin-secondary" disabled={offset===0 || loading}
        onclick={()=>offset=Math.max(0,offset-pageSize)}>Προηγούμενη</button>
      <button type="button" class="admin-secondary" disabled={loading || offset+pageSize>=page.total}
        onclick={()=>offset+=pageSize}>Επόμενη</button>
    </nav>{/if}
  {/if}
</section>

<style>
  .admin-player-directory{margin:16px 0;border-radius:11px}
  .admin-player-directory.admin-player-directory-focused{padding:0;border:0;border-radius:0;background:transparent}
  .admin-player-directory h2{font-size:clamp(18px,1.7vw,23px)}
  .admin-player-filters{margin-top:16px;padding:13px;border:1px solid var(--admin-line);
    border-radius:9px;background:var(--admin-surface);display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:9px}
  .admin-player-filters label{display:grid;gap:7px;margin:0;color:var(--admin-muted);font-size:12px}
  .admin-player-filters input{min-height:42px;border-radius:6px}
  .admin-player-filters p{grid-column:1/-1;font-size:11px;margin:0;line-height:1.5}
  @media(max-width:670px){.admin-player-filters{grid-template-columns:1fr}}
  .admin-player-filter-count{margin-left:auto}
  .admin-player-columns{display:grid;grid-template-columns:1fr 1.5fr;gap:15px;
    padding:9px 0;border-top:1px solid var(--admin-line);color:var(--admin-info-ink);letter-spacing:.08em;font-size:10px}
  .admin-player-list li:hover{background:color-mix(in srgb, var(--admin-text) 2%, transparent)}
  .admin-player-identity{display:flex;gap:12px;min-width:0;align-items:center}
  .admin-player-identity>div{display:grid;gap:3px;min-width:0}
  .admin-player-identity small{font-size:10px;color:var(--admin-muted);overflow-wrap:anywhere}
  .admin-player-avatar{width:35px;height:35px;border-radius:50%;display:grid;
    place-items:center;flex:none;background:var(--admin-elevated);color:var(--admin-accent);font-size:14px;font-weight:700}
  .admin-player-team-label{color:var(--admin-info-ink)!important}

  .admin-player-individual-workspace{grid-column:1/-1;min-width:0;display:grid;gap:12px}
  .admin-player360{padding:0;background:var(--admin-surface)}
  .admin-player360-head,.admin-player360-identity{display:flex;align-items:center;gap:16px;min-width:0}
  .admin-player360-head{justify-content:space-between;flex-wrap:wrap;padding:16px 0 20px;border-block:1px solid var(--admin-line)}
  .admin-player360-identity{flex:1 1 280px}
  .admin-player360-identity>div{min-width:0;display:grid;gap:6px}
  .admin-player360-head h3,.admin-player360-head p{margin:0;overflow-wrap:anywhere}
  .admin-player360-head h3{font:800 clamp(26px,2.4vw,36px)/1.1 var(--admin-display);letter-spacing:-.02em}
  .admin-player360 .admin-player360-avatar{width:64px;height:64px;border-radius:var(--admin-radius);background:var(--admin-tint);color:var(--admin-accent);font:800 32px/1 var(--admin-display)}
  .admin-player360 .admin-player360-roster-status{display:flex;align-items:center;gap:8px;color:var(--admin-muted);font-size:12px}
  .admin-player360-roster-status::before{content:'';width:6px;height:6px;border-radius:50%;background:var(--admin-accent);flex:none}
  .admin-player360-layout{display:grid;grid-template-columns:minmax(0,1fr);gap:24px;min-width:0}
  .admin-player360-layout .admin-player360-tabs{display:grid;align-content:start;align-items:stretch;gap:16px;min-width:0;margin:0;padding:4px 0 16px;border-block-end:1px solid var(--admin-line)}
  .admin-player360-nav-group{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));align-content:start;gap:4px;min-width:0}
  .admin-player360-tabs .admin-player360-nav-heading{grid-column:1/-1;margin:0;padding:0 12px 4px;color:var(--admin-muted);font-size:12px;font-weight:700;letter-spacing:.04em}
  .admin-player360-layout .admin-player360-tabs button{font:600 15px/1.35 var(--admin-display);color:var(--admin-text);background:transparent;border:0;border-inline-start:2px solid transparent;border-radius:0;min-height:44px;min-width:0;padding:8px 12px;text-align:start;display:flex;align-items:center;justify-content:flex-start;cursor:pointer;overflow-wrap:anywhere}
  .admin-player360-layout .admin-player360-tabs .admin-player360-overview-link{font-weight:800;border-block:1px solid var(--admin-line)}
  .admin-player360-layout .admin-player360-tabs button:not(:disabled):hover{background:var(--admin-soft)}
  .admin-player360-layout .admin-player360-tabs button[aria-pressed=true]{color:var(--admin-accent);border-inline-start-color:var(--admin-accent);background:var(--admin-tint);box-shadow:none}
  .admin-player360-layout .admin-player360-tabs button:focus-visible{outline:2px solid var(--admin-accent);outline-offset:2px}
  .admin-player360-content{display:grid;gap:16px;align-content:start;min-width:0}
  .admin-player360-section-heading{font:700 22px/1.15 var(--admin-display);margin:0;padding-bottom:12px;border-bottom:1px solid var(--admin-line)}
  .admin-player360-summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,180px),1fr));gap:16px}
  .admin-player360-summary>div{display:grid;align-content:start;gap:8px;padding:8px 0 16px;border-bottom:1px solid var(--admin-line);min-width:0;overflow-wrap:anywhere}
  .admin-player360-summary span,.admin-player360-save-note{font-size:12px}
  .admin-player360-save-note{margin:0}
  @media(min-width:1200px){
    .admin-player360-layout{grid-template-columns:220px minmax(0,1fr)}
    .admin-player360-layout .admin-player360-tabs{border-block-end:0;border-inline-end:1px solid var(--admin-line);padding:4px 16px 0 0}
    .admin-player360-nav-group{grid-template-columns:minmax(0,1fr)}
  }
  @media(max-width:767px){
    .admin-player360-head{gap:12px;padding:12px 0 16px}
    .admin-player360-identity{gap:12px}
    .admin-player360 .admin-player360-avatar{width:48px;height:48px;font-size:26px}
    .admin-player360-layout{gap:16px}
    .admin-player360-layout .admin-player360-tabs{gap:12px}
  }
  .admin-player-attendance-group{display:grid;gap:6px;max-width:420px;margin-block:12px}.admin-player-attendance-group select{min-height:44px;width:100%}
  .admin-player360-open{min-height:44px}
  .admin-player-name-link{background:none;border:0;padding:4px 0;color:inherit;text-align:left;font:inherit;font-weight:700;cursor:pointer;overflow-wrap:anywhere;min-height:44px}
  .admin-player-name-link:hover,.admin-player-name-link:focus-visible{color:var(--admin-accent);text-decoration:underline}
  .admin-player-list>li.admin-player-focused{display:block;padding:0;border:0;background:transparent}
  .admin-player-focused>.admin-player360{width:100%;box-sizing:border-box}
  .admin-player-attendance-details{padding:13px;border:1px solid var(--admin-accent-border);background:var(--admin-surface)}
  .admin-player-attendance-details>summary{cursor:pointer;font-weight:800;color:var(--admin-accent);min-height:44px;display:flex;align-items:center}
  .admin-player-attendance-details>summary:focus-visible{outline:3px solid var(--admin-accent-border);outline-offset:3px}
  .admin-player-finance-link{display:inline-flex;align-items:center;min-height:44px;
    padding:9px 13px;border:1px solid var(--admin-accent-border);border-radius:7px;
    color:var(--admin-accent);font-size:13px;font-weight:700}
  .admin-player-finance-link:hover{background:color-mix(in srgb, var(--admin-accent) 13%, transparent);border-color:var(--admin-accent-border)}
  .admin-player-finance-link:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:3px}
  .admin-player-heading{display:flex;align-items:start;justify-content:space-between;flex-wrap:wrap;gap:12px}
  .admin-player-heading h2{margin:0 0 7px}
  .admin-player-heading .admin-muted{margin:0;max-width:80ch}
  .admin-player-total{display:flex;align-items:baseline;gap:10px;padding:14px 0}
  .admin-player-total strong{font-family:'Fira Sans Extra Condensed',sans-serif;color:var(--admin-accent);font-size:29px}
  .admin-player-total span{color:var(--admin-muted);font-size:12px}
  .admin-player-list{list-style:none;padding:0;margin:0}
  .admin-player-list li{display:grid;grid-template-columns:1fr 1.5fr;gap:15px;align-items:center;border-top:1px solid var(--admin-line);min-height:58px;padding:10px 0}
  .admin-player-list strong{font-size:14px;overflow-wrap:anywhere}
  .admin-player-list span{font-size:12px;color:var(--admin-muted);overflow-wrap:anywhere}
  .admin-player-actions{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:12px}
  .admin-player-editor{width:100%;display:grid;gap:9px;padding:12px;border:1px solid var(--admin-line);border-radius:10px}
  .admin-player-editor label,.admin-player-editor legend{font-size:12px;color:var(--admin-muted)}
  .admin-player-editor fieldset{border:0;padding:0;margin:0;display:grid;gap:7px;max-height:230px;overflow-y:auto}
  .admin-player-group-choice{display:flex;align-items:center;gap:9px}
  .admin-player-editor select{width:100%;max-width:410px}
  .admin-player-editor-buttons{display:flex;gap:8px;flex-wrap:wrap}
  .admin-player-error{color:var(--admin-error-ink)}
  .admin-player-paging{display:flex;align-items:center;justify-content:flex-end;gap:10px;flex-wrap:wrap;padding-top:15px}
  .admin-player-paging span{font-size:12px;color:var(--admin-muted);margin-right:auto}
  @media(max-width:600px){.admin-player-list li{grid-template-columns:1fr}.admin-player-columns{display:none}.admin-player-heading{display:grid}.admin-player-paging span{width:100%}}

  .admin-player-group-scope{display:flex;flex-wrap:wrap;gap:7px;margin:11px 0 8px}
  .admin-player-group-scope button{min-height:44px;padding:10px 14px;border:1px solid var(--admin-border);
    border-radius:5px;background:var(--admin-soft);color:var(--admin-text);cursor:pointer;
    font:800 14px 'Fira Sans Extra Condensed',sans-serif}
  .admin-player-group-scope button[aria-pressed=true]{background:var(--admin-gold);color:#080808;border-color:var(--admin-accent-border)}
  .admin-player-group-scope button:focus-visible{outline:3px solid var(--admin-accent-border);outline-offset:2px}
  .admin-player-group-scope button:disabled{opacity:.6;cursor:not-allowed}
  .admin-group-minimal-roster-note{font-size:11px;color:var(--admin-accent);line-height:1.4;max-width:30ch}
  .roster-search-actions{display:flex;flex-wrap:wrap;gap:8px;align-items:end}
  .admin-player-departure-link{display:grid;gap:8px;padding:12px;border:1px solid var(--admin-line);border-radius:8px}
  .admin-player-departure-link a{justify-self:start}
  .admin-player-transfer-review{display:grid;gap:8px;padding:12px;border:1px solid var(--admin-line);border-radius:8px}
  .admin-player-transfer-review p{margin:0;overflow-wrap:anywhere}
</style>
