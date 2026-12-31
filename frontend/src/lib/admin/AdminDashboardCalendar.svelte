<script lang="ts">
  import {untrack} from 'svelte';
  import AdminFilterBar from './AdminFilterBar.svelte';
  import {activityLinks} from './daily-workspace.ts';
  import {academyCoachWeek} from './academy-schedule.ts';
  import {calendarLabels,dashboardAgenda,dashboardCalendarOwners,eventNames,moveMonth,ownerNames,readDashboardMonth,
    type CalendarOwner,type DashboardCalendarUser,type DashboardEvent} from './dashboard-calendar.ts';

  let {user,revision=0,onDenied}:{
    user:DashboardCalendarUser;revision?:number;onDenied:()=>void;
  }=$props();
  const owners=$derived(dashboardCalendarOwners(user));
  const scope=$derived(JSON.stringify([user.id,user.role,user.permissions,...owners]));
  const monthFormat=new Intl.DateTimeFormat('el-GR',{month:'long',year:'numeric',timeZone:'UTC'});
  const dateFormat=new Intl.DateTimeFormat('el-GR',{day:'numeric',month:'long',weekday:'long',timeZone:'UTC'});
  const today=academyCoachWeek().start;
  let month=$state(today.slice(0,7));
  let selected=$state(today);
  let owner=$state<CalendarOwner|''>('');
  let kind=$state<DashboardEvent['kind']|''>('');
  const kinds = ['training','match','event'] as const;
  let result=$state<DashboardEvent[]>([]);
  let loading=$state(true);
  let problem=$state('');
  let retry=$state(0);
  let previousScope='';
  let preferEvent=true;
  const labels=$derived(calendarLabels(result));
  const agenda=$derived(dashboardAgenda(result,month,owner,kind));
  const days=$derived(agenda.days.map(cell=>({...cell,
    colors:[...new Set(cell.entries.flatMap(item=>labels(item).map(group=>group.color)))]})));
  const detail=$derived(days.find(cell=>cell.day===selected)?.entries??[]);
  const active=$derived(detail.filter(row=>!row.is_cancelled));
  const trainingCount=$derived(active.filter(row=>row.kind==='training').length);
  const matchCount=$derived(active.filter(row=>row.kind==='match').length);
  const nextDay=$derived(agenda.activeDays.find(day=>day>selected));
  const views=[{id:'month',label:'Ημερολόγιο'},{id:'agenda',label:'Λίστα μήνα'}] as const;
  let view=$state<'month'|'agenda'>('month');
  const pageSize=6;
  let start=$state(0);
  const rows=$derived(view==='month'?detail:agenda.visible.slice(start,start+pageSize));
  const shortDate=new Intl.DateTimeFormat('el-GR',{day:'numeric',month:'short',timeZone:'UTC'});

  function filterCalendar(value:CalendarOwner|'',activity:DashboardEvent['kind']|''){
    start=0;
    owner=value;kind=activity;
    preferEvent=loading;
    if(!detail.length)selected=agenda.activeDays.find(day=>day>=today)
      ??agenda.activeDays[0]??days.find(cell=>cell.entries.length)?.day??selected;
  }
  function changeMonth(delta:number){
    start=0;
    if(delta===0)view='month';
    preferEvent=delta!==0;
    month=delta?moveMonth(month,delta):today.slice(0,7);
    selected=month===today.slice(0,7)?today:month+'-01';
  }
  function moveDay(event:KeyboardEvent,day:string){
    const direction:Record<string,number>={ArrowLeft:-1,ArrowRight:1,ArrowUp:-7,ArrowDown:7};
    if(event.altKey||event.metaKey||event.ctrlKey||!Object.hasOwn(direction,event.key))return;
    event.preventDefault();
    const grid=(event.currentTarget as HTMLButtonElement).parentElement;
    const index=Number(day.slice(-2))-1+direction[event.key];
    grid?.querySelectorAll<HTMLButtonElement>('button')[index]?.focus();
  }

  $effect(()=>{
    const key=scope,requested=month;
    void revision;void retry;
    if(previousScope!==key){previousScope=key;owner='';kind='';preferEvent=true;}
    const sources=untrack(()=>owners);
    const coach=untrack(()=>user.role==='coach');
    result=[];start=0;loading=sources.length>0;problem='';
    if(!sources.length)return;
    const controller=new AbortController();
    const current=()=>!controller.signal.aborted&&key===scope&&requested===month;
    void Promise.all(sources.map(async organization=>{
      const query=new URLSearchParams({organization_id:organization,month:requested});
      const response=await fetch('/api/admin/football/calendar?'+query,{
        credentials:'same-origin',cache:'no-store',signal:controller.signal
      });
      if(response.status===401||response.status===403)throw Error('denied');
      if(!response.ok)throw Error('unavailable');
      const rows=readDashboardMonth(await response.json(),organization,requested,coach);
      if(!rows)throw Error('invalid');
      return rows;
    })).then(pages=>{
      if(!current())return;
      result=pages.flat().sort((a,b)=>a.day.localeCompare(b.day)||(a.time??'99:99').localeCompare(b.time??'99:99'));
      loading=false;
      if(preferEvent)filterCalendar(owner,kind);
      preferEvent=false;
    }).catch(error=>{
      if(!current())return;
      loading=false;
      const denied=error instanceof Error&&error.message==='denied';
      problem=denied?'Η πρόσβασή σου στο ημερολόγιο άλλαξε.':'Το ημερολόγιο δεν είναι διαθέσιμο.';
      if(denied)onDenied();
    });
    return ()=>controller.abort();
  });
