<script lang="ts">
  import {onMount} from 'svelte';
  import type {AdminAuthController} from './controller.ts';
  import {AccessChanged} from './assistant-knowledge.ts';
  import {departmentReady,readTeam,saveTeam,startTeamMeeting,teamRoles,teamRoleNames,teamTopics,validTeamConfig,
    type TeamBoard,type TeamConfig,type TeamMeeting,type TeamTopic} from './catreen-team.ts';
  let {auth}:{auth:AdminAuthController}=$props();
  let board=$state.raw<TeamBoard>(),draft=$state<TeamConfig>({revision:0,departments:[],members:[]});
  let phase=$state<'idle'|'loading'|'saving'|'meeting'>('idle'),message=$state(''),departmentName=$state('');
  let selected=$state(''),topic=$state<TeamTopic>('python_async'),language=$state<'el-GR'|'en-US'>('el-GR');
  let uncertain=$state('');
  let active:AbortController|undefined,generation:number|null=null,alive=false;
  const busy=$derived(phase!=='idle');
  const dirty=$derived(!!board&&JSON.stringify(draft)!==JSON.stringify(board.team));
  const valid=$derived(validTeamConfig(draft));
  const running=$derived(board?.meetings.some(row=>row.status==='reserved')??false);
  const ready=$derived(!!board&&departmentReady(board.team,selected)&&!dirty&&board.provider_enabled&&!running&&!uncertain);
  const clone=<T,>(value:T):T=>JSON.parse(JSON.stringify(value));
  const current=()=>alive&&auth.isSessionCurrent(generation)&&!document.hidden;
  const statusNames:Record<TeamMeeting['status'],string>={reserved:'Έχει ανατεθεί · αναμονή αποτελέσματος',draft:'Πρόταση προς ανθρώπινο έλεγχο',
    needs_revision:'Χρειάζεται επανεξέταση',failed:'Ο έλεγχος δεν ολοκληρώθηκε',unconfirmed:'Το αποτέλεσμα δεν επιβεβαιώθηκε'};
  const stageNames={completed:'Ολοκληρώθηκε',needs_revision:'Χρειάζεται διόρθωση',failed:'Απέτυχε',skipped:'Δεν εκτελέστηκε'};
  const clock=new Intl.DateTimeFormat('el-GR',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  function reset(){active?.abort();active=undefined;phase='idle';board=undefined;draft={revision:0,departments:[],members:[]};message='';uncertain='';}
  function fail(error:unknown,operation:'load'|'save'|'meeting'){
    if(error instanceof AccessChanged){reset();void auth.bootstrap();return;}
    message=operation==='load'?'Δεν φορτώθηκε η ομάδα. Δοκίμασε ανανέωση.':operation==='save'?
      'Η αποθήκευση δεν επιβεβαιώθηκε. Ανανέωσε πριν επεξεργαστείς ξανά την ομάδα.':
      'Η κατάσταση της συνάντησης δεν επιβεβαιώθηκε. Ανανέωσε το ιστορικό. Δεν θα σταλεί ξανά αυτόματα.';
  }
  async function load(){
    if(!current()||busy)return;
    const c=new AbortController();active=c;phase='loading';message='';
    try{
      const value=await readTeam(c.signal);if(!current()||c.signal.aborted)return;
      board=value;draft=clone(value.team);
      if(!value.team.departments.some(row=>row.id===selected))selected=value.team.departments[0]?.id??'';
      if(uncertain&&value.meetings.some(row=>row.id===uncertain))uncertain='';
      if(uncertain)message='Η προηγούμενη συνάντηση δεν εμφανίζεται ακόμη. Κράτησε το αναγνωριστικό και έλεγξε ξανά το ιστορικό.';
    }catch(error){if(!c.signal.aborted&&current())fail(error,'load');}
    finally{if(active===c){active=undefined;phase='idle';}}
  }
  function addDepartment(){
    if(busy||!departmentName.trim()||draft.departments.length>=8)return;
    draft.departments.push({id:crypto.randomUUID(),name:departmentName.trim()});departmentName='';
  }
  function addMember(departmentId:string){
    if(busy||draft.members.length>=24)return;
    const role=teamRoles.find(role=>!draft.members.some(row=>row.department_id===departmentId&&row.role===role&&row.enabled));
    draft.members.push({id:crypto.randomUUID(),department_id:departmentId,name:'',role:role??'researcher',appearance:'female',enabled:!!role});
  }
  function fillTeam(departmentId:string){
    if(busy||draft.members.some(row=>row.department_id===departmentId)||draft.members.length>20)return;
    const names=['Catreen','Alex','Maria','Chris'];
    teamRoles.forEach((role,index)=>draft.members.push({id:crypto.randomUUID(),department_id:departmentId,name:names[index],role,
      appearance:index%2===0?'female':'male',enabled:true}));
  }
  async function save(){
    if(!current()||busy||!valid||!dirty)return;
    const value=clone(draft),c=new AbortController();active=c;phase='saving';message='';
    try{
      const saved=await saveTeam(value,c.signal);if(!current()||c.signal.aborted)return;
      if(board)board={...board,team:saved};draft=clone(saved);message='Η ομάδα αποθηκεύτηκε.';
      if(!saved.departments.some(row=>row.id===selected))selected=saved.departments[0]?.id??'';
    }catch(error){if(!c.signal.aborted&&current())fail(error,'save');}
    finally{if(active===c){active=undefined;phase='idle';}}
  }
  async function meet(){
    if(!current()||busy||!ready||!board)return;
    const requestId=crypto.randomUUID(),c=new AbortController();active=c;phase='meeting';message='';uncertain=requestId;
    try{
      const meeting=await startTeamMeeting(board.team,selected,topic,language,requestId,c.signal);
      if(!current()||c.signal.aborted)return;
      board={...board,meetings:[meeting,...board.meetings.filter(row=>row.id!==meeting.id)].slice(0,32)};
      uncertain='';message=statusNames[meeting.status];
    }catch(error){if(!c.signal.aborted&&current())fail(error,'meeting');}
    finally{if(active===c){active=undefined;phase='idle';}}
  }
  onMount(()=>{
    alive=true;generation=auth.captureSessionGeneration();
    const unsubscribe=auth.subscribe(()=>{if(!auth.isSessionCurrent(generation))reset();});
    const hide=()=>{
      if(!document.hidden||!active)return;
      if(phase==='meeting')message='Η συνάντηση έχει σταλεί. Ανανέωσε το ιστορικό όταν επιστρέψεις.';
      active.abort();active=undefined;phase='idle';
    };
    document.addEventListener('visibilitychange',hide);void load();
    return()=>{alive=false;unsubscribe();document.removeEventListener('visibilitychange',hide);reset();};
  });
</script>

<section class="admin-panel team" aria-labelledby="catreen-team-title" aria-busy={busy} data-testid="catreen-team">
  <header><div><h2 id="catreen-team-title">Η ομάδα της Catreen</h2><p>Τμήματα, υπεύθυνοι και συναντήσεις με τεκμηριωμένο αποτέλεσμα.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void load()} data-testid="catreen-team-refresh">
      {dirty?'Απόρριψη αλλαγών & ανανέωση':'Ανανέωση'}</button></header>
  <p role="status" class="notice" data-testid="catreen-team-status">{phase==='loading'?'Φόρτωση ομάδας…':phase==='saving'?'Αποθήκευση ομάδας…':
    phase==='meeting'?'Η συνάντηση ανατέθηκε. Περιμένω τις πραγματικές αναφορές των ρόλων…':message}</p>
  {#if board}
    <p class="explanation">Κάθε ενεργό μέλος έχει συγκεκριμένο ρόλο. Η συνάντηση μελετά επίσημη τεκμηρίωση, συντάσσει πρόταση και την ελέγχει.
      Τα αποτελέσματα παραμένουν προσχέδια μέχρι τον ανθρώπινο έλεγχο.</p>
    <details class="roster" open={!board.team.departments.length}>
      <summary>Τμήματα & μέλη · {draft.departments.length}/8 · {draft.members.length}/24</summary>
      <form onsubmit={event=>{event.preventDefault();void save();}}>
        <fieldset disabled={busy}>
          <div class="add-department"><label>Όνομα νέου τμήματος<input maxlength="60" bind:value={departmentName} placeholder="π.χ. Τεχνολογία" data-testid="catreen-department-name"/></label>
            <button type="button" class="admin-secondary" disabled={!departmentName.trim()||draft.departments.length>=8} onclick={addDepartment}>Προσθήκη τμήματος</button></div>
          {#each draft.departments as department (department.id)}
            <section class="department" aria-label={'Τμήμα '+department.name}>
              <div class="department-heading"><label>Τμήμα<input bind:value={department.name} maxlength="60" required/></label>
                <button type="button" class="quiet" disabled={draft.members.some(row=>row.department_id===department.id)}
                  onclick={()=>{draft.departments=draft.departments.filter(row=>row.id!==department.id);}}>Αφαίρεση τμήματος</button></div>
              {#each draft.members.filter(row=>row.department_id===department.id) as member (member.id)}
                <div class="member" data-testid="catreen-team-member">
                  <label>Όνομα<input bind:value={member.name} maxlength="60" required/></label>
                  <label>Ρόλος<select bind:value={member.role}>{#each teamRoles as role}<option value={role}>{teamRoleNames[role]}</option>{/each}</select></label>
                  <label>Εμφάνιση<select bind:value={member.appearance}><option value="female">Γυναίκα</option><option value="male">Άνδρας</option></select></label>
                  <label class="enabled"><input type="checkbox" bind:checked={member.enabled}/> Ενεργό μέλος</label>
                  <button type="button" class="quiet" onclick={()=>{draft.members=draft.members.filter(row=>row.id!==member.id);}}>Αφαίρεση</button>
                </div>
              {/each}
              <div class="actions"><button type="button" class="admin-secondary" disabled={draft.members.length>=24} onclick={()=>addMember(department.id)}>Προσθήκη μέλους</button>
                {#if !draft.members.some(row=>row.department_id===department.id)}<button type="button" class="admin-secondary" disabled={draft.members.length>20}
                  onclick={()=>fillTeam(department.id)} data-testid="catreen-fill-team">Προτεινόμενη τετραμελής ομάδα</button>{/if}</div>
            </section>
          {/each}
          {#if !draft.departments.length}<p>Πρόσθεσε το πρώτο τμήμα και τα μέλη του.</p>{/if}
          <p class="hint">Ένα ενεργό μέλος ανά ρόλο σε κάθε τμήμα. Η επιλογή εμφάνισης αποθηκεύεται· η τρισδιάστατη παρουσία απαιτεί εγκεκριμένο μοντέλο.</p>
          {#if !valid}<p class="notice">Συμπλήρωσε όλα τα ονόματα και κράτησε ένα ενεργό μέλος ανά ρόλο.</p>{/if}
          <button type="submit" class="admin-primary" disabled={!valid||!dirty} data-testid="catreen-team-save">Αποθήκευση ομάδας</button>
        </fieldset>
      </form>
    </details>
    <section class="meeting-form" aria-labelledby="catreen-meeting-title">
      <h3 id="catreen-meeting-title">Συνάντηση τεκμηρίωσης</h3>
      <div class="selectors"><label>Τμήμα<select bind:value={selected} disabled={busy||!board.team.departments.length}>
        <option value="">Επίλεξε τμήμα</option>{#each board.team.departments as department}<option value={department.id}>{department.name}</option>{/each}</select></label>
        <label>Θέμα<select bind:value={topic} disabled={busy}>{#each Object.entries(teamTopics) as [key,title]}<option value={key}>{title}</option>{/each}</select></label>
        <label>Γλώσσα<select bind:value={language} disabled={busy}><option value="el-GR">Ελληνικά</option><option value="en-US">English</option></select></label></div>
      {#if !board.provider_enabled}<p>Η υπηρεσία συναντήσεων δεν είναι ενεργή σε αυτόν τον διακομιστή.</p>
      {:else if dirty}<p>Αποθήκευσε πρώτα τις αλλαγές της ομάδας.</p>
      {:else if selected&&!departmentReady(board.team,selected)}<p>Χρειάζονται διευθυντής, ερευνητής, προγραμματιστής και ελεγκτής στο τμήμα.</p>
      {:else if running}<p>Υπάρχει συνάντηση σε εξέλιξη. Ανανέωσε το ιστορικό για την κατάστασή της.</p>{/if}
      {#if uncertain}<p class="notice">Μη επιβεβαιωμένη αποστολή · <code>{uncertain}</code>. Χρησιμοποίησε την ανανέωση για να ελέγξεις το αποτέλεσμα.</p>{/if}
      <button class="admin-primary" type="button" disabled={busy||!ready} onclick={()=>void meet()} data-testid="catreen-meeting-start">Έναρξη συνάντησης</button>
    </section>
    <section class="meeting-history" aria-labelledby="catreen-meetings-title"><h3 id="catreen-meetings-title">Ιστορικό συναντήσεων</h3>
      {#if !board.meetings.length}<p>Δεν υπάρχουν ακόμη καταγεγραμμένες συναντήσεις.</p>{/if}
      {#each board.meetings as meeting (meeting.id)}
        <details class="meeting" data-testid="catreen-meeting-receipt">
          <summary><strong>{meeting.department_name} · {teamTopics[meeting.topic]}</strong><span>{statusNames[meeting.status]}</span>
            <small>{clock.format(new Date(meeting.requested_at))}</small></summary>
          <p class="hint">Ανάθεση {meeting.id} · έκδοση ομάδας {meeting.team_revision}</p>
          {#if meeting.result}
            <ol>{#each meeting.result.stages as stage,index}<li><strong>{meeting.participants[index].name} · {teamRoleNames[stage.role]}</strong>
              <span>{stageNames[stage.state]}</span><p>{stage.summary}</p></li>{/each}</ol>
            {#if meeting.result.draft}<h4>Προσχέδιο προς έλεγχο</h4><pre>{meeting.result.draft}</pre>{/if}
            {#if meeting.result.evidence}<p class="evidence">Τεκμήριο: {meeting.result.evidence}</p>{/if}
            {#if meeting.result.sources.length}<h4>Πηγές</h4><ul>{#each meeting.result.sources as source}<li>
              <a href={source.url} target="_blank" rel="noopener noreferrer">{source.title}</a><small> · {source.version} · {clock.format(new Date(source.retrieved_at))}</small></li>{/each}</ul>{/if}
            <p class="hint">{meeting.result.next_step==='review_proposal'?'Απαιτείται έλεγχος της πρότασης πριν από οποιαδήποτε υλοποίηση.':
              meeting.result.next_step==='collect_evidence'?'Χρειάζονται περισσότερα τεκμήρια πριν προχωρήσει η πρόταση.':'Έλεγξε το σφάλμα πριν αναθέσεις νέα συνάντηση.'}</p>
          {:else}<p>Δεν υπάρχει επιβεβαιωμένο αποτέλεσμα. Η ανανέωση διαβάζει μόνο το ιστορικό και δεν επαναλαμβάνει τη συνάντηση.</p>{/if}
        </details>
      {/each}
    </section>
  {/if}
</section>

<style>
  .team{display:grid;gap:14px;min-width:0}header,.actions,.department-heading,.add-department{display:flex;align-items:end;justify-content:space-between;gap:10px;flex-wrap:wrap}
  h2,h3,h4{margin:0;font:650 1.05rem/1.35 var(--admin-type)}h3{font-size:.98rem}h4{font-size:.875rem}
  p{margin:0;color:var(--admin-muted);font-size:.875rem;line-height:1.55}.notice{color:var(--admin-gold)}.notice:empty{display:none}
  .explanation{max-width:85ch}.hint{font-size:.75rem;overflow-wrap:anywhere}code{overflow-wrap:anywhere}
  fieldset{display:grid;gap:14px;min-width:0;border:0;margin:0;padding:12px 0 0}.roster>summary{cursor:pointer;min-height:44px;padding-block:10px;font-weight:650}
  label{display:grid;gap:5px;font-size:.8125rem;min-width:0}input,select{min-width:0;width:100%;font:inherit}
  .add-department>label,.department-heading>label{flex:1;min-width:12rem}.department{display:grid;gap:10px;padding:12px;background:var(--admin-soft);border-radius:var(--admin-radius);min-width:0}
  .member{display:grid;grid-template-columns:minmax(0,1.1fr) minmax(0,1.3fr) minmax(0,.8fr) auto;gap:8px;align-items:end;border-block-start:1px solid var(--admin-line);padding-block:10px}
  .member>.quiet{grid-column:4}.enabled{display:flex;align-items:center;min-height:44px;white-space:nowrap}.enabled input{width:auto}
  .quiet{border:0;background:transparent;color:var(--admin-muted);font:500 .75rem/1.5 var(--admin-type);cursor:pointer;padding:7px}
  .quiet:disabled{opacity:.5;cursor:default}.meeting-form,.meeting-history{display:grid;gap:12px;border-block-start:1px solid var(--admin-line);padding-block-start:14px}
  .selectors{display:grid;grid-template-columns:1fr 1.5fr .7fr;gap:10px}.meeting-form>button,fieldset>button{justify-self:start}
  .meeting{border:1px solid var(--admin-line);padding:10px 12px;border-radius:var(--admin-radius);min-width:0}.meeting>summary{display:grid;gap:5px;cursor:pointer;font-size:.8125rem;min-height:44px}
  .meeting>summary span{color:var(--admin-gold)}small{font-size:.7rem;color:var(--admin-muted)}.meeting[open]{display:grid;gap:12px}
  .meeting ol,.meeting ul{margin:0;padding-inline-start:20px;display:grid;gap:9px;min-width:0}.meeting li{font-size:.8125rem;overflow-wrap:anywhere}.meeting li>span{display:block;color:var(--admin-gold);font-size:.75rem}
  pre{margin:0;white-space:pre-wrap;overflow-wrap:anywhere;font:400 .8125rem/1.6 var(--admin-type);padding:12px;background:var(--admin-soft);border-radius:8px;max-width:100%}.evidence{border-inline-start:2px solid var(--admin-gold);padding-inline-start:10px}
  @media(max-width:850px){.member{grid-template-columns:minmax(0,1fr) minmax(0,1fr)}.member>.quiet{grid-column:auto}.selectors{grid-template-columns:1fr}}
  @media(max-width:480px){.member{grid-template-columns:minmax(0,1fr)}.add-department>label,.department-heading>label{min-width:0;flex-basis:100%}.actions>*{flex:1 1 100%}}
</style>
