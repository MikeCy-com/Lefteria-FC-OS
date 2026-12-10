<script lang="ts">
  import {browser} from '$app/env';
  import {onMount} from 'svelte';
  import {parsePlayerAttendanceHistory,summarizeRecordedAttendance,validAttendanceRange,type PlayerAttendanceHistory} from './player-attendance-history.ts';
  let {playerId,actorId,refreshToken=0,onExpired,onRevoked}:{
    playerId:string;actorId:string;refreshToken?:number;onExpired:()=>void;onRevoked:()=>void;
  }=$props();
  let start=$state(''),end=$state(''),appliedStart=$state(''),appliedEnd=$state('');
  let reload=$state(0),loading=$state(false),error=$state('');
  let report=$state<PlayerAttendanceHistory|null>(null);
  const totals=$derived(report?summarizeRecordedAttendance(report.rows):null);
  const validDraft=$derived(validAttendanceRange(start,end));
  const rsvpLabels={going:'Θα έρθει',not_going:'Δεν θα έρθει',maybe:'Ίσως',no_response:'Χωρίς απάντηση'};
  const sourceLabels={os_manager:'Καταχώριση προσωπικού',legacy_import:'Ιστορική καταχώριση',not_recorded:'Χωρίς επιβεβαιωμένη παρουσία'};
  const formatDay=(day:string)=>day.split('-').reverse().join('/');
  onMount(()=>{
    const parts=new Intl.DateTimeFormat('en-GB',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).formatToParts(new Date());
    const field=(key:string)=>parts.find(part=>part.type===key)?.value??'';
    const today=field('year')+'-'+field('month')+'-'+field('day');
    end=today;start=new Date(Date.parse(today+'T00:00:00Z')-365*86400000).toISOString().slice(0,10);
    appliedStart=start;appliedEnd=end;
  });
  function apply(){
    if(!validDraft)return;
    appliedStart=start;appliedEnd=end;reload++;
  }
  $effect(()=>{
    const id=playerId,actor=actorId,from=appliedStart,to=appliedEnd,token=refreshToken,attempt=reload;
    report=null;error='';loading=false;
    if(!browser||!id||!validAttendanceRange(from,to))return;
    const controller=new AbortController();
    const current=()=>!controller.signal.aborted&&playerId===id&&actorId===actor&&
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
      finally{if(current())loading=false;}
    })();
    return()=>controller.abort();
  });
</script>

<section class="recorded-history" data-testid="player360-recorded-attendance" aria-label="Ιστορικό παρουσιών παίκτη">
  <h4>Ιστορικό παρουσιών</h4>
  <p class="admin-muted">Καταγεγραμμένα στοιχεία από τις επαληθευμένες προπονήσεις, ανεξάρτητα από το σημερινό τμήμα.</p>
  <div class="history-filters">
    <label>Ιστορικό από <input type="date" bind:value={start}/></label>
    <label>Ιστορικό έως <input type="date" bind:value={end}/></label>
    <button type="button" class="admin-secondary" data-testid="player360-attendance-history-refresh" disabled={!validDraft||loading} onclick={apply}>Προβολή / ανανέωση</button>
  </div>
  {#if start&&end&&!validDraft}<p role="status">Επιλέξτε διάστημα έως 366 ημερολογιακών ημερών.</p>{/if}
  {#if loading}<p role="status">Φόρτωση ιστορικού…</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if report&&totals}
    <p class="admin-muted">{formatDay(report.from)} – {formatDay(report.to)}</p>
    <dl class="history-summary" data-testid="player360-recorded-attendance-summary">
      <div><dt>Παρουσίες</dt><dd data-testid="player360-history-present">{totals.present}</dd></div>
      <div><dt>Απουσίες</dt><dd data-testid="player360-history-absent">{totals.absent}</dd></div>
      <div><dt>Δηλώσεις χωρίς επιβεβαίωση</dt><dd data-testid="player360-history-unrecorded">{totals.unrecorded}</dd></div>
      <div><dt>Παρουσίες στις καταχωρίσεις</dt><dd>{totals.recordedPresencePercent===null?'—':totals.recordedPresencePercent+'%'}</dd></div>
    </dl>
    <p class="admin-muted">Το ποσοστό αφορά μόνο επιβεβαιωμένες παρουσίες και απουσίες. Οι δηλώσεις και οι άγνωστες προπονήσεις δεν υπολογίζονται. Δεν αποτελεί πλήρες ποσοστό συμμετοχής της περιόδου.</p>
    {#if report.rows.length===0}
      <p role="status">Δεν βρέθηκαν καταγεγραμμένα στοιχεία για αυτό το διάστημα.</p>
    {:else}
      <ul class="history-rows" data-testid="player360-recorded-attendance-rows">
        {#each report.rows as row (row.event_id)}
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
  .recorded-history{display:grid;gap:12px;min-width:0;margin-bottom:20px}
  .recorded-history h4,.recorded-history p{margin:0}
  .history-filters{display:flex;align-items:end;gap:10px;flex-wrap:wrap}
  .history-filters label{display:grid;gap:5px;font-size:12px;min-width:0}
  .history-filters input{min-height:44px;max-width:100%}
  .history-filters button{min-height:44px}
  .history-summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(128px,1fr));gap:8px;margin:0}
  .history-summary div,.history-rows li{border:1px solid var(--admin-accent-border);padding:10px;min-width:0}
  .history-summary dt,.history-rows small{font-size:12px;color:var(--admin-muted)}
  .history-summary dd{margin:5px 0 0;font-weight:800;font-size:22px}
  .history-rows{display:grid;gap:6px;list-style:none;padding:0;margin:0}
  .history-rows li{display:flex;justify-content:space-between;gap:12px;overflow-wrap:anywhere;flex-wrap:wrap}
  .history-rows li>div{display:grid;gap:4px;min-width:0}
</style>
