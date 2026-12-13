<script lang="ts">
  import {getContext,untrack,onMount} from 'svelte';
  import {browser} from '$app/env';
  import {page} from '$app/state';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import AdminScopedTrainingProgress from '../../../lib/admin/AdminScopedTrainingProgress.svelte';
  import {summarizeAcademyAttendance} from '../../../lib/admin/attendance-summary.ts';

  type Group={id:string;name:string;kind:'academy_group';active_players:number};
  type GroupDirectory={
    organization_id:'lefteria_fc_academy';ready:true;groups:Group[];
  };
  type Session={id:string;day:string;title:string;is_cancelled:boolean;is_archived:boolean};
  type SessionList={
    organization_id:'lefteria_fc_academy';group_id:string;
    from:string;to:string;total:number;sessions:Session[];
  };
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
    $auth.session.user.organizations.some(org=>org.id==='lefteria_fc_academy') &&
    hasAdminPermission($auth.session.user.permissions,coachMode?'attendance:read_assigned':'attendance:read'));
  const canWrite=$derived(!!permitted&&$auth.session&&
    hasAdminPermission($auth.session.user.permissions,coachMode?'attendance:write_assigned':'attendance:write'));

  let groups=$state<Group[]>([]);
  let groupId=$state('');
  let sessions=$state<SessionList|null>(null);
  let selected=$state<string|null>(null);
  let register=$state<Register|null>(null);
  let progressPlayer=$state<string|null>(null);
  const summary=$derived(register?summarizeAcademyAttendance(register.players):null);
  let athlete=$state('');
  let actual=$state('all');
  let athleteInput=$state<HTMLInputElement>();
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{M}/gu,'').toLocaleUpperCase('el').trim();
  const needle=$derived(normalize(athlete));
  const visiblePlayers=$derived((register?.players??[]).filter(player=>
    (!needle||normalize(player.name).includes(needle))&&
    (actual==='all'||(player.attendance??'pending')===actual)));
  $effect(()=>{
    void selected;void groupId;void $auth.session?.user.id;
    athlete='';actual='all';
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
  let sessionReload=$state(0);
  let registerReload=$state(0);
  const idValid=(value:unknown):value is string=>
    typeof value==='string'&&value.length>=1&&value.length<=128&&!/[\x00-\x1f\x7f]/.test(value);
  const dayValid=(value:unknown):value is string=>
    typeof value==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(value);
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
    start=localDate(-90);
    end=localDate(0);
  });
  const base='/api/admin/academy/training';
  const scope='organization_id=lefteria_fc_academy';

  function validGroups(value:unknown):value is GroupDirectory{
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const x=value as Record<string,unknown>;
    return x.organization_id==='lefteria_fc_academy'&&x.ready===true&&
      Array.isArray(x.groups)&&x.groups.length<=150&&x.groups.every((g:unknown)=>{
        if(!g||typeof g!=='object'||Array.isArray(g))return false;
        const row=g as Record<string,unknown>;
        return idValid(row.id)&&typeof row.name==='string'&&row.name.length<=200&&
          row.kind==='academy_group'&&Number.isInteger(row.active_players);
      });
  }
  function validSessions(value:unknown,group:string,from:string,to:string):
    value is SessionList {
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const x=value as Record<string,unknown>;
    return x.organization_id==='lefteria_fc_academy'&&
      x.group_id===group&&x.from===from&&x.to===to&&
      Number.isSafeInteger(x.total)&&(x.total as number)>=0&&(x.total as number)<=500&&
      Array.isArray(x.sessions)&&x.sessions.length<=500&&x.sessions.every((s:unknown)=>{
        if(!s||typeof s!=='object'||Array.isArray(s))return false;
        const row=s as Record<string,unknown>;
        return idValid(row.id)&&dayValid(row.day)&&
          typeof row.title==='string'&&row.title.length<=250&&
          typeof row.is_cancelled==='boolean'&&typeof row.is_archived==='boolean';
      });
  }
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
      Array.isArray(x.players)&&x.players.length<=200&&
      x.players.every(validPlayer);
  }

  $effect(()=>{
    const actor=$auth.session?.user.id;
    const allowed=permitted,coach=coachMode;
    const requestedGroup=page.url.searchParams.get('group_id');
    void groupReload;void actor;
    let active=true;
    if(!browser||!allowed){groups=[];groupId='';return;}
    loadingGroups=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const response=await fetch((coach?'/api/admin/academy/training/plans/assigned-groups':'/api/admin/football/audiences')+'?'+scope,
          {credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'}});
        if(!active)return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Η συνεδρία άλλαξε.');
        }
        if(!response.ok)throw new Error('Δεν είναι διαθέσιμα τα τμήματα.');
        const payload:unknown=await response.json();
        if(!validGroups(payload))throw new Error('Μη επαληθευμένα τμήματα Ακαδημίας.');
        if(active){
          groups=payload.groups;
          if(!groups.some(g=>g.id===groupId))
            groupId=groups.find(g=>g.id===requestedGroup)?.id??groups[0]?.id??'';
        }
      }catch(e){
        if(active){groups=[];groupId='';error=e instanceof Error?e.message:'Σφάλμα τμημάτων.';}
      }finally{if(active)loadingGroups=false;}
    })();});
    return()=>{active=false;};
  });

  $effect(()=>{
    const actor=$auth.session?.user.id;
    const allowed=permitted;const group=groupId;const from=start;const to=end;
    void sessionReload;void actor;
    let active=true;
    selected=null;register=null;sessions=null;loadingSessions=false;
    if(!browser||!allowed||!idValid(group)||!dayValid(from)||!dayValid(to)||
      from>to)return;
    loadingSessions=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const params=new URLSearchParams({
          organization_id:'lefteria_fc_academy',
          group_id:group,start:from,end:to
        });
        const response=await fetch(base+'?'+params,{
          credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'}
        });
        if(!active)return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Η συνεδρία άλλαξε.');
        }
        if(!response.ok)throw new Error('Οι προπονήσεις δεν είναι ακόμη διαθέσιμες.');
        const payload:unknown=await response.json();
        if(!validSessions(payload,group,from,to))throw new Error('Μη επαληθευμένο ημερολόγιο.');
        if(active)sessions=payload;
      }catch(e){
        if(active){sessions=null;error=e instanceof Error?e.message:'Σφάλμα προπονήσεων.';}
      }finally{if(active)loadingSessions=false;}
    })();});
    return()=>{active=false;};
  });

  $effect(()=>{
    const actor=$auth.session?.user.id;
    const allowed=permitted;const event=selected;
    void registerReload;void actor;
    let active=true;
    register=null;progressPlayer=null;loadingRegister=false;
    if(!browser||!allowed||!idValid(event))return;
    loadingRegister=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const response=await fetch(base+'/'+encodeURIComponent(event)+
          '/attendance?'+scope,{
          credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'}
        });
        if(!active)return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Τα δικαιώματα άλλαξαν.');
        }
        if(!response.ok)throw new Error('Το παρουσιολόγιο δεν είναι διαθέσιμο.');
        const payload:unknown=await response.json();
        if(!validRegister(payload,event))throw new Error('Μη επαληθευμένο παρουσιολόγιο.');
        if(active)register=payload;
      }catch(e){
        if(active){register=null;error=e instanceof Error?e.message:'Σφάλμα παρουσιολογίου.';}
      }finally{if(active)loadingRegister=false;}
    })();});
    return()=>{active=false;};
  });

  async function mark(player:PlayerRow,status:'present'|'absent'){
    if(!canWrite||!browser||!selected||!register?.writable||
      !register.players.some(p=>p.player_id===player.player_id)||saving)return;
    const actor=$auth.session?.user.id;
    const event=selected;const group=groupId;const expected=player.version;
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
      if($auth.session?.user.id!==actor||selected!==event||
         groupId!==group||!canWrite)return;
      if(response.status===401||response.status===403){
        void auth.bootstrap();throw new Error('Η συνεδρία ή οι αναθέσεις άλλαξαν.');
      }
      if(response.status===409){
        registerReload++;throw new Error('Άλλαξε ήδη η παρουσία. Ελέγξτε τα νέα στοιχεία.');
      }
      if(!response.ok)throw new Error('Η παρουσία δεν καταχωρίστηκε.');
      const payload:unknown=await response.json();
      if(!payload||typeof payload!=='object'||Array.isArray(payload)||
        !('event_id' in payload)||payload.event_id!==event||
        !('player_id' in payload)||payload.player_id!==player.player_id||
        !('status' in payload)||payload.status!==status||
        !('version' in payload)||!Number.isInteger(payload.version)||
        !('changed' in payload)||typeof payload.changed!=='boolean')
        throw new Error('Μη επαληθευμένη καταχώριση παρουσίας.');
      notice='Η παρουσία καταχωρίστηκε ή είχε ήδη επιβεβαιωθεί.';
      registerReload++;
    }catch(e){error=e instanceof Error?e.message:'Η παρουσία δεν καταχωρίστηκε.';}
    finally{saving=null;}
  }
