<script lang="ts">
  import {flushSync,onMount,untrack} from 'svelte';
  import AdminTrainingSchoolPlayerCalendarHistory from './AdminTrainingSchoolPlayerCalendarHistory.svelte';
  import {mayLeaveProfile,profileEditState,type ProfileEditState} from './player360-edit-guard.ts';
  import type {SchoolCalendarMode} from './training-school-calendar.ts';
  import {readSchoolPlayerCalendar,schoolPlayerCalendarUrl,schoolPlayerCalendarDecision,schoolPlayerCalendarReceipt,
    canSaveSchoolPlayerCalendar,schoolPlayerCalendarState,type SchoolPlayerCalendar} from './training-school-player-calendar.ts';
  let {playerId,playerName,actorId,canEdit,onEditState=()=>{},onExpired,onRevoked}:{
    playerId:string;playerName:string;actorId:string;canEdit:boolean;onEditState?:(state:ProfileEditState)=>void;
    onExpired:()=>void;onRevoked:()=>void;
  }=$props();
  let expanded=$state(false),calendar=$state.raw<SchoolPlayerCalendar|null>(null),mode=$state<SchoolCalendarMode>('normal');
  let date=$state(''),reason=$state(''),confirmed=$state(false),busy=$state(false),saving=$state(false),error=$state(''),notice=$state('');
  let epoch=$state(0);
  let alive=false,active:AbortController|null=null,loadedContext='';
  const record=$derived(calendar?.rule);
  const ready=$derived(canEdit&&!busy&&!!record&&canSaveSchoolPlayerCalendar(record,mode,date,reason.trim(),confirmed));
  const dirty=$derived(!!record&&(mode!==record.mode||(mode==='not_before'&&date!==record.not_before_local)||reason.length>0||confirmed));
  const editState=$derived(profileEditState(canEdit&&expanded,dirty,saving));
  const restrictionState=$derived(calendar?schoolPlayerCalendarState(calendar):null);
  const format=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  function clear(){
    epoch++;active?.abort();active=null;calendar=null;mode='normal';date='';reason='';confirmed=false;busy=false;saving=false;error='';notice='';
  }
  function close(){expanded=false;clear();}
  function mayDiscard(){return mayLeaveProfile(editState,()=>window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές του ατομικού κανόνα;'));}
  function current(id:number,actor:string,player:string,signal:AbortSignal){
    return alive&&expanded&&canEdit&&actorId===actor&&playerId===player&&id===epoch&&!signal.aborted&&
      !document.hidden&&document.visibilityState==='visible';
  }
  function denied(status:number){
    if(status!==401&&status!==403)return false;
    close();if(status===401)onExpired();else onRevoked();return true;
  }
  async function run(save=false){
    if(!alive||!expanded||!canEdit||!actorId||busy||document.hidden||document.visibilityState!=='visible')return;
    const actor=actorId,player=playerId,prior=record,url=schoolPlayerCalendarUrl(player);
    const payload=save&&ready&&prior?schoolPlayerCalendarDecision(prior,mode,date,reason.trim(),confirmed,crypto.randomUUID()):null;
    if(!url||(save&&!payload))return;
    clear();busy=true;saving=save;
    const request=new AbortController(),id=epoch;active=request;
    const valid=()=>current(id,actor,player,request.signal);
    try{
      const response=await fetch(url,{method:save?'POST':'GET',credentials:'same-origin',cache:'no-store',signal:request.signal,
        headers:save?{'Content-Type':'application/json','X-Lefteria-Admin':'1'}:{Accept:'application/json'},
        ...(payload?{body:JSON.stringify(payload)}:{})});
      if(!valid()||denied(response.status))return;
      if(response.status===409){error='Ο ατομικός κανόνας άλλαξε. Επανελέγξτε την αποθηκευμένη κατάσταση πριν από νέα απόφαση.';return;}
      if(response.status===422){error='Η ημερομηνία ή η αιτιολογία δεν έγινε δεκτή. Επανελέγξτε και επιλέξτε μελλοντική, έγκυρη ώρα Κύπρου.';return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();if(!valid())return;
      const next=readSchoolPlayerCalendar(raw,player,canEdit);
      if(!next||(payload&&!schoolPlayerCalendarReceipt(next,payload)))throw Error();
      calendar=next;mode=next.rule.mode;date=next.rule.not_before_local??'';
      if(save)notice='Ο ατομικός κανόνας αποθηκεύτηκε για τις επόμενες νέες ψηφιακές ενότητες.';
    }catch{if(valid())error='Ο ατομικός κανόνας δεν επιβεβαιώθηκε. Επανελέγξτε την αποθηκευμένη κατάσταση πριν από νέα αλλαγή.';}
    finally{if(alive&&id===epoch){active=null;busy=false;saving=false;}}
  }
  function toggle(){
    if(expanded){if(mayDiscard())close();}
    else if(canEdit){expanded=true;void run();}
  }
  function refresh(){if(mayDiscard())void run();}
  $effect(()=>{const state=editState;untrack(()=>onEditState(state));});
  $effect(()=>{
    const key=JSON.stringify([playerId,actorId,canEdit]);
    untrack(()=>{if(alive&&key!==loadedContext){loadedContext=key;close();}});
  });
  function hide(){flushSync(()=>close());}
  function visibility(){if(document.hidden||document.visibilityState!=='visible')hide();}
  onMount(()=>{
    alive=true;loadedContext=JSON.stringify([playerId,actorId,canEdit]);
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);
    return()=>{alive=false;clear();onEditState('clean');document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',hide);};
  });
</script>

{#if canEdit}
  <section class="player-calendar" data-testid="school-player-calendar" aria-labelledby="school-player-calendar-title" aria-busy={busy}>
    <header><div><h3 id="school-player-calendar-title">Νέες ψηφιακές ενότητες παίκτη</h3>
      <p class="admin-muted">Πρόσθετος ατομικός περιορισμός για τις νέες ενότητες του Training Hub.</p></div>
      <button class="admin-secondary" type="button" disabled={saving} aria-expanded={expanded} onclick={toggle}>{expanded?'Απόκρυψη ατομικού κανόνα':'Ρύθμιση νέων ενοτήτων'}</button>
    </header>
    {#if expanded}
      <button class="admin-secondary" type="button" disabled={busy} onclick={refresh}>Επανέλεγχος ατομικού κανόνα</button>
      {#if busy}<p role="status" data-testid="school-player-calendar-loading">{saving?'Αποθήκευση και επαλήθευση ατομικού κανόνα…':'Επαλήθευση αποθηκευμένου ατομικού κανόνα…'}</p>{/if}
      {#if error}<p role="alert">{error}</p>{/if}
      {#if notice}<p role="status" data-testid="school-player-calendar-notice">{notice}</p>{/if}
      {#if calendar&&record}
        <section class="saved" data-testid="school-player-calendar-saved" data-player-id={record.player_id} data-revision={record.revision} aria-label="Αποθηκευμένος ατομικός κανόνας">
          <h4>{playerName}</h4>
          <p>Έκδοση #{record.revision} · <strong>{restrictionState==='paused'?'Παύση νέων ψηφιακών ενοτήτων':restrictionState==='delayed'?
            'Νέες ψηφιακές ενότητες όχι πριν από '+format.format(new Date(record.not_before!)):'Χωρίς πρόσθετο ατομικό περιορισμό'}</strong></p>
          {#if record.revision===0}<p class="admin-muted">Δεν έχει καταγραφεί ατομική απόφαση.</p>{/if}
          {#if record.mode==='not_before'&&restrictionState==='unrestricted'}<p class="admin-muted">Η αποθηκευμένη ημερομηνία {format.format(new Date(record.not_before!))} έχει περάσει. Η απόφαση παραμένει καταγεγραμμένη.</p>{/if}
          {#if record.changed_at}<p class="admin-muted">Τελευταία αλλαγή: <time datetime={record.changed_at}>{format.format(new Date(record.changed_at))}</time></p>{/if}
          {#if record.reason}<p class="reason" data-testid="school-player-calendar-reason"><strong>Αιτιολογία τελευταίας αλλαγής:</strong> {record.reason}</p>{/if}
          <p class="admin-muted note">Έλεγχος στις <time datetime={calendar.evaluated_at}>{format.format(new Date(calendar.evaluated_at))}</time> · Ώρα Κύπρου.</p>
        </section>
        <fieldset disabled={busy}>
          <legend>Νέα απόφαση για {playerName}</legend>
          <div class="fields">
            <label>Πρόσθετος περιορισμός<select aria-label="Ατομικός κανόνας νέων ενοτήτων" bind:value={mode} onchange={()=>confirmed=false}>
              <option value="normal">Χωρίς πρόσθετο ατομικό περιορισμό</option>
              <option value="paused">Παύση νέων ψηφιακών ενοτήτων</option>
              <option value="not_before">Νέες ενότητες από συγκεκριμένη ημερομηνία</option>
            </select></label>
            {#if mode==='not_before'}<label>Ημερομηνία και ώρα Κύπρου<input type="datetime-local" aria-label="Ημερομηνία ατομικού κανόνα" bind:value={date} oninput={()=>confirmed=false}/></label>{/if}
          </div>
          {#if mode==='not_before'}<p class="admin-muted note">Μελλοντική ημερομηνία έως 730 ημέρες. Η ώρα Κύπρου και οι αλλαγές θερινής ώρας ελέγχονται πριν από την αποθήκευση.</p>{/if}
          <label>Αιτιολογία απόφασης<textarea aria-label="Αιτιολογία ατομικού κανόνα" rows="2" maxlength="250" bind:value={reason} oninput={()=>confirmed=false}></textarea></label>
          <p class="admin-muted note">8–250 χαρακτήρες, χωρίς προσωπικά στοιχεία. Η αιτιολογία είναι διαθέσιμη μόνο σε Super Admin.</p>
          <label class="attest"><input type="checkbox" bind:checked={confirmed}/>Επιβεβαιώνω την αλλαγή για τον παίκτη «{playerName}» και τις επόμενες νέες ψηφιακές ενότητες.</label>
          <button class="admin-primary" type="button" disabled={!ready} onclick={()=>void run(true)}>Αποθήκευση ατομικού κανόνα</button>
        </fieldset>
      {/if}
      <AdminTrainingSchoolPlayerCalendarHistory {actorId} {playerId} {playerName} canView={canEdit&&!busy} contextRevision={epoch}
        onExpired={()=>{close();onExpired();}} onRevoked={()=>{close();onRevoked();}}/>
      <p class="admin-muted note" data-testid="school-player-calendar-boundary">Οι περιορισμοί της σχολής, της ηλικιακής κατηγορίας, όλων των τρεχόντων κύριων ή πρόσθετων τμημάτων και του παίκτη ισχύουν μαζί. Η επιλογή «Χωρίς πρόσθετο ατομικό περιορισμό» αφαιρεί μόνο τον προσωπικό περιορισμό. Η παράδοση απαιτεί επίσης επιλεξιμότητα, εγκεκριμένο υλικό και την απαιτούμενη πρόοδο.</p>
      <p class="admin-muted note" data-testid="school-player-calendar-existing">Η απόφαση μπορεί να αποθηκευτεί πριν από την εγγραφή στη διαδρομή. Ο περιορισμός δεν αλλάζει την εγγραφή, τα ήδη παραδομένα μαθήματα, τις αξιολογήσεις, την εξάσκηση, τους αποθηκευμένους χρόνους, την πρόοδο ή τις υπενθυμίσεις.</p>
    {/if}
  </section>
{/if}
<style>
  .player-calendar{display:grid;gap:12px;padding:clamp(12px,2vw,20px);border:1px solid var(--admin-border,var(--admin-line));border-radius:8px;min-width:0;margin-block:14px}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}header>div{display:grid;gap:5px;min-width:0}
  h3,h4,p{margin:0}h3{font-size:1.1rem}h4{font-size:1rem}p{line-height:1.55;overflow-wrap:anywhere}.note{font-size:12px}
  .saved{display:grid;gap:8px;padding:12px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  .reason{padding:10px;border-inline-start:2px solid var(--admin-gold)}
  fieldset{display:grid;gap:12px;border:0;margin:0;padding:0;min-width:0}legend{font-weight:700;margin-bottom:8px;overflow-wrap:anywhere}
  .fields{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:12px;min-width:0}
  label{display:grid;gap:5px;min-width:0;font-size:14px}input,select,textarea{font:inherit;color:inherit;box-sizing:border-box;min-width:0;width:100%;min-height:44px;background:var(--admin-surface);border:1px solid var(--admin-border);border-radius:6px;padding:8px}
  textarea{resize:vertical}.attest{display:flex;gap:10px;align-items:flex-start;line-height:1.5}.attest input{width:20px;height:20px;min-height:20px;flex:none;accent-color:var(--admin-gold)}
  .admin-primary,.admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
</style>
