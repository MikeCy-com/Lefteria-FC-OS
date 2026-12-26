<script lang="ts">
  import { clubToday, formatCalendarDate } from '../calendar.ts';
  import type { MobileAuthController } from '../controller.ts';
  import { followChildLink } from '../parent-child-progress.ts';
  import { parentTeamActivityHref, parentTeamHref, positionLabel, teamKind, teamRsvpLabels, todayTeamResponses, type ParentTeamDetail } from '../parent-team.ts';
  import MobileParentTeamActivities from './MobileParentTeamActivities.svelte';
  import MobileParentTeamMessage from './MobileParentTeamMessage.svelte';
  import MobileIcon from './MobileIcon.svelte';
  let {controller,identityId,childId,kind,teamId,memberId,day,onNavigate}:{controller:MobileAuthController;identityId:string;childId:string;kind:string|null;teamId:string|null;memberId:string|null;day:string;onNavigate:(href:string)=>void|Promise<void>}=$props();
  let detail=$state.raw<ParentTeamDetail|null>(null);
  let live=$state.raw<ReturnType<MobileAuthController['guardianTeamSession']>>(null);
  let status=$state<'loading'|'ready'|'denied'|'error'>('loading');
  let attempt=$state(0);
  const verifiedFamily=$derived($controller.status==='authenticated' && !$controller.busy &&
    $controller.user?.id===identityId && $controller.user.role==='parent' && $controller.user.current_role_available &&
    $controller.familyStatus==='ready' && !$controller.familyRevokingPlayerId ? $controller.family : null);
  $effect(()=>{
    const source=controller, id=childId, type=kind, group=teamId, actor=identityId, date=day;
    void attempt;
    if (!date || !verifiedFamily?.children.some(c=>c.id===id)) return;
    const session=source.guardianTeamSession(actor,id);
    if (!session || !teamKind(type) || !group) {status='denied';return;}
    live=session;status='loading';detail=null;
    const operation=new AbortController();const current=()=>!operation.signal.aborted && session.isCurrent() && date===clubToday();
    void session.detail(type,group,operation.signal).then(data=>{
      if (!current()) return;
      detail=data;status=data?'ready':'denied';
    }).catch(()=>{if (current()) status='error';});
    return ()=>{operation.abort();detail=null;live=null;status='loading';};
  });
  const member=$derived(detail && memberId!==null ? detail.roster.find(p=>p.id===memberId) : null);
  const activitiesToday=$derived(detail?.activities.filter(a=>a.date<=detail!.today && a.end_date>=detail!.today && !a.is_cancelled) ?? []);
  const sections=[['games','Αγώνες'],['training','Προπονήσεις'],['roster','Ρόστερ'],['staff','Τεχνική ομάδα'],['rsvps','Δηλώσεις σήμερα']];
  function jump(id:string){
    const target=document.getElementById('parent-team-'+id);
    target?.focus({preventScroll:true});
    target?.scrollIntoView({block:'start'});
  }
  const staffRoles:Record<string,string>={'Head Coach':'Πρώτος προπονητής','Assistant Coach':'Βοηθός προπονητή','Goalkeeper Coach':'Προπονητής τερματοφυλάκων','Fitness Coach':'Γυμναστής','Physiotherapist':'Φυσιοθεραπευτής','Team Manager':'Υπεύθυνος ομάδας','Youth Coach':'Προπονητής υποδομών','Scout':'Ανιχνευτής ταλέντων'};
