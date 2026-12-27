<script lang="ts">
  import {homeOwner} from '../management-scope.ts';
  import {onMount,tick,untrack} from 'svelte';
  import {readingInterrupted,watchActiveView} from '../../active-view';
  import type {Snippet} from 'svelte';
  import type {CoachFeedbackTargets} from '../coach-feedback-composer.ts';
  import type {GroupChatRoom} from '../group-chat.ts';
  import type {MobileRole,MobileTab} from '../navigation.ts';
  import {primaryTabs,tabNameFor,ROLE_NAMES} from '../navigation.ts';
  import type {MobileCalendar,MobileCalendarItem,AvailabilityStatus} from '../calendar.ts';
  import {clubToday,calendarWeekDays,CALENDAR_KIND_LABELS,formatCalendarDate,isCalendarKind} from '../calendar.ts';
  import {ROLE_HOME_SHORTCUTS,trustedRoleHomeEvents,trustedNextRoleMatch,
    isTrustedRoleHomeContext,trustedRoleHomeCancelledEvents,managementMonthReport,
    trustedPlayerTrainingResponsesNeeded} from '../role-home.ts';
  import './mobile-theme.css';
  import MobileIcon from './MobileIcon.svelte';
  import MobilePitchGraphic from './MobilePitchGraphic.svelte';
  import type { MobileAuthController } from '../controller.ts';
  import MobileFanClubFeed from './MobileFanClubFeed.svelte';
  import type {PlayerVerifiedMatchStatistics} from '../matchday.ts';
  import type {MobileIconName} from './component-types.ts';
  import { publicImages } from '../../public/images.ts';
  import type {ClubHomePreview} from '../club-home.ts';

  type HomeRole=Exclude<MobileRole,'parent'>;
  interface Props {
    playerPost?:Snippet;
    hasBottomNavigation?: boolean;
    fanController?: MobileAuthController;
    role:HomeRole;identityId:string;userName:string;
    avatarUrl?:string|null;playerStatistics?:PlayerVerifiedMatchStatistics[]|null;
    organizationId?:string|null;calendar:MobileCalendar|null;
    calendarStatus:'idle'|'loading'|'ready'|'error';calendarError:string|null;
    busy?:boolean;today?:string;
    clubHome?:ClubHomePreview|null;clubHomeLoading?:boolean;
    onRefreshCalendar?:(expected:MobileCalendar,signal:AbortSignal,idle:()=>boolean)=>Promise<boolean>;
    onLoadCalendar:(month:string)=>Promise<boolean>|boolean;
    onLoadGroupRooms?:()=>Promise<GroupChatRoom[]>;
    onLoadCoachRoster?:()=>Promise<CoachFeedbackTargets>;
    onOpenRoster?:()=>Promise<void>|void;
    onNavigate:(tab:MobileTab)=>Promise<void>|void;
    onRespond?:(item:MobileCalendarItem,status:AvailabilityStatus)=>Promise<boolean>|boolean;
  }
  let {role,fanController,playerPost,hasBottomNavigation = false,identityId,userName,avatarUrl=null,playerStatistics=null,organizationId=null,calendar,calendarStatus,
    calendarError,busy=false,today=clubToday(),clubHome=null,onLoadCalendar,onRefreshCalendar,onLoadGroupRooms,onLoadCoachRoster,onOpenRoster,onNavigate,onRespond}:Props=$props();
  const id=$props.id();
  const needsOrganization=$derived(role==='management'&&!organizationId);
  const contextIsCurrent=$derived(calendarStatus==='ready'&&role!=='fan'&&
    isTrustedRoleHomeContext(calendar,role,identityId,organizationId,today));
  const calendarUnavailable=$derived(calendarStatus==='error'||calendarStatus==='ready'&&!contextIsCurrent);
  const shortcuts=$derived(ROLE_HOME_SHORTCUTS[role]);
  const bottomTabs=$derived(primaryTabs(role));
  const cancellations=$derived(role==='fan'||!contextIsCurrent?[]:
    trustedRoleHomeCancelledEvents(calendar,role,identityId,organizationId,today));
  const nextMatch=$derived(role==='fan'||role==='management'||!contextIsCurrent?null:
    trustedNextRoleMatch(calendar,role,identityId,organizationId,today));
  const upcoming=$derived(role==='fan'||!contextIsCurrent?[]:
    trustedRoleHomeEvents(calendar,role,identityId,organizationId,today,5)
      .filter(event=>!nextMatch||event.id!==nextMatch.id||event.kind!==nextMatch.kind||
        event.organization_id!==nextMatch.organization_id)
      .slice(0,4));
  const moreCalendarPages=$derived(contextIsCurrent&&calendar?.next_offset!=null);

  const playerRsvp=$derived(role==='player'&&nextMatch&&calendar?.selected_player_id
    ?(nextMatch.responses.find(r=>r.player_id===calendar?.selected_player_id)?.status??null):null);
  const trainingResponsesNeeded=$derived(role==='player'&&contextIsCurrent&&onRespond
    ?trustedPlayerTrainingResponsesNeeded(calendar,identityId,today):[]);
  // Preserve pending training responses even when earlier fixtures fill the home preview.
  const trainingRows=$derived.by(()=>{
    if(role!=='player' && role!=='coach')return [];
    const visible=upcoming.filter(event=>event.kind==='training');
    return [...visible,...trainingResponsesNeeded.filter(event=>!visible.includes(event))];
  });
  const agendaRows=$derived(role==='player'||role==='coach' ? upcoming.filter(event=>event.kind!=='training') : upcoming);
  const showAgenda=$derived(agendaRows.length>0 || moreCalendarPages || !nextMatch && (role!=='coach' || !trainingRows.length));
  function detailHref(item:MobileCalendarItem){
    if(!isCalendarKind(item.kind)||!/^[A-Za-z0-9_-]{1,128}$/.test(item.id)||
      calendar?.items.filter(other=>other.kind===item.kind&&other.id===item.id).length!==1)return null;
    return '/app/'+item.kind+'/'+encodeURIComponent(item.id);
  }
  let coachRosterCount=$state<number|null>(null);
  const rosterSize = $derived(coachRosterCount === null ? null :
    coachRosterCount === 1 ? '1 παίκτης' : coachRosterCount + ' παίκτες');
  $effect(()=>{
    const read = onLoadCoachRoster;
    coachRosterCount = null;
    if (role !== 'coach' || !identityId || !read) return;
    let current = true;
    read().then(directory => {
      if (current) coachRosterCount = directory.items.length;
    }).catch(() => { /* The shortcut still opens the roster to verify or retry. */ });
    return () => { current = false; };
  });
  function followHomeLink(event:MouseEvent, open:(()=>Promise<void>|void)|undefined){
    if (busy || !open || event.button !== 0 || event.ctrlKey || event.metaKey ||
      event.shiftKey || event.altKey) return;
    event.preventDefault();
    void open();
  }
  let roomAttempt=$state(0);
  const roomScope=$derived(role==='coach' && identityId ? 'coach:'+identityId :
    role==='management' && identityId && organizationId ? 'management:'+identityId+':'+organizationId : null);
  let roomState=$state.raw<{scope:string;rooms:GroupChatRoom[];status:'ready'|'error'}|null>(null);
  const currentRooms=$derived(onLoadGroupRooms && roomScope && roomState?.scope===roomScope ? roomState : null);
  $effect(()=>{
    const scope=roomScope, owner=organizationId, managing=role==='management', read=onLoadGroupRooms;
    // A retry, organization change, account switch or unmount invalidates the outstanding read.
    void roomAttempt;
    roomState=null;
    if(!scope||!read)return;
    let current=true;
    read().then(rooms=>{
      if(!current)return;
      if(managing && rooms.some(room=>!homeOwner(owner,room.organization_id))){
        roomState={scope,rooms:[],status:'error'};
      }else{
        roomState={scope,rooms,status:'ready'};
      }
    }).catch(()=>{
      if(current)roomState={scope,rooms:[],status:'error'};
    });
    return ()=>{current=false;};
  });
  let loadedHomeMonth=$state.raw<MobileCalendar|null>(null);
  const completeHomeMonth=$derived(contextIsCurrent && calendar && loadedHomeMonth===calendar && calendar.next_offset===null ? calendar : null);
  const weeklyTrainingCount=$derived.by(()=>{
    const snapshot=completeHomeMonth;
    if(role!=='coach' || !snapshot) return null;
    const week=calendarWeekDays(today);
    // A month projection cannot count the portion of a week across its boundary.
    if(week.length!==7 || !week.every(day=>day.startsWith(snapshot.month))) return null;
    const sessions=snapshot.items.filter(item=>item.kind==='training' && !item.is_cancelled &&
      item.date<=week[6] && item.end_date>=week[0] &&
      (item.organization_id==='lefteria_fc' || item.organization_id==='lefteria_fc_academy'));
    return new Set(sessions.map(item=>item.organization_id+':'+item.id)).size;
  });
  const monthlyItems=$derived(completeHomeMonth &&
    completeHomeMonth.items.every(item=>role==='coach'
      ? item.organization_id==='lefteria_fc' || item.organization_id==='lefteria_fc_academy'
      : homeOwner(organizationId,item.organization_id))
    ? completeHomeMonth.items.filter(item=>!item.is_cancelled) : null);
  function monthlyCount(kind:'training'|'match'|'event'){
    return monthlyItems ? new Set(monthlyItems.filter(item=>item.kind===kind).map(item=>item.organization_id+':'+item.id)).size : null;
  }
  const managementMetrics=$derived([
    {label:'Προπονήσεις μήνα',value:monthlyCount('training'),icon:'calendar'},
    {label:'Ομάδες',value:currentRooms?.status==='ready' ? currentRooms.rooms.length : null,icon:'crest'},
    {label:'Αγώνες μήνα',value:monthlyCount('match'),icon:'trophy'},
    {label:'Εκδηλώσεις μήνα',value:monthlyCount('event'),icon:'news'}
  ] as const);
  const ownPlayer = $derived(role==='player' && contextIsCurrent ? calendar?.players[0] : null);
  const statistics = $derived(ownPlayer ? playerStatistics?.find(row =>
    row.player_id===ownPlayer.id && row.organization_id===ownPlayer.organization_id)?.statistics : null);
  const coachGroupLabel=$derived(currentRooms?.rooms.length===1 ? currentRooms.rooms[0].name :
    currentRooms?.rooms.length ? currentRooms.rooms.length+' ομάδες' : null);
  const shortcutIcons = {
    calendar:'calendar', hub:'grid', chat:'messages', announcements:'bell', profile:'user',
    squad:'users', teams:'users', financials:'wallet', matches:'trophy', news:'grid',
    team:'users', shop:'cart', potm:'trophy'
  } satisfies Record<(typeof ROLE_HOME_SHORTCUTS)[HomeRole][number], MobileIconName>;
  const showCoachMonth=$derived(role==='coach' && hasBottomNavigation && monthlyItems!==null);
  const primaryShortcuts=$derived.by(()=>{
    const candidates=role==='management' ? ['announcements','financials','calendar','teams'] as const
      : shortcuts.slice(0,hasBottomNavigation && role==='player' ? 5 : 4);
    if(!hasBottomNavigation) return candidates;
    // Coach training opens the filtered calendar, a different destination from the calendar tab.
    return candidates.filter(tab=>!bottomTabs.includes(tab) || role==='coach' && tab==='calendar');
  });
  const calendarScope=$derived(identityId+':'+role+':'+(organizationId??'')+':'+today.slice(0,7));
  const reportRows=[
    {kind:'training',label:'Προπονήσεις'}, {kind:'match',label:'Αγώνες'}, {kind:'event',label:'Εκδηλώσεις'}
  ] as const;
  const monthReport=$derived(role==='management' ?
    managementMonthReport(completeHomeMonth,identityId,organizationId,today) : null);
  let expandedReportScope=$state<string|null>(null);
  const reportExpanded=$derived(!!monthReport && expandedReportScope===calendarScope);
  $effect(()=>{
    if (!monthReport || expandedReportScope!==calendarScope) expandedReportScope=null;
  });
  onMount(()=>{
    if(role==='fan'||!onRefreshCalendar)return;
    return watchActiveView(async signal=>{
      const current=calendar, scope=calendarScope;
      const idle=()=>contextIsCurrent && scope===calendarScope && current===calendar &&
        !reportExpanded && !busy && !readingInterrupted();
      if(!current||!idle()||!onRefreshCalendar)return;
      const loaded=await onRefreshCalendar(current,signal,idle);
      if(loaded && !signal.aborted && (role==='coach'||role==='management')){
        await tick();
        if(!signal.aborted&&scope===calendarScope&&contextIsCurrent)loadedHomeMonth=calendar;
      }
    });
  });
  let requestedScope=$state('');
  const trainingCalendar='/app?tab=calendar&kind=training';
  async function refreshHomeCalendar(){
    const scope=calendarScope;
    loadedHomeMonth=null;
    const loaded=await onLoadCalendar(today.slice(0,7));
    // A detail screen also puts a single-item result in the calendar store.
    // Count only the full projection fetched for this role home.
    if((role==='coach' || role==='management') && loaded){
      await tick();
      if(calendarScope===scope && contextIsCurrent)loadedHomeMonth=calendar;
    }
  }
  $effect(()=>{
    if(role==='fan'||needsOrganization||busy||requestedScope===calendarScope)return;
    requestedScope=calendarScope;
    untrack(()=>{void refreshHomeCalendar();});
  });
