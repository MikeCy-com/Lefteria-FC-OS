<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendar,MobileCalendarItem} from '../calendar.ts';
  import {calendarMonthDays,calendarOrganizationLabel,clubToday,formatCalendarDate,CALENDAR_KIND_LABELS,isCalendarKind} from '../calendar.ts';
  import {validParentTrainingFees} from '../finance.ts';
  import {calendarActionHref,calendarActions,feeActions} from '../member-actions.ts';
  import MobileIcon from './MobileIcon.svelte';

  let {controller,role,onCalendar,onFinancials}:{
    controller:MobileAuthController;
    role:'parent'|'player'|'coach'|'management';
    onCalendar:(childId?:string)=>void|Promise<void>;
    onFinancials:()=>void|Promise<void>;
  }=$props();
  let calendar=$state<MobileCalendar|null>(null);
  let fees=$state<ReturnType<typeof feeActions>|null>(null);
  let calendarStatus=$state<'loading'|'ready'|'error'>('loading');
  let feeStatus=$state<'loading'|'ready'|'error'>('loading');
  let today=$state(clubToday());
  let selectedChild=$state<string|undefined>(undefined);
  let request=0,feeRequest=0,alive=false;
  let schedulePanel:HTMLElement;
  const monthEnd=$derived(calendarMonthDays(today.slice(0,7)).at(-1)??today);
  const actions=$derived(calendar?calendarActions(calendar,today):null);
  const children=$derived(calendar?.players??[]);
  const busy=$derived(calendarStatus==='loading'||(role==='parent'&&feeStatus==='loading'));

  async function reloadSelection(childId?:string){
    const pending=loadCalendar(childId);
    const marker=request;
    await pending;
    await tick();
    if(alive&&marker===request&&document.activeElement===document.body){
      schedulePanel.querySelector<HTMLElement>('select,.retry')?.focus({preventScroll:true});
    }
  }

  async function loadCalendar(childId?:string){
    const marker=++request;
    const day=clubToday();
    // Keep the intended child for a retry or visibility refresh even if this read fails.
    selectedChild=role==='parent'?childId:undefined;
    calendar=null;calendarStatus='loading';today=day;
    try{
      const data=await controller.getMemberActionCalendar(day.slice(0,7),childId);
      if(!alive||marker!==request)return;
      calendar=data;
      selectedChild=role==='parent'?data.selected_player_id??undefined:undefined;
      calendarStatus='ready';
    }catch{
      if(alive&&marker===request){calendar=null;calendarStatus='error';}
    }
  }
  async function loadFees(){
    const marker=++feeRequest;
    fees=null;feeStatus='loading';
    if(role!=='parent')return;
    try{
      const raw=await controller.getTrainingFees();
      if(!alive||marker!==feeRequest)return;
      if(!validParentTrainingFees(raw))throw new Error('Unverified fees.');
      fees=feeActions(raw);feeStatus='ready';
    }catch{if(alive&&marker===feeRequest){fees=null;feeStatus='error';}}
  }
  function refresh(){
    if(!alive)return;
    void loadCalendar(selectedChild);
    if(role==='parent')void loadFees();
  }
  onMount(()=>{
    alive=true;
    function hide(){
      request++;feeRequest++;calendar=null;fees=null;
      calendarStatus='loading';feeStatus='loading';
    }
    function visibility(){
      if(document.visibilityState==='visible')refresh();
      else hide();
    }
    visibility();
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',hide);
    window.addEventListener('pageshow',restore);
    function restore(event:PageTransitionEvent){
      if(event.persisted)visibility();
    }
    return()=>{alive=false;request++;feeRequest++;
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);
      window.removeEventListener('pageshow',restore);
    };
  });
</script>