</script>

{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="attendance"
    busy={$auth.busy} onLogout={()=>void auth.logout()}>
    {#if permitted}
      <div class="academy-attendance" data-testid="admin-academy-attendance">
        <header class="admin-workspace-intro">
          <h1>Παρουσίες προπονήσεων</h1>
          <p class="admin-muted">Η πραγματική παρουσία καταχωρίζεται χωριστά από τις απαντήσεις συμμετοχής των γονέων.</p>
        </header>
        <section class="admin-panel attendance-filters">
          <label>Τμήμα
            <select value={groupId} disabled={loadingGroups}
              onchange={e=>groupId=e.currentTarget.value} data-testid="attendance-group">
              {#each groups as group (group.id)}
                <option value={group.id}>{group.name}</option>
              {/each}
            </select>
          </label>
          <label>Από <input type="date" bind:value={start}/></label>
          <label>Έως <input type="date" bind:value={end}/></label>
          <button class="admin-secondary" type="button"
            disabled={loadingGroups||loadingSessions}
            onclick={()=>{groupReload++;sessionReload++;}}>Ανανέωση</button>
        </section>
        {#if notice}<p class="attendance-notice" role="status">{notice}</p>{/if}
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
        {:else if !loadingGroups}
          <section class="admin-panel">Δεν υπάρχει διαθέσιμο επαληθευμένο πρόγραμμα.</section>
        {/if}
        {#if loadingRegister}
          <section class="admin-panel" role="status">Φόρτωση παρουσιολογίου…</section>
        {:else if register}
          <section class="admin-panel attendance-register">
            <div class="attendance-register-head">
              <div><h2>{register.title}</h2>
                <p>{register.day} · {register.total} επιτρεπόμενοι αθλητές</p></div>
              <button class="admin-secondary" onclick={()=>registerReload++}
                type="button">Ανανέωση παρουσιών</button>
            </div>
            {#if summary}
              <section class="attendance-summary" aria-label="Σύνοψη συμμετοχής και πραγματικής παρουσίας" data-testid="attendance-rsvp-summary">
                <div><h3>Απαντήσεις συμμετοχής (RSVP)</h3>
                  <p>Θα έρθει: <strong>{summary.responses.going}</strong></p>
                  <p>Δεν θα έρθει: <strong>{summary.responses.not_going}</strong></p>
                  <p>Ίσως: <strong>{summary.responses.maybe}</strong></p>
                  <p>Χωρίς απάντηση: <strong>{summary.responses.no_response}</strong></p>
                </div>
                <div><h3>Πραγματική παρουσία</h3>
                  <p>Παρόντες: <strong>{summary.actual.present}</strong></p>
                  <p>Απόντες: <strong>{summary.actual.absent}</strong></p>
                  <p>Χωρίς καταχώριση: <strong>{summary.actual.not_recorded}</strong></p>
                </div>
              </section>
              <p class="attendance-summary-note">Η δήλωση συμμετοχής δεν υποκαθιστά την επιβεβαιωμένη φυσική παρουσία.</p>
            {/if}
            {#if !register.writable}
              <p class="attendance-warning">Η προπόνηση είναι μελλοντική,
                ακυρωμένη ή αρχειοθετημένη. Η παρουσία δεν μπορεί
                να τροποποιηθεί.</p>
            {/if}
            {#if register.players.length}
              <div class="athlete-filter">
                <label>Αναζήτηση αθλητή
                  <input type="search" bind:this={athleteInput} bind:value={athlete} placeholder="Όνομα ή επώνυμο" maxlength="160"/>
                </label>
                <label>Πραγματική παρουσία
                  <select bind:value={actual}>
                    <option value="all">Όλοι οι αθλητές</option>
                    <option value="pending">Χωρίς καταχώριση</option>
                    <option value="present">Παρόντες</option>
                    <option value="absent">Απόντες</option>
                  </select>
                </label>
                {#if athlete||actual!=='all'}
                  <button type="button" class="admin-secondary"
                    onclick={()=>{athlete='';actual='all';athleteInput?.focus();}}>Καθαρισμός</button>
                {/if}
              </div>
              <p role="status" class="attendance-count">{visiblePlayers.length?visiblePlayers.length+' από '+register.players.length+' στη λίστα':'Δεν βρέθηκαν αθλητές με αυτά τα φίλτρα.'}</p>
            {:else}
              <p role="status">Δεν υπάρχουν διαθέσιμοι αθλητές στο παρουσιολόγιο.</p>
            {/if}
            <ul class="attendance-players">
              {#each visiblePlayers as player (player.player_id)}
                <li>
                  <div class="attendance-player">
                    <strong>{player.name}</strong>
                    <span>RSVP: {player.rsvp?rsvp[player.rsvp]:'—'} ·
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
                      <button type="button" disabled={saving!==null}
                        class:chosen={player.attendance==='present'}
                        aria-pressed={player.attendance==='present'} aria-label={'Παρόν · '+player.name}
                        onclick={()=>void mark(player,'present')}
                        data-testid="attendance-present">Παρόν</button>
                      <button type="button" disabled={saving!==null}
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
  .academy-attendance{width:100%;max-width:none;min-width:0}.academy-attendance h1{margin:0 0 12px}
  .attendance-filters,.athlete-filter{display:flex;gap:12px;flex-wrap:wrap;align-items:end;margin-bottom:14px}
  .attendance-filters label,.athlete-filter label{display:grid;gap:7px;color:var(--admin-muted);font-size:12px;min-width:0;flex:1 1 152px}
  .attendance-filters label:first-child,.athlete-filter label:first-child{flex-grow:2;flex-basis:218px}
  .attendance-filters :is(input,select),.athlete-filter :is(input,select){min-width:0;width:100%;min-height:44px}
  .athlete-filter{border-top:1px solid var(--admin-line);padding-top:16px;margin-top:18px}
  .attendance-count{font-size:13px;font-weight:600;color:var(--admin-accent);margin-bottom:10px}
  .attendance-notice{color:var(--admin-success-ink)}.attendance-error{color:var(--admin-error-ink)}
  .attendance-events{display:grid;grid-template-columns:repeat(auto-fit,minmax(190px,1fr));gap:10px}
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
  .attendance-summary{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;margin:14px 0}
  .attendance-summary>div{padding:15px;background:var(--admin-soft);border:1px solid var(--admin-line);border-radius:3px}
  .attendance-summary h3{margin:0 0 12px;color:var(--admin-accent);font-size:15px}
  .attendance-summary p{font-size:12px;color:var(--admin-muted);margin:7px 0;display:flex;justify-content:space-between;gap:10px}
  .attendance-summary strong{color:var(--admin-text)}
  .attendance-summary-note{font-size:12px;color:var(--admin-muted)}
  @media(max-width:580px){.attendance-summary{grid-template-columns:1fr}}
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
    .attendance-filters{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}
    .attendance-filters label:first-child,.attendance-filters button{grid-column:1/-1}
    .attendance-filters input{padding-inline:6px;font-size:13px}
    .athlete-filter button{flex-grow:1}
  }
  @media(max-width:374px){.attendance-filters{grid-template-columns:minmax(0,1fr)}}
</style>
