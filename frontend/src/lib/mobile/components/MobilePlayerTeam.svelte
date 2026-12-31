<script lang="ts">
  import {searchKey} from '../../public/fixture-month';
  import { clubToday, formatCalendarDate } from '../calendar.ts';
  import type { MobileAuthController } from '../controller.ts';
  import {
    playerTeamKind, readPlayerTeams, readPlayerTeamDetail, playerTeamHref,
    playerTeamCommunicationHref, playerTeamActivityHref, positionLabel,
    type PlayerTeamDirectory, type PlayerTeamDetail, type PlayerTeamSession
  } from '../player-team.ts';
  import MobileIcon from './MobileIcon.svelte';

  let {controller,identityId,initialKind,initialTeam,day,onNavigate}:{
    controller:MobileAuthController;identityId:string;initialKind:string|null;
    initialTeam:string|null;day:string;onNavigate:(href:string)=>void|Promise<void>;
  }=$props();
  const componentId=$props.id();
  let directory=$state.raw<PlayerTeamDirectory|null>(null);
  let detail=$state.raw<PlayerTeamDetail|null>(null);
  let live=$state.raw<PlayerTeamSession|null>(null);
  let status=$state<'loading'|'ready'|'empty'|'denied'|'error'>('loading');
  let attempt=$state(0);
  let failedBanner=$state<string|null>(null);
  const verifiedPlayer=$derived($controller.status==='authenticated' && !$controller.busy &&
    $controller.user?.id===identityId && $controller.user.role==='player' &&
    $controller.user.current_role_available ? $controller.user : null);
  $effect(()=>{
    const source=controller, actor=identityId, kind=initialKind, teamId=initialTeam, today=day;
    const player=verifiedPlayer;
    void attempt;
    directory=null;detail=null;live=null;failedBanner=null;
    if (!player) {status='denied';return;}
    if (!today) {status='loading';return;}
    const session=source.playerTeamSession(actor);
    if (!session) {status='denied';return;}
    live=session;status='loading';
    const operation=new AbortController();
    const current=()=>!operation.signal.aborted && session.isCurrent() && today===clubToday();
    void (async()=>{
      const received=await session.teams(operation.signal);
      if (!current()) return;
      const confirmed=readPlayerTeams(received,actor);
      if (!confirmed) {status='denied';return;}
      directory=confirmed;
      const requested=kind!==null || teamId!==null;
      const chosen=requested
        ? playerTeamKind(kind) && teamId ? confirmed.teams.find(t=>t.kind===kind && t.id===teamId) : undefined
        : confirmed.teams[0];
      if (!chosen) {status=!requested && !confirmed.teams.length?'empty':'denied';return;}
      const response=await session.detail(chosen.kind,chosen.id,operation.signal);
      if (!current()) return;
      const result=readPlayerTeamDetail(response,confirmed,chosen.kind,chosen.id,today);
      detail=result;status=result?'ready':'denied';
    })().catch(()=>{if (current()) {detail=null;status='error';}});
    return ()=>{operation.abort();directory=null;detail=null;live=null;};
  });
  const currentDetail=$derived(verifiedPlayer && live?.isCurrent() ? detail : null);
  const selectedKey=$derived(currentDetail ? currentDetail.team.kind+':'+currentDetail.team.id : '');
  const activities=$derived(currentDetail ? [...currentDetail.activities].sort((a,b)=>
    a.date.localeCompare(b.date) || (a.start_time??'').localeCompare(b.start_time??'') ||
    a.kind.localeCompare(b.kind) || a.id.localeCompare(b.id)) : []);
  const nextActivity=$derived(activities.find(a=>!a.is_cancelled && a.end_date>=day));
  const self=$derived(currentDetail?.roster.find(person=>person.id===currentDetail?.player_id));
  let lineupQuery=$state('');
  const lineup=$derived(currentDetail?.roster.filter(player=>searchKey([player.name,player.number,positionLabel(player.position)].join(' ')).includes(searchKey(lineupQuery.trim().replace(/^#/,''))))??[]);
  let fixtureFilter=$state<'all'|'training'|'match'>('all');
  const kinds=[['all','Όλα'],['training','Προπονήσεις'],['match','Αγώνες']] as const;
  const staffRoles:Record<string,string>={
    'Head Coach':'Πρώτος προπονητής','Assistant Coach':'Βοηθός προπονητή',
    'Goalkeeper Coach':'Προπονητής τερματοφυλάκων','Fitness Coach':'Γυμναστής',
    'Physiotherapist':'Φυσιοθεραπευτής','Team Manager':'Υπεύθυνος ομάδας',
    'Youth Coach':'Προπονητής υποδομών','Scout':'Ανιχνευτής ταλέντων'
  };
  const communication=[
    {destination:'group',icon:'messages',title:'Συνομιλία ομάδας',description:'Παίκτες και τεχνική ομάδα'},
    {destination:'announcements',icon:'news',title:'Ανακοινώσεις',description:'Οι ενημερώσεις της ομάδας σου'},
    {destination:'private',icon:'user',title:'Προσωπικά μηνύματα',description:'Από προπονητές και διοίκηση'}
  ] as const;
  function follow(event:MouseEvent,href:string) {
    if (event.button!==0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    if (verifiedPlayer && live?.isCurrent()) void onNavigate(href);
  }
  function selectTeam(value:string) {
    const chosen=directory?.teams.find(t=>t.kind+':'+t.id===value);
    if (chosen && verifiedPlayer && live?.isCurrent()) void onNavigate(playerTeamHref(chosen.kind,chosen.id));
  }
</script>

<section class="player-team" data-testid="player-team" aria-label="Η ομάδα μου" aria-busy={status==='loading'}>
  {#if directory && directory.teams.length>1 && verifiedPlayer && live?.isCurrent()}
    <div class="team-picker">
      <label for={componentId+'-team'}>Η ομάδα μου</label>
      <select id={componentId+'-team'} value={selectedKey} disabled={status==='loading'}
        onchange={event=>selectTeam(event.currentTarget.value)} data-testid="player-team-picker">
        {#if !selectedKey}<option value="" disabled>Επίλεξε ομάδα</option>{/if}
        {#each directory.teams as team (team.kind+':'+team.id)}
          <option value={team.kind+':'+team.id}>{team.name}</option>
        {/each}
      </select>
    </div>
  {/if}
  {#if status==='loading'}
    <div class="state-panel" role="status" data-testid="player-team-loading">
      <MobileIcon name="crest" size={30}/><p>Φόρτωση της ομάδας σου…</p>
    </div>
  {:else if status==='error'}
    <div class="state-panel" data-testid="player-team-error">
      <h1>Η ομάδα σου δεν φορτώθηκε</h1>
      <p role="alert">Δεν ήταν δυνατή η σύνδεση. Δοκίμασε ξανά.</p>
      <button type="button" class="action-button" onclick={()=>attempt++}>Δοκιμή ξανά</button>
    </div>
  {:else if status==='empty'}
    <div class="state-panel" data-testid="player-team-empty">
      <MobileIcon name="crest" size={36}/>
      <h1>Η ομάδα σου εμφανίζεται εδώ</h1>
      <p>Δεν έχει οριστεί ενεργή ομάδα για το προφίλ σου.</p>
      <a class="action-button" href="/app?tab=home" onclick={event=>follow(event,'/app?tab=home')}>Στην αρχική</a>
    </div>
  {:else if status==='denied' || !currentDetail || !directory}
    <div class="state-panel" data-testid="player-team-denied">
      <h1>Η ομάδα δεν είναι διαθέσιμη</h1>
      <p>Αυτή η ομάδα δεν είναι διαθέσιμη για τον λογαριασμό σου.</p>
      {#if directory && verifiedPlayer && live?.isCurrent()}
        <a class="action-button" href={playerTeamHref()} onclick={event=>follow(event,playerTeamHref())}>Οι ομάδες μου</a>
      {/if}
    </div>
  {:else}
    <header class="team-banner" data-testid="player-team-banner">
      {#if currentDetail.team.banner_url && failedBanner!==currentDetail.team.banner_url}
        <img src={currentDetail.team.banner_url} alt="" referrerpolicy="no-referrer"
          onerror={()=>failedBanner=currentDetail?.team.banner_url??null}/>
      {/if}
      <span class="team-crest" aria-hidden="true"><MobileIcon name="crest" size={30}/></span>
      <div class="team-identity">
        <p class="eyebrow">{currentDetail.organization_id==='lefteria_fc_academy'?'ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑΣ FC':'ΛΕΥΤΕΡΙΑ FC'}</p>
        <h1>{currentDetail.team.name}</h1>
        <p class="team-meta">{currentDetail.roster.length} παίκτες <span aria-hidden="true">·</span> Η ομάδα μου</p>
      </div>
    </header>

    {#if self}
      <a class="own-card" href="/app?tab=profile" onclick={event=>follow(event,'/app?tab=profile')}>
        <strong>{self.number>0?'#'+self.number:'Εσύ'}</strong>
        <span>{self.name}<small>{positionLabel(self.position)}</small></span>
        <MobileIcon name="arrow" size={20}/>
      </a>
    {/if}
    <nav class="team-jump" aria-label="Στην ομάδα μου">
      <a href={'#'+componentId+'-fixtures'}>Πρόγραμμα</a>
      <a href={'#'+componentId+'-roster'}>Ρόστερ</a>
      <a href={'#'+componentId+'-staff'}>Επιτελείο</a>
    </nav>
    <nav class="communication" aria-label="Επικοινωνία ομάδας" data-testid="player-team-communication">
      {#each communication as action}
        {@const href=playerTeamCommunicationHref(action.destination,directory,currentDetail.team)}
        {#if href}
          <a {href} onclick={event=>follow(event,href)} data-testid={'player-team-'+action.destination}>
            <span class="action-icon"><MobileIcon name={action.icon} size={22}/></span>
            <span><strong>{action.title}</strong><small>{action.description}</small></span>
            <span class="action-arrow"><MobileIcon name="arrow" size={18}/></span>
          </a>
        {/if}
      {/each}
    </nav>

    <div class="team-content">
      <div class="team-agenda">
        {#if nextActivity}
          {@const nextHref=playerTeamActivityHref(currentDetail.team,nextActivity)}
          <section class="next-activity" data-testid="player-team-next">
            <p class="eyebrow">{nextActivity.date<=day?'ΣΗΜΕΡΑ ΜΕ ΤΗΝ ΟΜΑΔΑ':'ΕΠΟΜΕΝΗ ΔΡΑΣΤΗΡΙΟΤΗΤΑ'}</p>
            <h2>{nextActivity.title}</h2>
            <p class="activity-meta">
              <span><MobileIcon name="calendar" size={16}/>{formatCalendarDate(nextActivity.date,{weekday:'short',day:'numeric',month:'short'})}</span>
              {#if nextActivity.start_time}<span><MobileIcon name="clock" size={16}/>{nextActivity.start_time.slice(0,5)}</span>{/if}
            </p>
            {#if nextActivity.location}<p class="location">{nextActivity.location}</p>{/if}
            {#if nextHref}<a class="activity-link" href={nextHref} onclick={event=>follow(event,nextHref)}>
              Προβολή {nextActivity.kind==='training'?'προπόνησης':'αγώνα'} <MobileIcon name="arrow" size={18}/>
            </a>{/if}
          </section>
        {/if}
        <section class="team-section" id={componentId+'-fixtures'} data-testid="player-team-schedule">
          <header class="section-title"><h2>Πρόγραμμα ομάδας</h2><MobileIcon name="calendar" size={22}/></header>
          {#if currentDetail.training_schedule}<p class="training-schedule">{currentDetail.training_schedule}</p>{/if}
          {#if activities.length}
            <div class="filter" role="group" aria-label="Είδος δραστηριότητας">
              {#each kinds as [kind,label]}
                <button type="button" aria-pressed={kind===fixtureFilter} onclick={()=>fixtureFilter=kind}>{label}</button>
              {/each}
            </div>
          {/if}
          <ul class="activity-list">
            {#each activities.filter(row=>fixtureFilter==='all'||row.kind===fixtureFilter) as activity (activity.kind+':'+activity.id)}
              {@const href=playerTeamActivityHref(currentDetail.team,activity)}
              {#snippet activityContent()}
                <time datetime={activity.date}>{formatCalendarDate(activity.date,{day:'numeric',month:'short'})}</time>
                <span class="activity-copy"><strong>{activity.title}</strong>
                  <small>{activity.kind==='training'?'Προπόνηση':'Αγώνας'}{activity.start_time?' · '+activity.start_time.slice(0,5):''}</small>
                  {#if activity.location}<small>{activity.location}</small>{/if}
                  {#if activity.is_cancelled}<small class="cancelled">Ακυρώθηκε</small>{/if}
                </span>
              {/snippet}
              <li class:cancelled-row={activity.is_cancelled}>
                {#if href}
                  <a class="activity-row" {href} onclick={event=>follow(event,href)}>
                    {@render activityContent()}<MobileIcon name="arrow" size={18}/>
                  </a>
                {:else}<div class="activity-row">{@render activityContent()}</div>{/if}
              </li>
            {:else}<li class="empty-copy">{fixtureFilter==='match'?'Δεν υπάρχουν αγώνες τις επόμενες 30 ημέρες.':fixtureFilter==='training'?'Δεν υπάρχουν προπονήσεις τις επόμενες 30 ημέρες.':'Δεν υπάρχουν προγραμματισμένοι αγώνες ή προπονήσεις τις επόμενες 30 ημέρες.'}</li>{/each}
          </ul>
        </section>
        <section class="team-section" id={componentId+'-staff'} data-testid="player-team-staff">
          <header class="section-title"><h2>Τεχνική ομάδα</h2><MobileIcon name="shield" size={22}/></header>
          <ul class="staff-list">
            {#each currentDetail.staff as person}
              <li><span class="staff-icon"><MobileIcon name="user" size={20}/></span><span><strong>{person.name}</strong><small>{staffRoles[person.role]??person.role}</small></span></li>
            {:else}<li class="empty-copy">Δεν έχουν αναρτηθεί μέλη της τεχνικής ομάδας.</li>{/each}
          </ul>
        </section>
      </div>
      <section class="team-section roster-section" id={componentId+'-roster'} data-testid="player-team-roster">
        <header class="section-title"><h2>Το ρόστερ μας</h2><span class="count">{currentDetail.roster.length}</span></header>
        {#if currentDetail.roster.length}
          <label class="lf-field-caption" for={componentId+'-roster'}>Αναζήτηση στο ρόστερ</label>
          <input id={componentId+'-roster'} type="search" bind:value={lineupQuery} placeholder="Όνομα, θέση ή αριθμός" aria-label="Αναζήτηση στο ρόστερ"/>
        {/if}
        <ul class="roster-list">
          {#each lineup as player (player.id)}
            <li class:own-player={player.id===currentDetail.player_id}>
              <span class="squad-number" aria-label={player.number>0?'Αριθμός φανέλας '+player.number:undefined}>{player.number>0?player.number:'—'}</span>
              <span class="player-name"><strong>{player.name}</strong><small>{positionLabel(player.position)}</small></span>
              {#if player.id===currentDetail.player_id}<span class="own-label">Εσύ</span>{/if}
            </li>
          {:else}
            <li class="empty-copy">{lineupQuery?'Δεν βρέθηκε παίκτης.':'Δεν υπάρχουν διαθέσιμοι παίκτες.'}</li>
          {/each}
        </ul>
      </section>
    </div>
  {/if}
</section>

<style>
  .player-team,.team-agenda {display:grid;gap:16px;min-width:0;}
  h1,h2,p,ul {margin:0;} ul {padding:0;list-style:none;}
  h1,h2,strong,p,small {overflow-wrap:anywhere;}
  h1 {font:700 30px/1.1 var(--lf-heading);}
  h2 {font:700 22px/1.2 var(--lf-heading);}
  small {font:400 12px/1.45 var(--lf-body);color:var(--lf-muted);}
  a,button,select {-webkit-tap-highlight-color:transparent;}
  a:focus-visible,button:focus-visible,select:focus-visible {outline:2px solid var(--lf-accent);outline-offset:3px;}
  .team-picker {display:grid;gap:6px;min-width:0;}
  .team-picker label {font:600 13px var(--lf-body);color:var(--lf-muted);}
  .team-picker select {width:100%;min-width:0;min-height:44px;padding:8px 12px;color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:8px;font:600 14px var(--lf-body);}
  .team-banner {position:relative;isolation:isolate;overflow:hidden;display:flex;align-items:end;gap:16px;min-height:168px;padding:24px;border:1px solid var(--lf-line);border-radius:12px;background:linear-gradient(130deg,var(--lf-accent-wash),var(--lf-surface) 70%);}
  .team-banner img {position:absolute;inset:0;z-index:-2;width:100%;height:100%;object-fit:cover;}
  .team-banner::after {position:absolute;inset:0;z-index:-1;content:'';background:linear-gradient(0deg,var(--lf-bg),color-mix(in srgb,var(--lf-bg) 25%,transparent));}
  .team-crest {display:grid;place-items:center;flex:none;width:52px;height:60px;color:var(--lf-accent);border:1px solid var(--lf-line);border-radius:8px;background:var(--lf-accent-wash);}
  .team-identity {display:grid;gap:6px;min-width:0;}
  .eyebrow {color:var(--lf-accent);font:700 11px/1.4 var(--lf-body);letter-spacing:.08em;}
  .team-meta {font:400 13px/1.4 var(--lf-body);color:var(--lf-muted);}
  .team-meta span {padding-inline:6px;}
  .communication {display:grid;gap:0;border-block:1px solid var(--lf-line);}
  .communication a {display:flex;align-items:center;gap:12px;min-width:0;min-height:72px;padding:12px 0;color:var(--lf-text);text-decoration:none;}
  .communication a+a {border-top:1px solid var(--lf-line);}
  .communication a>span:nth-child(2) {display:grid;gap:3px;min-width:0;}
  .communication strong {font:600 14px/1.35 var(--lf-body);}
  .action-icon {display:grid;place-items:center;flex:none;width:40px;height:40px;border-radius:8px;background:var(--lf-accent-wash);color:var(--lf-accent);}
  .action-arrow {margin-inline-start:auto;flex:none;color:var(--lf-muted);}
  .team-content {display:grid;gap:16px;min-width:0;align-items:start;}
  .team-section,.next-activity {min-width:0;border:1px solid var(--lf-line);border-radius:12px;padding:16px;background:var(--lf-surface);}
  .next-activity {display:grid;gap:8px;background:linear-gradient(115deg,var(--lf-accent-wash),var(--lf-surface) 80%);}
  .activity-meta {display:flex;flex-wrap:wrap;gap:12px;}
  .activity-meta span {display:flex;align-items:center;gap:6px;font:500 13px/1.5 var(--lf-body);}
  .location,.training-schedule,.empty-copy {font:400 13px/1.5 var(--lf-body);color:var(--lf-muted);}
  .activity-link {display:flex;align-items:center;justify-content:space-between;gap:12px;min-height:44px;border-top:1px solid var(--lf-line);margin-top:4px;padding-top:8px;color:var(--lf-accent);text-decoration:none;font:600 14px var(--lf-body);}
  .section-title {display:flex;align-items:center;justify-content:space-between;gap:12px;min-height:32px;margin-bottom:12px;}
  .section-title :global(svg) {flex:none;color:var(--lf-accent);}
  .training-schedule {white-space:pre-line;padding-bottom:12px;}
  .activity-list li {border-top:1px solid var(--lf-line);}
  .activity-row {display:grid;grid-template-columns:52px minmax(0,1fr) auto;align-items:center;gap:12px;min-height:64px;padding:12px 0;color:var(--lf-text);text-decoration:none;}
  .activity-row time {font:700 16px/1.2 var(--lf-heading);color:var(--lf-accent);}
  .activity-row :global(svg) {flex:none;color:var(--lf-muted);}
  .activity-copy,.staff-list li>span:last-child,.player-name {display:grid;gap:3px;min-width:0;}
  .activity-copy strong,.staff-list strong,.player-name strong {font:600 14px/1.35 var(--lf-body);}
  .cancelled {color:var(--lf-accent);font-weight:600;}
  .cancelled-row time {color:var(--lf-muted);}
  .count {display:grid;place-items:center;min-width:28px;height:28px;padding-inline:6px;color:var(--lf-accent);background:var(--lf-accent-wash);border-radius:6px;font:600 13px var(--lf-body);}
  .roster-list li {display:flex;align-items:center;gap:12px;min-height:64px;padding:10px 0;border-top:1px solid var(--lf-line);}
  .squad-number {display:grid;place-items:center;flex:none;width:36px;height:40px;border-radius:6px;background:var(--lf-bg);color:var(--lf-muted);font:700 20px var(--lf-heading);}
  .own-player .squad-number {background:var(--lf-accent-wash);color:var(--lf-accent);}
  .own-label {flex:none;margin-inline-start:auto;color:var(--lf-accent);font:600 11px var(--lf-body);}
  .staff-list li {display:flex;align-items:center;gap:12px;min-height:60px;padding:12px 0;border-top:1px solid var(--lf-line);}
  .staff-icon {display:grid;place-items:center;flex:none;width:36px;height:36px;background:var(--lf-bg);color:var(--lf-muted);border-radius:50%;}
  .empty-copy {padding-block:12px;}
  .state-panel {display:grid;justify-items:start;gap:12px;padding:24px;border:1px solid var(--lf-line);border-radius:12px;background:var(--lf-surface);}
  .state-panel h1 {font-size:24px;}
  .state-panel p {font:400 14px/1.5 var(--lf-body);color:var(--lf-muted);}
  .state-panel :global(svg) {color:var(--lf-accent);}
  .action-button {display:inline-flex;align-items:center;justify-content:center;min-height:44px;min-width:44px;padding:10px 16px;border:1px solid var(--lf-line);border-radius:8px;background:var(--lf-accent-wash);color:var(--lf-accent);text-decoration:none;font:600 14px var(--lf-body);}
  @media(min-width:768px) {
    .team-banner {min-height:192px;padding:24px;}
    h1 {font-size:36px;}
    .team-picker {grid-template-columns:auto minmax(200px,360px);align-items:center;justify-content:space-between;}
    .communication {grid-template-columns:repeat(3,minmax(0,1fr));gap:16px;}
    .communication a {padding-block:16px;}
    .communication a+a {border-top:0;}
    .communication small {font-size:11px;}
    .communication .action-arrow {display:none;}
    .team-content {grid-template-columns:minmax(0,1.3fr) minmax(0,1fr);}
  }
  @media(prefers-reduced-motion:no-preference) {
    .communication a,.activity-row {transition:color .15s ease;}
    .communication a:hover,.activity-row:hover {color:var(--lf-accent);}
  }
  .team-banner{min-height:clamp(196px,26vw,320px);border-bottom:3px solid var(--lf-accent);padding:clamp(16px,3vw,32px)}
  .team-banner h1{font:800 clamp(30px,5vw,52px)/1 var(--lf-heading)}
  .own-card{display:flex;align-items:center;gap:16px;min-height:68px;padding:12px 16px;background:var(--lf-surface);border-left:3px solid var(--lf-accent);color:var(--lf-text);text-decoration:none}
  .own-card strong{font:800 36px/1 var(--lf-heading);color:var(--lf-accent)}
  .own-card span{display:grid;flex:1;min-width:0;font:700 21px/1.1 var(--lf-heading);overflow-wrap:anywhere}
  .team-section{scroll-margin-block-start:calc(var(--app-bar,64px) + 12px)}
  .team-jump,.filter{display:flex;gap:4px;flex-wrap:wrap}
  .team-jump a,.filter button{flex:1;display:grid;place-items:center;min-height:46px;color:var(--lf-text);border:1px solid var(--lf-line);background:var(--lf-surface);font:700 16px/1.1 var(--lf-heading);text-decoration:none;padding:6px;cursor:pointer}
  .team-jump a{border-bottom:2px solid var(--lf-accent)}
  .team-jump a:is(:hover,:focus-visible),.filter button[aria-pressed=true]{color:var(--lf-on-accent);background:var(--lf-accent)}
  .roster-section input{width:100%;min-height:46px;background:var(--lf-bg);color:var(--lf-text);padding:8px 12px;font:400 16px/1.2 var(--lf-body);border:1px solid var(--lf-line);border-radius:var(--lf-radius);margin-bottom:12px}
</style>