{#snippet eventRow(item:MobileCalendarItem)}
  <time datetime={item.date}>
    <b>{formatCalendarDate(item.date,{day:'2-digit'})}</b>
    {formatCalendarDate(item.date,{month:'short'})}
  </time>
  <span class="event-info">
    <strong>{item.title}</strong>
    <span>{isCalendarKind(item.kind)?CALENDAR_KIND_LABELS[item.kind]:'Δραστηριότητα'}{item.start_time?' · '+item.start_time:''}</span>
    {#if role==='management'||role==='coach'}<span>{calendarOrganizationLabel(item.organization_id)}</span>{/if}
  </span>
{/snippet}

{#snippet eventGroup(heading:string,items:MobileCalendarItem[],source:MobileCalendar)}
  {#if items.length}
    <h4>{heading}</h4>
    <ul>
      {#each items as item (item.kind+':'+item.id)}
        {@const href=calendarActionHref(item,source,today)}
        <li>
          {#if href}
            <a class="event" {href}>
              {@render eventRow(item)}
              <MobileIcon name="arrow" size={18} />
            </a>
          {:else}
            <div class="event">{@render eventRow(item)}</div>
          {/if}
        </li>
      {/each}
    </ul>
  {/if}
{/snippet}

<section class="actions-panel" aria-label="Ενέργειες και ενημερώσεις" data-testid="mobile-member-actions">
  <header>
    <h2>Ενέργειες & ενημερώσεις</h2>
    <ContextHint label="Πώς μετρούν οι εκκρεμότητες" context={role} text="Οι εκκρεμότητες δεν προσμετρώνται στις μη αναγνωσμένες ανακοινώσεις."/>
    <button type="button" class="refresh" aria-label="Ανανέωση" title="Ανανέωση" disabled={busy} onclick={refresh}>
      <MobileIcon name="refresh" size={19} />
    </button>
  </header>

  <section class="action-card" aria-label="Πρόγραμμα" bind:this={schedulePanel}>
    <div class="section-head">
      <h3>Πρόγραμμα</h3>
      <button type="button" class="jump" disabled={calendarStatus!=='ready'} onclick={()=>void onCalendar(selectedChild)}>
        Ημερολόγιο <MobileIcon name="arrow" size={17} />
      </button>
    </div>
    {#if calendarStatus==='loading'}
      <p role="status">Έλεγχος προγράμματος…</p>
    {:else if calendarStatus==='error'}
      <p role="alert">Το πρόγραμμα δεν επαληθεύτηκε.</p>
      <div class="options">
        <button type="button" class="retry" onclick={()=>reloadSelection(selectedChild)}>Δοκίμασε ξανά</button>
        {#if role==='parent'&&selectedChild}
          <button type="button" onclick={()=>reloadSelection()}>Αρχική επιλογή</button>
        {/if}
      </div>
    {:else if actions&&calendar}
      {#if role==='parent'&&children.length}
        <label>Παιδί
          <select value={selectedChild} onchange={event=>{
            const id=event.currentTarget.value;
            if(children.some(child=>child.id===id))void reloadSelection(id);
          }}>
            {#each children as child (child.id)}<option value={child.id}>{child.name}</option>{/each}
          </select>
        </label>
      {/if}
      {#if role==='parent'&&!calendar.selected_player_id}
        <p>Δεν υπάρχει επαληθευμένη σύνδεση παιδιού.</p>
      {:else if role==='player'&&!calendar.selected_player_id}
        <p>Δεν υπάρχει επαληθευμένη σύνδεση αθλητή.</p>
      {:else}
        <p class="range">Σήμερα – {formatCalendarDate(monthEnd,{day:'numeric',month:'long'})}</p>
        {@render eventGroup('Ακυρωμένες δραστηριότητες',actions.cancelled,calendar)}
        {@render eventGroup('Χωρίς δήλωση συμμετοχής',actions.unanswered,calendar)}
        {#if !actions.cancelled.length&&!actions.unanswered.length}
          <p role="status">{role==='management'||role==='coach'
            ?'Δεν εμφανίζονται ακυρώσεις στη σύνοψη.'
            :'Δεν εμφανίζονται ακυρώσεις ή εκκρεμείς δηλώσεις στη σύνοψη.'}</p>
        {/if}
        {#if actions.limited}<p class="hint more">Η σύνοψη είναι μερική. Δες το πλήρες ημερολόγιο.</p>{/if}
      {/if}
    {/if}
  </section>
  {#if role==='parent'}
    <section class="action-card" aria-label="Οικονομικά Ακαδημίας">
      <div class="section-head">
        <h3>Οικονομικά Ακαδημίας</h3>
        <button type="button" class="jump" onclick={()=>void onFinancials()}>
          Χρεώσεις <MobileIcon name="arrow" size={17} />
        </button>
      </div>
      {#if feeStatus==='loading'}
        <p role="status">Έλεγχος χρεώσεων…</p>
      {:else if feeStatus==='error'}
        <p role="alert">Οι χρεώσεις δεν επαληθεύτηκαν.</p>
        <button type="button" class="retry" onclick={()=>void loadFees()}>Δοκίμασε ξανά</button>
      {:else if fees}
        <p class="hint">Εκδοθείσες χρεώσεις για όλα τα παιδιά του λογαριασμού.</p>
        <dl>
          <div><dt>Εκκρεμείς χρεώσεις</dt><dd>{fees.outstanding}</dd></div>
          <div><dt>Αναμονή εκκαθάρισης</dt><dd>{fees.settling}</dd></div>
          <div><dt>Χρειάζονται έλεγχο</dt><dd>{fees.review}</dd></div>
        </dl>
        {#if fees.settling||fees.review}
          <p class="hint">Η ένδειξη εκκαθάρισης ή ελέγχου δεν αποτελεί αίτημα νέας πληρωμής.</p>
        {/if}
      {/if}
    </section>
  {/if}
</section>

<style>
  .actions-panel { container-type:inline-size; min-width:0; color:var(--lf-text); font:var(--lf-type-body)/1.45 var(--lf-body); overflow-wrap:anywhere; }
  header,.section-head,.options { display:flex; justify-content:space-between; align-items:center; gap:4px 10px; }
  .section-head,.options { flex-wrap:wrap; }
  h2,h3,h4,p,dl,dd,ul { margin:0; }
  h2 { min-width:0; flex:1; overflow-wrap:anywhere; font-size:var(--lf-workspace-title); }
  h3 { font-size:var(--lf-workspace-section); }
  h4 { margin:16px 0 6px; font:700 16px/1.2 var(--lf-heading); }
  .hint,.range { color:var(--lf-muted); font-size:13px; }
  .action-card { margin-top:16px; border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); padding:6px clamp(12px,2vw,18px) 16px; background:var(--lf-surface); }
  button,select { min-height:44px; border:1px solid var(--lf-line); background:var(--lf-bg); color:var(--lf-text); border-radius:var(--lf-radius); cursor:pointer; padding:7px 10px; }
  button { display:inline-flex; align-items:center; justify-content:center; gap:6px; font-weight:700; }
  .refresh { flex:none; width:44px; color:var(--lf-accent); }
  .jump { color:var(--lf-accent-bright); padding-inline:0; border:0; background:none; }
  button:disabled { opacity:.55; cursor:default; }
  button:enabled:hover,select:hover { border-color:var(--lf-accent); }
  .jump:enabled:hover,a:hover strong { text-decoration:underline; text-underline-offset:3px; }
  .retry { color:var(--lf-on-accent); background:var(--lf-accent); }
  [role="alert"] { margin:8px 0 12px; }
  label { display:grid; grid-template-columns:auto minmax(0,1fr); align-items:center; gap:12px; margin:6px 0 12px; color:var(--lf-muted); }
  select { width:100%; min-width:0; font-size:16px; }
  ul { padding:0; list-style:none; }
  li { border-top:1px solid var(--lf-line); }
  .event { display:grid; grid-template-columns:44px minmax(0,1fr) auto; align-items:center; gap:12px; min-height:64px; padding:10px 0; text-decoration:none; color:var(--lf-accent); }
  time { display:grid; background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-size:12px; text-align:center; padding:5px 0; }
  time b { font:800 21px/1 var(--lf-heading); }
  .event-info { display:grid; font-size:13px; color:var(--lf-muted); }
  .event-info strong { color:var(--lf-text); font-size:16px; }
  .more { border-top:1px solid var(--lf-line); padding-top:10px; }
  dl { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:1px; background:var(--lf-line); border:1px solid var(--lf-line); margin:12px 0; }
  dl div { background:var(--lf-bg); display:flex; flex-direction:column-reverse; justify-content:flex-end; padding:12px 8px; gap:5px; }
  dt { font-size:13px; line-height:1.25; }
  dd { color:var(--lf-accent-bright); font:800 26px/1 var(--lf-heading); }
  @container (max-width:370px) {
    dl { grid-template-columns:1fr; }
    dl div { flex-direction:row; justify-content:space-between; align-items:center; padding:8px 12px; }
    dd { font-size:21px; }
  }
</style>
