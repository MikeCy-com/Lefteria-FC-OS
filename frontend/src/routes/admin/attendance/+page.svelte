<script lang="ts">
  import ChoiceSearch from '../../../lib/ui/ChoiceSearch.svelte';
  import {getContext,untrack,onMount} from 'svelte';
  import {browser} from '$app/env';
  import {page} from '$app/state';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminProgress from '../../../lib/admin/AdminProgress.svelte';
  import AdminFilterBar from '../../../lib/admin/AdminFilterBar.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import AdminScopedTrainingProgress from '../../../lib/admin/AdminScopedTrainingProgress.svelte';
  import {isAcademyScheduleGroupList as validGroups,isAcademyTrainingList as validSessions,
    type AdminRosterGroup as Group,type AcademyTrainingList as SessionList} from '../../../lib/admin/academy-schedule.ts';
  import {activeTraining,dailyTarget,validTrainingDay as dayValid,validTrainingId,verifiedMark} from '../../../lib/admin/daily-workspace.ts';
  import {summarizeAcademyAttendance} from '../../../lib/admin/attendance-summary.ts';

  type AttendanceStatus='present'|'absent'|null;
  type PlayerRow={
    player_id:string;name:string;rsvp:'going'|'not_going'|'maybe'|'no_response'|null;
    historical_attendance:AttendanceStatus;
    attendance:AttendanceStatus;
    attendance_source:'legacy_import'|'os_manager'|'not_recorded';
    version:number;
  };
  type Register={
    organization_id:'lefteria_fc_academy';event_id:string;title:string;day:string;
    is_cancelled:boolean;is_archived:boolean;writable:boolean;total:number;players:PlayerRow[];
  };
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const coachMode=$derived($auth.session?.user.role==='coach');
  const permitted=$derived($auth.status==='authenticated'&&$auth.session &&
    (['manager','super_admin'].includes($auth.session.user.role)||coachMode)&&
    hasAdminPermission($auth.session.user.permissions,coachMode?'attendance:read_assigned':'attendance:read')&&
    $auth.session.user.organizations.some(org=>org.id==='lefteria_fc_academy'));
  const canWrite=$derived(!!permitted&&$auth.session&&
    hasAdminPermission($auth.session.user.permissions,coachMode?'attendance:write_assigned':'attendance:write'));

  const access=$derived(permitted&&$auth.session?JSON.stringify([$auth.session.user.id,$auth.session.user.role,
    $auth.session.expires_at,$auth.session.user.permissions,$auth.session.user.organizations.map(org=>org.id)]):'');
  let visible=$state(false);
  let link=$state<ReturnType<typeof dailyTarget>>(null);
  let groups=$state<Group[]>([]);
  let groupId=$state('');
  let sessions=$state<SessionList|null>(null);
  let selected=$state<string|null>(null);
  let register=$state<Register|null>(null);
  let progressPlayer=$state<string|null>(null);
  const summary=$derived(register?summarizeAcademyAttendance(register.players):null);
  let athlete=$state('');
  let actual=$state<'all'|'pending'|'present'|'absent'>('all');
  let responseFilter=$state('all');
  let athleteInput=$state<HTMLInputElement>();
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{M}/gu,'').toLocaleUpperCase('el').trim();
  const needle=$derived(normalize(athlete));
  const visiblePlayers=$derived((register?.players??[]).filter(player=>
    (!needle||normalize(player.name).includes(needle))&&
    (responseFilter==='all'||(player.rsvp??'no_response')===responseFilter)&&
    (actual==='all'||(player.attendance??'pending')===actual)));
  $effect(()=>{
    void selected;void groupId;void access;
    athlete='';actual='all';responseFilter='all';notice='';
  });
  let start=$state('');
  let end=$state('');
  let loadingGroups=$state(false);
  let loadingSessions=$state(false);
  let loadingRegister=$state(false);
  let saving=$state<string|null>(null);
  let error=$state('');
  let notice=$state('');
  let groupReload=$state(0);
  let registerEpoch=0;
  let registerReload=$state(0);
  const idValid=(value:unknown):value is string=>
    typeof value==='string'&&value.length>=1&&value.length<=128&&!/[\x00-\x1f\x7f]/.test(value);
  const statuses:Record<Exclude<AttendanceStatus,null>,string>={
    present:'Παρόν',absent:'Απών'
  };
  const rsvp:Record<string,string>={
    going:'Θα έρθει',not_going:'Δεν θα έρθει',
    maybe:'Ίσως',no_response:'Χωρίς απάντηση'
  };
  function localDate(days:number):string {
    const now=new Date();
    now.setUTCDate(now.getUTCDate()+days);
    const parts=new Intl.DateTimeFormat('en-GB',{
      timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'
    }).formatToParts(now);
    const field=(type:string)=>parts.find(p=>p.type===type)?.value??'';
    return field('year')+'-'+field('month')+'-'+field('day');
  }
  onMount(()=>{
    const hide=()=>{visible=false;};
    const show=()=>{visible=!document.hidden;};
    document.addEventListener('visibilitychange',show);
    window.addEventListener('pagehide',hide);
    window.addEventListener('pageshow',show);
    show();
    return ()=>{
      registerEpoch++;
      document.removeEventListener('visibilitychange',show);
      window.removeEventListener('pagehide',hide);
      window.removeEventListener('pageshow',show);
    };
  });
  const base='/api/admin/academy/training';
  const scope='organization_id=lefteria_fc_academy';

  function validPlayer(value:unknown):value is PlayerRow {
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const x=value as Record<string,unknown>;
    return idValid(x.player_id)&&typeof x.name==='string'&&x.name.length<=200&&
      (x.rsvp===null||typeof x.rsvp==='string'&&Object.hasOwn(rsvp,x.rsvp))&&
      (x.historical_attendance===null||x.historical_attendance==='present'||x.historical_attendance==='absent')&&
      (x.attendance===null||x.attendance==='present'||x.attendance==='absent')&&
      ['os_manager','legacy_import','not_recorded'].includes(String(x.attendance_source))&&
      Number.isSafeInteger(x.version)&&(x.version as number)>=0&&(x.version as number)<=10000;
  }
  function validRegister(value:unknown,event:string):value is Register{
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const x=value as Record<string,unknown>;
    return x.organization_id==='lefteria_fc_academy'&&x.event_id===event&&
      typeof x.title==='string'&&x.title.length<=250&&dayValid(x.day)&&
      typeof x.is_cancelled==='boolean'&&typeof x.is_archived==='boolean'&&
      typeof x.writable==='boolean'&&
      Number.isSafeInteger(x.total)&&(x.total as number)>=0&&(x.total as number)<=200&&
      Array.isArray(x.players)&&x.players.length===x.total&&
      x.players.every(validPlayer)&&new Set(x.players.map(p=>p.player_id)).size===x.total;
  }

  let lastRoute='';
  $effect(()=>{
    const actor=access,coach=coachMode;
    const requestedGroup=page.url.searchParams.get('group_id');
    const params=page.url.searchParams;
    const route=JSON.stringify([actor,page.url.search]);
    const fresh=lastRoute!==route;
    void groupReload;
    const previous=untrack(()=>groupId);
    groups=[];groupId='';loadingGroups=false;error='';
    if(!browser||!actor||!visible){lastRoute='';link=null;return;}
    lastRoute=route;
    const explicit=params.has('day')||params.has('event_id');
    const target=dailyTarget(params);
    const malformed=params.getAll('group_id').length>1||explicit&&!target;
    if(fresh){
      start=target?.day??localDate(-90);
      end=target?.day??localDate(0);
    }
    link=null;
    loadingGroups=true;
    const controller=new AbortController();
    const current=()=>!controller.signal.aborted&&visible&&actor===access&&route===lastRoute;
    untrack(()=>{void(async()=>{
      try{
        const response=await fetch((coach?'/api/admin/academy/training/plans/assigned-groups':'/api/admin/football/audiences')+'?'+scope,
          {credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'},signal:controller.signal});
        if(!current())return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Η συνεδρία άλλαξε.');
        }
        if(!response.ok)throw new Error('Δεν είναι διαθέσιμα τα τμήματα.');
        const payload:unknown=await response.json();
        if(!current())return;
        if(!validGroups(payload))throw new Error('Μη επαληθευμένα τμήματα Ακαδημίας.');
        groups=payload.groups;
        const requested=groups.find(g=>g.id===requestedGroup);
        if(!fresh&&previous){
          groupId=groups.find(g=>g.id===previous)?.id??'';
          if(!groupId)error='Το τμήμα δεν είναι πλέον διαθέσιμο. Επίλεξε άλλο τμήμα.';
        }else if(malformed||requestedGroup!==null&&!requested){
          error='Ο σύνδεσμος δεν αντιστοιχεί σε διαθέσιμη προπόνηση. Επίλεξε τμήμα.';
        }else{
          link=target;
          groupId=requested?.id??groups[0]?.id??'';
        }
      }catch(e){
        if(current()){groups=[];groupId='';error=e instanceof Error?e.message:'Σφάλμα τμημάτων.';}
      }finally{if(current())loadingGroups=false;}
    })();});
    return()=>controller.abort();
  });

  $effect(()=>{
    const actor=access,group=groupId,from=start,to=end;
    const target=untrack(()=>link);
    selected=null;register=null;sessions=null;loadingSessions=false;
    if(!browser||!visible||!actor||!idValid(group)||!groups.some(g=>g.id===group)||
      !dayValid(from)||!dayValid(to)||from>to)return;
    const controller=new AbortController();
    const current=()=>!controller.signal.aborted&&visible&&actor===access&&groupId===group&&start===from&&end===to;
    loadingSessions=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const params=new URLSearchParams({
          organization_id:'lefteria_fc_academy',
          group_id:group,start:from,end:to
        });
        const response=await fetch(base+'?'+params,{
          credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'},signal:controller.signal
        });
        if(!current())return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Η συνεδρία άλλαξε.');
        }
        if(!response.ok)throw new Error('Οι προπονήσεις δεν είναι ακόμη διαθέσιμες.');
        const payload:unknown=await response.json();
        if(!current())return;
        if(!validSessions(payload,group,from,to)||payload.sessions.length!==payload.total||
          !payload.sessions.every(row=>validTrainingId(row.id)))throw new Error('Μη επαληθευμένο ημερολόγιο.');
        sessions=payload;
        if(target&&target.group===group&&from===target.day&&to===target.day){
          selected=activeTraining(payload,target);
          if(!selected)error='Η προπόνηση μετακινήθηκε, ακυρώθηκε ή δεν είναι διαθέσιμη για αυτό το τμήμα.';
        }
        link=null;
      }catch(e){
        if(current()){sessions=null;error=e instanceof Error?e.message:'Σφάλμα προπονήσεων.';}
      }finally{if(current())loadingSessions=false;}
    })();});
    return()=>controller.abort();
  });

  const selectedSession=$derived(sessions?.group_id===groupId&&sessions.from===start&&sessions.to===end
    ?sessions.sessions.find(row=>row.id===selected):undefined);
  $effect(()=>{
    const actor=access,event=selectedSession?.id,day=selectedSession?.day;
    void registerReload;
    const epoch=++registerEpoch;
    register=null;progressPlayer=null;loadingRegister=false;saving=null;
    if(!browser||!visible||!actor||!validTrainingId(event))return;
    const controller=new AbortController();
    const current=()=>!controller.signal.aborted&&epoch===registerEpoch&&visible&&actor===access&&selectedSession?.id===event;
    loadingRegister=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const response=await fetch(base+'/'+encodeURIComponent(event)+
          '/attendance?'+scope,{
          credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'},signal:controller.signal
        });
        if(!current())return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Τα δικαιώματα άλλαξαν.');
        }
        if(!response.ok)throw new Error('Το παρουσιολόγιο δεν είναι διαθέσιμο.');
        const payload:unknown=await response.json();
        if(!current())return;
        if(!validRegister(payload,event)||payload.day!==day||
           payload.writable&&(payload.is_cancelled||payload.is_archived||payload.day>localDate(0)))
          throw new Error('Μη επαληθευμένο παρουσιολόγιο.');
        register=payload;
      }catch(e){
        if(current()){register=null;error=e instanceof Error?e.message:'Σφάλμα παρουσιολογίου.';}
      }finally{if(current())loadingRegister=false;}
    })();});
    return()=>controller.abort();
  });

  async function mark(player:PlayerRow,status:'present'|'absent'){
    if(!canWrite||!browser||!visible||!selected||!register?.writable||register.is_cancelled||register.is_archived||
      register.day>localDate(0)||register.event_id!==selectedSession?.id||selectedSession.is_cancelled||
      selectedSession.is_archived||!register.players.includes(player)||saving)return;
    const actor=access,epoch=registerEpoch;
    const event=selected;const group=groupId;const expected=player.version;
    const current=()=>epoch===registerEpoch&&visible&&actor===access&&group===groupId&&
      selectedSession?.id===event&&canWrite;
    saving=player.player_id;notice='';error='';
    try{
      const response=await fetch(base+'/'+encodeURIComponent(event)+
        '/attendance?'+scope,{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({
          player_id:player.player_id,status,expected_version:expected
        })
      });
      if(!current())return;
      if(response.status===401||response.status===403){
        register=null;
        void auth.bootstrap();
        error='Η συνεδρία ή οι αναθέσεις άλλαξαν.';
        return;
      }
      if(response.status===409){
        notice='Κάποιος άλλαξε ήδη την παρουσία. Έλεγξε τα νέα στοιχεία πριν συνεχίσεις.';
      }else{
        if(!response.ok||!verifiedMark(await response.json(),event,player.player_id,status,expected))
          throw new Error('Δεν επιβεβαιώθηκε η καταχώριση.');
        if(!current())return;
        notice=player.name+' · '+statuses[status];
      }
    }catch{
      if(current())notice='Δεν επιβεβαιώθηκε η καταχώριση. Έλεγξε το ανανεωμένο παρουσιολόγιο.';
    }finally{
      if(current()){
        saving=null;
        // A conflict or lost response requires a fresh read, never a repeated write.
        if(register)registerReload++;
      }
    }
  }