</script>
<section class="team-page" data-testid="parent-team" aria-label="Ομάδα παίκτη">
{#if status==='error'}<p role="alert">Δεν ήταν δυνατή η φόρτωση της ομάδας.</p><button class="retry" type="button" onclick={()=>attempt++}>Δοκιμή ξανά</button>
{:else if status==='denied'}<p>Η ομάδα δεν είναι διαθέσιμη για αυτόν τον λογαριασμό.</p>
{:else if !day || status==='loading' || !detail || !live?.isCurrent()}<p role="status">Φόρτωση ομάδας…</p>
{:else if memberId!==null}
  {#if member}
    <section class="member-panel" data-testid="parent-team-player">
      <div class="member-avatar" aria-hidden="true"><MobileIcon name="user" size={34}/></div>
      <small>{detail.team.name}</small>
      <h1>{member.name}</h1>
      <dl><div><dt>Αριθμός φανέλας</dt><dd>{member.number>0?member.number:'Δεν έχει οριστεί'}</dd></div>
        <div><dt>Θέση</dt><dd>{positionLabel(member.position)}</dd></div></dl>
      {#if member.id!==childId}{#key member.id}<MobileParentTeamMessage session={live} teamId={detail.team.id} memberId={member.id} {onNavigate}/>{/key}{/if}
    </section>
  {:else}<p>Ο παίκτης δεν είναι διαθέσιμος στο ρόστερ αυτής της ομάδας.</p>{/if}
{:else}
  <header class="team-banner" data-testid="parent-team-banner">
    {#if detail.team.banner_url}<img src={detail.team.banner_url} alt="" referrerpolicy="no-referrer" onerror={event=>event.currentTarget.setAttribute('hidden','')}/>{/if}
    <div><small>{detail.organization_id==='lefteria_fc_academy'?'ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑΣ FC':'ΛΕΥΤΕΡΙΑ FC'}</small><h1>{detail.team.name}</h1>
      <p>{detail.roster.find(player=>player.id===childId)?.name}</p></div>
  </header>
  <nav class="team-jumps" aria-label="Μετάβαση στην ενότητα της ομάδας">
    {#each sections as [id,label]}
      <button type="button" aria-controls={'parent-team-'+id} onclick={()=>jump(id)}>{label}</button>
    {/each}
  </nav>
  <div class="team-columns">
  <div class="team-stack">
  <section class="panel" id="parent-team-games" tabindex="-1" data-testid="parent-team-games"><h2>Αγώνες</h2><MobileParentTeamActivities {childId} {onNavigate} team={detail.team} activities={detail.activities.filter(a=>a.kind==='match')} empty="Δεν υπάρχουν προγραμματισμένοι αγώνες τις επόμενες 30 ημέρες."/></section>
  <section class="panel" id="parent-team-training" tabindex="-1" data-testid="parent-team-training"><h2>Πρόγραμμα προπονήσεων</h2>
    {#if detail.training_schedule}<p class="schedule">{detail.training_schedule}</p>{/if}
    <MobileParentTeamActivities {childId} {onNavigate} team={detail.team} activities={detail.activities.filter(a=>a.kind==='training')} empty="Δεν υπάρχουν προπονήσεις στο ημερολόγιο των επόμενων 30 ημερών."/>
  </section>
  </div>
  <div class="team-stack">
  <section class="panel" id="parent-team-roster" tabindex="-1" data-testid="parent-team-roster"><h2>Ρόστερ ομάδας <small>({detail.roster.length})</small></h2>
    <ul class="roster">{#each detail.roster as p (p.id)}<li><a class:own={p.id===childId} href={parentTeamHref(childId,detail.team.kind,detail.team.id,p.id)} onclick={e=>followChildLink(e,onNavigate)}>
        <span class="squad-number" aria-hidden="true">{p.number>0?p.number:'—'}</span><span><strong>{p.name}</strong><small>{positionLabel(p.position)}</small></span><MobileIcon name="chevron" size={15}/>
      </a></li>{/each}</ul>
  </section>
  <section class="panel" id="parent-team-staff" tabindex="-1" data-testid="parent-team-staff"><h2>Τεχνική ομάδα</h2>{#each detail.staff as person}<div class="staff"><strong>{person.name}</strong><small>{staffRoles[person.role]??person.role}</small></div>{:else}<p>Δεν έχουν αναρτηθεί μέλη της τεχνικής ομάδας.</p>{/each}</section>
  </div>
  </div>
  <section class="panel" id="parent-team-rsvps" tabindex="-1" data-testid="parent-team-rsvps"><h2>Σημερινές δηλώσεις συμμετοχής</h2><small>{formatCalendarDate(detail.today)}</small>
    {#each activitiesToday as event (event.kind+':'+event.id)}
      {@const rows=todayTeamResponses(detail,event)}
      {@const href=parentTeamActivityHref(childId, detail.team, event)}
      {@const own=rows.find(row=>row.player.id===childId)}
      <div class="event"><h3>{event.title}</h3>
        {#if href && own}
          <a class="own-reply" {href} onclick={e=>followChildLink(e,onNavigate)}><MobileIcon name="calendar" size={16}/>Δήλωση συμμετοχής · {own.player.name}</a>
        {/if}
        <div class="counts">{#each Object.entries(teamRsvpLabels) as [status,label]}<span>{label} <b>{rows.filter(row=>row.status===status).length}</b></span>{/each}</div>
        <ul>{#each rows as r (r.player.id)}<li class="rsvp"><span>{r.player.name}</span><strong class="team-rsvp-status" data-status={r.status} title={teamRsvpLabels[r.status]}><span class="rsvp-sr-only">{teamRsvpLabels[r.status]}</span>{#if r.status==='going' || r.status==='not_going'}<MobileIcon name={r.status==='going'?'check':'close'} size={20}/>{:else}<span aria-hidden="true">—</span>{/if}</strong></li>{/each}</ul>
      </div>
    {:else}<p>Δεν υπάρχει σημερινός αγώνας ή προπόνηση για δηλώσεις συμμετοχής.</p>{/each}
  </section>
{/if}
</section>
<style>
  .team-page,.panel,.member-panel,.event { display:grid; gap:10px; min-width:0; }
  .team-columns,.team-stack {display:grid;align-content:start;gap:14px;min-width:0}
  .team-jumps {display:flex;flex-wrap:wrap;gap:6px}
  .team-jumps button {flex:1 1 auto;padding:8px;min-height:44px;background:var(--lf-elevated);border:1px solid var(--lf-line);border-radius:2px;color:var(--lf-text);font-size:14px;cursor:pointer}
  .team-jumps button:last-child{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
  .panel {scroll-margin-top:94px}
  .panel:focus,.team-jumps button:focus-visible {outline:2px solid var(--lf-accent);outline-offset:3px}
  .panel h2::before{content:'';display:inline-block;width:var(--lf-title-mark);height:.95em;margin-inline-end:8px;vertical-align:middle;background:var(--lf-accent)}
  .team-banner p{margin-top:4px;color:#eee;font-size:16px}
  .team-banner::before{content:'';position:absolute;inset:0 10% 0 auto;width:12%;border-left:3px solid #ffc14666;background:#ffc14629;transform:skewX(-22deg);z-index:-1}
  .member-panel{justify-items:center;max-width:680px;width:100%;margin-inline:auto}
  .member-panel dl{width:100%}
  .member-panel dl div{border-top:1px solid var(--lf-line)}
  .own .squad-number{background:var(--lf-accent);color:var(--lf-on-accent)}
  .roster a:hover,.team-jumps button:hover{color:var(--lf-accent);background:var(--lf-bg)}
  @media(min-width:820px){.team-columns{grid-template-columns:repeat(2,minmax(0,1fr))}}
  .team-page { gap:14px; } h1,h2,h3,p,ul,dl,dd { margin:0; } h1,h2,h3,strong,p,dd {overflow-wrap:anywhere;}
  h1 {font:700 28px/1.1 var(--lf-heading);} h2 {font:700 20px/1.15 var(--lf-heading);} h3 {font:700 16px/1.25 var(--lf-body);}
  ul {padding:0;list-style:none;} small,.panel p {color:var(--lf-muted);font:400 13px/1.45 var(--lf-body);}
  .team-banner { position:relative; isolation:isolate; overflow:hidden; display:grid; align-items:end; min-height:110px; padding:clamp(16px,2vw,26px); border:1px solid var(--lf-line); border-radius:2px; background:linear-gradient(125deg,#31250e,#121315); }
  .team-banner img {position:absolute;z-index:-2;inset:0;width:100%;height:100%;object-fit:cover;}
  .team-banner::after {position:absolute;z-index:-1;inset:0;content:'';background:linear-gradient(0deg,#060809ef,transparent 100%);}
  .team-banner small {color:var(--lf-accent);letter-spacing:.08em;font-weight:700;} .team-banner h1 {color:#fff;}
  .panel,.member-panel {padding:14px;border:1px solid var(--lf-line);border-radius:2px;background:var(--lf-surface);}
  .roster li,.staff,.rsvp {border-top:1px solid var(--lf-line);} .roster a { min-height:52px;display:flex;align-items:center;gap:12px;color:var(--lf-text);text-decoration:none;}
  .roster a span:nth-child(2),.staff {display:grid;gap:2px;} .roster :global(svg){margin-inline-start:auto;transform:rotate(-90deg);color:var(--lf-accent);}
  .squad-number,.member-avatar { display:grid;place-items:center;flex:none;border-radius:2px;background:var(--lf-accent-wash);color:var(--lf-accent);font:700 18px var(--lf-heading);}
  .squad-number {width:34px;height:34px;} .member-avatar {width:62px;height:62px;border-radius:50%;} .staff {padding-block:8px;}
  .own-reply {padding:8px 12px;border:1px solid var(--lf-brand-edge);background:var(--lf-accent-wash);display:inline-flex;align-items:center;justify-self:start;gap:7px;min-height:44px;color:var(--lf-accent);font-size:14px;font-weight:600;text-underline-offset:3px;}
  .schedule {white-space:pre-line;} .counts {display:flex;flex-wrap:wrap;gap:6px;}.counts span {padding:6px 9px;background:var(--lf-bg);border-radius:2px;color:var(--lf-muted);font-size:14px;}.counts b {color:var(--lf-text);}
  .rsvp,dl div {display:flex;align-items:baseline;justify-content:space-between;gap:12px;padding-block:8px;font-size:14px;}.rsvp strong,dd {text-align:end;}.rsvp strong {font-size:13px;} dt {color:var(--lf-muted);}
  .retry {min-height:44px;color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:2px;}

  .team-rsvp-status { display:inline-flex; align-items:center; justify-content:center; min-width:24px; color:var(--lf-muted); }
  .team-rsvp-status[data-status="going"] { color:#34d399; }
  .team-rsvp-status[data-status="not_going"] { color:#f87171; }
  .rsvp-sr-only { position:absolute; width:1px; height:1px; padding:0; overflow:hidden; clip-path:inset(50%); white-space:nowrap; }
</style>
