<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {researchTopics,researchStates,type ResearchTopic} from './zev-research.ts';
  import {scheduleBoard,scheduleCommand,matchesSchedule,researchIntervals,type ResearchScheduleBoard} from './zev-research-schedule.ts';

  let {auth,onRefresh}:{auth:AdminAuthController;onRefresh:()=>void}=$props();
  let board=$state.raw<ResearchScheduleBoard|null>(null);
  let topic=$state<ResearchTopic>('youth_training'),hours=$state(24),enabled=$state(false);
  let busy=$state(false),notice=$state(''),error=$state('');
  let active:AbortController|undefined;
  const dirty=$derived(!!board&&(topic!==board.schedule.topic||hours!==board.schedule.interval_hours||enabled!==board.schedule.enabled));
  const ready=$derived(!!board&&dirty&&!!scheduleCommand(board,enabled,topic,hours));
  const dates=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const fmt=(value:string)=>dates.format(new Date(value));
  const name=(value:string)=>researchTopics[value as ResearchTopic]??'Μη επιβεβαιωμένο θέμα';
  function populate(next:ResearchScheduleBoard){
    board=next;topic=next.schedule.topic as ResearchTopic;hours=next.schedule.interval_hours;enabled=next.schedule.enabled;
  }
  async function sync(action:'read'|'save'|'pause'='read'){
    if(busy||action!=='read'&&!board)return;
    const before=board;
    const input=action==='save'&&before?scheduleCommand(before,enabled,topic,hours):
      action==='pause'&&before?scheduleCommand(before,false,before.schedule.topic,before.schedule.interval_hours):null;
    if(action!=='read'&&!input)return;
    const c=new AbortController();active=c;busy=true;notice='';error='';
    const live=()=>active===c&&!c.signal.aborted;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
        signal:AbortSignal.any([c.signal,AbortSignal.timeout(15000)])};
      const r=input?await api.PUT('/api/admin/zev/research/schedule',{...options,headers:{'X-Lefteria-Admin':'1'},body:input}):
        await api.GET('/api/admin/zev/research/schedule',options);
      if(!live())return;
      if(r.response.status===401||r.response.status===403){
        board=null;enabled=false;error='Η πρόσβαση χρειάζεται επαλήθευση.';
        if(r.response.status===401)auth.invalidateSession();else void auth.bootstrap();
        return;
      }
      if(r.response.status===409){
        board=null;enabled=false;error='Η ρύθμιση άλλαξε ή ο worker δεν είναι ενεργοποιημένος. Ανανέωσε πριν επαναλάβεις.';return;
      }
      const next=r.response.ok?scheduleBoard(r.data):null;
      if(!next||input&&!matchesSchedule(next,input))throw Error();
      const changedSearch=before?.schedule.last_search?.id!==next.schedule.last_search?.id||
        before?.schedule.last_search?.state!==next.schedule.last_search?.state;
      populate(next);
      if(input)notice=next.schedule.enabled?'Ο προγραμματισμός επιβεβαιώθηκε.':'Η παύση επιβεβαιώθηκε.';
      if(changedSearch)onRefresh();
    }catch{
      if(live()){
        board=null;enabled=false;
        error='Η κατάσταση του προγραμματισμού δεν επιβεβαιώθηκε. Ανανέωσε πριν από άλλη ενέργεια.';
      }
    }finally{if(active===c){active=undefined;busy=false;}}
  }
  onMount(()=>{void sync();return()=>{active?.abort();active=undefined;};});
</script>

