<script lang="ts">
  import {onMount} from 'svelte';
  import {page} from '$app/state';
  import ZevTaskPanel from './ZevTaskPanel.svelte';
  import CatreenTeamPanel from './CatreenTeamPanel.svelte';
  import ZevCreationsPanel from './ZevCreationsPanel.svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController,WebAdminSession} from './controller.ts';
  import AdminInboxPanel from './AdminInboxPanel.svelte';
  import ZevMonitorPanel from './ZevMonitorPanel.svelte';
  import ZevBrainPanel from './ZevBrainPanel.svelte';
  import ZevResearchPanel from './ZevResearchPanel.svelte';
  import ZevEngineeringPanel from './ZevEngineeringPanel.svelte';
  import ZevReleasePanel from './ZevReleasePanel.svelte';
  import ZevCycleHistoryPanel from './ZevCycleHistoryPanel.svelte';
  import ZevNativeEvidencePanel from "./ZevNativeEvidencePanel.svelte";
  let brainPanel=$state<{refreshKnowledge:()=>void}>();
  let showCreations=$state(false);
  let showTeam=$state(false);
  let teamMounted=$state(false);
  $effect(()=>{if(showTeam)teamMounted=true;});
  import ZevActionPanel from './ZevActionPanel.svelte';
  import ZevSchedulePanel from './ZevSchedulePanel.svelte';
  import ZevDebtorsPanel from './ZevDebtorsPanel.svelte';
  import type {ActionSelection} from './zev-actions.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import {probeHealth} from './health-status.ts';
  import {agentBoard,pendingRun} from './playerx-agents.ts';
  import {enabledFootVersFeatures,footVersFeatureKeys,projectProbe,zevProjects,type ZevProbe} from './zev-access.ts';
  import {useZevDock} from './ZevMini.svelte';

  let {user,auth}:{user:WebAdminSession['user'];auth:AdminAuthController}=$props();
  const dock=useZevDock();
  let showTextFallback=$state(false);
  function toggleTextFallback(){if(!dock)return;dock.open=!dock.open;}
  $effect(()=>{showTextFallback=!!dock?.open;});
  type Project=typeof zevProjects[number]['id'];
  type Reading={status:ZevProbe;detail:string};
  const empty=():Record<Project,Reading>=>({
    club:{status:'checking',detail:''},playerx:{status:'checking',detail:''},footvers:{status:'checking',detail:''}});
  let readings=$state.raw(empty()),checked=$state(''),checking=$state(false);
  let revision=$state(0);
  let actionSelection=$state.raw<ActionSelection|null>(null);
  let scheduleSelection=$state.raw<ActionSelection|null>(null);
  let active:AbortController|undefined;
  let mounted=false;
  let sessionGeneration:number|null=null;
  const currentSession=()=>mounted&&auth.isSessionCurrent(sessionGeneration);
  function stop(){active?.abort();active=undefined;checking=false;checked='';readings=empty();}
  const labels:Record<ZevProbe,string>={checking:'Έλεγχος…',verified:'Επιβεβαιώθηκε',unavailable:'Μη διαθέσιμο',unknown:'Χωρίς επιβεβαίωση'};
  const date=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});

  async function check(){
    if(!currentSession()||document.hidden||checking)return;
    const controller=new AbortController();
    active=controller;checking=true;checked='';readings=empty();
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([controller.signal,AbortSignal.timeout(15000)])};
    let denied=false;
    const live=()=>currentSession()&&!document.hidden&&active===controller&&!controller.signal.aborted;
    const guard=(status:number)=>{
      if(!live())return;
      if(status===401||status===403){
        denied=true;controller.abort();checked='';
        readings={club:{status:'unknown',detail:'Η πρόσβαση χρειάζεται επαλήθευση.'},
          playerx:{status:'unknown',detail:'Η πρόσβαση χρειάζεται επαλήθευση.'},
          footvers:{status:'unknown',detail:'Η πρόσβαση χρειάζεται επαλήθευση.'}};
        if(status===401)auth.invalidateSession();else void auth.bootstrap();
      }
    };
    const update=(id:Project,reading:Reading)=>{
      if(live())readings={...readings,[id]:reading};
    };
    try{
      await Promise.allSettled([
        (async()=>{
          const probes=await probeHealth(async signal=>{
            const result=await api.GET('/api/admin/health',{...options,signal});
            guard(result.response.status);return result;
          },controller.signal);
          const ready=probes.find(row=>row.kind==='ready');
          update('club',{status:ready?.status==='ok'?'verified':ready?.status==='unavailable'?'unavailable':'unknown',
            detail:ready?.status==='ok'?'Το κοινό API και η ετοιμότητα της βάσης επιβεβαιώθηκαν.':
              'Δεν επιβεβαιώθηκε η ετοιμότητα του κοινού API και της βάσης.'});
        })(),
        (async()=>{
          try{
            const r=await api.GET('/api/admin/playerx/agents',{...options,params:{query:{organization_id:'lefteria_fc_academy'}}});
            guard(r.response.status);
            const board=r.response.ok?agentBoard(r.data,'lefteria_fc_academy'):null;
            update('playerx',{status:projectProbe(r.response.status,!!board),
              detail:board?board.agents.filter(agent=>agent.enabled).length+' ενεργοί βοηθοί · '+
                board.agents.filter(pendingRun).length+' βοηθοί με εκκρεμή εργασία · '+
                (board.provider_enabled?'Πάροχος AI ενεργοποιημένος':'Πάροχος AI ανενεργός'):
                'Δεν επιβεβαιώθηκε ο πίνακας AI της Ακαδημίας.'});
          }catch{update('playerx',{status:'unknown',detail:'Δεν επιβεβαιώθηκε ο πίνακας AI της Ακαδημίας.'});}
        })(),
        (async()=>{
          try{
            const r=await api.GET('/api/admin/footvers/settings',{...options,params:{query:{organization_id:'lefteria_fc'}}});
            guard(r.response.status);
            const count=r.response.ok?enabledFootVersFeatures(r.data):null;
            update('footvers',{status:projectProbe(r.response.status,count!==null),
              detail:count===null?'Δεν επιβεβαιώθηκαν οι ρυθμίσεις λειτουργιών.':
                count+' από '+footVersFeatureKeys.length+' διακόπτες λειτουργιών ενεργοί.'});
          }catch{update('footvers',{status:'unknown',detail:'Δεν επιβεβαιώθηκαν οι ρυθμίσεις λειτουργιών.'});}
        })()
      ]);
    }finally{
      if(currentSession()&&active===controller){
        if(!controller.signal.aborted&&!denied){
          checked=date.format(new Date());revision++;
        }
        active=undefined;checking=false;
      }
    }
  }
  // Keep the panels mounted so collapsing a group never drops an in-flight
  // review. Some anchors (e.g. the cycle panel) appear only after a board read.
  function reveal(id:string){
    if(id==='catreen-team'||id==='catreen-team-title'){
      showTeam=true;document.getElementById('catreen-team')?.scrollIntoView({block:'start'});return;
    }
    if(!id.startsWith('zev-'))return;
    const target=document.getElementById(id) ??
      (id==='zev-cycle-panel'?document.getElementById('zev-engineering-title'):null);
    if(!target?.closest('[data-testid="zev-control-center"]'))return;
    const group=target.closest<HTMLDetailsElement>('details.zev-group');
    if(group)group.open=true;
    target.scrollIntoView({block:'start'});
  }
  const followHash=()=>reveal(location.hash.slice(1));
  $effect(()=>{void page.url.hash;followHash();});
  function execute(next:ActionSelection){
    if(next.goal==='club_match')scheduleSelection=next;
    else actionSelection=next;
    reveal(next.goal==='club_match'?'zev-schedule-title':'zev-actions-title');
  }
  onMount(()=>{
    document.body.classList.add('catreen-immersive');
    window.addEventListener('hashchange',followHash);
    sessionGeneration=auth.captureSessionGeneration();mounted=true;
    const unsubscribe=auth.subscribe(()=>{if(!auth.isSessionCurrent(sessionGeneration))stop();});
    const visibility=()=>{if(document.hidden)stop();else void check();};
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',stop);
    void check();
    return()=>{document.body.classList.remove('catreen-immersive');dock&&(dock.open=false);window.removeEventListener('hashchange',followHash);mounted=false;unsubscribe();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',stop);stop();};
  });
</script>

<section class="zev" aria-labelledby="zev-title" data-testid="zev-control-center">
  <header class="hero">
    <div class="identity">
      <svg viewBox="0 0 96 96" width="48" height="48" fill="none" aria-hidden="true">
        <circle cx="48" cy="48" r="44" stroke="currentColor" opacity=".3"/>
        <circle cx="48" cy="48" r="35" stroke="currentColor" stroke-width="1.5" stroke-dasharray="27 7 62 8"/>
        <circle cx="48" cy="48" r="27" stroke="currentColor" opacity=".24"/>
        <path d="M33 35h30L33 61h30" stroke="currentColor" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/>
        <path d="M48 1v6M48 89v6M1 48h6M89 48h6" stroke="currentColor" stroke-width="2"/>
      </svg>
      <div>
        <h1 id="zev-title">ZÆVROX · ZEV</h1>
        <p>Εργασίες και ρυθμίσεις</p>
      </div>
    </div>
    <a class="admin-secondary" id="zev-conversation" href="/admin#overview-assistant">
      Επιστροφή στην Catreen <PublicIcon name="arrow" size={18}/>
    </a>
  </header>

  <ZevTaskPanel {auth}/>

  <details class="zev-group" id="catreen-team" bind:open={showTeam}>
    <summary><span class="icon"><PublicIcon name="users" size={22}/></span><span><strong>Η ομάδα της Catreen</strong>
      <small>Τμήματα, υπεύθυνοι, πραγματικές συναντήσεις και προτάσεις για έλεγχο.</small></span><span class="chevron"><PublicIcon name="chevron" size={18}/></span></summary>
    {#if teamMounted}<div class="panels"><CatreenTeamPanel {auth}/></div>{/if}
  </details>
  <details class="zev-group" id="zev-creations" bind:open={showCreations}>
    <summary id="zev-creations-title">
      <span class="icon"><PublicIcon name="academy" size={22}/></span>
      <span><strong>Δημιουργίες ZEV</strong><small>Προτάσεις κώδικα, μαθήματα, κουίζ, παιχνίδια και προπονήσεις</small></span>
      <span class="chevron"><PublicIcon name="chevron" size={18}/></span>
    </summary>
    {#if showCreations}
      <div class="panels"><ZevCreationsPanel {auth} onImported={()=>brainPanel?.refreshKnowledge()}/></div>
    {/if}
  </details>

  <details class="zev-group" id="zev-operations">
    <summary>
      <span class="icon"><PublicIcon name="calendar" size={22}/></span>
      <span><strong>Λειτουργίες συλλόγου</strong><small>Αναφορές, αγώνες, προπονήσεις και οφειλές</small></span>
      <span class="chevron"><PublicIcon name="chevron" size={18}/></span>
    </summary>
    <div class="panels">
      <ZevActionPanel {auth} selection={actionSelection}/>
      <ZevSchedulePanel {auth} {user} selection={scheduleSelection} onChange={()=>revision++}/>
      <ZevDebtorsPanel {auth}/>
      <section class="admin-panel" aria-labelledby="zev-activity">
        <h2 id="zev-activity">Εκκρεμότητες συλλόγου</h2>
        <AdminInboxPanel {revision}/>
      </section>
    </div>
  </details>

  <details class="zev-group" id="zev-knowledge">
    <summary>
      <span class="icon"><PublicIcon name="academy" size={22}/></span>
      <span><strong>Γνώση και έρευνα</strong><small>Σχέδια εργασίας, μνήμη και επιστημονικές πηγές</small></span>
      <span class="chevron"><PublicIcon name="chevron" size={18}/></span>
    </summary>
    <div class="panels">
      <ZevBrainPanel bind:this={brainPanel} {auth} onExecute={execute}/>
      <ZevResearchPanel {auth} onImported={()=>brainPanel?.refreshKnowledge()}/>
    </div>
  </details>

  <details class="zev-group" id="zev-technical">
    <summary>
      <span class="icon"><PublicIcon name="shield" size={22}/></span>
      <span><strong>Τεχνικοί έλεγχοι</strong><small>Υπηρεσίες, GitHub, δοκιμές και ιστορικό εκδόσεων</small></span>
      <span class="chevron"><PublicIcon name="chevron" size={18}/></span>
    </summary>
    <div class="panels">
      <section class="admin-panel" aria-labelledby="zev-projects" aria-busy={checking}>
        <div class="panel-heading">
          <div><h2 id="zev-projects">Κατάσταση υπηρεσιών</h2>
            <p role="status">{checking?'Ελέγχονται οι υπηρεσίες…':checked?'Τελευταίος έλεγχος: '+checked+' (Κύπρος)':'Δεν υπάρχει επιβεβαιωμένος έλεγχος.'}</p></div>
          <button class="admin-secondary" type="button" disabled={checking} onclick={()=>void check()}>Ανανέωση</button>
        </div>
        <div class="projects">
          {#each zevProjects as project (project.id)}
            {@const reading=readings[project.id]}
            <article class="project" data-testid={'zev-project-'+project.id}>
              <div class="project-heading">
                <PublicIcon name={project.id==='club'?'shield':project.id==='playerx'?'academy':'users'} size={25}/>
                <h3>{project.name}</h3>
              </div>
              <p>{project.description}</p>
              <div class="reading" class:verified={reading.status==='verified'} role="status">
                <strong>{labels[reading.status]}</strong>
                <small>{reading.detail||'Αναμονή απάντησης από το API.'}</small>
              </div>
              <nav aria-label={'Λειτουργίες '+project.name}>
                {#each project.links as link}
                  <a href={link.href}>{link.label}<PublicIcon name="arrow" size={15}/></a>
                {/each}
              </nav>
            </article>
          {/each}
        </div>
        <p class="boundary">Οι ενδείξεις αφορούν τις υπηρεσίες που ελέγχθηκαν στην τελευταία ανανέωση.</p>
      </section>
      <ZevMonitorPanel {auth}/>
      <ZevEngineeringPanel {auth}/>
      <ZevReleasePanel {auth}/>
      <ZevCycleHistoryPanel {auth}/>
      <ZevNativeEvidencePanel {auth}/>
    </div>
  </details>
</section>

<style>
  .zev,.panels{display:grid;grid-template-columns:minmax(0,1fr);gap:12px;min-width:0}
  .hero{display:flex;align-items:center;justify-content:space-between;gap:14px;flex-wrap:wrap;padding:6px 0}
  .hero a{display:inline-flex;align-items:center;gap:8px;min-height:44px}
  .identity{display:flex;align-items:center;gap:12px}
  .identity svg,.icon{color:var(--admin-gold)}
  .hero h1{font:700 clamp(1.35rem,3vw,1.8rem)/1.2 var(--admin-display);letter-spacing:.03em;margin:0}
  .zev-group{border:1px solid var(--admin-line);border-radius:var(--admin-radius);min-width:0}
  .zev-group>summary{cursor:pointer;list-style:none;padding:14px 16px;display:grid;grid-template-columns:auto minmax(0,1fr) auto;align-items:center;gap:12px;border-radius:inherit}
  .zev-group>summary::-webkit-details-marker{display:none}
  .zev-group>summary:hover,.zev-group[open]>summary{background:var(--admin-soft)}
  .zev-group>summary:focus-visible{outline:2px solid var(--admin-gold);outline-offset:3px}
  .zev-group[open]>summary{border-end-start-radius:0;border-end-end-radius:0}
  .zev-group strong{font-size:1rem}
  summary small{display:block;color:var(--admin-muted);line-height:1.45;margin-top:3px}
  .icon,.chevron{display:grid;place-items:center}
  .zev-group[open]>summary .chevron{transform:rotate(90deg)}
  .panels{padding:clamp(6px,1vw,12px)}
  .zev :global([id^="zev-"]){scroll-margin-block-start:90px}
  .panel-heading{display:flex;align-items:start;justify-content:space-between;gap:12px;flex-wrap:wrap;margin-bottom:12px}
  h2{margin:0 0 5px;font:650 1.15rem/1.35 var(--admin-type)}
  h3{margin:0;font:650 1rem/1.3 var(--admin-type)}
  p{margin:0;color:var(--admin-muted);line-height:1.55;font-size:.875rem}
  .projects{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:12px}
  .project{padding:15px;display:grid;gap:12px;align-content:start;border:1px solid var(--admin-line);
    border-radius:var(--admin-radius);min-width:0}
  .project-heading{display:flex;align-items:center;gap:8px;color:var(--admin-gold)}
  .reading{display:grid;gap:4px;min-height:84px;padding:10px;background:var(--admin-soft);border-radius:8px}
  .reading strong{font-size:.85rem}
  .reading.verified strong{color:var(--admin-success-ink)}
  .reading small{font-size:.78rem;color:var(--admin-muted);line-height:1.45}
  nav{display:grid;gap:3px}
  nav a{display:flex;align-items:center;justify-content:space-between;gap:8px;min-height:44px;
    font-size:.875rem;border-top:1px solid var(--admin-line);text-decoration:none}
  .boundary{margin-top:12px;font-size:.78rem}
  @media(max-width:820px){.projects{grid-template-columns:minmax(0,1fr)}.reading{min-height:0}}
  @media(max-width:520px){.zev-group>summary{gap:9px;padding:12px}.hero a{width:100%;justify-content:center}}
</style>

<style>
  :global(body.catreen-immersive) { overflow:hidden; }
  :global(body.catreen-immersive .admin-brand),
  :global(body.catreen-immersive .admin-header),
  :global(body.catreen-immersive .admin-content),
  :global(body.catreen-immersive .admin-skip) { display:none !important; }
  :global(body.catreen-immersive .admin-workspace-body) { display:block !important; min-height:100dvh; }
  :global(body.catreen-immersive .admin-navigation-rail) {
    position:fixed !important; inset:0 !important; width:100vw !important; height:100dvh !important;
    padding:0 !important; margin:0 !important; border:0 !important; background:#090a0b !important;
    z-index:20 !important; display:block !important;
  }
  :global(body.catreen-immersive .admin-navigation-rail > nav) { display:none !important; }
  :global(body.catreen-immersive .admin-navigation-rail > .catreen-slot) {
    position:absolute !important; inset:0 !important; width:100% !important; height:100% !important;
    min-height:100dvh !important; padding:0 !important; border:0 !important; border-radius:0 !important;
    box-shadow:none !important; background:#090a0b !important;
  }
  :global(body.catreen-immersive .catreen) {
    position:absolute !important; inset:0 !important; display:block !important; width:100% !important;
    height:100% !important; padding:0 !important; border:0 !important; border-radius:0 !important;
    background:radial-gradient(ellipse at 50% 80%,#24221d 0%,#101112 48%,#08090a 100%) !important;
  }
  :global(body.catreen-immersive .catreen .stage),
  :global(body.catreen-immersive .catreen.ready .stage) { width:100% !important; height:100% !important; border-radius:0 !important; }
  :global(body.catreen-immersive .catreen canvas) { width:100% !important; height:100% !important; }
  :global(body.catreen-immersive .catreen .content),
  :global(body.catreen-immersive .catreen .identity),
  :global(body.catreen-immersive .catreen .model-status),
  :global(body.catreen-immersive .catreen .team-link),
  :global(body.catreen-immersive .catreen .retry),
  :global(body.catreen-immersive .catreen .unload),
  :global(body.catreen-immersive .catreen .talk) { display:none !important; }
  :global(body.catreen-immersive .catreen-text-fallback) {
    position:fixed; z-index:80; top:16px; right:18px; width:42px; height:42px;
    display:grid; place-items:center; border:1px solid #ffffff35; border-radius:50%;
    color:#fff; background:#17191dcc; backdrop-filter:blur(12px); cursor:pointer;
  }
  :global(body.catreen-immersive #zev-mini-panel) {
    z-index:90; top:68px; right:18px; bottom:auto; left:auto; width:min(440px,calc(100vw - 28px));
    max-height:calc(100dvh - 90px);
  }
  :global(body.catreen-immersive #zev-mini-panel[hidden]) { display:none !important; }
  @media(max-width:1023px) {
    :global(body.catreen-immersive .admin-navigation-rail > .catreen-slot) { min-height:100dvh !important; }
    :global(body.catreen-immersive .catreen-text-fallback) { top:12px; right:12px; }
    :global(body.catreen-immersive #zev-mini-panel) { top:62px; right:10px; left:10px; width:auto; }
  }
</style>
