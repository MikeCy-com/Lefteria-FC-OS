<script lang="ts">
  import type {AdminAuthController,WebAdminSession} from './controller.ts';
  import {page} from '$app/state';
  import {academyCoachWeek} from './academy-schedule.ts';
  import AdminDashboardCalendar from './AdminDashboardCalendar.svelte';
  import {dashboardCalendarOwners} from './dashboard-calendar.ts';
  import AdminInboxPanel from './AdminInboxPanel.svelte';
  import {overviewAccess} from './admin-overview-data.ts';
  import {isAdminRole} from './permissions.ts';
  import AdminAssistant from './AdminAssistant.svelte';
  import {useZevDock} from './ZevMini.svelte';
  import AdminFrame from './AdminFrame.svelte';
  import AdminClubMetrics from './AdminClubMetrics.svelte';
  import AdminRoleWorkboard from './AdminRoleWorkboard.svelte';
  import {adminOrganizationsFor} from './admin-organization.ts';
  import {workspaceDirectoryFor} from './workspace-directory.ts';
  import {adminLanding} from './workspace-navigation.ts';
  import {canOpenZev} from './zev-access.ts';

  let {auth,session,busy=false,onLogout,onRefresh}:{
    auth:AdminAuthController;
    session:WebAdminSession;busy?:boolean;onLogout:()=>void;onRefresh:()=>void;
  }=$props();
  const user=$derived(session.user);
  const landing=$derived(adminLanding(user,page.url));
  const zevAllowed=$derived(canOpenZev(user));
  const dock=useZevDock();
  let refreshed=$state(0);
  const revision=$derived(refreshed+(dock?.revision??0));
  const showCalendar=$derived(dashboardCalendarOwners(user).length>0);
  const weekday=new Intl.DateTimeFormat('el-GR',{weekday:'long',timeZone:'UTC'});
  const date=new Intl.DateTimeFormat('el-GR',{day:'numeric',month:'long',timeZone:'UTC'});
  const clock=new Intl.DateTimeFormat('el-GR',{hour:'2-digit',minute:'2-digit',hourCycle:'h23',timeZone:'Asia/Nicosia'});
  let today=$state(academyCoachWeek().start);
  let currentTime=$state('');
  let saving=$state(false);
  $effect(()=>{
    if(landing==='zaevrox')return;
    const update=()=>{
      const now=new Date();
      today=academyCoachWeek(now).start;
      currentTime=clock.format(now);
    };
    update();
    const interval=window.setInterval(update,10_000);
    document.addEventListener('visibilitychange',update);
    return ()=>{window.clearInterval(interval);document.removeEventListener('visibilitychange',update);};
  });
  const role=$derived(isAdminRole(user.role)?user.role:null);
  const football=$derived(workspaceDirectoryFor(user).find(area=>area.id==='football')?.links);
  const organizations=$derived(adminOrganizationsFor(user).filter(owner=>overviewAccess(user,owner).visible));
</script>

