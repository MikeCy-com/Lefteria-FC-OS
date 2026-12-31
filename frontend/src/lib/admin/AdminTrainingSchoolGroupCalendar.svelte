<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import {flushSync,onMount,untrack} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import AdminTrainingSchoolGroupCalendarHistory from './AdminTrainingSchoolGroupCalendarHistory.svelte';
  import type {SchoolCalendarMode} from './training-school-calendar.ts';
  import {readSchoolCalendarGroups,readSchoolGroupCalendar,schoolGroupCalendarUrl,schoolGroupCalendarDecision,
    canSaveSchoolGroupCalendar,schoolGroupCalendarState,type SchoolCalendarGroup,type SchoolGroupCalendar} from './training-school-group-calendar.ts';
  let {actorId,canEdit,onExpired,onRevoked}:{actorId:string;canEdit:boolean;onExpired:()=>void;onRevoked:()=>void}=$props();
  let expanded=$state(false),groups=$state.raw<SchoolCalendarGroup[]|null>(null),selected=$state('');
  let calendar=$state.raw<SchoolGroupCalendar|null>(null),mode=$state<SchoolCalendarMode>('normal');
  let date=$state(''),reason=$state(''),confirmed=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let epoch=$state(0);
  let alive=false,active:AbortController|null=null,loadedContext='';
  const api=createApiClient({baseUrl:''}),endpoint='/api/admin/hub/school-group-calendar';
  const group=$derived(groups?.find(item=>item.id===selected));
  const record=$derived(calendar?.rule);
  const ready=$derived(canEdit&&!!record&&canSaveSchoolGroupCalendar(record,mode,date,reason.trim(),confirmed));
  const restrictionState=$derived(calendar?schoolGroupCalendarState(calendar):null);
  const format=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  function clearRule(){
    epoch++;active?.abort();active=null;calendar=null;mode='normal';date='';reason='';confirmed=false;busy=false;error='';notice='';
  }
  function clearAll(){clearRule();groups=null;selected='';}
  function close(){expanded=false;clearAll();}
  function current(id:number,actor:string,selection:string,signal:AbortSignal){
    return alive&&expanded&&canEdit&&actorId===actor&&id===epoch&&selected===selection&&!signal.aborted&&document.visibilityState==='visible';
  }
  function denied(status:number){
    if(status!==401&&status!==403)return false;
    close();if(status===401)onExpired();else onRevoked();return true;
  }
  async function loadGroups(){
    if(!alive||!expanded||!canEdit||document.visibilityState!=='visible')return;
    const actor=actorId;clearAll();busy=true;
    const request=new AbortController(),id=epoch;active=request;
    const valid=()=>current(id,actor,'',request.signal);
    try{
      const result=await api.GET('/api/admin/football/audiences',{credentials:'same-origin',signal:request.signal,
        params:{query:{organization_id:'lefteria_fc_academy'}}});
      if(!valid()||denied(result.response.status))return;
      if(!result.response.ok)throw Error();
      const next=readSchoolCalendarGroups(result.data);if(!next)throw Error();groups=next;
    }catch{if(valid())error='Τα τμήματα δεν επιβεβαιώθηκαν. Επανελέγξτε τον κατάλογο για να συνεχίσετε.';}
    finally{if(alive&&id===epoch){active=null;busy=false;}}
  }
  async function run(save=false){
    if(!alive||!expanded||!canEdit||!group||document.visibilityState!=='visible'||(save&&busy))return;
    const actor=actorId,selection=selected,prior=record;
    const payload=save&&ready&&prior?schoolGroupCalendarDecision(prior,mode,date,reason.trim(),confirmed,crypto.randomUUID()):null;
    if(save&&!payload)return;
    const url=save?endpoint:schoolGroupCalendarUrl(selection);if(!url)return;
    clearRule();busy=true;
    const request=new AbortController(),id=epoch;active=request;
    const valid=()=>current(id,actor,selection,request.signal);
    try{
      const response=await fetch(url,{method:save?'POST':'GET',credentials:'same-origin',cache:'no-store',signal:request.signal,
        headers:save?{'Content-Type':'application/json','X-Lefteria-Admin':'1'}:{Accept:'application/json'},
        ...(payload?{body:JSON.stringify(payload)}:{})});
      if(!valid()||denied(response.status))return;
      if(response.status===409){error='Ο κανόνας του τμήματος άλλαξε. Επανελέγξτε τον πριν αποθηκεύσετε νέα απόφαση.';return;}
      if(response.status===422){error='Η ημερομηνία ή η αιτιολογία δεν έγινε δεκτή. Επανελέγξτε και επιλέξτε μελλοντική, έγκυρη ώρα Κύπρου.';return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();if(!valid())return;
      const next=readSchoolGroupCalendar(raw,selection,canEdit);if(!next)throw Error();
      if(payload&&(next.rule.revision!==payload.expected_revision+1||next.rule.mode!==payload.mode||
        next.rule.not_before_local!==payload.not_before_local||next.rule.reason!==payload.reason))throw Error();
      calendar=next;mode=next.rule.mode;date=next.rule.not_before_local??'';
      if(save)notice='Ο κανόνας αποθηκεύτηκε για τις επόμενες νέες αναθέσεις ψηφιακών μαθημάτων σε αυτό το τμήμα.';
    }catch{if(valid())error='Ο κανόνας δεν επιβεβαιώθηκε. Επανελέγξτε την αποθηκευμένη κατάσταση πριν από νέα αλλαγή.';}
    finally{if(alive&&id===epoch){active=null;busy=false;}}
  }
  function toggle(){if(expanded)close();else if(canEdit){expanded=true;void loadGroups();}}
  function choose(value:string){
    clearRule();selected=groups?.some(item=>item.id===value)?value:'';if(selected)void run();
  }
  $effect(()=>{
    const key=actorId+':'+canEdit;
    untrack(()=>{if(alive&&key!==loadedContext){loadedContext=key;close();}});
  });
  function hide(){flushSync(()=>close());}
  function visibility(){if(document.visibilityState!=='visible')hide();}
  onMount(()=>{
    alive=true;loadedContext=actorId+':'+canEdit;
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);
    return()=>{alive=false;clearAll();document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',hide);};
  });
</script>

{#if canEdit}
  <section class="group-calendar" data-testid="school-group-calendar" aria-labelledby="school-group-calendar-title">
    <header><div><h3 id="school-group-calendar-title">Ψηφιακά μαθήματα ανά τμήμα</h3>
      <p class="admin-muted">Πρόσθετος περιορισμός για τις νέες ενότητες του Training Hub σε ένα τμήμα της Ακαδημίας.</p></div>
      <button class="admin-secondary" type="button" aria-expanded={expanded} onclick={toggle}>{expanded?'Απόκρυψη τμημάτων':'Ρύθμιση τμήματος'}</button>
    </header>
    {#if expanded}
      <div class="selection">
        {#if groups?.length}
          <ChoiceSearch title="Τμήμα Ακαδημίας">
            <label>Τμήμα Ακαδημίας<select aria-label="Τμήμα ψηφιακών μαθημάτων" value={selected} onchange={event=>choose(event.currentTarget.value)}>
              <option value="">Επιλέξτε τμήμα</option>
              {#each groups as item (item.id)}<option value={item.id}>{item.name}</option>{/each}
            </select></label>
          </ChoiceSearch>
        {/if}
        <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void loadGroups()}>Επανέλεγχος τμημάτων</button>
        {#if selected}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run()}>Επανέλεγχος κανόνα τμήματος</button>{/if}
      </div>
      {#if busy}<p role="status" data-testid="school-group-calendar-loading">Επαλήθευση τμήματος και αποθηκευμένου κανόνα…</p>{/if}
      {#if error}<p role="alert">{error}</p>{/if}
      {#if notice}<p role="status">{notice}</p>{/if}
      {#if groups?.length===0}<p data-testid="school-group-calendar-empty">Δεν υπάρχουν διαθέσιμα τμήματα Ακαδημίας στον κατάλογο.</p>{/if}
      {#if groups?.length&&!selected}<p class="admin-muted">Επιλέξτε ένα τμήμα για να ελέγξετε τον αποθηκευμένο κανόνα του.</p>{/if}
      {#if calendar&&record&&group}
        <section class="saved" data-testid="school-group-calendar-saved" data-group-id={record.group_id} data-revision={record.revision} aria-label="Αποθηκευμένος κανόνας τμήματος">
          <h4>{group.name}</h4>
          <p>Έκδοση #{record.revision} · <strong>{restrictionState==='paused'?'Παύση νέων ψηφιακών μαθημάτων':restrictionState==='delayed'?
            'Νέα ψηφιακά μαθήματα όχι πριν από '+format.format(new Date(record.not_before!)):'Χωρίς πρόσθετο περιορισμό τμήματος'}</strong></p>
          {#if record.mode==='not_before'&&restrictionState==='unrestricted'}<p class="admin-muted">Η αποθηκευμένη ημερομηνία {format.format(new Date(record.not_before!))} έχει περάσει. Ο κανόνας παραμένει καταγεγραμμένος.</p>{/if}
          {#if record.changed_at}<p class="admin-muted">Τελευταία αλλαγή: <time datetime={record.changed_at}>{format.format(new Date(record.changed_at))}</time></p>{/if}
          {#if record.reason}<p class="reason" data-testid="school-group-calendar-reason"><strong>Αιτιολογία τελευταίας αλλαγής:</strong> {record.reason}</p>{/if}
          <p class="admin-muted note">Έλεγχος στις {format.format(new Date(calendar.evaluated_at))} · Ώρα Κύπρου.</p>
        </section>
        <AdminTrainingSchoolGroupCalendarHistory {actorId} canView={canEdit} groupId={selected} groupName={group.name} contextRevision={epoch}
          onExpired={()=>{close();onExpired();}} onRevoked={()=>{close();onRevoked();}}/>
        <fieldset disabled={busy}>
          <legend>Νέα απόφαση για {group.name}</legend>
          <label>Πρόσθετος περιορισμός<select aria-label="Κανόνας ψηφιακών μαθημάτων τμήματος" bind:value={mode} onchange={()=>confirmed=false}>
            <option value="normal">Χωρίς πρόσθετο περιορισμό τμήματος</option>
            <option value="paused">Παύση νέων ψηφιακών μαθημάτων</option>
            <option value="not_before">Νέα ψηφιακά μαθήματα από συγκεκριμένη ημερομηνία</option>
          </select></label>
          {#if mode==='not_before'}<label>Ημερομηνία και ώρα Κύπρου<input type="datetime-local" aria-label="Ημερομηνία μαθημάτων τμήματος" bind:value={date} oninput={()=>confirmed=false}/></label>
            <p class="admin-muted note">Μελλοντική ημερομηνία έως 730 ημέρες. Το σύστημα ελέγχει την ώρα Κύπρου και τις αλλαγές θερινής ώρας πριν αποθηκεύσει.</p>{/if}
          <label>Αιτιολογία απόφασης<textarea aria-label="Αιτιολογία κανόνα τμήματος" rows="3" maxlength="250" bind:value={reason} oninput={()=>confirmed=false}></textarea></label>
          <p class="admin-muted note">8–250 χαρακτήρες, χωρίς προσωπικά στοιχεία. Η αιτιολογία είναι διαθέσιμη μόνο σε Super Admin.</p>
          <label class="attest"><input type="checkbox" bind:checked={confirmed}/>Επιβεβαιώνω την αλλαγή για το τμήμα «{group.name}» και τις επόμενες νέες ψηφιακές ενότητες.</label>
          <button class="admin-primary" type="button" disabled={!ready} onclick={()=>void run(true)}>Αποθήκευση κανόνα τμήματος</button>
        </fieldset>
      {/if}
      <p class="admin-muted note" data-testid="school-group-calendar-boundary">Οι περιορισμοί της σχολής, της ηλικιακής κατηγορίας και όλων των τρεχόντων κύριων ή πρόσθετων τμημάτων του παίκτη ισχύουν μαζί. Η επιλογή «Χωρίς πρόσθετο περιορισμό τμήματος» αφαιρεί μόνο τον περιορισμό αυτού του τμήματος. Η παράδοση απαιτεί επίσης επιλεξιμότητα, εγκεκριμένο υλικό και την απαιτούμενη πρόοδο.</p>
      <p class="admin-muted note">Η αλλαγή δεν τροποποιεί τα ήδη παραδομένα μαθήματα, τις αξιολογήσεις ή την πρόοδο. Οι ρυθμίσεις αφορούν ψηφιακές ενότητες του Training Hub και δεν αλλάζουν το πρόγραμμα προπονήσεων στο γήπεδο.</p>
    {/if}
  </section>
{/if}
<style>
  .group-calendar{display:grid;gap:12px;padding:clamp(12px,2vw,20px);border:1px solid var(--admin-border,var(--admin-line));border-radius:8px;min-width:0}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}header>div{display:grid;gap:5px}
  h3,h4,p{margin:0}h3{font-size:1.1rem}h4{font-size:1rem}p{line-height:1.55;overflow-wrap:anywhere}.note{font-size:12px}
  .selection{display:flex;align-items:flex-end;gap:12px;flex-wrap:wrap;min-width:0}.selection label{flex:1 1 260px}
  .saved{display:grid;gap:8px;padding:12px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  .reason{padding:10px;border-inline-start:2px solid var(--admin-gold)}
  fieldset{display:grid;gap:12px;border:0;margin:0;padding:0;min-width:0}legend{font-weight:700;margin-bottom:8px;overflow-wrap:anywhere}
  label{display:grid;gap:5px;min-width:0;font-size:14px}input,select,textarea{font:inherit;color:inherit;box-sizing:border-box;min-width:0;width:100%;min-height:44px;background:var(--admin-surface);border:1px solid var(--admin-border);border-radius:6px;padding:8px}
  textarea{resize:vertical}.attest{display:flex;gap:10px;align-items:flex-start;line-height:1.5}.attest input{width:20px;height:20px;min-height:20px;flex:none;accent-color:var(--admin-gold)}
  .admin-primary,.admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
</style>
