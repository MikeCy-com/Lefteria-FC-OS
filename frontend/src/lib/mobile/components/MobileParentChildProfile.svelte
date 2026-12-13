<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { clubToday, formatCalendarDate } from '../calendar.ts';
  import type { MobileAuthController } from '../controller.ts';
  import { childProfileHref, followChildLink, type GuardianChildProgress } from '../parent-child-progress.ts';
  import MobileAthleticGoals from './MobileAthleticGoals.svelte';
  import MobileGuardianLearningSummary from './MobileGuardianLearningSummary.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobileParentTeam from './MobileParentTeam.svelte';
  import MobileSportingPublicationConsent from './MobileSportingPublicationConsent.svelte';

  let { controller, identityId, playerId, showProgress, teamView, onNavigate }: {
    controller:MobileAuthController; identityId:string; playerId:string; showProgress:boolean;
    teamView?:{kind:string|null;teamId:string|null;memberId:string|null}|null;
    onNavigate:(href:string)=>void|Promise<void>;
  } = $props();

  let visible = $state(false);
  let today = $state(clubToday());
  let reload = $state(0);
  let started = $state(false);
  let progress = $state.raw<GuardianChildProgress | null>(null);
  let progressState = $state<'loading'|'ready'|'denied'|'error'>('loading');
  type Session = NonNullable<ReturnType<MobileAuthController['guardianChildProgressSession']>>;
  let session = $state.raw<Session | null>(null);
  const parent = $derived(visible && $controller.status === 'authenticated' && !$controller.busy &&
    $controller.user?.role === 'parent' && $controller.user.id === identityId && $controller.user.current_role_available);
  const child = $derived(parent && started && $controller.familyStatus === 'ready'
    ? $controller.family?.children.find(link => link.id === playerId) : null);

  onMount(() => {
    const refreshVisibility = () => { today = clubToday(); visible = document.visibilityState === 'visible'; };
    refreshVisibility();
    document.addEventListener('visibilitychange', refreshVisibility);
    window.addEventListener('focus', refreshVisibility);
    // Recheck eligibility at the next Cyprus date even when this page stays open overnight.
    let timer: ReturnType<typeof setTimeout>;
    function scheduleDateCheck() {
      const now = Date.now();
      const currentDay = clubToday('Asia/Nicosia', now);
      let start = now, end = now + 26 * 60 * 60 * 1000;
      while (end - start > 1) {
        const middle = Math.floor((start + end) / 2);
        if (clubToday('Asia/Nicosia', middle) === currentDay) start = middle;
        else end = middle;
      }
      timer = setTimeout(() => { refreshVisibility(); scheduleDateCheck(); }, Math.max(1, end - Date.now()));
    }
    scheduleDateCheck();
    return () => {
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', refreshVisibility);
      window.removeEventListener('focus', refreshVisibility);
    };
  });

  $effect(() => {
    if (!parent) return;
    const source = controller;
    started = true;
    untrack(() => { if (source.getState().familyStatus !== 'loading') void source.loadFamily(); });
    return () => { started = false; };
  });

  $effect(() => {
    const source = controller, day = today, id = identityId;
    const target = child;
    void reload;
    if (!target || !showProgress) return;
    const active = source.guardianChildProgressSession(id,target.id);
    session = active;
    progressState = active ? 'loading' : 'denied';
    progress = null;
    const request = new AbortController();
    if (active) void active.read(request.signal).then(data => {
      if (request.signal.aborted || !active.isCurrent() || clubToday() !== day) return;
      progress = data;
      progressState = data ? 'ready' : 'denied';
    }).catch(() => {
      if (!request.signal.aborted && active.isCurrent()) progressState = 'error';
    });
    return () => { request.abort(); session = null; progress = null; };
  });

  function canReadEducation(id: string, selected: string) {
    return !!(session?.isCurrent() && progress?.training_hub_eligible && id === identityId && child &&
      selected === playerId && child.id === selected && child.organization_id === 'lefteria_fc_academy' &&
      child.team_type === 'Academy' && showProgress && today === clubToday());
  }
</script>