{#snippet assistant()}
  <AdminAssistant {user} zevAuth={zevAllowed?auth:undefined} onChange={()=>refreshed++} onDenied={onRefresh} onSaving={value=>saving=value}/>
{/snippet}

<AdminFrame {user} active={landing} {busy} {onLogout}>
  {#if landing==='zaevrox'}
    {#if dock}
      <div id="overview-assistant" data-testid="admin-zev-home" bind:this={dock.home}></div>
    {:else}
      <div id="overview-assistant" data-testid="admin-zev-home">{@render assistant()}</div>
    {/if}
  {:else}
  <div class="admin-dashboard-body">
    <nav class="admin-section-links" aria-label="Ενότητες επισκόπησης">
      {#if showCalendar}<a href="#overview-calendar">Ημερολόγιο</a>{/if}
      <a href="#overview-actions">Ενέργειες</a>
      {#if zevAllowed}<a href="/admin/zev/settings">Ρυθμίσεις ZEV</a>{/if}
      {#if organizations.length}<a href="#overview-metrics">Στοιχεία</a>{/if}
    </nav>
    <div class="summary" class:paired={showCalendar}>
      <div class="today-panel" id={zevAllowed?undefined:'overview-assistant'}>
        <header class="admin-dashboard-top" data-testid="admin-dashboard-heading">
          <svg class="pitch" viewBox="0 0 480 160" fill="none" stroke="currentColor" aria-hidden="true">
            <g transform="translate(222 78) rotate(-17)">
              <path d="M-225 -129H225V129H-225ZM0 -129V129M225 -80H163V80H225M225 -36H201V36H225M163 -27A36 36 0 0 0 163 27"/>
              <circle r="38"/><circle r="3" fill="currentColor"/>
              <path stroke-dasharray="6 6" d="M-115 0 Q-50 -86 69 -17T189 4"/>
              <g fill="currentColor"><circle cx="-115" r="5"/><circle cx="69" cy="-17" r="5"/><circle cx="189" cy="4" r="5"/></g>
            </g>
          </svg>
          <h1>
            <time datetime={today}>
              <span>{weekday.format(new Date(today))} · {today.slice(0,4)}{currentTime?' · '+currentTime:''}</span>
              {date.format(new Date(today))}
            </time>
          </h1>
          <button type="button" class="admin-secondary" disabled={busy||(!zevAllowed&&saving)} aria-label="Ανανέωση" title="Ανανέωση"
            onclick={()=>{refreshed++;onRefresh();}} data-testid="admin-dashboard-refresh">
            <svg width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M20 5v6h-6M20 11a8 8 0 1 0-1.6 6"/>
            </svg>
          </button>
        </header>
        {#if !zevAllowed}{@render assistant()}{/if}
      </div>
      {#if showCalendar}
        <div class="agenda admin-section-target" id="overview-calendar" tabindex="-1" role="group" aria-label="Ημερολόγιο">
          {#key today}<AdminDashboardCalendar {user} {revision} onDenied={onRefresh}/>{/key}
        </div>
      {/if}
      <AdminInboxPanel {revision}/>
      {#if role==='coach' && showCalendar}<AdminRoleWorkboard {user} {today} expiresAt={session.expires_at}/>{/if}
    </div>
    {#if role!=='coach' || !showCalendar}<AdminRoleWorkboard {user} {today} expiresAt={session.expires_at}/>{/if}
    {#if organizations.length}
      <section class="admin-dashboard-metrics admin-section-target" id="overview-metrics" tabindex="-1" aria-label="Επιβεβαιωμένα στοιχεία οργανισμών">
        {#each organizations as organization (organization)}
          <AdminClubMetrics {user} {organization} {revision}
            groupsHref={football?.find(link=>link.id===(organization==='lefteria_fc'?'first-team':'academy'))?.href}/>
        {/each}
      </section>
    {/if}
  </div>
  {/if}
</AdminFrame>

<style>
  .admin-dashboard-body { display:grid; grid-template-columns:minmax(0,1fr); gap:14px; align-items:start; }
  .summary { display:grid; gap:12px; min-width:0; align-items:start; }
  .summary > :global(*) { min-width:0; }
  .today-panel { background:var(--admin-surface); border:1px solid var(--admin-line); border-radius:var(--admin-radius); overflow:hidden; }
  .admin-dashboard-top {
    position:relative; isolation:isolate; display:flex; align-items:center;
    justify-content:space-between; gap:8px; overflow:hidden;
    padding:clamp(12px,1.2vw,18px); min-height:88px;
    background:linear-gradient(108deg,var(--admin-surface) 30%,var(--admin-tint));
  }
  .pitch { position:absolute; z-index:-1; right:-8%; width:90%; height:130%; pointer-events:none; color:var(--admin-gold); opacity:.52; mask-image:linear-gradient(to right,transparent 12%,black 68%); }
  .admin-dashboard-top h1 { margin:0; font:700 var(--admin-title-size)/1.2 var(--admin-display); letter-spacing:-.02em; }
  time span { display:block; margin-bottom:4px; font:600 .875rem/1.35 var(--admin-type); color:var(--admin-gold); letter-spacing:0; }
  time span::first-letter { text-transform:uppercase; }
  .admin-dashboard-top button { display:inline-grid; place-items:center; min-width:44px; padding:0; border-color:var(--admin-line); }
  @media(min-width:800px) {
    .paired { grid-template-columns:repeat(2,minmax(0,1fr)); grid-template-rows:auto 1fr; gap:12px 16px; }
    .agenda { grid-area:1/2/3/3; }
    .paired .admin-dashboard-top { min-height:100px; }
    .summary:not(.paired) .pitch { width:60%; right:4%; }
  }
  .admin-dashboard-metrics { display:grid; min-width:0; gap:14px; }
  .admin-dashboard-metrics :global(.admin-panel + .admin-panel) { margin-block-start:0; }
</style>
