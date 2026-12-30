<script lang="ts">
  import AdminListControls from './AdminListControls.svelte';
  import AdminProgress from './AdminProgress.svelte';
  import {orderRecords,type ListOrder} from './records-table.ts';
  import ContextHint from '../ui/ContextHint.svelte';
  import {browser} from '$app/env';
  import {flushSync,onMount} from 'svelte';
  import {parsePlayerAttendanceHistory,summarizeRecordedAttendance,validAttendanceRange,type PlayerAttendanceHistory,type PlayerAttendanceHistoryRow} from './player-attendance-history.ts';
  let {playerId,actorId,refreshToken=0,onExpired,onRevoked}:{
    playerId:string;actorId:string;refreshToken?:number;onExpired:()=>void;onRevoked:()=>void;
  }=$props();
  let start=$state(''),end=$state(''),appliedStart=$state(''),appliedEnd=$state('');
  let reload=$state(0),loading=$state(false),error=$state('');
  let report=$state<PlayerAttendanceHistory|null>(null);
  let visible=$state(false),visibilityEpoch=$state(0);
  let query=$state(''),mark=$state('all'),month=$state(''),order=$state(-1);
  const orders:ListOrder<PlayerAttendanceHistoryRow>[]=[
    {label:'Νεότερες πρώτα',by:r=>r.day,descending:true},
    {label:'Παλαιότερες πρώτα',by:r=>r.day},
    {label:'Τίτλος',by:r=>r.title}
  ];
  const months=$derived([...new Set(report?.rows.map(r=>r.day.slice(0,7)))].sort().reverse());
  function resetRows(){mark='all';month='';}
  let alive=false,pageAway=false,request:AbortController|null=null;
  function clear(){
    request?.abort();request=null;report=null;error='';loading=false;
    query='';order=-1;resetRows();
  }
  function syncVisibility(){
    const next=alive&&!pageAway&&!document.hidden;
    if(next===visible)return;
    flushSync(()=>{
      visibilityEpoch++;visible=next;
      if(!next)clear();
    });
  }
  const totals=$derived(report?summarizeRecordedAttendance(report.rows):null);
  const validDraft=$derived(validAttendanceRange(start,end));
  const rsvpLabels={going:'Θα έρθει',not_going:'Δεν θα έρθει',maybe:'Ίσως',no_response:'Χωρίς απάντηση'};
  const sourceLabels={os_manager:'Καταχώριση προσωπικού',legacy_import:'Ιστορική καταχώριση',not_recorded:'Χωρίς επιβεβαιωμένη παρουσία'};
  const formatDay=(day:string)=>day.split('-').reverse().join('/');
  const filtered=$derived(orderRecords((report?.rows??[]).filter(row=>
    (!month||row.day.startsWith(month))&&(mark==='all'||(row.attendance??'unrecorded')===mark)),
    orders[order],query,row=>[row.title,row.day,formatDay(row.day),sourceLabels[row.attendance_source]].join(' ')));
  const selectedTotals=$derived(summarizeRecordedAttendance(filtered));
  onMount(()=>{
    const parts=new Intl.DateTimeFormat('en-GB',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).formatToParts(new Date());
    const field=(key:string)=>parts.find(part=>part.type===key)?.value??'';
    const today=field('year')+'-'+field('month')+'-'+field('day');
    end=today;start=new Date(Date.parse(today+'T00:00:00Z')-365*86400000).toISOString().slice(0,10);
    appliedStart=start;appliedEnd=end;
    alive=true;visible=!document.hidden;
    const hide=()=>{pageAway=true;syncVisibility();};
    const show=()=>{pageAway=false;syncVisibility();};
    document.addEventListener('visibilitychange',syncVisibility);
    window.addEventListener('pagehide',hide);window.addEventListener('pageshow',show);
    return()=>{
      alive=false;request?.abort();request=null;
      document.removeEventListener('visibilitychange',syncVisibility);
      window.removeEventListener('pagehide',hide);window.removeEventListener('pageshow',show);
    };
  });
  function apply(){
    if(!visible||!validDraft)return;
    appliedStart=start;appliedEnd=end;reload++;
  }
  $effect(()=>{
    const id=playerId,actor=actorId,from=appliedStart,to=appliedEnd,token=refreshToken,attempt=reload;
    const shown=visible,epoch=visibilityEpoch;
    clear();
    if(!browser||!shown||!id||!actor||!validAttendanceRange(from,to))return;
    const controller=new AbortController();request=controller;
    const current=()=>alive&&visible&&!pageAway&&!document.hidden&&visibilityEpoch===epoch&&
      !controller.signal.aborted&&playerId===id&&actorId===actor&&
      appliedStart===from&&appliedEnd===to&&refreshToken===token&&reload===attempt;
    loading=true;
    void(async()=>{
      try{
        const query=new URLSearchParams({organization_id:'lefteria_fc_academy',start:from,end:to});
        const response=await fetch('/api/admin/academy/training/players/'+encodeURIComponent(id)+'/history?'+query,
          {credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'},signal:controller.signal});
        if(!current())return;
        if(response.status===401){onExpired();return;}
        if(response.status===403){onRevoked();return;}
        if(response.status===413)throw Error('Επιλέξτε μικρότερο διάστημα.');
        if(!response.ok)throw Error('Το ιστορικό παρουσιών δεν είναι διαθέσιμο.');
        const raw:unknown=await response.json();
        if(!current())return;
        const verified=parsePlayerAttendanceHistory(raw,id,from,to);
        if(!verified)throw Error('Μη επαληθευμένα στοιχεία ιστορικού.');
        report=verified;
      }catch(e){if(current())error=e instanceof Error?e.message:'Σφάλμα ιστορικού.';}
      finally{if(current()){loading=false;request=null;}}
    })();
    return()=>controller.abort();
  });
</script>

<section class="recorded-history" data-testid="player360-recorded-attendance" aria-label="Ιστορικό παρουσιών παίκτη">
  <h4>Ιστορικό παρουσιών</h4>
  <p class="admin-muted">Επαληθευμένες προπονήσεις από όλα τα τμήματα του παίκτη.</p>
  <div class="history-filters">
    <label>Ιστορικό από <input type="date" bind:value={start}/></label>
    <label>Ιστορικό έως <input type="date" bind:value={end}/></label>
    <button type="button" class="admin-secondary" data-testid="player360-attendance-history-refresh" disabled={!visible||!validDraft||loading} onclick={apply}>Προβολή / ανανέωση</button>
  </div>
  {#if start&&end&&!validDraft}<p role="status">Επιλέξτε διάστημα έως 366 ημερολογιακών ημερών.</p>{/if}
  {#if loading}<p role="status">Φόρτωση ιστορικού…</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if report&&totals}
    <p class="admin-muted">Σύνολα περιόδου · {formatDay(report.from)} – {formatDay(report.to)}</p>
    {#if start!==report.from||end!==report.to}
      <p role="status">Οι νέες ημερομηνίες δεν έχουν εφαρμοστεί.</p>
    {/if}
    <dl class="history-summary admin-stat-grid" data-testid="player360-recorded-attendance-summary">
      <div class="admin-stat-tile"><dt class="admin-stat-label">Παρουσίες</dt><dd data-testid="player360-history-present">{totals.present}</dd></div>
      <div class="admin-stat-tile"><dt class="admin-stat-label">Απουσίες</dt><dd data-testid="player360-history-absent">{totals.absent}</dd></div>
      <div class="admin-stat-tile"><dt class="admin-stat-label">Δηλώσεις χωρίς επιβεβαίωση</dt><dd data-testid="player360-history-unrecorded">{totals.unrecorded}</dd></div>
      <div class="admin-stat-tile"><dt class="admin-stat-label">Παρουσίες στις καταχωρίσεις <ContextHint label="Πώς υπολογίζεται το ποσοστό παρουσιών;" text="Το ποσοστό αφορά μόνο επιβεβαιωμένες παρουσίες και απουσίες. Οι δηλώσεις και οι άγνωστες προπονήσεις δεν υπολογίζονται. Δεν αποτελεί πλήρες ποσοστό συμμετοχής της περιόδου."/></dt><dd>{totals.recordedPresencePercent===null?'—':totals.recordedPresencePercent+'%'}</dd></div>
    </dl>
    {#if report.rows.length===0}
      <p role="status">Δεν βρέθηκαν καταγεγραμμένα στοιχεία για αυτό το διάστημα.</p>
    {:else}
      <AdminListControls label="Φίλτρα ιστορικού" searchLabel="Τίτλος, ημερομηνία ή πηγή"
        bind:query bind:order {orders} filtered={!!month||mark!=='all'} reset={resetRows}>
        <label>Μήνας<select bind:value={month}>
          <option value="">Όλη η περίοδος</option>
          {#each months as value}<option {value}>{value.split('-').reverse().join('/')}</option>{/each}
        </select></label>
        <label>Καταχώριση<select bind:value={mark}>
          <option value="all">Όλες</option><option value="present">Παρουσία</option>
          <option value="absent">Απουσία</option><option value="unrecorded">Χωρίς καταχώριση</option>
        </select></label>
      </AdminListControls>
      <p role="status" data-testid="attendance-results">{filtered.length} από {report.rows.length} προπονήσεις · {selectedTotals.unrecorded} χωρίς καταχώριση</p>
      {#if selectedTotals.recorded}
        <AdminProgress label="Παρουσίες στις εμφανιζόμενες καταχωρίσεις" value={selectedTotals.present} total={selectedTotals.recorded}/>
      {:else if filtered.length}
        <p>Δεν υπάρχουν επιβεβαιωμένες παρουσίες ή απουσίες σε αυτή την προβολή.</p>
      {:else}
        <p>Δεν βρέθηκαν προπονήσεις με αυτά τα φίλτρα.</p>
      {/if}
      <ul class="history-rows" data-testid="player360-recorded-attendance-rows">
        {#each filtered as row (row.event_id)}
          <li>
            <div><strong>{row.title}</strong><small>{formatDay(row.day)}</small></div>
            <div><strong>{row.attendance==='present'?'Παρόν':row.attendance==='absent'?'Απών':'Χωρίς καταχώριση'}</strong>
              <small>{sourceLabels[row.attendance_source]}</small><small>Δήλωση: {row.rsvp?rsvpLabels[row.rsvp]:'Χωρίς δήλωση'}</small></div>
          </li>
        {/each}
      </ul>
    {/if}
  {/if}
</section>
<style>
  .recorded-history{display:grid;grid-template-columns:minmax(0,1fr);gap:12px;min-width:0;margin-bottom:20px}
  .recorded-history h4,.recorded-history p{margin:0}
  .history-filters{display:flex;align-items:end;gap:10px;flex-wrap:wrap}
  .history-filters label{display:grid;gap:5px;font-size:12px;min-width:0}
  .history-filters input{min-height:44px;max-width:100%}
  .history-filters button{min-height:44px}
  @media(max-width:600px){
    .history-filters{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,9rem),1fr));gap:8px}
    .history-filters input{width:100%;min-width:0}
    .history-filters button{grid-column:1/-1}
  }
  .history-summary{margin:0}
  .history-rows li{border:1px solid var(--admin-accent-border);padding:10px;min-width:0}
  .history-rows small{font-size:12px;color:var(--admin-muted)}
  .history-summary dd{order:-1;margin:0 0 6px;font:700 1.55rem/1.05 var(--admin-display);color:var(--admin-gold);font-variant-numeric:tabular-nums}
  .history-rows{display:grid;gap:6px;list-style:none;padding:0;margin:0}
  .history-rows li{display:flex;justify-content:space-between;gap:12px;overflow-wrap:anywhere;flex-wrap:wrap}
  .history-rows li>div{display:grid;gap:4px;min-width:0}
</style>
