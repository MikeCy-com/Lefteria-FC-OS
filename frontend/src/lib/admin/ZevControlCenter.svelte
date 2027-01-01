<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController,WebAdminSession} from './controller.ts';
  import AdminAssistant from './AdminAssistant.svelte';
  import AdminInboxPanel from './AdminInboxPanel.svelte';
  import ZevMonitorPanel from './ZevMonitorPanel.svelte';
  import ZevBrainPanel from './ZevBrainPanel.svelte';
  import ZevResearchPanel from './ZevResearchPanel.svelte';
  import ZevEngineeringPanel from './ZevEngineeringPanel.svelte';
  import ZevReleasePanel from './ZevReleasePanel.svelte';
  import ZevCycleHistoryPanel from './ZevCycleHistoryPanel.svelte';
  import ZevNativeEvidencePanel from "./ZevNativeEvidencePanel.svelte";
  let brainPanel=$state<{refreshKnowledge:()=>void}>();
  import ZevActionPanel from './ZevActionPanel.svelte';
  import ZevSchedulePanel from './ZevSchedulePanel.svelte';
  import ZevDebtorsPanel from './ZevDebtorsPanel.svelte';
  import type {ActionSelection} from './zev-actions.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import {probeHealth} from './health-status.ts';
  import {agentBoard,pendingRun} from './playerx-agents.ts';
  import {enabledFootVersFeatures,footVersFeatureKeys,projectProbe,zevProjects,type ZevProbe} from './zev-access.ts';

  let {user,auth}:{user:WebAdminSession['user'];auth:AdminAuthController}=$props();
  type Project=typeof zevProjects[number]['id'];
  type Reading={status:ZevProbe;detail:string};
  const empty=():Record<Project,Reading>=>({
    club:{status:'checking',detail:''},playerx:{status:'checking',detail:''},footvers:{status:'checking',detail:''}});
  let readings=$state.raw(empty()),checked=$state(''),checking=$state(false);
  let saving=$state(false),revision=$state(0);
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
    if(!currentSession()||document.hidden||checking||saving)return;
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
  onMount(()=>{
    sessionGeneration=auth.captureSessionGeneration();mounted=true;
    const unsubscribe=auth.subscribe(()=>{if(!auth.isSessionCurrent(sessionGeneration))stop();});
    const visibility=()=>{if(document.hidden)stop();else void check();};
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',stop);
    void check();
    return()=>{mounted=false;unsubscribe();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',stop);stop();};
  });
</script>

<section class="zev" aria-labelledby="zev-title" data-testid="zev-control-center">
  <header class="hero">
    <div class="identity">
      <svg viewBox="0 0 96 96" width="82" height="82" fill="none" aria-hidden="true">
        <circle cx="48" cy="48" r="44" stroke="currentColor" opacity=".3"/>
        <circle cx="48" cy="48" r="35" stroke="currentColor" stroke-width="1.5" stroke-dasharray="27 7 62 8"/>
        <circle cx="48" cy="48" r="27" stroke="currentColor" opacity=".24"/>
        <path d="M33 35h30L33 61h30" stroke="currentColor" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/>
        <path d="M48 1v6M48 89v6M1 48h6M89 48h6" stroke="currentColor" stroke-width="2"/>
      </svg>
      <div>
        <p class="eyebrow">ΛΕΥΤΕΡΙΑ FC TECHNOLOGY</p>
        <h1 id="zev-title">ZÆVROX</h1>
        <p>Κεντρικό σύστημα νοημοσύνης</p>
      </div>
    </div>
    <div class="stage"><span>Πρώτη έκδοση · Ελεγχόμενες ενέργειες</span><small>Πρόσβαση Super Admin</small></div>
  </header>

  <div class="control-grid">
    <section class="admin-panel conversation" aria-labelledby="zev-conversation">
      <div class="panel-heading">
        <div><h2 id="zev-conversation">Επικοινωνία με τον ZEV</h2>
          <p>Ζήτησε οικονομική αναφορά, οφειλές, αναφορά FootVers, εκπαιδευτικό προσχέδιο ή αλλαγή προγράμματος. Ο ZEV επιλέγει το εργαλείο και ζητά τα στοιχεία που λείπουν.</p></div>
      </div>
      <AdminAssistant {user} zevAuth={auth} onChange={()=>{if(currentSession())revision++;}}
        onDenied={()=>{if(currentSession())void auth.bootstrap();}} onSaving={value=>{if(currentSession())saving=value;}}/>
      <p class="boundary">Η συνομιλία παραμένει προσωρινή. Η προαιρετική φωνή χρησιμοποιεί την ίδια διαδρομή εντολών και απαιτεί υποστηριζόμενη τοπική αναγνώριση και φωνή.</p>
    </section>
    <section class="admin-panel activity" aria-labelledby="zev-activity">
      <div class="panel-heading"><div><h2 id="zev-activity">Εκκρεμότητες συλλόγου</h2>
        <p>Επιβεβαιωμένες εγγραφές από το υπάρχον κέντρο εργασιών.</p></div></div>
      <AdminInboxPanel {revision}/>
    </section>
  </div>

  <section class="admin-panel" aria-labelledby="zev-projects" aria-busy={checking}>
    <div class="panel-heading">
      <div><h2 id="zev-projects">Τα τρία projects</h2>
        <p role="status">{checking?'Ελέγχονται οι υπηρεσίες…':checked?'Τελευταίος έλεγχος: '+checked+' (Κύπρος)':'Δεν υπάρχει επιβεβαιωμένος έλεγχος.'}</p></div>
      <button class="admin-secondary" type="button" disabled={checking||saving} onclick={()=>void check()}>Ανανέωση</button>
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
    <p class="boundary">Οι έλεγχοι αφορούν τα συγκεκριμένα APIs, όχι τη διαθεσιμότητα κάθε κινητής εφαρμογής, παρόχου πληρωμών ή υπηρεσίας του VPS.</p>
  </section>

  <ZevMonitorPanel {auth}/>
  <ZevBrainPanel bind:this={brainPanel} {auth} onExecute={next=>{if(next.goal==='club_match')scheduleSelection=next;else actionSelection=next;}}/>
  <ZevResearchPanel {auth} onImported={()=>brainPanel?.refreshKnowledge()}/>
  <ZevEngineeringPanel {auth}/>
  <ZevReleasePanel {auth}/>
  <ZevCycleHistoryPanel {auth}/>
      <ZevNativeEvidencePanel {auth}/>
  <ZevActionPanel {auth} selection={actionSelection}/>
  <ZevSchedulePanel {auth} {user} selection={scheduleSelection} onChange={()=>revision++}/>
  <ZevDebtorsPanel {auth}/>

  <section class="admin-panel boundaries" aria-labelledby="zev-safety">
    <h2 id="zev-safety">Αυτονομία & ασφάλεια</h2>
    <dl>
      <div><dt>Υφιστάμενες λειτουργίες</dt><dd>Ανάγνωση και επιβεβαιωμένες ενέργειες μέσω των τρεχόντων δικαιωμάτων.</dd></div>
      <div><dt>Αυτόνομη εκτέλεση</dt><dd>Μόνο ο σταθερός έλεγχος schema μπορεί να προγραμματιστεί, μετά την ενεργοποίηση του worker. Δεν εκτελούνται αυθαίρετες εντολές ή αλλαγές GitHub.</dd></div>
      <div><dt>Μόνιμη μνήμη & εργασίες</dt><dd>Μόνιμο ιστορικό ελέγχων, ελεγχόμενες γνώσεις και σχέδια εργασιών. Η αυτόματη μνήμη συνομιλιών εκκρεμεί.</dd></div>
      <div><dt>AI μοντέλο, έρευνα & φωνή</dt><dd>Τοπικός σχεδιασμός, προαιρετικός adapter μοντέλου και φωνητικές συνεδρίες σε συμβατές συσκευές. Βιβλιογραφική έρευνα Europe PMC με ενεργοποίηση στον host. Περιοδική έρευνα με ανεξάρτητη ρύθμιση και δικαιώματα worker. Ανεξάρτητη υπηρεσία φωνής VPS εκκρεμεί.</dd></div>
    </dl>
  </section>
</section>

<style>
  .zev{display:grid;gap:16px;min-width:0}
  .hero{display:flex;align-items:center;justify-content:space-between;gap:20px;flex-wrap:wrap;
    padding:clamp(18px,3vw,34px);border:1px solid var(--admin-line);border-radius:var(--admin-radius);
    background:linear-gradient(115deg,#101113,#22201a);color:#f6f3eb}
  .identity{display:flex;align-items:center;gap:16px;min-width:0}
  .identity svg{color:#d8b967;flex:none}
  .hero h1{font:700 clamp(1.8rem,4vw,3rem)/1.1 var(--admin-display);letter-spacing:.07em;margin:4px 0}
  .hero p,.hero small{margin:0;color:#d9d3c4}
  .hero .eyebrow{font-size:.67rem;letter-spacing:.13em;color:#d8b967}
  .stage{display:grid;gap:4px;font-size:.85rem}
  .stage span{color:#d8b967}
  .control-grid{display:grid;grid-template-columns:minmax(0,1.3fr) minmax(0,1fr);gap:14px;align-items:start}
  .panel-heading{display:flex;align-items:start;justify-content:space-between;gap:12px;flex-wrap:wrap;margin-bottom:12px}
  h2{margin:0 0 5px;font:650 1.15rem/1.35 var(--admin-type)}
  h3{margin:0;font:650 1rem/1.3 var(--admin-type)}
  p,dd{margin:0;color:var(--admin-muted);line-height:1.55;font-size:.875rem}
  .conversation,.activity{min-width:0}
  .conversation :global(.assistant){padding-inline:0;padding-top:12px}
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
  dl{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;margin:12px 0 0}
  dl div{border-top:1px solid var(--admin-line);padding-block:10px}
  dt{font-weight:600;margin-bottom:5px}
  @media(max-width:1000px){.control-grid{grid-template-columns:minmax(0,1fr)}}
  @media(max-width:820px){.projects{grid-template-columns:minmax(0,1fr)}.reading{min-height:0}}
  @media(max-width:520px){.identity svg{width:60px;height:60px}.identity{gap:10px}dl{grid-template-columns:minmax(0,1fr)}}
</style>
