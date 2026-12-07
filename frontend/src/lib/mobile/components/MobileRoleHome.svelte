<script lang="ts">
  import {untrack} from 'svelte';
  import type {MobileRole,MobileTab} from '../navigation.ts';
  import {tabNameFor,ROLE_NAMES} from '../navigation.ts';
  import type {MobileCalendar,MobileCalendarItem,AvailabilityStatus} from '../calendar.ts';
  import {clubToday,CALENDAR_KIND_LABELS,formatCalendarDate,isCalendarKind} from '../calendar.ts';
  import {ROLE_HOME_SHORTCUTS,trustedRoleHomeEvents,trustedNextRoleMatch,
    isTrustedRoleHomeContext,trustedRoleHomeCancelledEvents,
    trustedPlayerTrainingResponsesNeeded} from '../role-home.ts';
  import './mobile-theme.css';
  import MobileIcon from './MobileIcon.svelte';
  import MobileFanClubFeed from './MobileFanClubFeed.svelte';
  import type {PlayerVerifiedMatchStatistics} from '../matchday.ts';
  import type {MobileIconName} from './component-types.ts';
  import { publicImages } from '../../public/images.ts';
  import type {ClubHomePreview} from '../club-home.ts';

  type HomeRole=Exclude<MobileRole,'parent'>;
  interface Props {
    role:HomeRole;identityId:string;userName:string;
    avatarUrl?:string|null;playerStatistics?:PlayerVerifiedMatchStatistics[]|null;
    organizationId?:string|null;calendar:MobileCalendar|null;
    calendarStatus:'idle'|'loading'|'ready'|'error';calendarError:string|null;
    busy?:boolean;today?:string;
    clubHome?:ClubHomePreview|null;clubHomeLoading?:boolean;
    onLoadCalendar:(month:string)=>Promise<boolean>|boolean;
    onNavigate:(tab:MobileTab)=>Promise<void>|void;
    onRespond?:(item:MobileCalendarItem,status:AvailabilityStatus)=>Promise<boolean>|boolean;
  }
  let {role,identityId,userName,avatarUrl=null,playerStatistics=null,organizationId=null,calendar,calendarStatus,
    calendarError,busy=false,today=clubToday(),clubHome=null,onLoadCalendar,onNavigate,onRespond}:Props=$props();
  const id=$props.id();
  const needsOrganization=$derived(role==='management'&&!organizationId);
  const contextIsCurrent=$derived(calendarStatus==='ready'&&role!=='fan'&&
    isTrustedRoleHomeContext(calendar,role,identityId,organizationId,today));
  const calendarUnavailable=$derived(calendarStatus==='error'||calendarStatus==='ready'&&!contextIsCurrent);
  const shortcuts=$derived(ROLE_HOME_SHORTCUTS[role]);
  const cancellations=$derived(role==='fan'||!contextIsCurrent?[]:
    trustedRoleHomeCancelledEvents(calendar,role,identityId,organizationId,today));
  const nextMatch=$derived(role==='fan'||!contextIsCurrent?null:
    trustedNextRoleMatch(calendar,role,identityId,organizationId,today));
  const upcoming=$derived(role==='fan'||!contextIsCurrent?[]:
    trustedRoleHomeEvents(calendar,role,identityId,organizationId,today,5)
      .filter(event=>!nextMatch||event.id!==nextMatch.id||event.kind!==nextMatch.kind||
        event.organization_id!==nextMatch.organization_id)
      .slice(0,4));
  const moreCalendarPages=$derived(contextIsCurrent&&calendar?.next_offset!=null);
  const showAgenda=$derived(!nextMatch||upcoming.length>0||moreCalendarPages);
  const playerRsvp=$derived(role==='player'&&nextMatch&&calendar?.selected_player_id
    ?(nextMatch.responses.find(r=>r.player_id===calendar?.selected_player_id)?.status??null):null);
  const trainingResponsesNeeded=$derived(role==='player'&&contextIsCurrent&&onRespond
    ?trustedPlayerTrainingResponsesNeeded(calendar,identityId,today):[]);
  const ownPlayer = $derived(role==='player' && contextIsCurrent ? calendar?.players[0] : null);
  const statistics = $derived(ownPlayer ? playerStatistics?.find(row =>
    row.player_id===ownPlayer.id && row.organization_id===ownPlayer.organization_id)?.statistics : null);
  const shortcutIcons = {
    calendar:'calendar', hub:'grid', chat:'messages', announcements:'bell', profile:'user',
    squad:'users', teams:'users', financials:'wallet', matches:'trophy', news:'grid',
    team:'users', shop:'cart', potm:'trophy'
  } satisfies Record<(typeof ROLE_HOME_SHORTCUTS)[HomeRole][number], MobileIconName>;
  const shortcutDetails: Partial<Record<HomeRole, Partial<Record<MobileTab, string>>>> = {
    player: { calendar:'Προπονήσεις', matches:'Ομάδα', hub:'Εκπαίδευση', chat:'Ομάδα' },
    coach: { squad:'Ανατροφοδότηση παικτών', calendar:'Προπονήσεις', chat:'Ομάδα', announcements:'Ενημερώσεις συλλόγου' },
    management: { calendar:'Προπονήσεις και αγώνες', teams:'Τμήματα συλλόγου', financials:'Τιμολόγια', chat:'Συνομιλίες' }
  };
  let requestedScope=$state('');
  $effect(()=>{
    const scope=identityId+':'+role+':'+(organizationId??'')+':'+today.slice(0,7);
    if(role==='fan'||needsOrganization||busy||contextIsCurrent||requestedScope===scope)return;
    requestedScope=scope;
    untrack(()=>{void onLoadCalendar(today.slice(0,7));});
  });