</script>
{#snippet trainingIcon(size:number)}
  <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
    <path d="m3 19 8.1-16.4a1 1 0 0 1 1.8 0L21 19M3 19c0 1.66 4.03 3 9 3s9-1.34 9-3-4.03-3-9-3-9 1.34-9 3Z"/>
  </svg>
{/snippet}
{#snippet coachTrainingShortcut()}
  <a class="shortcut" data-testid="coach-home-training-filter" href={busy ? undefined : trainingCalendar} aria-disabled={busy}>
    {@render trainingIcon(19)}
    <strong>Προπόνηση</strong><small class="shortcut-detail">{weeklyTrainingCount===null ? 'Πρόγραμμα ομάδας' : weeklyTrainingCount+' αυτή την εβδομάδα'}</small>
  </a>
{/snippet}
{#snippet shortcutPanel()}
  <section class="panel app-surface shortcut-panel" data-testid="member-home-shortcuts" aria-labelledby={id+'-tools'}>
    <div class="tools-heading">
      <h2 id={id+'-tools'}>Γρήγορη πρόσβαση</h2>
      {#if role==='management' && (!hasBottomNavigation || !bottomTabs.includes('chat'))}
      <div class="management-actions">
        <button class="management-action" type="button" disabled={busy||needsOrganization} onclick={()=>void onNavigate('chat')}>
          <MobileIcon name="messages" size={18}/>Μηνύματα
        </button>
      </div>
      {/if}
    </div>
    <div class="shortcuts">
      {#if role==='management' && !needsOrganization}
        <a class="shortcut" href={busy ? undefined : '/app?tab=matches'} aria-disabled={busy}
          data-testid="management-home-matches" onclick={event=>followHomeLink(event,()=>onNavigate('matches'))}>
          <MobileIcon name="trophy" size={19}/><strong>Αγώνες</strong>
        </a>
      {/if}
      {#each primaryShortcuts as tab (tab)}
        {#if role==='coach' && tab==='squad'}
          <a class="shortcut" data-testid="coach-roster-shortcut" href={busy ? undefined : '/app?tab=squad&view=roster'} aria-disabled={busy} onclick={event=>followHomeLink(event,onOpenRoster)}>
            <MobileIcon name="users" size={19}/><strong>Ρόστερ</strong>
            <small class="shortcut-detail">{rosterSize ?? 'Παίκτες για καθοδήγηση'}</small>
          </a>
        {:else if role==='coach' && tab==='calendar'}
          {@render coachTrainingShortcut()}
        {:else}
          <button type="button" class="shortcut" disabled={busy||(needsOrganization&&role==='management')}
            onclick={()=>void onNavigate(tab)}>
            <MobileIcon name={shortcutIcons[tab]} size={19}/>
            <strong>{tabNameFor(tab, role)}</strong>
            {#if role==='management' && tab==='financials'}<small class="shortcut-detail">Διαχείριση</small>{/if}
          </button>
        {/if}
      {/each}
      {#if role==='coach'}
        <a class="shortcut" href={busy ? undefined : '/app?tab=reports'} aria-disabled={busy}
          data-testid="coach-home-reports" onclick={event=>followHomeLink(event,()=>onNavigate('reports'))}>
          <MobileIcon name="chart" size={19}/><strong>Αναφορές</strong><small class="shortcut-detail">Πρόσφατοι αγώνες</small>
        </a>
      {/if}
      {#if monthReport}
        <button type="button" class="shortcut" disabled={busy} data-testid="management-home-report-toggle"
          aria-expanded={reportExpanded} aria-controls={id+'-report'}
          onclick={()=>expandedReportScope=reportExpanded ? null : calendarScope}>
          <MobileIcon name="chart" size={19}/><strong>Αναφορές</strong><small class="shortcut-detail">Πρόγραμμα μήνα</small>
        </button>
      {/if}
    </div>
    {#if monthReport}
      <div id={id+'-report'} class="month-report" hidden={!reportExpanded} data-testid="management-home-schedule-report">
        <table>
          <caption>Πρόγραμμα · {formatCalendarDate(today,{month:'long',year:'numeric'})}</caption>
          <thead><tr><th scope="col">Δραστηριότητα</th><th scope="col">Πριν από σήμερα</th><th scope="col">Από σήμερα</th><th scope="col">Ακυρωμένες</th></tr></thead>
          <tbody>
            {#each reportRows as {kind,label} (kind)}
              {@const row=monthReport[kind]}
              <tr><th scope="row">{label}</th>
                <td>{row.past}</td><td>{row.currentAndUpcoming}</td><td>{row.cancelled}</td></tr>
            {/each}
          </tbody>
        </table>
      </div>
    {/if}
  </section>
{/snippet}

{#snippet groupPanel()}
    {#if roomScope && onLoadGroupRooms}
      <section class="home-list" aria-labelledby={id+'-groups'} data-testid={role+'-home-groups'}>
        {#if role==='management'}
          <div class="section-label"><h2 id={id+'-groups'}>Ομάδες &amp; Τμήματα</h2>
            {#if !hasBottomNavigation}<button type="button" disabled={busy} onclick={()=>void onNavigate('teams')}>Όλες οι ομάδες</button>{/if}
          </div>
        {:else}
          <h2 id={id+'-groups'}>Ομάδες μου</h2>
        {/if}
        {#if !currentRooms}
          <p role="status" class="notice">Φόρτωση ομάδων…</p>
        {:else if currentRooms.status==='error'}
          <div class="club-row unavailable"><p>Οι ομαδικές συνομιλίες δεν είναι διαθέσιμες.</p>
            <button type="button" disabled={busy} onclick={()=>roomAttempt+=1}>Νέα προσπάθεια</button>
          </div>
        {:else if !currentRooms.rooms.length}
          <p class="club-row unavailable">Δεν υπάρχουν διαθέσιμες ομαδικές συνομιλίες.</p>
        {:else}
          <ul class="club-list">
            {#each currentRooms.rooms as room (room.organization_id+':'+room.group_id)}
              <li><a class="club-row" href={'/app?'+new URLSearchParams({tab:'chat',organization_id:room.organization_id,group:room.group_id})}>
                <span class="club-icon"><MobileIcon name="crest" size={18}/></span>
                <span class="club-copy"><strong>{room.name}</strong><small>Ομαδική συνομιλία</small></span>
                <span class="row-chevron"><MobileIcon name="chevron" size={15}/></span>
              </a></li>
            {/each}
          </ul>
        {/if}
      </section>
    {/if}
{/snippet}

<section class="role-home" data-testid={role+'-dashboard-home'} data-home-role={role} aria-labelledby={id+'-title'}>
  {#if role==='fan'}
    <MobileFanClubFeed headingId={id+'-title'} preview={clubHome} controller={fanController}/>
  {:else}
    {#if role==='player'}
      <header class="player-card app-home-heading" data-testid="player-hero-card">
        <MobilePitchGraphic/>
        {#snippet playerAvatar()}{#if avatarUrl}<img src={avatarUrl} alt="" />{:else}<MobileIcon name="user" size={24} />{/if}{/snippet}
        <button class="identity-avatar" disabled={busy} onclick={()=>void onNavigate('profile')} aria-label="Το προφίλ μου">{@render playerAvatar()}</button>
        <div><h1 id={id+'-title'}>{ownPlayer?.name || userName}</h1>
          <p>{ownPlayer?.organization_id==='lefteria_fc_academy' ? 'Ακαδημία' : ownPlayer?.organization_id==='lefteria_fc' ? 'ΛΕΥΤΕΡΙΑ FC' : ROLE_NAMES[role]}</p>
        </div>
        {@render playerPost?.()}
      </header>
      {#if statistics}
        <dl class="player-statistics" aria-label="Επιβεβαιωμένα στατιστικά αγώνων">
          {#each [
            {label:'Γκολ',value:statistics.goals,icon:'target'},
            {label:'Ασίστ',value:statistics.assists,icon:'star'},
            {label:'Αγώνες',value:statistics.appearances,icon:'trophy'},
            {label:'Λεπτά',value:statistics.minutes_played,icon:'clock'}
          ] as stat (stat.label)}
            <div><MobileIcon name={stat.icon as MobileIconName} size={15} /><dt>{stat.label}</dt><dd>{stat.value}</dd></div>
          {/each}
        </dl>
      {/if}
      {@render shortcutPanel()}
    {:else}
      <header class="role-greeting app-home-heading" data-testid="mobile-role-home-hero">
        <MobilePitchGraphic/>
        <div><p class="welcome">Καλώς ήρθες,</p><h1 id={id+'-title'}>{userName || ROLE_NAMES[role]}</h1>
          {#if role==='coach' && (coachGroupLabel || rosterSize)}
            <small class="coach-group-label">
              {[coachGroupLabel,rosterSize].filter(Boolean).join(' · ')}{#if rosterSize}<span class="visually-hidden"> για καθοδήγηση συνολικά</span>{/if}
            </small>
          {/if}
        </div>
        {#if role==='management'}
          <time datetime={today}>{formatCalendarDate(today,{weekday:'long',day:'numeric',month:'short',year:'numeric'})}</time>
        {:else if role==='coach' && hasBottomNavigation && onLoadCoachRoster}
          <a class="calendar-action feedback-action" href={busy ? undefined : '/app?tab=squad'} aria-disabled={busy}
            aria-label="Ιδιωτική ανατροφοδότηση παίκτη" onclick={event=>followHomeLink(event,()=>onNavigate('squad'))}>
            <MobileIcon name="target" size={17}/><span>Ανατροφοδότηση</span><small>Ιδιωτική για παίκτη</small>
          </a>
        {:else if !hasBottomNavigation}
          <button class="calendar-action" type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>
            <MobileIcon name="calendar" size={17} /><span>Πρόγραμμα</span>
            <small>{formatCalendarDate(today,{month:'long',year:'numeric'})}</small>
          </button>
        {/if}
      </header>
      {#if showCoachMonth}
        <div class="coach-month">
          <section aria-labelledby={id+'-month'} data-testid="coach-home-month-summary">
            <h2 id={id+'-month'}>Πρόγραμμα · <time datetime={today.slice(0,7)}>{formatCalendarDate(today,{month:'long',year:'numeric'})}</time></h2>
            <dl>
              <div><dt>Προπονήσεις</dt><dd>{monthlyCount('training')}</dd></div>
              <div><dt>Αγώνες</dt><dd>{monthlyCount('match')}</dd></div>
              <div><dt>Εκδηλώσεις</dt><dd>{monthlyCount('event')}</dd></div>
            </dl>
          </section>
        </div>
      {:else if role==='coach' && !hasBottomNavigation}
        <nav class="coach-sections" aria-label="Ενότητες προπονητή">
          <span aria-current="page">Επισκόπηση</span>
          <a href={busy ? undefined : '/app?tab=squad&view=roster'} aria-disabled={busy} onclick={event=>followHomeLink(event,onOpenRoster)} data-testid="coach-roster-tab">Ρόστερ</a>
          <button type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>{tabNameFor('calendar',role)}</button>
          <a href={busy ? undefined : trainingCalendar} aria-disabled={busy}>Προπόνηση</a>
          <button type="button" disabled={busy} onclick={()=>void onNavigate('matches')}>{tabNameFor('matches',role)}</button>
        </nav>
      {/if}
    {/if}
    {#if role==='management' && !needsOrganization}
      <dl class="management-metrics" aria-label={'Σύνοψη συλλόγου · '+formatCalendarDate(today,{month:'long',year:'numeric'})}>
        {#each managementMetrics as metric (metric.label)}
          <div><dt>{metric.label}</dt>
            <dd>{#if metric.value!==null}{metric.value}{:else}<span aria-hidden="true">—</span><span class="visually-hidden">Μη διαθέσιμο σύνολο</span>{/if}</dd>
            <MobileIcon name={metric.icon} size={15}/>
          </div>
        {/each}
      </dl>
      {#if contextIsCurrent && calendar?.next_offset!=null}
        <p class="summary-note">Το πρόγραμμα του μήνα έχει επιπλέον καταχωρίσεις. Τα μηνιαία σύνολα δεν είναι ακόμη διαθέσιμα.</p>
      {/if}
    {/if}
    {#if cancellations.length}
      <section class="panel app-surface cancellations" role="status"
        aria-labelledby={id+'-cancellations'} data-testid="role-home-cancellations">
        <div class="panel-heading">
          <h2 id={id+'-cancellations'}>Ακυρώσεις προγράμματος</h2>
          {#if !hasBottomNavigation}
            <button type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>Ημερολόγιο ›</button>
          {/if}
        </div>
        <ul class="cancelled-events">
          {#each cancellations as item (item.organization_id+':'+item.kind+':'+item.id)}
            <li>
              <strong>{item.title}</strong>
              <small>{formatCalendarDate(item.date,{day:'numeric',month:'short'})}{item.start_time?' · '+item.start_time:''}</small>
              <p>{item.cancel_reason?.trim()||'Η δραστηριότητα ακυρώθηκε.'}</p>
            </li>
          {/each}
        </ul>
        <p class="cancel-note">Οι προηγούμενες απαντήσεις συμμετοχής διατηρούνται. Δεν γίνονται νέες δηλώσεις για ακυρωμένες δραστηριότητες.</p>
      </section>
    {/if}
    {#if role==='management'}{@render shortcutPanel()}{/if}
    {#if nextMatch}
      <section class="panel app-surface matchday" class:solo-match={!showAgenda}
      class:coach-match={role==='coach'}
      style:background-image={role==='coach' ? `linear-gradient(0deg,#000f,#000b 55%,#0005),url("${publicImages.hero}")` : undefined} aria-labelledby={id+'-matchday'} data-testid="role-home-matchday">
      <h2 id={id+'-matchday'}>Ο επόμενος αγώνας</h2>
        <p class="match-date">{formatCalendarDate(nextMatch.date,{weekday:'long',day:'numeric',month:'long'})}</p>
        <h3>{nextMatch.title}</h3>
        <p class="match-meta">{nextMatch.start_time||'Ώρα προς επιβεβαίωση'}{nextMatch.location?' · '+nextMatch.location:''}</p>
        {#if role==='player' && onRespond && !nextMatch.is_cancelled}
          <fieldset class="match-rsvp" disabled={busy} data-testid="player-matchday-rsvp">
            <legend>Η δήλωση συμμετοχής μου: {playerRsvp==='going'?'Θα έρθω':playerRsvp==='not_going'?'Δεν θα έρθω':playerRsvp==='maybe'?'Ίσως':'Χωρίς απάντηση'}</legend>
            {#each [['going','Θα έρθω'],['not_going','Δεν θα έρθω']] as choice}
              <button type="button" class="binary-rsvp" data-choice={choice[0]} aria-label={choice[1]} title={choice[1]} aria-pressed={playerRsvp===choice[0]}
                onclick={()=>void onRespond?.(nextMatch,choice[0] as AvailabilityStatus)}><MobileIcon name={choice[0]==='going'?'check':'close'} size={21}/></button>
            {/each}
          </fieldset>
        {/if}
        <div class="match-actions">
          {#if hasBottomNavigation && bottomTabs.includes('matches')}
            {@const href=detailHref(nextMatch)}
            {#if href}<a class="match-detail" href={busy ? undefined : href} aria-disabled={busy}>Στοιχεία αγώνα ›</a>{/if}
          {:else}
            <button type="button" class="match-open" disabled={busy}
              onclick={()=>void onNavigate('matches')}>Πρόγραμμα αγώνων ›</button>
          {/if}
          {#if !showAgenda && !hasBottomNavigation}
            <button type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>Πλήρες πρόγραμμα ›</button>
          {/if}
        </div>
    </section>
    {/if}
    {#if role==='coach'}{@render shortcutPanel()}{/if}
    {#if role==='coach'}{@render groupPanel()}{/if}
    {#if trainingRows.length}
      <section class="home-list training-list" aria-labelledby={id+'-training'} data-testid={role+'-home-training'}>
        <div class="section-label"><h2 id={id+'-training'}>Προπονήσεις</h2>
          {#if role==='coach' && !hasBottomNavigation}<a href={busy ? undefined : trainingCalendar} aria-disabled={busy}>Όλες</a>{/if}
        </div>
        {#snippet trainingEntries()}
          {#each trainingRows as event (event.organization_id+':'+event.kind+':'+event.id)}
            {@const href=detailHref(event)}
            <li class="training-row" data-testid={trainingResponsesNeeded.includes(event)?'player-training-response-needed':undefined}>
              <div class="club-row">
                <span class="club-icon training-symbol">{@render trainingIcon(17)}</span>
                <span class="club-copy">
                  <strong>{#if href}<a href={href}>{event.title}</a>{:else}{event.title}{/if}</strong>
                  <small>{formatCalendarDate(event.date,{weekday:'short',day:'numeric',month:'short'})}{event.start_time?' · '+event.start_time:''}</small>
                </span>
                {#if href}<span class="row-chevron"><MobileIcon name="chevron" size={15}/></span>{/if}
              </div>
              {#if role==='player' && trainingResponsesNeeded.length>0 && onRespond && trainingResponsesNeeded.includes(event)}
                <details class="training-rsvp">
                  <summary aria-label={'Δήλωση συμμετοχής · '+event.title}><MobileIcon name="chevron" size={15}/>Συμμετοχή</summary>
                  <div class="player-training-buttons" role="group" aria-label={'Διαθεσιμότητα προπόνησης '+event.title}>
                    {#each [['going','Θα έρθω'],['not_going','Δεν θα έρθω']] as choice}
                      <button type="button" class="binary-rsvp" data-choice={choice[0]} aria-label={choice[1]} title={choice[1]} disabled={busy} onclick={()=>void onRespond?.(event,choice[0] as AvailabilityStatus)}><MobileIcon name={choice[0]==='going'?'check':'close'} size={21}/></button>
                    {/each}
                  </div>
                </details>
              {/if}
            </li>
          {/each}
        {/snippet}
        {#if role==='player' && trainingResponsesNeeded.length>0 && onRespond}
          <ul class="club-list" data-testid="player-training-response-queue" aria-label="Προπονήσεις και δηλώσεις συμμετοχής">{@render trainingEntries()}</ul>
        {:else}
          <ul class="club-list">{@render trainingEntries()}</ul>
        {/if}
      </section>
    {/if}
    {#if showAgenda}
    <section class="panel app-surface agenda" aria-labelledby={id+'-schedule'} data-testid="role-home-schedule">
      <div class="panel-heading">
        <h2 id={id+'-schedule'}>{role==='player'?'Πρόγραμμα':'Σήμερα & Επόμενα'}</h2>
        {#if !hasBottomNavigation && (role!=='player' || !contextIsCurrent || agendaRows.length || moreCalendarPages)}
          <button type="button" disabled={busy||needsOrganization} onclick={()=>void onNavigate('calendar')}><span class="desktop-agenda">Πλήρες πρόγραμμα ›</span><span class="phone-agenda">Ημερολόγιο</span></button>
        {/if}
      </div>
      {#if needsOrganization}
        <p class="notice" role="status">Επίλεξε οργανισμό από την επίσημη επιλογή επάνω πριν εμφανιστεί το πρόγραμμα.</p>
      {:else if calendarUnavailable}
        <p class="notice error" role="alert">{calendarError||'Το πρόγραμμα δεν είναι διαθέσιμο.'}</p>
        <button type="button" disabled={busy} onclick={()=>void refreshHomeCalendar()}>Δοκιμή ξανά</button>
      {:else if !contextIsCurrent}
        <p class="notice" role="status">Έλεγχος του προσωπικού προγράμματος…</p>
      {:else if agendaRows.length===0}
        {#if role==='player' && !moreCalendarPages}
          {#snippet emptyAgenda()}<MobileIcon name="calendar" size={24}/><span>Δεν υπάρχουν άλλα γεγονότα αυτόν τον μήνα.</span>{/snippet}
          {#if hasBottomNavigation}<p class="empty-agenda">{@render emptyAgenda()}</p>
          {:else}
            <a class="empty-agenda" href={busy ? undefined : '/app?tab=calendar'} aria-disabled={busy} aria-label="Πρόγραμμα · άνοιγμα ημερολογίου">{@render emptyAgenda()}</a>
          {/if}
        {:else}
          <p class="agenda-empty" data-testid="member-empty-agenda"><MobileIcon name="calendar" size={22}/><span>{moreCalendarPages ? 'Υπάρχουν επιπλέον καταχωρίσεις στο πλήρες πρόγραμμα.' : 'Δεν υπάρχουν άλλες δημοσιευμένες δραστηριότητες αυτόν τον μήνα.'}</span></p>
        {/if}
      {:else}
        <ol class="events">
          {#each agendaRows as event (event.organization_id+':'+event.kind+':'+event.id)}
            {@const href=detailHref(event)}
            {@const kindLabel = isCalendarKind(event.kind) ? CALENDAR_KIND_LABELS[event.kind] : 'Δραστηριότητα'}
            <li>
              <span class="day">{formatCalendarDate(event.date,{day:'numeric',month:'short'})}</span>
              {#if role==='management'}<strong class="event-time phone-agenda">{event.start_time || '—'}</strong>{/if}
              <span class="event-kind phone-agenda" class:training={event.kind === 'training'}>
                {#if event.kind === 'training'}
                  {@render trainingIcon(17)}
                {:else}
                  <MobileIcon name={event.kind === 'match' ? 'trophy' : 'calendar'} size={17}/>
                {/if}
              </span>
              <span class="event-copy">
                {#if role==='management'}<span class="event-category phone-agenda">{kindLabel} · {formatCalendarDate(event.date,{weekday:'short',day:'numeric',month:'short'})}</span>{/if}
                <strong>{#if href}<a href={href}>{event.title}</a>{:else}{event.title}{/if}</strong>
                <small class="desktop-agenda">{kindLabel}{event.start_time?' · '+event.start_time:''}</small>
                {#if role!=='management' || event.location}
                  <small class="phone-agenda">{role==='management' ? event.location : formatCalendarDate(event.date,{weekday:'short',day:'numeric',month:'short'}) + (event.start_time ? ' · ' + event.start_time : '')}</small>
                {/if}
              </span>
              {#if href && role==='management'}<span class="row-chevron agenda-chevron"><MobileIcon name="chevron" size={15}/></span>{/if}
            </li>
          {/each}
        </ol>
      {/if}
    </section>
    {/if}
    {#if role==='management'}
      {@render groupPanel()}
    {:else if !hasBottomNavigation && shortcuts.length>4}
      <nav class="more-shortcuts" aria-label="Πρόσθετες ενότητες">
        {#each shortcuts.slice(4) as tab (tab)}
          <button type="button" disabled={busy||needsOrganization} onclick={()=>void onNavigate(tab)}>
            <MobileIcon name={shortcutIcons[tab]} size={16}/>{tabNameFor(tab,role)}
          </button>
        {/each}
      </nav>
    {/if}
  {/if}
</section>
<style>
  .visually-hidden { position:absolute; width:1px; height:1px; margin:-1px; padding:0; overflow:hidden; clip-path:inset(50%); white-space:nowrap; }
  .phone-agenda, .shortcut-detail { display:none; }
  .role-home { display:grid; gap:clamp(10px,1vw,14px); min-width:0; }
  .role-home .app-home-heading { position:relative; isolation:isolate; background:linear-gradient(108deg,var(--lf-elevated),var(--lf-surface) 60%,var(--lf-bg)); }
  .role-home .welcome { font-weight:600; }
  .role-home :is(.tools-heading h2,.home-list h2,.agenda .panel-heading h2) {
    display:flex; gap:8px; align-items:center; font:700 var(--lf-workspace-section)/1.2 var(--lf-heading);
  }
  .role-home :is(.tools-heading h2,.home-list h2,.agenda .panel-heading h2)::before {
    content:''; flex:none; width:var(--lf-title-mark); height:.95em; background:var(--lf-accent);
  }
  .role-greeting, .player-card, .coach-sections, .player-statistics { grid-column:1/-1; }
  .role-greeting { display:flex; align-items:center; justify-content:space-between; gap:12px; }
  .coach-group-label { display:block; margin-top:3px; color:var(--lf-muted); font-size:13px; line-height:1.3; overflow-wrap:anywhere; }
  .role-greeting time { max-width:112px; text-align:end; font:600 16px/1.26 var(--lf-heading); color:var(--lf-accent); }
  .calendar-action { display:grid; grid-template-columns:19px minmax(0,1fr); align-content:center; align-items:center; gap:2px 6px; max-width:180px; min-height:48px; padding:8px 12px; border:1px solid var(--lf-accent); border-radius:var(--lf-radius); background:var(--lf-accent); color:var(--lf-on-accent); text-align:left; cursor:pointer; }
  .calendar-action :global(svg) { grid-row:span 2; }
  .calendar-action span { font:700 16px/1.2 var(--lf-heading); }
  .calendar-action small { color:inherit; font:500 13px/1.25 var(--lf-body); }
  .calendar-action:hover:not(:disabled) { background:var(--lf-accent-bright); }
  .feedback-action { flex:none; text-decoration:none; }
  .coach-month { grid-column:1/-1; }
  .coach-month h2 { margin:0 0 8px; color:var(--lf-text); font:700 18px/1.3 var(--lf-heading); }
  .coach-month time { color:var(--lf-accent); }
  .coach-month dl { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:8px; margin:0; }
  .coach-month dl div { display:grid; align-content:center; gap:4px; padding:8px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); }
  .coach-month dt { color:var(--lf-muted); font:600 14px/1.25 var(--lf-heading); overflow-wrap:anywhere; }
  .coach-month dd { margin:0; color:var(--lf-accent); font:700 22px/1 var(--lf-heading); font-variant-numeric:tabular-nums; }
  .feedback-action:focus-visible { outline:2px solid var(--lf-accent); outline-offset:2px; }
  .coach-sections { display:flex; gap:14px; overflow-x:auto; border-bottom:1px solid var(--lf-line); scrollbar-width:none; }
  .coach-sections > * { position:relative; flex:none; display:grid; place-items:center; min-height:44px; padding:0 8px; border:0; font:600 16px/1.3 var(--lf-heading); color:#d0d0d0; background:transparent; text-decoration:none; }
  .coach-sections button,.coach-sections a { cursor:pointer; }
  .coach-sections [aria-current] { color:var(--lf-accent); }
  .coach-sections [aria-current]::after { position:absolute; right:8px; bottom:0; left:8px; height:2px; background:var(--lf-accent); content:""; }

  .player-card { display:flex; gap:16px; align-items:center; }
  .identity-avatar { width:64px; height:64px; flex:none; display:grid; place-items:center; border:2px solid color-mix(in srgb,var(--lf-accent) 40%,transparent); border-radius:var(--lf-radius); padding:0; overflow:hidden; color:var(--lf-accent); background:#1a1a1a; cursor:pointer; }
  .identity-avatar img { width:100%; height:100%; object-fit:cover; }
  .player-card p { color:var(--lf-accent); margin:4px 0 0; font-size:13px; }
  .player-statistics { display:grid; grid-template-columns:repeat(4,minmax(0,1fr)); gap:8px; margin:0; }
  .player-statistics div { display:flex; flex-direction:column; align-items:center; justify-content:center; min-width:0; padding:10px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:#111; }
  .player-statistics :global(svg) { box-sizing:content-box; padding:6px; margin-bottom:6px; color:var(--lf-accent); background:color-mix(in srgb,var(--lf-accent) 12%,transparent); border-radius:var(--lf-radius); }
  .player-statistics dd { order:1; font-weight:700; margin:0; line-height:1; }
  .player-statistics dt { order:2; color:var(--lf-muted); font-size:10px; margin-top:3px; }

  .panel.app-surface { border-radius:var(--lf-radius); padding:12px; }
  .management-metrics { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; margin:0; grid-column:1/-1; }
  .management-metrics > div { display:grid; grid-template-columns:minmax(0,1fr) 26px; align-items:center; gap:4px 8px; min-height:68px; padding:8px 12px; background:var(--lf-surface); border:1px solid var(--lf-line); border-radius:var(--lf-radius); }
  .management-metrics dt { color:var(--lf-text); font:600 16px/1.2 var(--lf-heading); }
  .management-metrics dd { grid-column:1; grid-row:2; margin:0; color:var(--lf-accent); font:700 28px/1 var(--lf-heading); font-variant-numeric:tabular-nums; }
  .management-metrics :global(svg) { grid-column:2; grid-row:1/3; justify-self:center; color:var(--lf-muted); height:22px; width:22px; }
  .tools-heading { display:flex; flex-wrap:wrap; gap:6px; align-items:center; justify-content:space-between; margin-bottom:10px; }
  .tools-heading h2, .agenda .panel-heading h2 { margin:0; }
  .agenda .panel-heading { align-items:center; margin-bottom:10px; }
  .management-actions { display:flex; justify-content:flex-end; align-items:flex-start; flex-wrap:wrap; gap:8px; }
  .management-action { text-decoration:none; display:inline-flex; align-items:center; gap:8px; min-height:44px; padding:0 12px; border:1px solid var(--lf-line); background:var(--lf-surface); color:var(--lf-accent); font:600 15px/1.2 var(--lf-heading); cursor:pointer; }
  .month-report { overflow-x:auto; margin-top:10px; padding:12px; background:#111; border:1px solid var(--lf-line); border-radius:var(--lf-radius); }
  .month-report table { width:100%; border-collapse:collapse; text-align:right; font:400 13px/1.4 var(--lf-body); font-variant-numeric:tabular-nums; }
  .month-report caption { padding-bottom:8px; text-align:left; font-weight:700; }
  .month-report th, .month-report td { padding:7px 4px; border-top:1px solid var(--lf-line); }
  .month-report thead th { color:var(--lf-muted); font-size:12px; font-weight:500; }
  .month-report th:first-child { padding-left:0; text-align:left; }
  .management-action:first-child { background:var(--lf-accent); border-color:var(--lf-accent); color:var(--lf-on-accent); }
  .management-action:hover, .club-row[href]:hover, .shortcut[aria-expanded='true'] { border-color:var(--lf-accent); }
  .management-action:focus-visible, .shortcut:focus-visible { outline:2px solid var(--lf-accent); outline-offset:2px; }
  .summary-note { grid-column:1/-1; margin:0; color:var(--lf-muted); font-size:13px; }
  .agenda-chevron { display:none; }
  .home-list { min-width:0; }
  .home-list h2 { margin:0 0 10px; font:700 var(--lf-workspace-section)/1.3 var(--lf-heading); }
  .section-label { display:flex; align-items:center; justify-content:space-between; gap:8px; margin-bottom:10px; }
  .section-label h2 { margin:0; }
  .section-label :is(a,button), .unavailable button { display:inline-flex; align-items:center; min-height:44px; padding:0 6px; border:0; background:transparent; color:var(--lf-accent); text-decoration:none; font-weight:600; cursor:pointer; }
  .training-list .section-label a { min-width:44px; justify-content:flex-end; padding:0; font:500 13px/1.4 var(--lf-body); }
  .club-list { display:grid; gap:8px; margin:0; padding:0; list-style:none; }
  .club-row { position:relative; display:flex; align-items:center; gap:12px; min-height:64px; padding:12px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:#111; color:var(--lf-text); text-decoration:none; }
  .club-row.unavailable { flex-wrap:wrap; justify-content:space-between; margin:0; color:var(--lf-muted); }
  .club-row.unavailable p { flex:1 1 11rem; margin:0; }
  .club-row.unavailable button { flex:none; }
  .club-icon { flex:none; display:grid; place-items:center; width:44px; height:44px; border-radius:var(--lf-radius); background:color-mix(in srgb,var(--lf-accent) 10%,transparent); color:var(--lf-accent); }
  .club-icon.training-symbol { width:40px; height:40px; color:#34d399; background:#10b9811a; }
  .club-copy { display:grid; gap:2px; flex:1; min-width:0; }
  .club-copy strong, .club-copy small { overflow-wrap:anywhere; }
  .club-copy strong { font:600 13px/1.4 var(--lf-body); }
  .club-copy small { color:var(--lf-muted); font-size:12px; }
  .club-copy a, .event-copy a { color:inherit; text-decoration:none; }
  .club-copy a::after { position:absolute; inset:0; content:''; }
  .club-copy a:focus-visible::after { outline:2px solid var(--lf-accent); outline-offset:-3px; }
  .row-chevron { display:grid; flex:none; color:var(--lf-muted); transform:rotate(-90deg); }
  .training-row { position:relative; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:#111; }
  .training-row .club-row { border:0; }
  .training-row:has(.training-rsvp) .club-row { padding-right:72px; }
  .training-row:has(.training-rsvp) .row-chevron { display:none; }
  .training-row:has(.training-rsvp) .club-copy a::after { right:70px; }
  .training-rsvp summary { position:absolute; top:0; right:0; display:grid; justify-items:center; align-content:center; gap:4px; width:70px; min-height:64px; padding:4px; color:var(--lf-accent); font:600 11px/1.2 var(--lf-body); list-style:none; cursor:pointer; }
  .training-rsvp summary::-webkit-details-marker { display:none; }
  .training-rsvp summary :global(svg) { transform:rotate(-90deg); }
  .training-rsvp[open] summary :global(svg) { transform:none; }
  .training-rsvp .player-training-buttons { padding:0 12px 12px; }
  [data-home-role='player'] .empty-agenda { display:flex; align-items:center; gap:8px; padding:10px 12px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-muted); text-align:start; text-decoration:none; font:400 13px/1.45 var(--lf-body); }
  [data-home-role='player'] .empty-agenda :global(svg) { color:#666; }
  .panel h2 { font:700 16px/1.2 var(--lf-heading); }
  .panel.shortcut-panel { padding:0; border:0; background:none; }
  .panel-heading { display:flex; flex-wrap:wrap; align-items:start; justify-content:space-between; gap:4px 12px; }
  .panel-heading h2 { margin:0 0 8px; }
  .panel-heading button, .panel > button, .match-actions button, .match-rsvp button, .player-training-buttons button {
    min-height:44px;
    padding:8px 11px;
    border:1px solid var(--lf-line);
    border-radius:8px;
    background:var(--lf-bg);
    color:var(--lf-text);
    font-size:14px;
    cursor:pointer;
  }
  .panel-heading button:hover:not(:disabled), .panel > button:hover:not(:disabled), .match-actions button:hover:not(:disabled), .match-rsvp button:hover:not(:disabled), .player-training-buttons button:hover:not(:disabled) {
    border-color:var(--lf-accent);
    color:var(--lf-accent-bright);
  }
  .notice { margin:0 0 10px; font-size:15px; }
  .agenda-empty { display:flex; gap:12px; align-items:center; margin:0; padding:14px; border:1px solid var(--lf-line); color:var(--lf-muted); background:var(--lf-bg); font-size:15px; }
  .agenda-empty :global(svg) { flex:none; color:var(--lf-accent); }
  .notice.error { color:#ffc2bf; }
  .shortcuts { display:grid; grid-template-columns:repeat(4,minmax(0,1fr)); gap:6px; }
  .shortcut { position:relative; display:flex; flex-direction:column; justify-content:center; align-items:center; gap:6px; min-width:0; min-height:76px; padding:8px 4px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-text); text-align:center; cursor:pointer; }
  .more-shortcuts { display:flex; flex-wrap:wrap; gap:6px; grid-column:1/-1; }
  .more-shortcuts button { display:flex; align-items:center; gap:6px; min-height:44px; border:0; background:none; padding:4px 8px; color:var(--lf-accent); cursor:pointer; }
  .shortcut strong { font:700 16px/1.15 var(--lf-heading); overflow-wrap:anywhere; }
  .shortcut :global(svg) { flex-shrink:0; color:var(--lf-accent); }
  .shortcut[aria-expanded]::after { content:""; position:absolute; right:12px; top:12px; width:6px; height:6px; border:solid currentColor; border-width:0 2px 2px 0; transform:rotate(45deg); }
  .shortcut[aria-expanded="true"]::after { transform:rotate(225deg); }
  .shortcut:hover:not(:disabled) { border-color:var(--lf-brand-edge); background:var(--lf-elevated); }
  a.shortcut { text-decoration:none; }
  [data-home-role='coach'] .shortcuts, [data-home-role='player'] .shortcuts { grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
  [data-home-role='player'] .shortcut { flex-direction:row; min-height:72px; border-top:2px solid var(--lf-accent); background:#111; }
  .cancellations { border-color:#9c654f; background:#332820; }
  .cancellations h2 { color:#ffcbab; }
  .cancelled-events { display:grid; gap:8px; list-style:none; margin:10px 0 0; padding:0; }
  .cancelled-events li { display:grid; gap:5px; padding:12px; border:1px solid #845a49; border-radius:8px; overflow-wrap:anywhere; }
  .cancelled-events small { color:#ffcbab; font-size:13px; }
  .cancelled-events p, .cancel-note { margin:0; color:var(--lf-muted); font-size:14px; }
  .cancel-note { margin:10px 0 0; }

  .player-training-buttons, .match-rsvp { display:flex; flex-wrap:wrap; gap:6px; }

  .matchday { background:#111; }
  .matchday.coach-match { min-height:208px; display:flex; flex-direction:column; background-color:#111; background-position:center; background-size:cover; padding:16px; }
  .coach-match .match-actions { margin-top:auto; }
  .matchday h3 { margin:6px 0; font:700 16px/1.2 var(--lf-heading); }
  .match-date { margin:8px 0 0; color:var(--lf-accent-bright); font-weight:700; }
  .match-meta { margin:4px 0; font-size:14px; }
  .match-actions { display:flex; flex-wrap:wrap; gap:8px; margin-top:10px; }
  .panel .match-open { border-color:transparent; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; }
  .panel .match-open:hover:not(:disabled) { background:var(--lf-accent-bright); color:var(--lf-on-accent); }
  .match-rsvp { margin:12px 0; padding:0; border:0; }
  .match-rsvp legend { margin-bottom:6px; color:var(--lf-muted); font-size:14px; }
  .match-rsvp button[aria-pressed='true'] { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-weight:700; }

  .events { list-style:none; margin:7px 0 0; padding:0; }
  .events li { display:flex; align-items:start; gap:10px; padding:10px 0; border-top:1px solid var(--lf-line); }
  .day { flex:0 0 66px; padding:4px; border-radius:var(--lf-radius); background:var(--lf-bg); color:var(--lf-accent-bright); font-size:14px; font-weight:700; text-align:center; }
  .event-copy { display:grid; gap:2px; min-width:0; }
  .event-copy strong { font-size:16px; overflow-wrap:anywhere; }
  .event-copy small { color:var(--lf-muted); font-size:14px; }

  @media(min-width:730px) and (max-width:1023px), (min-width:1190px) {
    .role-home { grid-template-columns:repeat(2,minmax(0,1fr)); align-items:start; }
    .role-home:not([data-home-role='fan']) .shortcut-panel { grid-column:1/-1; }
    .role-home:not([data-home-role='fan']) .shortcuts { grid-template-columns:repeat(auto-fit,minmax(min(100%,128px),1fr)); gap:10px; }
    [data-home-role='player']:not(:has(.training-list,.matchday)) .agenda { grid-column:1/-1; }
    .cancellations, .solo-match { grid-column:1/-1; }
  }
  @media(min-width:730px) {
    [data-home-role='coach'] .shortcut-detail { display:block; font:400 12px/1.4 var(--lf-body); color:var(--lf-muted); }
    .management-metrics { grid-template-columns:repeat(4,minmax(0,1fr)); }
    .role-home .shortcuts .shortcut { display:grid; align-content:center; grid-template-columns:auto minmax(0,1fr); justify-items:start; gap:4px 8px; text-align:start; min-height:68px; padding:10px; }
    .shortcuts .shortcut :global(svg) { box-sizing:content-box; padding:8px; background:var(--lf-accent-wash); }
    .shortcuts .shortcut:has(.shortcut-detail) :global(svg) { grid-row:1 / 3; }
    .shortcuts .shortcut strong { font-size:var(--club-subheading-size, 1rem); }
    .shortcuts .shortcut-detail { display:block; font-size:13px; font-weight:400; color:var(--lf-muted); overflow-wrap:anywhere; }
    .tools-heading { margin-top:4px; }
    .home-list, .agenda.panel { min-width:0; padding:12px; border:1px solid var(--lf-line); background:var(--lf-surface); }
    .home-list .club-row { background:var(--lf-bg); }
    [data-home-role='management']:not(:has(.home-list)) .agenda { grid-column:1/-1; }
    [data-home-role='management'] .shortcut-detail { display:block; font-size:13px; font-weight:400; color:var(--lf-muted); }
  }
  @media(max-width:729px) {
    .shortcut-detail { display:block; min-width:0; max-width:100%; font:400 12px/1.3 var(--lf-body); color:var(--lf-muted); }
    .role-home { gap:10px; }
    .player-card { gap:10px; }
    .identity-avatar { width:46px; height:46px; }
    .player-card p { margin-top:2px; }
    .player-statistics { grid-template-columns:repeat(2,minmax(0,1fr)); }
    .player-statistics div { display:grid; grid-template-columns:auto minmax(0,1fr); gap:2px 10px; align-content:center; min-height:60px; padding:8px 10px; }
    .player-statistics :global(svg) { grid-row:1/3; margin:0; }
    .player-statistics dd { font:700 22px/1 var(--lf-heading); color:var(--lf-accent); font-variant-numeric:tabular-nums; }
    .player-statistics dt { order:0; margin:0; font:600 14px/1.2 var(--lf-heading); }
    .role-home .shortcuts { grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
    .role-home .shortcuts .shortcut { flex-direction:column; min-height:80px; gap:4px; padding:6px 4px; }
    .role-home .shortcuts .shortcut strong { font-size:15px; line-height:1.2; }
    .role-home .shortcuts .shortcut small { margin:0; text-wrap:balance; }
    [data-home-role='coach'] .tools-heading { display:none; }
    .feedback-action { min-height:48px; }
    .calendar-action span { font-size:14px; }
    .calendar-action small { font-size:12px; }
    [data-home-role='coach'] .role-greeting { min-height:62px; }
    [data-home-role='coach'] .role-greeting > div { align-self:flex-start; }
    .coach-sections { gap:8px; flex-wrap:wrap; }
    .coach-sections > * { font-size:14px; padding:0 4px; }
    [data-home-role='coach'] .home-list, [data-home-role='player'] .training-list { margin-top:6px; }
    :is([data-home-role='player'],[data-home-role='coach']) .home-list h2 { line-height:1.45; }
    :is([data-home-role='player'],[data-home-role='coach']) .club-copy strong { font-size:12px; line-height:1.45; }
    :is([data-home-role='player'],[data-home-role='coach']) .club-copy small { font-size:13px; line-height:1.4; }
    .management-metrics > div { min-height:64px; padding:9px 11px; }
    .management-metrics dt { font-size:15px; }
    .management-metrics :global(svg) { width:18px; height:18px; }
    .role-greeting time { max-width:76px; font-size:14px; }
    .calendar-action { max-width:140px; padding:6px 8px; }
    .agenda-empty { background:var(--lf-surface); font-size:14px; }
    .management-metrics dd { font-size:23px; }
    [data-home-role='management'] .home-list .club-row:not(.unavailable) { display:grid; grid-template-columns:58px minmax(0,1fr) 17px 16px; min-height:66px; gap:9px; padding:7px; border-radius:0; background:var(--lf-surface); }
    [data-home-role='management'] .home-list .club-icon { width:56px; height:48px; border-radius:3px; background:#1b1a17; }
    [data-home-role='management'] .club-icon :global(svg) { width:19px; height:19px; }
    [data-home-role='management'] .club-copy { gap:3px; }
    [data-home-role='management'] .club-copy strong { font:700 14px/1.3 var(--lf-body); }
    [data-home-role='management'] .club-copy small { font-size:10px; line-height:1.25; }
    [data-home-role='management'] .home-list .row-chevron { color:var(--lf-text); }
    [data-home-role='management'] .home-list .row-chevron :global(svg) { width:17px; height:17px; }
    [data-home-role='management'] :is(.home-list h2,.agenda .panel-heading h2) { line-height:1.45; }
    [data-home-role='management'] :is(.section-label button,.agenda .panel-heading button) { padding:0; font:500 13px/1.4 var(--lf-body); }
    .agenda.panel { padding:0; border:0; background:none; }
    .agenda .panel-heading { align-items:center; }
    .agenda .panel-heading h2 { margin:0; font:600 16px/1.4 var(--lf-heading); }
    [data-home-role='player'] .agenda { margin-top:6px; }
    [data-home-role='player'] .agenda .panel-heading { margin-bottom:10px; }
    [data-home-role='player'] .agenda .panel-heading h2 { line-height:1.45; }
    .agenda .panel-heading button { border:0; background:none; padding:0; color:var(--lf-accent); font:600 13px/1.2 var(--lf-body); }
    .agenda .day, .agenda .desktop-agenda { display:none; }
    .phone-agenda { display:inline; }
    .events { margin:10px 0 0; overflow:hidden; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:#111; }
    .events li { align-items:center; gap:12px; min-height:64px; padding:7px 12px; }
    .events li:first-child { border-top:0; }
    .event-kind { display:grid; flex:none; width:40px; height:40px; place-items:center; border-radius:var(--lf-radius); color:var(--lf-accent); background:color-mix(in srgb,var(--lf-accent) 10%,transparent); }
    .event-kind.training { color:#34d399; background:#10b9811a; }
    [data-home-role='management'] .events { background:#0d0f10; }
    [data-home-role='management'] .events li { position:relative; min-height:70.4px; padding:7px 9px; }
    [data-home-role='management'] .event-copy { flex:1; }
    [data-home-role='management'] :is(.event-time,.event-copy strong) { font:600 12px/16px var(--lf-body); }
    [data-home-role='management'] .event-copy small { font-size:13px; line-height:1.4; }
    [data-home-role='management'] .event-copy a::after { position:absolute; inset:0; content:''; }
    [data-home-role='management'] .event-copy a:focus-visible::after { outline:2px solid var(--lf-accent); outline-offset:-3px; }
    .row-chevron.agenda-chevron { display:grid; }
    [data-home-role='management'] .event-kind { width:32px; height:32px; border-radius:3px; color:var(--lf-accent); background:color-mix(in srgb,var(--lf-accent) 10%,transparent); }
    .event-time { min-width:40px; text-align:center; font-size:13px; font-variant-numeric:tabular-nums; }
    .event-category { font:400 13px/1.4 var(--lf-body); letter-spacing:.025em; text-transform:uppercase; color:var(--lf-accent); }
    .event-copy strong { line-height:1; }
    .event-copy small { line-height:1.3; }
  }
  @media(min-width:380px) and (max-width:729px) {
    .role-home .shortcuts:has(> :nth-child(3)) { grid-template-columns:repeat(3,minmax(0,1fr)); }
    .role-home .shortcuts .shortcut:last-child:nth-child(4) { grid-column:1/-1; flex-direction:row; min-height:46px; gap:10px; }
  }
  @media(max-width:379px) {
    .role-home .shortcuts .shortcut:last-child:nth-child(odd) { grid-column:1/-1; flex-direction:row; min-height:50px; gap:8px; }
  }
  @media(max-width:359px) {
    .management-metrics > div { grid-template-columns:minmax(0,1fr) 16px; column-gap:4px; }
    .management-metrics dt { font-size:14px; }
    [data-home-role='coach'] .role-greeting { flex-wrap:wrap; }
    [data-home-role='coach'] .feedback-action { width:100%; }
    [data-home-role='management'] .event-category { font-size:12px; letter-spacing:0; }
  }
  @media(max-width:430px) {
    .match-rsvp button, .player-training-buttons button { flex:1 1 auto; }
  }
  @media(max-width:1023px) {
    span.identity-avatar { cursor:default; }
    p.empty-agenda { margin:0; }
    .match-detail { display:inline-flex; align-items:center; min-height:44px; padding:0 10px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); color:var(--lf-accent); text-decoration:none; }
    [data-home-role='management'] :is(.home-list .section-label,.agenda .panel-heading),
    [data-home-role='coach'] .training-list .section-label { min-height:44px; }
  }

  button.binary-rsvp { display:inline-flex; align-items:center; justify-content:center; min-width:44px; min-height:44px; }
  button.binary-rsvp[data-choice="going"] { color:#34d399; }
  button.binary-rsvp[data-choice="not_going"] { color:#f87171; }
  button.binary-rsvp[data-choice="going"][aria-pressed="true"] { color:#fff; background:#047857; border-color:#047857; }
  button.binary-rsvp[data-choice="not_going"][aria-pressed="true"] { color:#fff; background:#b91c1c; border-color:#b91c1c; }
  .player-card.app-home-heading{min-height:clamp(132px,22vw,220px);isolation:isolate;border-inline-start:4px solid var(--lf-accent);background:linear-gradient(115deg,var(--lf-bg) 15%,var(--lf-accent-wash) 90%),var(--lf-surface);padding:clamp(16px,4vw,32px)}
  .player-card .identity-avatar{width:clamp(72px,14vw,130px);height:auto;aspect-ratio:1;border-radius:50%;border:3px solid var(--lf-accent);background:var(--lf-bg)}
  .player-card h1{font:800 clamp(26px,5vw,48px)/1.02 var(--lf-heading);overflow-wrap:anywhere}
  .player-card p{font:700 16px/1.1 var(--lf-heading)}
  .player-statistics div{background:var(--lf-surface);border-radius:var(--lf-radius)}
  .player-statistics dd{font:800 clamp(24px,4vw,36px)/1 var(--lf-heading);color:var(--lf-accent);font-variant-numeric:tabular-nums}
</style>