<section class="schedule" aria-labelledby="zev-research-schedule-title" aria-busy={busy} data-testid="zev-research-schedule">
  <header><div><h3 id="zev-research-schedule-title">Περιοδική αυτόνομη έρευνα</h3>
    <p>Μία δημόσια βιβλιογραφική αναζήτηση ανά επιλεγμένο διάστημα.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void sync()}>Ανανέωση</button></header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if board}
    <p><strong>{board.schedule.enabled?'Πρόγραμμα ενεργό':'Πρόγραμμα σε παύση'}</strong> · {board.worker_configured?'Ο worker έχει ρυθμιστεί στον host':'Ο worker δεν έχει ενεργοποιηθεί στον host'}</p>
    {#if board.schedule.next_due_at}<p>Επόμενη προγραμματισμένη αναζήτηση: {fmt(board.schedule.next_due_at)}</p>{/if}
    {#if board.schedule.running}<p role="status">Υπάρχει ενεργή κράτηση αναζήτησης. Δεν έχει επιβεβαιωθεί ακόμη αποτέλεσμα.</p>{/if}
    {#if board.schedule.last_search}
      {@const last=board.schedule.last_search}
      <div class="observation">
        <strong>Τελευταία προγραμματισμένη αναζήτηση</strong>
        <p>{name(last.topic)} · {researchStates[last.state as keyof typeof researchStates]} · {fmt(last.requested_at)}</p>
        {#if last.state==='completed'}<p>{last.articles.length} αποθηκευμένες βιβλιογραφικές εγγραφές. Δες το ιστορικό έρευνας του διαχειριστή που εξουσιοδότησε το πρόγραμμα.</p>{/if}
      </div>
    {/if}
    <form onsubmit={event=>{event.preventDefault();if(ready)void sync('save');}}>
      <div class="fields">
        <label>Θέμα<select bind:value={topic} disabled={busy}>
          {#each Object.entries(researchTopics) as [value,label]}<option {value}>{label}</option>{/each}
        </select></label>
        <label>Συχνότητα<select bind:value={hours} disabled={busy}>
          {#each researchIntervals as value}<option {value}>{value===168?'Κάθε εβδομάδα':'Κάθε '+value+' ώρες'}</option>{/each}
        </select></label>
      </div>
      <label class="enable"><input type="checkbox" bind:checked={enabled} disabled={busy||!board.worker_configured&&!enabled}/>
        Εξουσιοδοτώ τον ZEV να εκτελεί αυτή την περιοδική αναζήτηση.</label>
      <p>Η πρώτη εκτέλεση γίνεται μετά το επιλεγμένο διάστημα. Τα κοινά όρια έρευνας ισχύουν και για τον worker. Οι πηγές δεν εγκρίνονται ή εισάγονται αυτόματα ως γνώση.</p>
      <div class="actions">
        <button class="admin-primary" type="submit" disabled={busy||!ready}>Αποθήκευση ρύθμισης</button>
        {#if board.schedule.enabled}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>void sync('pause')}>Άμεση παύση</button>{/if}
      </div>
    </form>
  {:else}<p role="status">{busy?'Έλεγχος προγραμματισμού…':'Ο προγραμματισμός δεν έχει επαληθευτεί.'}</p>{/if}
</section>
<style>
  .schedule,form,.observation{display:grid;gap:10px;min-width:0}
  .schedule{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:12px}
  header,.actions{display:flex;align-items:flex-start;justify-content:space-between;gap:10px;flex-wrap:wrap}
  h3,p{margin:0}h3{font:650 1rem/1.35 var(--admin-type)}p{color:var(--admin-muted);font-size:.875rem;line-height:1.55}
  .fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}
  label{display:grid;gap:5px;font-size:.85rem;font-weight:600;min-width:0}select{width:100%;min-height:44px}
  .enable{display:flex;align-items:center;gap:8px;min-height:44px}.enable input{width:20px;height:20px;flex:none;accent-color:var(--admin-gold)}
  .actions{justify-content:flex-start}.notice{color:var(--admin-success-ink)}
  .observation{padding:10px;border:1px solid var(--admin-line);border-radius:var(--admin-radius)}
  @media(max-width:600px){.fields{grid-template-columns:minmax(0,1fr)}}
</style>
