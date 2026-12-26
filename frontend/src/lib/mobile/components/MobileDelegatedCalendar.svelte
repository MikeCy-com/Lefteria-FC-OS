<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { AVAILABILITY_LABELS, CALENDAR_KIND_LABELS, clubToday,
    calendarItemKey, formatCalendarDate, calendarLocationView, shiftCalendarMonth } from '../calendar.ts';
  import type { AvailabilityStatus, CalendarKind, CalendarLoadStatus, MobileCalendar, MobileCalendarItem } from '../calendar.ts';
  import MobileIcon from './MobileIcon.svelte';
  import './mobile-theme.css';

  interface Props {
    calendar: MobileCalendar | null;
    status: CalendarLoadStatus;
    error: string | null;
    busy?: boolean;
    loadingMore?: boolean;
    onLoad: (month: string, append?: boolean) => boolean | Promise<boolean>;
    onRespond?: (item: MobileCalendarItem, status: AvailabilityStatus) => boolean | Promise<boolean>;
    respondingKey?: string | null;
    respondError?: string | null;
    respondSuccess?: string | null;
  }

  let { calendar,status,error,busy=false,loadingMore=false,onLoad,
    onRespond,respondingKey=null,respondError=null,respondSuccess=null }: Props=$props();
  const id=$props.id();
  const today=clubToday();
  let selectedMonth=$state(untrack(()=>calendar?.month ?? today.slice(0,7)));
  const month=$derived(calendar?.month??selectedMonth);
  let requested=$state(false);
  const items=$derived((calendar?.items??[]).toSorted((a,b)=>
    a.date.localeCompare(b.date) ||
    (a.start_time??'').localeCompare(b.start_time??'') ||
    a.title.localeCompare(b.title,'el-GR')));
  const child=$derived(calendar?.players.find(p=>p.id===calendar.selected_player_id));
  const response=(item:MobileCalendarItem)=>
    item.responses.find(r=>r.player_id===calendar?.selected_player_id)?.status;
  const responseLabel=(value:string|null|undefined)=>
    value==='going'||value==='not_going'||value==='maybe'
      ?AVAILABILITY_LABELS[value]:'Χωρίς απάντηση';

  // No SSR/API side effects; the controller validates current fan identity,
  // live delegation, role, token, and response scope at every load.
  $effect(()=>{
    if(!requested && status==='idle' && !busy) {
      requested=true;
      untrack(()=>{void onLoad(month);});
    }
  });

  const locked=$derived(busy||loadingMore||!!respondingKey||status==='loading'||status==='idle');
  let kind=$state<CalendarKind|''>(''),pendingOnly=$state(false);
  const filtered=$derived(!!kind||pendingOnly);
  const visible=$derived(items.filter(item=>(!kind||item.kind===kind)&&
    (!pendingOnly||(!response(item)&&!item.is_cancelled))));
  const kinds=['training','match','event'] as const;
  const feedbackId=id+'-feedback';
  const eventId=(item:MobileCalendarItem)=>id+'-event-'+visible.findIndex(row=>calendarItemKey(row)===calendarItemKey(item));
  function reset(){
    pendingOnly=false;kind='';
  }
  async function changeMonth(next:string){
    if(locked||next===month)return;
    selectedMonth=next;
    reset();
    await onLoad(next);
  }
  async function more(){
    if(locked||!calendar||calendar.next_offset===null)return;
    const previous=new Set(items.map(calendarItemKey));
    const ok=await onLoad(month,true);
    await tick();
    const first=ok&&visible.find(item=>!previous.has(calendarItemKey(item)));
    const target=first?eventId(first):id+'-more';
    const focusTarget=document.getElementById(target)??document.getElementById(feedbackId)??
      document.getElementById(id+'-counts');
    focusTarget?.focus();
  }
  async function respond(item:MobileCalendarItem,choice:AvailabilityStatus){
    if(locked||!onRespond||item.is_cancelled)return;
    await onRespond(item,choice);
    await tick();
    // Refresh can remove the event from a filtered or paginated result.
    const target=document.getElementById(eventId(item))??document.getElementById(feedbackId);
    target?.focus();
  }
</script>