</script>
{#snippet shortcutPanel()}
  <section class="panel app-surface shortcut-panel" aria-labelledby={id+'-tools'}>
    <h2 class="visually-hidden" id={id+'-tools'}>Γρήγορη πρόσβαση</h2>
    <div class="shortcuts">
      {#each shortcuts.slice(0,4) as tab (tab)}
        <button type="button" class="shortcut" disabled={busy||(needsOrganization&&role==='management')}
          onclick={()=>void onNavigate(tab)}>
          <MobileIcon name={tab==='chat' && role!=='management' ? 'bell' : shortcutIcons[tab]} size={19}/>
          <strong>{tabNameFor(tab, role)}</strong>
          <small class="shortcut-detail">{shortcutDetails[role]?.[tab]}</small>
        </button>
      {/each}
    </div>
  </section>
{/snippet}

<section class="role-home" data-testid={role+'-dashboard-home'} data-home-role={role} aria-labelledby={id+'-title'}>
  {#if role==='fan'}
    <MobileFanClubFeed headingId={id+'-title'} preview={clubHome}/>
  {:else}
    {#if role==='player'}
      <header class="player-card" data-testid="player-hero-card">
        <button class="identity-avatar" disabled={busy} onclick={()=>void onNavigate('profile')} aria-label="Το προφίλ μου">
          {#if avatarUrl}<img src={avatarUrl} alt="" />{:else}<MobileIcon name="user" size={24} />{/if}
        </button>
        <div><h1 id={id+'-title'}>{ownPlayer?.name || userName}</h1>
          <p>{ownPlayer?.organization_id==='lefteria_fc_academy' ? 'Ακαδημία' : ownPlayer?.organization_id==='lefteria_fc' ? 'Λευτεριά FC' : ROLE_NAMES[role]}</p>
        </div>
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
      <header class="role-greeting" data-testid="mobile-role-home-hero">
        <div><p>Welcome back,</p><h1 id={id+'-title'}>{userName || ROLE_NAMES[role]}</h1></div>
        {#if role==='management'}
          <time datetime={today}>{formatCalendarDate(today,{weekday:'long',day:'numeric',month:'short',year:'numeric'})}</time>
        {:else}
          <button class="calendar-action" type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>
            <MobileIcon name="calendar" size={17} /> Πρόγραμμα
          </button>
        {/if}
      </header>
      {#if role==='coach'}
        <nav class="coach-sections" aria-label="Ενότητες προπονητή">
          <span aria-current="page">Επισκόπηση</span>
          {#each ['squad','calendar','matches'] as tab}
            <button type="button" disabled={busy} onclick={()=>void onNavigate(tab as MobileTab)}>{tabNameFor(tab as MobileTab,role)}</button>
          {/each}
        </nav>
      {/if}
    {/if}
    {#if role==='management'}{@render shortcutPanel()}{/if}
    {#if cancellations.length}
      <section class="panel app-surface cancellations" role="status"
        aria-labelledby={id+'-cancellations'} data-testid="role-home-cancellations">
        <div class="panel-heading">
          <h2 id={id+'-cancellations'}>Ακυρώσεις προγράμματος</h2>
          <button type="button" disabled={busy}
            onclick={()=>void onNavigate('calendar')}>Ημερολόγιο ›</button>
        </div>
        <ul class="cancelled-events">
          {#each cancellations as item (item.kind+':'+item.id)}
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
    {#if role==='player' && trainingResponsesNeeded.length>0 && onRespond}
      <section class="panel app-surface player-training-queue" data-testid="player-training-response-queue"
        aria-labelledby={id+'-training-response-title'}>
        <div class="panel-heading">
          <div>
            <p class="eyebrow">Η ΣΥΜΜΕΤΟΧΗ ΜΟΥ</p>
            <h2 id={id+'-training-response-title'}>Απαντήσεις προπονήσεων</h2>
          </div>
          <button type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>
            Πρόγραμμα ›
          </button>
        </div>
        <p class="player-training-note">Μόνο οι επόμενες προπονήσεις σου με
          επιβεβαιωμένη ταυτότητα και χωρίς ήδη καταχωρισμένη απάντηση.</p>
        <ul class="player-training-items">
          {#each trainingResponsesNeeded as event (event.kind+':'+event.id)}
            <li data-testid="player-training-response-needed">
              <div class="player-training-copy">
                <strong>{event.title}</strong>
                <small>{formatCalendarDate(event.date,{weekday:'short',day:'numeric',month:'short'})}
                  {event.start_time?' · '+event.start_time:''}</small>
              </div>
              <div class="player-training-buttons" role="group"
                aria-label={'Διαθεσιμότητα προπόνησης '+event.title}>
                <button type="button" disabled={busy}
                  onclick={()=>void onRespond?.(event,'going')}>Θα έρθω</button>
                <button type="button" disabled={busy}
                  onclick={()=>void onRespond?.(event,'not_going')}>Δεν θα έρθω</button>
                <button type="button" disabled={busy}
                  onclick={()=>void onRespond?.(event,'maybe')}>Ίσως</button>
              </div>
            </li>
          {/each}
        </ul>
        <p class="player-training-note">Η απάντησή σου αποθηκεύεται μόνο μετά
          την επιβεβαίωση από το σύστημα.</p>
      </section>
    {/if}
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
            {#each [['going','Θα έρθω'],['not_going','Δεν θα έρθω'],['maybe','Ίσως']] as choice}
              <button type="button" aria-pressed={playerRsvp===choice[0]}
                onclick={()=>void onRespond?.(nextMatch,choice[0] as AvailabilityStatus)}>{choice[1]}</button>
            {/each}
          </fieldset>
        {/if}
        <div class="match-actions">
          <button type="button" class="match-open" disabled={busy}
            onclick={()=>void onNavigate('matches')}>Πρόγραμμα αγώνων ›</button>
          {#if !showAgenda}
            <button type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>Πλήρες πρόγραμμα ›</button>
          {/if}
        </div>
    </section>
    {/if}
    {#if role==='coach'}{@render shortcutPanel()}{/if}
    {#if showAgenda}
    <section class="panel app-surface agenda" aria-labelledby={id+'-schedule'} data-testid="role-home-schedule">
      <div class="panel-heading">
        <h2 id={id+'-schedule'}>Σήμερα &amp; Επόμενα</h2>
        <button type="button" disabled={busy||needsOrganization} onclick={()=>void onNavigate('calendar')}><span class="desktop-agenda">Πλήρες πρόγραμμα ›</span><span class="phone-agenda">Ημερολόγιο</span></button>
      </div>
      {#if needsOrganization}
        <p class="notice" role="status">Επίλεξε οργανισμό από την επίσημη επιλογή επάνω πριν εμφανιστεί το πρόγραμμα.</p>
      {:else if calendarUnavailable}
        <p class="notice error" role="alert">{calendarError||'Το πρόγραμμα δεν είναι διαθέσιμο.'}</p>
        <button type="button" disabled={busy} onclick={()=>void onLoadCalendar(today.slice(0,7))}>Δοκιμή ξανά</button>
      {:else if !contextIsCurrent}
        <p class="notice" role="status">Έλεγχος του προσωπικού προγράμματος…</p>
      {:else if upcoming.length===0}
        <p class="notice">{moreCalendarPages ? 'Υπάρχουν επιπλέον καταχωρίσεις στο πλήρες πρόγραμμα.' : 'Δεν υπάρχουν επόμενες δημοσιευμένες δραστηριότητες στα φορτωμένα δεδομένα του μήνα.'}</p>
      {:else}
        <ol class="events">
          {#each upcoming as event (event.kind+':'+event.id)}
            {@const kindLabel = isCalendarKind(event.kind) ? CALENDAR_KIND_LABELS[event.kind] : 'Δραστηριότητα'}
            <li>
              <span class="day">{formatCalendarDate(event.date,{day:'numeric',month:'short'})}</span>
              {#if role==='management'}<strong class="event-time phone-agenda">{event.start_time || '—'}</strong>{/if}
              <span class="event-kind phone-agenda" class:training={event.kind === 'training'}>
                {#if event.kind === 'training'}
                  <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m3 19 8.1-16.4a1 1 0 0 1 1.8 0L21 19M3 19c0 1.66 4.03 3 9 3s9-1.34 9-3-4.03-3-9-3-9 1.34-9 3Z"/></svg>
                {:else}
                  <MobileIcon name={event.kind === 'match' ? 'trophy' : 'calendar'} size={17}/>
                {/if}
              </span>
              <span class="event-copy">
                {#if role==='management'}<span class="event-category phone-agenda">{kindLabel} · {formatCalendarDate(event.date,{weekday:'short',day:'numeric',month:'short'})}</span>{/if}
                <strong>{event.title}</strong>
                <small class="desktop-agenda">{kindLabel}{event.start_time?' · '+event.start_time:''}</small>
                {#if role!=='management' || event.location}
                  <small class="phone-agenda">{role==='management' ? event.location : formatCalendarDate(event.date,{weekday:'short',day:'numeric',month:'short'}) + (event.start_time ? ' · ' + event.start_time : '')}</small>
                {/if}
              </span>
            </li>
          {/each}
        </ol>
      {/if}
    </section>
    {/if}
    {#if shortcuts.length>4}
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
  .role-home { display:grid; gap:14px; min-width:0; }
  .role-greeting, .player-card, .coach-sections, .player-statistics { grid-column:1/-1; }
  .role-greeting { display:flex; align-items:center; justify-content:space-between; gap:12px; }
  .role-greeting p { color:#d6d6d6; font:400 16px/1.25 system-ui,sans-serif; margin:0 0 3px; }
  .role-greeting h1, .player-card h1 { font:700 16px/1.2 var(--lf-heading); margin:0; overflow-wrap:anywhere; }
  .role-greeting time { max-width:82px; text-align:right; font-size:10px; line-height:1.25; color:#d0d0d0; }
  .calendar-action { display:flex; align-items:center; gap:6px; min-height:44px; padding:6px 8px; border:1px solid var(--lf-accent); border-radius:4px; background:transparent; color:var(--lf-accent); cursor:pointer; }
  .coach-sections { display:flex; gap:14px; overflow-x:auto; border-bottom:1px solid var(--lf-line); scrollbar-width:none; }
  .coach-sections > * { display:grid; place-items:center; min-height:42px; padding:0 8px; border:0; border-bottom:2px solid transparent; font:600 13px/1.2 var(--lf-heading); color:#d0d0d0; background:transparent; }
  .coach-sections button { cursor:pointer; }
  .coach-sections [aria-current] { border-color:var(--lf-accent); color:var(--lf-accent); }

  .player-card { display:flex; gap:16px; align-items:center; padding:20px 16px; border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); border-radius:7px; background:linear-gradient(135deg,#17120a,#101010 52%,#0b0b0b); }
  .identity-avatar { width:64px; height:64px; flex:none; display:grid; place-items:center; border:2px solid color-mix(in srgb,var(--lf-accent) 40%,transparent); border-radius:7px; padding:0; overflow:hidden; color:var(--lf-accent); background:#1a1a1a; cursor:pointer; }
  .identity-avatar img { width:100%; height:100%; object-fit:cover; }
  .player-card p { color:var(--lf-accent); margin:4px 0 0; font-size:13px; }
  .player-statistics { display:grid; grid-template-columns:repeat(4,minmax(0,1fr)); gap:8px; margin:0; }
  .player-statistics div { display:flex; flex-direction:column; align-items:center; justify-content:center; min-width:0; padding:10px; border:1px solid var(--lf-line); border-radius:7px; background:#111; }
  .player-statistics :global(svg) { box-sizing:content-box; padding:6px; margin-bottom:6px; color:var(--lf-accent); background:color-mix(in srgb,var(--lf-accent) 12%,transparent); border-radius:6px; }
  .player-statistics dd { order:1; font-weight:700; margin:0; line-height:1; }
  .player-statistics dt { order:2; color:var(--lf-muted); font-size:10px; margin-top:3px; }

  .panel.app-surface { border-radius:7px; padding:12px; }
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
  .notice.error { color:#ffc2bf; }
  .shortcuts { display:grid; grid-template-columns:repeat(4,minmax(0,1fr)); gap:6px; }
  .shortcut { display:flex; flex-direction:column; justify-content:center; align-items:center; gap:6px; min-width:0; min-height:76px; padding:8px 4px; border:1px solid var(--lf-line); border-radius:5px; background:#101212; color:var(--lf-text); text-align:center; cursor:pointer; }
  .more-shortcuts { display:flex; flex-wrap:wrap; gap:6px; grid-column:1/-1; }
  .more-shortcuts button { display:flex; align-items:center; gap:6px; min-height:44px; border:0; background:none; padding:4px 8px; color:var(--lf-accent); cursor:pointer; }
  .shortcut strong { font:700 12px/1.1 var(--lf-heading); overflow-wrap:anywhere; }
  .shortcut :global(svg) { flex-shrink:0; color:var(--lf-accent); }
  .shortcut:hover:not(:disabled) { border-color:var(--lf-brand-edge); background:var(--lf-elevated); }
  [data-home-role='coach'] .shortcuts, [data-home-role='player'] .shortcuts { grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
  [data-home-role='player'] .shortcut { flex-direction:row; min-height:72px; border-top:2px solid var(--lf-accent); background:#111; }
  .cancellations { border-color:#9c654f; background:#332820; }
  .cancellations h2 { color:#ffcbab; }
  .cancelled-events, .player-training-items { display:grid; gap:8px; list-style:none; margin:10px 0 0; padding:0; }
  .cancelled-events li { display:grid; gap:5px; padding:12px; border:1px solid #845a49; border-radius:8px; overflow-wrap:anywhere; }
  .cancelled-events small { color:#ffcbab; font-size:13px; }
  .cancelled-events p, .cancel-note, .player-training-note { margin:0; color:var(--lf-muted); font-size:14px; }
  .cancel-note, .player-training-note { margin:10px 0 0; }

  .eyebrow { margin:0 0 6px; color:var(--lf-accent); font-size:12px; font-weight:700; letter-spacing:.06em; }
  .player-training-queue { border-left:3px solid var(--lf-accent); }
  .player-training-items li { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:9px; padding:11px; border:1px solid var(--lf-line); border-radius:8px; }
  .player-training-copy { display:grid; flex:1 1 155px; min-width:0; gap:4px; }
  .player-training-copy small { color:var(--lf-muted); font-size:13px; }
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
  .day { flex:0 0 66px; padding:4px; border-radius:6px; background:var(--lf-bg); color:var(--lf-accent-bright); font-size:14px; font-weight:700; text-align:center; }
  .event-copy { display:grid; gap:2px; min-width:0; }
  .event-copy strong { font-size:16px; overflow-wrap:anywhere; }
  .event-copy small { color:var(--lf-muted); font-size:14px; }

  @media(min-width:730px) and (max-width:1023px), (min-width:1190px) {
    .role-home { grid-template-columns:repeat(2,minmax(0,1fr)); align-items:start; }
    .role-home:not([data-home-role='fan']) .shortcut-panel { grid-column:1/-1; }
    .role-home:not([data-home-role='fan']) .shortcuts { grid-template-columns:repeat(auto-fit,minmax(min(100%,150px),1fr)); }
    .cancellations, .player-training-queue, .solo-match { grid-column:1/-1; }
  }
  @media(min-width:730px) {
    [data-home-role='management'] .shortcut-panel { order:1; }
    [data-home-role='management'] .more-shortcuts { order:2; }
  }
  @media(max-width:729px) {
    .shortcut-detail { display:block; min-width:0; max-width:100%; font:400 10px/1.25 var(--lf-body); color:var(--lf-muted); }
    .player-card { min-height:128px; padding-bottom:40px; margin-bottom:10px; background:linear-gradient(135deg,#241d12,#101010 58%,#14110c); }
    .player-card h1 { font:600 12px/1.45 var(--lf-body); }
    .player-card p { margin-top:8px; }
    .player-statistics { margin-bottom:6px; }
    .player-statistics div { min-height:91px; justify-content:flex-start; }
    .player-statistics :global(svg) { width:13px; height:13px; padding:7.5px; border-radius:4px; }
    .player-statistics dd { font-size:14px; line-height:1.3; }
    [data-home-role='player'] .shortcut { display:grid; grid-template-columns:26px minmax(0,1fr); align-content:center; justify-items:start; gap:3px 9px; min-height:59px; padding:9px 12px; border-left:0; border-radius:0; text-align:left; }
    [data-home-role='player'] .shortcut :global(svg) { grid-row:1/3; justify-self:center; }
    [data-home-role='player'] .shortcut strong { font-size:14px; }
    [data-home-role='coach'] .role-greeting { min-height:62px; }
    [data-home-role='coach'] .role-greeting > div { align-self:flex-start; }
    .coach-sections { margin-inline:-14px; padding-inline:8px; }
    [data-home-role='coach'] .shortcut-panel { margin-top:-2px; }
    [data-home-role='coach'] .shortcut { min-height:80px; }
    [data-home-role='management'] .shortcut-panel { margin-bottom:6px; }
    [data-home-role='management'] .shortcuts { grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
    [data-home-role='management'] .shortcut { display:grid; grid-template-columns:minmax(0,1fr) 30px; align-content:center; gap:4px 8px; min-height:64px; padding:8px 10px; border-radius:6px; background:linear-gradient(115deg,#121817,#101010 72%); text-align:left; }
    [data-home-role='management'] .shortcut :global(svg) { grid-column:2; grid-row:1/3; justify-self:center; }
    [data-home-role='management'] .shortcut strong { font-size:16px; }
    [data-home-role='management'] .shortcut-detail { color:#bdbdbd; }
    .agenda.panel { padding:0; border:0; background:none; }
    .agenda .panel-heading { align-items:center; }
    .agenda .panel-heading h2 { margin:0; font:600 16px/1.4 -apple-system,BlinkMacSystemFont,"Segoe UI",Roboto,sans-serif; }
    .agenda .panel-heading button { border:0; background:none; padding:0; color:var(--lf-accent); font:600 13px/1.2 var(--lf-body); }
    .agenda .day, .agenda .desktop-agenda { display:none; }
    .phone-agenda { display:inline; }
    .events { margin:10px 0 0; overflow:hidden; border:1px solid var(--lf-line); border-radius:6px; background:#111; }
    .events li { align-items:center; gap:12px; min-height:64px; padding:7px 12px; }
    .events li:first-child { border-top:0; }
    .event-kind { display:grid; flex:none; width:40px; height:40px; place-items:center; border-radius:7px; color:var(--lf-accent); background:color-mix(in srgb,var(--lf-accent) 10%,transparent); }
    .event-kind.training { color:#34d399; background:#10b9811a; }
    [data-home-role='management'] .events { background:#0d0f10; }
    [data-home-role='management'] .events li { min-height:70.4px; padding:7px 9px; }
    [data-home-role='management'] .event-kind { width:32px; height:32px; border-radius:3px; color:var(--lf-accent); background:color-mix(in srgb,var(--lf-accent) 10%,transparent); }
    .event-time { min-width:40px; text-align:center; font-size:13px; font-variant-numeric:tabular-nums; }
    .event-category { font:400 13px/1.4 var(--lf-body); letter-spacing:.025em; text-transform:uppercase; color:var(--lf-accent); }
    .event-copy strong { line-height:1; }
    .event-copy small { line-height:1.3; }
  }
  @media(max-width:430px) {
    .match-rsvp button, .player-training-buttons button { flex:1 1 auto; }
  }
</style>
