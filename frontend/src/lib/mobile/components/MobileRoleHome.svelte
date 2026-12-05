<script lang="ts">
  import {untrack} from 'svelte';
  import type {MobileRole,MobileTab} from '../navigation.ts';
  import {TAB_NAMES,ROLE_NAMES,fanPublicDestination} from '../navigation.ts';
  import type {MobileCalendar,MobileCalendarItem,AvailabilityStatus} from '../calendar.ts';
  import {clubToday,CALENDAR_KIND_LABELS,formatCalendarDate,isCalendarKind} from '../calendar.ts';
  import {ROLE_HOME_SHORTCUTS,trustedRoleHomeEvents,trustedNextRoleMatch,
    isTrustedRoleHomeContext,trustedRoleHomeCancelledEvents,
    trustedPlayerTrainingResponsesNeeded} from '../role-home.ts';
  import './mobile-theme.css';
  import { publicImages } from '../../public/images.ts';
  import MobileIcon from './MobileIcon.svelte';

  type HomeRole=Exclude<MobileRole,'parent'>;
  interface Props {
    role:HomeRole;identityId:string;userName:string;
    organizationId?:string|null;calendar:MobileCalendar|null;
    calendarStatus:'idle'|'loading'|'ready'|'error';calendarError:string|null;
    busy?:boolean;today?:string;
    onLoadCalendar:(month:string)=>Promise<boolean>|boolean;
    onNavigate:(tab:MobileTab)=>Promise<void>|void;
    onRespond?:(item:MobileCalendarItem,status:AvailabilityStatus)=>Promise<boolean>|boolean;
  }
  let {role,identityId,userName,organizationId=null,calendar,calendarStatus,
    calendarError,busy=false,today=clubToday(),onLoadCalendar,onNavigate,onRespond}:Props=$props();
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
    <h2 id={id+'-tools'}>{role==='fan'?'Ο σύλλογός μου':'Γρήγορη πρόσβαση'}</h2>
    <div class="shortcuts">
      {#each shortcuts as tab (tab)}
        {@const publicHref = role==='fan'&&tab==='potm'?'/app?tab=potm':fanPublicDestination(tab, role)}
        {#if publicHref}
          <a class="shortcut" href={publicHref}
            data-testid={'fan-home-'+tab}><strong>{TAB_NAMES[tab]}</strong><MobileIcon name="arrow" size={17} /></a>
        {:else}
          <button type="button" class="shortcut" disabled={busy||(needsOrganization&&role==='management')}
            onclick={()=>void onNavigate(tab)}><strong>{TAB_NAMES[tab]}</strong><MobileIcon name="arrow" size={17} /></button>
        {/if}
      {/each}
    </div>
  </section>
{/snippet}

<section class="role-home" data-testid={role+'-dashboard-home'} data-home-role={role} aria-labelledby={id+'-title'}>
  <header class="hero app-hero" class:has-photo={role==='player'||role==='coach'} class:hero-photographic={role==='player'||role==='coach'}
    data-testid="mobile-role-photo-hero"
    style:background-image={role==='player'||role==='coach'
      ? `linear-gradient(90deg,#080808f7 0%,#080808d9 42%,#08080866 100%),linear-gradient(0deg,#080808e0,transparent 80%),url("${publicImages.hero}"),url('/club/sideline-background.webp')`
      : undefined}>
    <p class="app-kicker">ΛΕΥΤΕΡΙΑ FC · {ROLE_NAMES[role]}</p>
    <h1 id={id+'-title'}>Καλώς ήρθες, <span>{userName}</span></h1>
    <p class="intro">
      {#if role==='player'}Το ποδόσφαιρό μου · πρόγραμμα και ενημερώσεις της ομάδας μου.
      {:else if role==='coach'}Οι προπονήσεις, οι αθλητές μου και η επικοινωνία με την ομάδα.
      {:else if role==='management'}Οι δραστηριότητες του επιλεγμένου οργανισμού και τα εργαλεία διοίκησης.
      {:else}Τα νέα, οι αγώνες και οι ψηφοφορίες της Λευτεριάς FC.{/if}
    </p>
    {#if role==='fan'}
      <a class="app-hero-action" href="/app?tab=matches">Αγώνες <MobileIcon name="arrow" size={17} /></a>
    {:else if !needsOrganization}
      <button class="app-hero-action" type="button" disabled={busy} onclick={()=>void onNavigate('calendar')}>
        Άνοιγμα προγράμματος <MobileIcon name="arrow" size={17} />
      </button>
    {/if}
  </header>
  {#if role==='fan'}
    {@render shortcutPanel()}
    <section class="panel app-surface" aria-labelledby={id+'-fan'}>
      <h2 id={id+'-fan'}>Η Λευτεριά κοντά σου</h2>
      <p>Εξερεύνησε τα επίσημα νέα και τους αγώνες. Το εκπαιδευτικό HUB για φιλάθλους απαιτεί ξεχωριστή επαληθευμένη συνδρομή· η επιλογή ενδιαφέροντος δεν δίνει πρόσβαση σε παιδικά δεδομένα.</p>
      <a class="standalone-link" href="/app?tab=news">Τελευταία νέα ›</a>
    </section>
  {:else}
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
    <section class="panel app-surface matchday" class:solo-match={!showAgenda} aria-labelledby={id+'-matchday'} data-testid="role-home-matchday">
      <h2 id={id+'-matchday'}>Ο επόμενος αγώνας</h2>
      {#if needsOrganization}
        <p class="notice">Επίλεξε τον οργανισμό για να δεις επιτρεπόμενους αγώνες.</p>
      {:else if calendarUnavailable}
        <p class="notice error" role="status">Δεν ήταν δυνατή η φόρτωση του αγώνα.</p>
      {:else if !contextIsCurrent}
        <p class="notice" role="status">Επαλήθευση αγωνιστικού προγράμματος…</p>
      {:else if nextMatch}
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
      {:else}
        <p class="notice">Δεν υπάρχει δημοσιευμένος επόμενος αγώνας στα φορτωμένα δεδομένα του μήνα.</p>
      {/if}
    </section>
    {#if showAgenda}
    <section class="panel app-surface" aria-labelledby={id+'-schedule'} data-testid="role-home-schedule">
      <div class="panel-heading">
        <h2 id={id+'-schedule'}>Σήμερα & επόμενα</h2>
        <button type="button" disabled={busy||needsOrganization} onclick={()=>void onNavigate('calendar')}>Πλήρες πρόγραμμα ›</button>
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
            <li>
              <span class="day">{formatCalendarDate(event.date,{day:'numeric',month:'short'})}</span>
              <span class="event-copy"><strong>{event.title}</strong><small>{(isCalendarKind(event.kind)?CALENDAR_KIND_LABELS[event.kind]:'Δραστηριότητα')}{event.start_time?' · '+event.start_time:''}</small></span>
            </li>
          {/each}
        </ol>
      {/if}
    </section>
    {/if}
    {@render shortcutPanel()}
  {/if}
</section>
<style>
  .role-home { display:grid; gap:16px; }
  .hero { grid-column:1/-1; min-height:clamp(222px,27vw,318px); }
  .hero.hero-photographic { background-position:65% 42%; }
  .hero h1 span { color:var(--lf-accent); }
  .hero .intro { max-width:42ch; margin:0; color:var(--lf-paper); font-size:15px; }
  .panel h2 { font-size:clamp(23px,3vw,30px); }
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
  .shortcuts { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
  .shortcut { display:flex; align-items:center; justify-content:space-between; gap:6px; min-height:52px; padding:9px 10px; border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-bg); color:var(--lf-text); text-align:left; text-decoration:none; cursor:pointer; }
  .shortcut strong { font-size:15px; overflow-wrap:anywhere; }
  .shortcut :global(svg) { flex-shrink:0; color:var(--lf-accent); }
  .shortcut:hover:not(:disabled) { border-color:var(--lf-brand-edge); background:var(--lf-elevated); }
  .standalone-link { display:inline-flex; align-items:center; min-height:44px; color:var(--lf-accent-bright); font-weight:700; }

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

  .matchday { background:var(--lf-elevated); }
  .matchday h3 { margin:6px 0; font-size:25px; }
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
  @media(max-width:430px) {
    .hero.hero-photographic { background-position:61% center; }
    .match-rsvp button, .player-training-buttons button { flex:1 1 auto; }
  }
</style>