</script>

<section class="calendar" aria-label="Ημερολόγιο δραστηριοτήτων" data-testid="admin-dashboard-calendar">
  <header>
    <h2 aria-live="polite">{monthFormat.format(new Date(month+'-01'))}</h2>
    <div class="steps">
      <button type="button" aria-label="Προηγούμενος μήνας" disabled={month<='2000-01'} onclick={()=>changeMonth(-1)}>‹</button>
      <button type="button" onclick={()=>changeMonth(0)}>Σήμερα</button>
      <button type="button" aria-label="Επόμενος μήνας" disabled={month>='2100-12'} onclick={()=>changeMonth(1)}>›</button>
    </div>
  </header>
  <div class="view">
    <AdminFilterBar label="Προβολή ημερολογίου" items={views} selected={view} onSelect={id=>{view=id;start=0;}}/>
  </div>
  {#if owners.length>1}
    <div class="filters" role="group" aria-label="Οργανισμός">
      <button type="button" aria-pressed={!owner} onclick={()=>filterCalendar('',kind)}>Όλα</button>
      {#each owners as id}
        <button type="button" aria-pressed={owner===id} onclick={()=>filterCalendar(id,kind)}>{ownerNames[id]}</button>
      {/each}
    </div>
  {:else if owners.length}
    <span class="scope">{ownerNames[owners[0]]}{user.role==='coach'?' · Οι αναθέσεις μου':''}</span>
  {/if}
  <div class="filters types" role="group" aria-label="Είδος δραστηριότητας">
    <button type="button" aria-pressed={!kind} onclick={()=>filterCalendar(owner,'')}>Όλα τα είδη</button>
    {#each kinds as type}
      {#if type!=='event'||user.role!=='coach'}
        <button type="button" aria-pressed={kind===type} onclick={()=>filterCalendar(owner,type)}>{eventNames[type]}</button>
      {/if}
    {/each}
  </div>
  {#if view==='month'}
  <div class="dates" aria-busy={loading}>
    {#each ['Δ','Τ','Τ','Π','Π','Σ','Κ'] as weekday}<span aria-hidden="true">{weekday}</span>{/each}
    {#each days as cell}
      {#if cell.day}
        <button type="button" aria-pressed={cell.day===selected} aria-current={cell.day===today?'date':undefined}
          aria-label={dateFormat.format(new Date(cell.day))+(cell.entries.length?', δραστηριότητες '+cell.entries.length:'')}
          tabindex={cell.day===selected?0:-1}
          onkeydown={event=>moveDay(event,cell.day)}
          onfocus={()=>{preferEvent=false;selected=cell.day;}}
          onclick={()=>{preferEvent=false;selected=cell.day;}}>
          {Number(cell.day.slice(-2))}
          <span class="dots" aria-hidden="true">{#each cell.colors.slice(0,3) as color}<i style:background={color}></i>{/each}{#if cell.colors.length>3}+{/if}</span>
        </button>
      {:else}<span></span>{/if}
    {/each}
  </div>
  {/if}
  <div class="agenda" aria-live="polite">
    {#if loading}<p role="status">Φόρτωση ημερολογίου…</p>
    {:else if problem}
      <p role="alert">{problem}</p><button class="retry" type="button" onclick={()=>retry++}>Δοκίμασε ξανά</button>
    {:else}
      {#if view==='month'}
        <div class="day-heading">
          <h3>{dateFormat.format(new Date(selected))}</h3>
          {#if nextDay}
            <button type="button" class="jump" onclick={()=>{preferEvent=false;if(nextDay)selected=nextDay;}}
              aria-label={'Επόμενη ημέρα με δραστηριότητα, '+dateFormat.format(new Date(nextDay))}>
              Επόμενη ημέρα · {Number(nextDay.slice(-2))}/{Number(nextDay.slice(5,7))} →
            </button>
          {/if}
        </div>
        {#if detail.length}
          <p class="daily-counts">
            {#if selected===today}<strong>Σήμερα</strong>{/if}
            {#if trainingCount}<span>Προπονήσεις · {trainingCount}</span>{/if}
            {#if matchCount}<span>Αγώνες · {matchCount}</span>{/if}
            {#if active.length>trainingCount+matchCount}<span>Εκδηλώσεις · {active.length-trainingCount-matchCount}</span>{/if}
            {#if active.length<detail.length}<span>Ακυρώσεις · {detail.length-active.length}</span>{/if}
          </p>
        {/if}
      {:else if rows.length}
        <div class="day-heading">
          <h3>Δραστηριότητες · {start+1}–{start+rows.length} από {agenda.visible.length}</h3>
          {#if agenda.visible.length>pageSize}
            <div class="pager">
              <button type="button" class="jump" disabled={!start} onclick={()=>start=Math.max(0,start-pageSize)}>Προηγούμενες</button>
              <button type="button" class="jump" disabled={start+pageSize>=agenda.visible.length} onclick={()=>start+=pageSize}>Επόμενες</button>
            </div>
          {/if}
        </div>
      {/if}
      {#each rows as event}
        <article>
          {#if view==='agenda'}
            <div class="when">
              <time datetime={event.day}>{shortDate.format(new Date(event.day))}</time>
              {#if event.end_day!==event.day}<time datetime={event.end_day}>έως {shortDate.format(new Date(event.end_day))}</time>{/if}
              {#if event.time}<span>{event.time}</span>{/if}
            </div>
          {:else}
            <time datetime={event.day}>{event.day===selected?event.time??'—':'Συν.'}</time>
          {/if}
          <div>
            <strong>{event.title}</strong>
            <p>{eventNames[event.kind]}{event.is_cancelled?' · Ακυρώθηκε':''}{!owner&&owners.length>1&&event.groups.length?' · '+ownerNames[event.owner]:''}{event.location?' · '+event.location:''}</p>
            <div class="labels">
              {#each labels(event) as label}
                <span><i style:background={label.color}></i>{label.name}</span>
              {/each}
            </div>
            {#each activityLinks(user,event) as link (link.href)}
              <a class="activity-link" href={link.href} aria-label={link.label+' · '+event.title+' · '+event.day}>
                {link.label} →
              </a>
            {/each}
          </div>
        </article>
      {:else}
        <p>{view==='month'&&agenda.visible.length?'Δεν υπάρχουν δραστηριότητες αυτή την ημέρα.':
          kind||owner?'Δεν υπάρχουν δραστηριότητες με αυτά τα φίλτρα αυτόν τον μήνα.':'Δεν υπάρχουν δραστηριότητες αυτόν τον μήνα.'}</p>
        {#if !agenda.visible.length&&(kind||owner)}
          <button type="button" class="retry" onclick={()=>filterCalendar('','')}>Καθαρισμός φίλτρων</button>
        {/if}
      {/each}
    {/if}
  </div>
</section>

<style>
  .calendar { min-width:0; border:1px solid var(--admin-line); background:var(--admin-surface); border-radius:var(--admin-radius); padding:clamp(10px,1.15vw,16px); }
  header,.steps,.filters,.labels,.labels span,.dots { display:flex; align-items:center; }
  header,.filters,.labels { flex-wrap:wrap; gap:4px 10px; }
  header { justify-content:space-between; }
  h2,h3,p { margin:0; font-family:var(--admin-type); }
  h2 { font-size:1.04rem; font-weight:650; }
  h2::first-letter,h3::first-letter { text-transform:uppercase; }
  button { padding:0; min-height:40px; border:1px solid transparent; border-radius:6px; background:transparent; color:inherit; font:500 .875rem var(--admin-type); cursor:pointer; }
  button:hover { background:var(--admin-elevated); }
  button:focus-visible { outline:2px solid var(--admin-gold); outline-offset:-2px; }
  .steps button { min-width:44px; min-height:44px; }
  .view {margin:8px 0}
  .pager {display:flex;flex-wrap:wrap;gap:8px}
  .pager button:disabled {color:var(--admin-muted);opacity:.65}
  .when {display:grid;align-content:start;color:var(--admin-accent);font-variant-numeric:tabular-nums}
  .when span {color:var(--admin-muted)}
  article:has(.when) {grid-template-columns:4.5rem minmax(0,1fr)}
  .steps button[aria-label] { font-size:1.35rem; }
  .steps button:disabled { opacity:.5; }
  .filters { gap:3px; margin-block:6px 10px; }
  .filters button { padding-inline:9px; font-size:.8125rem; min-height:44px; }
  .types { padding-top:6px; border-top:1px solid var(--admin-line); }
  .day-heading { display:flex; flex-wrap:wrap; gap:4px 10px; align-items:center; justify-content:space-between; }
  .jump { color:var(--admin-gold); font-weight:650; padding-inline:5px; min-height:44px; }
  .filters button[aria-pressed=true],.retry { color:var(--admin-gold); background:var(--admin-tint); }
  .retry { padding-inline:10px; }
  .dates { display:grid; grid-template-columns:repeat(7,minmax(0,1fr)); gap:2px; text-align:center; font-variant-numeric:tabular-nums; }
  .dates>span,.scope,p,.labels { color:var(--admin-muted); font:400 .8125rem/1.4 var(--admin-type); }
  .dates>span { padding:5px 0; }
  .dates button { display:grid; gap:3px; place-content:center; min-width:0; }
  .dates button[aria-current] { color:var(--admin-gold); font-weight:750; }
  .dates button[aria-pressed=true] { border-color:var(--admin-accent-border); background:var(--admin-tint); }
  .dots { height:6px; justify-content:center; gap:2px; font-size:.625rem; }
  i { display:inline-block; width:6px; height:6px; flex:none; border-radius:50%; }
  .agenda { margin-top:10px; padding-top:12px; border-top:1px solid var(--admin-line); overflow-wrap:anywhere; }
  h3 { font-size:.9rem; margin-bottom:5px; }
  article { display:grid; grid-template-columns:3rem minmax(0,1fr); gap:8px; padding:8px 0; font:500 .875rem/1.45 var(--admin-type); }
  .daily-counts { display:flex; flex-wrap:wrap; gap:4px 12px; margin:4px 0; }
  .daily-counts strong { color:var(--admin-text); }
  .activity-link { display:flex; align-items:center; min-height:44px; color:var(--admin-gold); font-weight:650; }
  .activity-link:focus-visible { outline:2px solid var(--admin-gold); outline-offset:2px; }
  article+article { border-top:1px solid var(--admin-line); }
  .labels span { gap:5px; margin-top:4px; }
</style>