<section class="delegated-calendar" aria-labelledby={id+'-title'} data-testid="family-delegated-calendar">
  <header>
    <div><h3 id={id+'-title'}>Πρόγραμμα αθλητή</h3>
      {#if child}<p class="child-name">{child.name}</p>{/if}
    </div>
    {#if month!==today.slice(0,7)}
      <button type="button" disabled={locked} onclick={()=>changeMonth(today.slice(0,7))}>Τρέχων μήνας</button>
    {/if}
  </header>
  <nav aria-label="Μήνας οικογενειακού προγράμματος">
    <button type="button" aria-label="Προηγούμενος μήνας"
      disabled={locked||month==='0001-01'} onclick={()=>changeMonth(shiftCalendarMonth(month,-1))}>
      <MobileIcon name="back" size={18}/></button>
    <strong aria-live="polite">{formatCalendarDate(month+'-01',{month:'long',year:'numeric'})}</strong>
    <button type="button" aria-label="Επόμενος μήνας"
      disabled={locked||month==='9999-12'} onclick={()=>changeMonth(shiftCalendarMonth(month,1))}>
      <MobileIcon name="arrow" size={18}/></button>
  </nav>

  {#if status==='idle'||status==='loading'}
    <p role="status" data-testid="delegated-calendar-loading">Φόρτωση προγράμματος…</p>
  {:else if status==='error'}
    <div role="alert" id={feedbackId} tabindex="-1" data-testid="delegated-calendar-error">
      <p>{error??'Το πρόγραμμα δεν είναι διαθέσιμο.'}</p>
      <button type="button" disabled={busy} onclick={()=>void onLoad(month)}>Δοκιμή ξανά</button>
    </div>
  {:else if calendar}
    <p class="zone">Ώρες συλλόγου · {calendar.time_zone==='Asia/Nicosia'?'Κύπρος':calendar.time_zone}</p>
    {#if respondError}
      <p id={feedbackId} tabindex="-1" role="alert" data-testid="delegated-rsvp-error">{respondError}</p>
    {:else if respondSuccess}
      <p id={feedbackId} tabindex="-1" role="status" data-testid="delegated-rsvp-success">{respondSuccess}</p>
    {/if}
    {#if items.length}
      <div class="filters">
        <select aria-label="Είδος δραστηριότητας" bind:value={kind} disabled={locked}>
          <option value="">Όλο το πρόγραμμα</option>
          {#each kinds as value}
            <option value={value}>{CALENDAR_KIND_LABELS[value]}</option>
          {/each}
        </select>
        <button type="button" aria-pressed={pendingOnly} disabled={locked} onclick={()=>pendingOnly=!pendingOnly}>Χωρίς απάντηση</button>
      </div>
      <div class="counts" id={id+'-counts'} role="status" tabindex="-1">
        <p>{filtered?visible.length+' από '+items.length:items.length===1?'1 δραστηριότητα':items.length+' δραστηριότητες'}
          {calendar.next_offset!==null?' · Υπάρχουν κι άλλες':''}</p>
        {#if filtered}<button type="button" disabled={locked} onclick={reset}>Καθαρισμός</button>{/if}
      </div>
    {/if}
    {#if !items.length&&calendar.next_offset===null}
      <p data-testid="delegated-calendar-empty">Δεν υπάρχουν γεγονότα για αυτόν τον μήνα.</p>
    {:else if !visible.length}
      <p role="status">Δεν βρέθηκε δραστηριότητα στις καταχωρίσεις που φορτώθηκαν.</p>
    {:else}
      <div class="events">
        {#each visible as item,index (calendarItemKey(item))}
          {@const rowId=id+'-event-'+index}
          {@const locationView = calendarLocationView(item.location,item.location_url)}
          {@const selected=response(item)}
          {@const submitting=respondingKey===calendarItemKey(item)}
          <article id={rowId} tabindex="-1" aria-labelledby={rowId+'-title'}
            class:cancelled={item.is_cancelled} data-testid="delegated-calendar-event">
            <div class="heading">
              <div class="day" aria-hidden="true">
                <b>{item.date.slice(-2)}</b>
                {formatCalendarDate(item.date,{weekday:'short'})}
              </div>
              <div>
                <p class="type">{CALENDAR_KIND_LABELS[item.kind as CalendarKind]}{item.date===today?' · Σήμερα':''}</p>
                <h4 id={rowId+'-title'}>{item.title}</h4>
                <time datetime={item.date}>{formatCalendarDate(item.date,{day:'numeric',month:'long'})}</time>
                {#if item.end_date!==item.date} – <time datetime={item.end_date}>{formatCalendarDate(item.end_date,{day:'numeric',month:'long'})}</time>{/if}
                {#if item.start_time} · <strong>{item.start_time}</strong>{/if}
              </div>
            </div>
            {#if item.is_cancelled}<strong class="status">Ακυρώθηκε</strong>{/if}
            {#if locationView.venue}<div class="location"><p>{locationView.venue}</p></div>{/if}
            {#if !item.is_cancelled&&locationView.message&&(locationView.state!=='missing'||item.kind!=='event')}<p class="map-unavailable" data-testid="delegated-calendar-map-in-app-unavailable" data-location-state={locationView.state}>{locationView.message}</p>{/if}
            {#if item.member_summary}<p>{item.member_summary}</p>{/if}
            {#if item.preparation}<p>{item.preparation}</p>{/if}
            {#if onRespond&&!item.is_cancelled}
              <fieldset disabled={locked} data-testid="delegated-rsvp-controls">
                <legend>{submitting?'Αποθήκευση…':'Δήλωση συμμετοχής · '+responseLabel(selected)}</legend>
                <div class="choices">
                  {#each (['going','not_going','maybe'] as AvailabilityStatus[]) as choice}
                    <button type="button" aria-pressed={selected===choice}
                      data-testid={'delegated-rsvp-'+choice} onclick={()=>respond(item,choice)}>
                      {AVAILABILITY_LABELS[choice]}
                    </button>
                  {/each}
                </div>
              </fieldset>
            {:else}
              <p>Δήλωση συμμετοχής · {responseLabel(selected)}</p>
            {/if}
            {#if submitting}<p role="status">Αναμονή επιβεβαίωσης…</p>{/if}
          </article>
        {/each}
      </div>
    {/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if calendar.next_offset!==null}
      <button type="button" id={id+'-more'} disabled={locked}
        data-testid="delegated-calendar-load-more" onclick={more}>
        {loadingMore?'Φόρτωση…':error?'Δοκιμή ξανά':'Περισσότερα γεγονότα'}
      </button>
    {/if}
  {/if}
</section>

<style>
  .delegated-calendar{container-type:inline-size;display:grid;grid-template-columns:minmax(0,1fr);gap:10px;overflow-wrap:anywhere;min-width:0}
  h3,h4{font:700 var(--lf-workspace-section)/1.2 var(--lf-heading);margin:0}
  h4{font-size:20px;margin-block:3px}
  header,.filters,.location,.counts{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:8px}
  p{color:var(--lf-muted);font-size:15px;line-height:1.45;margin:0}
  .child-name{color:var(--lf-accent);margin-top:4px;font-weight:600}
  nav{display:grid;grid-template-columns:44px minmax(0,1fr) 44px;align-items:center;gap:6px;background:var(--lf-bg);text-align:center;font:700 19px/1.2 var(--lf-heading)}
  button,select{min-width:0;min-height:44px;box-sizing:border-box;border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:8px 10px;cursor:pointer;background:var(--lf-bg);font:700 16px/1.15 var(--lf-heading);color:var(--lf-text);scroll-margin-block:96px}
  nav button{display:grid;place-items:center;color:var(--lf-accent)}
  button:disabled,select:disabled{opacity:.6;cursor:default}
  .filters select{flex:2 1 160px;font:500 16px var(--lf-body)}
  .filters button{flex:1 1 116px}
  .counts{scroll-margin-block:96px}
  .counts p,.zone{font-size:14px}
  .counts button{border:0;background:none;color:var(--lf-accent);text-decoration:underline;text-underline-offset:4px}
  [aria-pressed=true]{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  .events{display:grid;gap:10px;grid-template-columns:repeat(auto-fit,minmax(min(100%,310px),1fr))}
  article{display:flex;flex-direction:column;gap:8px;padding:14px;min-width:0;background:var(--lf-bg);border:1px solid var(--lf-line);scroll-margin-block:96px}
  .heading{display:grid;grid-template-columns:50px minmax(0,1fr);gap:12px;align-items:start}
  time{font-size:14px;color:var(--lf-muted)}
  .day{text-align:center;background:var(--lf-surface);border-top:3px solid var(--lf-accent);padding:5px 2px;font:700 14px/1.2 var(--lf-heading)}
  .day b{display:block;font:800 28px/1.15 var(--lf-heading)}
  .type,.status{font:700 15px/1.15 var(--lf-heading);color:var(--lf-accent)}
  .cancelled .day{border-color:var(--lf-muted)}
  .map-unavailable{font-size:14px;color:var(--lf-muted)}
  fieldset{margin:auto 0 0;padding:0;min-width:0;border:0}
  legend{padding:10px 0 6px;color:var(--lf-muted);font-size:14px;max-width:100%}
  .choices{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:5px}
  .choices button{padding-inline:3px}
  [role=alert],p[tabindex="-1"][role=status]{background:var(--lf-accent-wash);border-inline-start:3px solid var(--lf-accent);padding:12px;color:var(--lf-text);scroll-margin-block:96px}
  [role=alert] button{margin-top:8px}
  :is(button,select,[tabindex]):focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  @container(max-width:290px){
    article{padding:10px}.heading{grid-template-columns:42px minmax(0,1fr);gap:8px}
    .choices button{font-size:15px}
  }
</style>