<section class="child-page" aria-label={teamView ? 'Ομάδα παίκτη' : undefined} aria-labelledby={teamView ? undefined : 'child-profile-title'} data-testid="parent-child-profile">
  {#if !started || $controller.familyStatus === 'loading' || $controller.familyStatus === 'idle'}
    <h1 id="child-profile-title">Προφίλ παίκτη</h1><p role="status">Έλεγχος οικογενειακής σύνδεσης…</p>
  {:else if $controller.familyStatus === 'error'}
    <h1 id="child-profile-title">Προφίλ παίκτη</h1><p role="alert">Δεν ήταν δυνατή η επαλήθευση της σύνδεσης.</p>
    <button type="button" class="action" onclick={() => void controller.loadFamily()}>Δοκιμή ξανά</button>
  {:else if !child}
    <h1 id="child-profile-title">Προφίλ παίκτη</h1><p>Το προφίλ δεν είναι διαθέσιμο για αυτόν τον λογαριασμό.</p>
  {:else if teamView}
    {#key JSON.stringify([playerId,teamView.kind,teamView.teamId])}
      <MobileParentTeam {controller} {identityId} childId={playerId} kind={teamView.kind} teamId={teamView.teamId} memberId={teamView.memberId} day={today} {onNavigate}/>
    {/key}
  {:else}
    <header class="identity"><span class="avatar"><MobileIcon name="user" size={24}/></span>
      <div><p>{child.team_type === 'Academy' ? 'Ακαδημία' : 'Πρώτη ομάδα'}</p><h1 id="child-profile-title">{child.name}</h1></div>
    </header>
    {#if !showProgress}
      <nav aria-label="Προφίλ παίκτη" class="child-menu">
        <a href={childProfileHref(child.id,true)} onclick={event=>followChildLink(event,onNavigate)}
          data-testid="parent-child-open-progress"><MobileIcon name="chart" size={19}/><span>Προπονητική πρόοδος<small>Αναφορές προπονητή{child.organization_id==='lefteria_fc_academy' && child.team_type==='Academy'?' και στόχοι':''}</small></span> <MobileIcon name="chevron" size={16}/></a>
        <a href={'/app?'+new URLSearchParams({tab:'calendar',player_id:child.id})} onclick={event=>followChildLink(event,onNavigate)}>
          <MobileIcon name="calendar" size={19}/><span>Πρόγραμμα<small>Αγώνες και προπονήσεις</small></span> <MobileIcon name="chevron" size={16}/></a>
      </nav>
      {#if child.organization_id === 'lefteria_fc_academy' && child.team_type === 'Academy'}
        {#key JSON.stringify([identityId,child.id])}
          <MobileSportingPublicationConsent {controller} {identityId} playerId={child.id}/>
        {/key}
      {/if}
    {:else}
      <section class="progress" aria-labelledby="training-progress-title" data-testid="parent-child-training-progress">
        <h2 id="training-progress-title">Προπονητική πρόοδος</h2>
        {#if progressState === 'loading'}<p role="status">Φόρτωση προόδου…</p>
        {:else if progressState === 'error'}
          <p role="alert">Δεν ήταν δυνατή η φόρτωση της προόδου.</p>
          <button type="button" class="action" onclick={()=>reload++}>Δοκιμή ξανά</button>
        {:else if !progress || !session?.isCurrent()}
          <p>Η πρόοδος αυτού του παίκτη δεν είναι διαθέσιμη για τον λογαριασμό σου.</p>
        {:else}
          {#if child.organization_id === 'lefteria_fc_academy' && child.team_type === 'Academy'}
            {#key child.id}<MobileAthleticGoals {controller} {identityId} childId={child.id}/>{/key}
          {/if}
          {#if canReadEducation(identityId,child.id)}
            <section class="panel" data-testid="parent-child-education" aria-labelledby="child-learning-title">
              <h3 id="child-learning-title">Εκπαίδευση στο Training Hub</h3>
              <MobileGuardianLearningSummary {controller} {identityId} playerId={child.id} inScope={canReadEducation}/>
            </section>
          {/if}
          <section class="panel" data-testid="parent-child-coach-reports" aria-labelledby="child-reports-title">
            <h3 id="child-reports-title">Αναφορές προπονητή <small>({progress.coach_reports.length})</small></h3>
            {#each progress.coach_reports as report (report.id)}
              <article><time datetime={report.published_at}>{formatCalendarDate(clubToday('Asia/Nicosia',Date.parse(report.published_at)), {day:'numeric',month:'long',year:'numeric'})}</time><p>{report.text}</p></article>
            {:else}<p>Ο προπονητής δεν έχει κοινοποιήσει αναφορά για αυτόν τον παίκτη.</p>{/each}
          </section>
        {/if}
      </section>
    {/if}
  {/if}
</section>
<style>
  .child-page,.progress,.panel,.child-menu { display:grid; gap:12px; min-width:0; }
  h1,h2,h3,p { margin:0; overflow-wrap:anywhere; }
  .identity{display:flex;align-items:center;gap:16px;padding:clamp(16px,2.5vw,28px);border-inline-start:3px solid var(--lf-accent);background:linear-gradient(112deg,transparent 71%,#ffbe3719 71% 76%,transparent 76% 79%,#ffbe3710 79% 83%,transparent 83%),var(--lf-surface)}
  .child-page .identity p{font-size:14px;font-weight:700;color:var(--lf-gold-light);margin-bottom:3px}
  .child-menu a span{font:700 20px/1.2 var(--lf-heading);overflow-wrap:anywhere}
  .child-menu a small{display:block;margin-top:6px;font:400 14px/1.3 var(--lf-body);color:var(--lf-muted)}
  .child-menu a:hover{border-color:var(--lf-accent)}
  .child-menu a :global(svg){flex:none}
  .panel time{color:var(--lf-gold-light);font-size:14px}
  .panel article p{line-height:1.55;max-width:72ch}
  @media(min-width:730px){.child-menu{grid-template-columns:repeat(2,minmax(0,1fr))}.child-menu a{min-height:92px}}
  .avatar { display:grid; place-items:center; flex:none; width:46px; height:46px; border:1px solid var(--lf-accent); border-radius:50%; color:var(--lf-accent); }
  h1 { font:700 clamp(24px,2.5vw,32px)/1.15 var(--lf-heading); }
  h2 { font:700 21px/1.2 var(--lf-heading); }
  h3 { font:700 20px/1.2 var(--lf-heading); }
  .identity p,time { color:var(--lf-muted); font-size:13px; }
  .panel,.child-menu a { padding:clamp(14px,2vw,24px); border:1px solid var(--lf-line); border-radius:2px; background:var(--lf-surface); }
  .child-menu a { display:flex; align-items:center; gap:10px; min-height:48px; color:var(--lf-text); font-weight:600; text-decoration:none; }
  .child-menu a :global(svg) { color:var(--lf-accent); }
  .child-menu a :global(svg:last-child) { margin-inline-start:auto; transform:rotate(-90deg); }
  article { display:grid; gap:5px; border-top:1px solid var(--lf-line); padding-top:8px; }
  article p { white-space:pre-wrap; }
  .action { min-height:44px; justify-self:start; border:1px solid var(--lf-line); border-radius:6px; background:var(--lf-bg); color:var(--lf-text); padding:6px 12px; }
</style>