</script>

{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="attendance"
    busy={$auth.busy} onLogout={()=>void auth.logout()}>
    {#if permitted}
      <div class="academy-attendance" data-testid="admin-academy-attendance">
        <header class="admin-page-heading"><h1>Παρουσίες προπονήσεων</h1></header>
        <section class="admin-panel attendance-filters">
          <ChoiceSearch title="Τμήμα">
            <label>Τμήμα
              <select value={groupId} disabled={loadingGroups||!!saving||!groups.length}
                onchange={e=>{link=null;groupId=e.currentTarget.value;}} data-testid="attendance-group">
                {#if !groupId}<option value="">Επίλεξε τμήμα</option>{/if}
                {#each groups as group (group.id)}
                  <option value={group.id}>{group.name}</option>
                {/each}
              </select>
            </label>
          </ChoiceSearch>
          <label>Από <input type="date" disabled={!!saving} bind:value={start} onchange={()=>link=null}/></label>
          <label>Έως <input type="date" disabled={!!saving} bind:value={end} onchange={()=>link=null}/></label>
          <button class="admin-secondary" type="button"
            disabled={loadingGroups||!!saving}
            onclick={()=>{link=null;start=localDate(0);end=start;}}>Σήμερα</button>
          <button class="admin-secondary" type="button"
            disabled={loadingGroups||loadingSessions||!!saving}
            onclick={()=>groupReload++}>Ανανέωση</button>
        </section>
        {#if notice}<p class="attendance-notice" role="status">{notice}</p>{/if}
        {#if saving}<p role="status">Καταχώριση παρουσίας…</p>{/if}
        {#if error}<p role="alert" class="attendance-error">{error}</p>{/if}
        {#if start&&end&&start>end}
          <p role="alert" class="attendance-error">Η ημερομηνία έναρξης πρέπει να προηγείται ή να συμπίπτει με την ημερομηνία λήξης.</p>
        {:else if loadingGroups||loadingSessions}
          <section class="admin-panel" role="status">Φόρτωση προπονήσεων…</section>
        {:else if sessions}
          <section class="admin-panel">
            <h2>Ημερολόγιο προπονήσεων · {sessions.total}</h2>
            {#if sessions.sessions.length===0}
              <p>Δεν υπάρχουν επαληθευμένες προπονήσεις για αυτό το τμήμα.</p>
            {:else}
              <div class="attendance-events">
                {#each sessions.sessions as session (session.id)}
                  <button type="button"
                    class:selected={selected===session.id}
                    disabled={!!saving}
                    aria-pressed={selected===session.id}
                    onclick={()=>selected=session.id}
                    data-testid="attendance-session">
                    <strong>{session.title}</strong>
                    <span>{session.day}</span>
                    {#if session.is_cancelled||session.is_archived}
                      <span>Ακυρωμένη ή αρχειοθετημένη</span>
                    {/if}
                  </button>
                {/each}
              </div>
            {/if}
          </section>
        {:else if !loadingGroups&&!error}
          <section class="admin-panel">{!groups.length?'Δεν υπάρχουν διαθέσιμα τμήματα.':!groupId?'Επίλεξε τμήμα για να δεις τις προπονήσεις.':'Επίλεξε χρονικό διάστημα.'}</section>
        {/if}
        {#if loadingRegister}
          <section class="admin-panel" role="status">Φόρτωση παρουσιολογίου…</section>
        {:else if selected&&!register&&error}
          <button class="admin-secondary" type="button" onclick={()=>registerReload++}>Επανάληψη φόρτωσης παρουσιών</button>
        {:else if register}
          <section class="admin-panel attendance-register">
            <div class="attendance-register-head">
              <div><h2>{register.title}</h2>
                <p>{register.day} · {register.total} επιτρεπόμενοι αθλητές</p></div>
              <button class="admin-secondary" disabled={!!saving} onclick={()=>registerReload++}
                type="button">Ανανέωση παρουσιών</button>
            </div>
            {#if summary}
              <section class="attendance-summary" aria-label="Σύνοψη συμμετοχής και πραγματικής παρουσίας" data-testid="attendance-rsvp-summary">
                <AdminProgress label="Καταχωρίσεις παρουσίας" value={summary.actual.present+summary.actual.absent} total={summary.total}/>
                <AdminFilterBar label="Πραγματική παρουσία" selected={actual} disabled={!summary.total||!!saving}
                  items={[{id:'all',label:'Όλοι',count:summary.total},
                    {id:'pending',label:'Εκκρεμούν',count:summary.actual.not_recorded},
                    {id:'present',label:'Παρόντες',count:summary.actual.present},
                    {id:'absent',label:'Απόντες',count:summary.actual.absent}] as const}
                  onSelect={id=>actual=id}/>
                <div class="answers">
                  <strong>Δηλώσεις συμμετοχής</strong>
                  <span>Θα έρθει · {summary.responses.going}</span>
                  <span>Δεν θα έρθει · {summary.responses.not_going}</span>
                  <span>Ίσως · {summary.responses.maybe}</span>
                  <span>Χωρίς απάντηση · {summary.responses.no_response}</span>
                </div>
              </section>
              <p class="attendance-summary-note">Η δήλωση συμμετοχής δεν υποκαθιστά την επιβεβαιωμένη φυσική παρουσία.</p>
            {/if}
            {#if !register.writable||selectedSession?.is_archived||selectedSession?.is_cancelled}
              <p class="attendance-warning">Η προπόνηση είναι μελλοντική,
                ακυρωμένη ή αρχειοθετημένη. Η παρουσία δεν μπορεί
                να τροποποιηθεί.</p>
            {/if}
            {#if register.players.length}
              <div class="athlete-filter">
                <label>Αναζήτηση αθλητή
                  <input type="search" bind:this={athleteInput} bind:value={athlete} placeholder="Όνομα ή επώνυμο" maxlength="160"/>
                </label>
                <label>Δήλωση συμμετοχής
                  <select bind:value={responseFilter} data-testid="attendance-rsvp-filter">
                    <option value="all">Όλες οι απαντήσεις</option>
                    {#each Object.entries(rsvp) as [key,label]}
                      <option value={key}>{label}</option>
                    {/each}
                  </select>
                </label>
                {#if athlete||actual!=='all'||responseFilter!=='all'}
                  <button type="button" class="admin-secondary"
                    onclick={()=>{athlete='';actual='all';responseFilter='all';athleteInput?.focus();}}>Καθαρισμός</button>
                {/if}
              </div>
              <p role="status" class="attendance-count">
                {visiblePlayers.length?visiblePlayers.length+' από '+register.players.length+' στη λίστα':
                  actual==='pending'&&summary?.actual.not_recorded===0?'Η καταχώριση ολοκληρώθηκε για όλους.':
                  'Δεν βρέθηκαν αθλητές με αυτά τα φίλτρα.'}
              </p>
            {:else}
              <p role="status">Δεν υπάρχουν διαθέσιμοι αθλητές στο παρουσιολόγιο.</p>
            {/if}
            <ul class="attendance-players">
              {#each visiblePlayers as player (player.player_id)}
                <li>
                  <div class="attendance-player">
                    <strong>{player.name}</strong>
                    <span>RSVP: {rsvp[player.rsvp??'no_response']} ·
                      Παρουσία: {player.attendance?statuses[player.attendance]:'Χωρίς καταχώριση'}</span>
                    {#if player.attendance_source==='legacy_import'}
                      <small>Ιστορική παρουσία από την αρχική εισαγωγή</small>
                    {:else if player.attendance_source==='os_manager'}
                      <small>Καταχώριση διαχείρισης · έκδοση {player.version}</small>
                    {/if}
                  </div>
                  {#if coachMode&&$auth.session&&hasAdminPermission($auth.session.user.permissions,'training:read_assigned')&&groups.some(g=>g.id===groupId)}
                    <button class="admin-secondary" type="button" aria-expanded={progressPlayer===player.player_id}
                      onclick={()=>progressPlayer=progressPlayer===player.player_id?null:player.player_id} data-testid="coach-training-progress-toggle">Training Hub</button>
                    {#if progressPlayer===player.player_id}
                      {#key $auth.session.user.id+':'+groupId+':'+selected+':'+player.player_id}
                        <AdminScopedTrainingProgress playerId={player.player_id} {groupId} actorId={$auth.session.user.id} scope="group" onExpired={()=>void auth.bootstrap()}/>
                      {/key}
                    {/if}
                  {/if}
                  {#if canWrite&&register.writable}
                    <div class="attendance-actions">
                      <button type="button" disabled={saving!==null||selectedSession?.is_archived||selectedSession?.is_cancelled}
                        class:chosen={player.attendance==='present'}
                        aria-pressed={player.attendance==='present'} aria-label={'Παρόν · '+player.name}
                        onclick={()=>void mark(player,'present')}
                        data-testid="attendance-present">Παρόν</button>
                      <button type="button" disabled={saving!==null||selectedSession?.is_archived||selectedSession?.is_cancelled}
                        class:chosen={player.attendance==='absent'}
                        aria-pressed={player.attendance==='absent'} aria-label={'Απών · '+player.name}
                        onclick={()=>void mark(player,'absent')}
                        data-testid="attendance-absent">Απών</button>
                    </div>
                  {/if}
                </li>
              {/each}
            </ul>
          </section>
        {/if}
      </div>
    {:else}
      <section class="admin-panel" data-testid="attendance-denied">
        <h1>Δεν έχετε δικαίωμα πρόσβασης στο παρουσιολόγιο της Ακαδημίας.</h1>
        <a href="/admin">Επιστροφή στη διαχείριση</a>
      </section>
    {/if}
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'}
    busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  .academy-attendance{width:100%;max-width:none;min-width:0}.academy-attendance h1{margin:0}
  .attendance-filters,.athlete-filter{display:flex;gap:12px;flex-wrap:wrap;align-items:end;margin-bottom:14px}
  .attendance-filters label,.athlete-filter label{display:grid;gap:7px;color:var(--admin-muted);font-size:12px;min-width:0;flex:1 1 152px}
  .attendance-filters label:first-child,.athlete-filter label:first-child{flex-grow:2;flex-basis:218px}
  .attendance-filters :is(input,select),.athlete-filter :is(input,select){min-width:0;width:100%;min-height:44px}
  .athlete-filter{border-top:1px solid var(--admin-line);padding-top:16px;margin-top:18px}
  .attendance-count{font-size:13px;font-weight:600;color:var(--admin-accent);margin-bottom:10px}
  .attendance-notice{color:var(--admin-text);overflow-wrap:anywhere}.attendance-error{color:var(--admin-error-ink)}
  .attendance-events{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,190px),1fr));gap:10px}
  .attendance-events button{border:1px solid var(--admin-line);background:var(--admin-surface);color:inherit;
    border-radius:3px;display:grid;text-align:left;gap:5px;padding:12px 14px;cursor:pointer;overflow-wrap:anywhere}
  .attendance-events button:hover{border-color:var(--admin-accent-border)}
  .attendance-events button.selected{border-color:var(--admin-accent);background:var(--admin-tint);box-shadow:inset 3px 0 var(--admin-accent)}
  .attendance-events button.selected strong{color:var(--admin-accent)}
  .attendance-events button span{font-size:12px;color:var(--admin-muted)}
  .attendance-register{margin-top:16px}
  .attendance-register-head{display:flex;flex-wrap:wrap;justify-content:space-between;gap:12px}
  .attendance-register-head h2{margin:0}.attendance-register-head p{font-size:13px;color:var(--admin-muted)}
  .attendance-warning{color:var(--admin-warning-ink)}
  .attendance-summary{display:grid;grid-template-columns:minmax(0,1fr);gap:12px;margin:14px 0 6px}
  .answers{display:flex;gap:4px 16px;flex-wrap:wrap;font-size:.875rem;font-variant-numeric:tabular-nums}
  .answers strong{color:var(--admin-accent)}
  .attendance-summary-note{font-size:.8125rem;color:var(--admin-muted);margin:0}
  .attendance-players{list-style:none;margin:0;padding:0}
  .attendance-players li{display:flex;justify-content:space-between;flex-wrap:wrap;
    gap:12px;align-items:center;border-top:1px solid var(--admin-line);padding:16px 0}
  .attendance-player{display:grid;gap:6px;min-width:0;overflow-wrap:anywhere}
  .attendance-player span,.attendance-player small{font-size:12px;color:var(--admin-muted)}
  .attendance-actions{display:flex;gap:8px;flex-wrap:wrap}
  .attendance-actions button{border:1px solid var(--admin-border);color:var(--admin-text);padding:9px 13px;
    min-height:44px;border-radius:3px;background:transparent;cursor:pointer}
  .attendance-actions button.chosen{background:var(--admin-tint);border-color:var(--admin-accent-border);color:var(--admin-accent)}
  .attendance-actions button:disabled{opacity:.55;cursor:not-allowed}
  @media(max-width:620px){
    .answers{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:4px 8px}
    .answers strong,.attendance-player{grid-column:1/-1}
    .attendance-players li{display:grid;grid-template-columns:auto 1fr;gap:8px}
    .attendance-actions{justify-self:end;flex-wrap:nowrap}
    .attendance-actions button{padding-inline:10px}
    .attendance-players li>button{padding-inline:6px;max-width:100%;overflow-wrap:anywhere}
    .attendance-filters{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}
    .attendance-filters label:first-child{grid-column:1/-1}
    .attendance-filters button{min-width:0;min-height:44px;padding-inline:6px;overflow-wrap:anywhere}
    .attendance-filters input{padding-inline:6px}
    .athlete-filter button{flex-grow:1}
  }
  @media(max-width:374px){
    .attendance-filters{grid-template-columns:minmax(0,1fr)}
    .attendance-actions{grid-column:1/-1;justify-self:stretch}
    .attendance-actions button{flex:1}
  }
</style>
