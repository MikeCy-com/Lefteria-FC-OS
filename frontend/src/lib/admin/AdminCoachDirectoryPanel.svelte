<script lang="ts">
  import { tick } from 'svelte';
  import AdminListControls from './AdminListControls.svelte';
  import {orderRecords,type ListOrder} from './records-table.ts';
  import ContextHint from '../ui/ContextHint.svelte';
  import AdminAcademyCoachPhotoPanel from './AdminAcademyCoachPhotoPanel.svelte';
  import { browser } from '$app/env';
  import IconAction from '../public/IconAction.svelte';
  import RecordActions from '../public/RecordActions.svelte';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type Group={id:string;name:string;kind:'team'|'academy_group';active_players:number};
  type Coach={id:string;name:string;job_role:string;group_ids:string[]};
  type Page={organization_id:Owner;ready:true;offset:number;limit:number;total:number;coaches:Coach[]};

  let {owner,actorId,groups,focusGroupId=null,revision=0,onExpired,onRevoked}: {
    owner:Owner;actorId:string;groups:Group[];focusGroupId?:string|null;revision?:number;
    onExpired:()=>void;onRevoked:()=>void;
  }=$props();

  const pageSize=20;
  const roleNames=new Map([
    ['Head Coach','Πρώτος προπονητής'],['Assistant Coach','Βοηθός προπονητή'],
    ['Goalkeeper Coach','Προπονητής τερματοφυλάκων'],['Fitness Coach','Γυμναστής'],
    ['Youth Coach','Προπονητής υποδομών']
  ]);
  const orders:ListOrder<Coach>[]=[
    {label:'Όνομα',by:coach=>coach.name},
    {label:'Περισσότερα τμήματα',by:coach=>coach.group_ids.length,descending:true},
    {label:'Ρόλος',by:coach=>roleNames.get(coach.job_role)??''}
  ];
  let offset=$state(0);
  let refresh=$state(0),assignmentRevision=$state(0);
  let page=$state<Page|null>(null);
  let loading=$state(false);
  let unavailable=$state(false);
  let editing=$state<string|null>(null);
  let selectedGroups=$state<string[]>([]);
  let reviewId=$state<string|null>(null);
  let coachList=$state<HTMLUListElement>();
  let saveError=$state<string|null>(null);
  let savedNotice=$state<string|null>(null);
  let errorAlert=$state<HTMLParagraphElement>();
  // Keep the result through its own reload, but never across actors, groups or pages.
  const assignmentScope=$derived({owner,actorId,focusGroupId,revision,offset,refresh});
  let pending=$state.raw<{scope:typeof assignmentScope}>();
  const saving=$derived(pending?.scope===assignmentScope);
  $effect(()=>{
    const scope=assignmentScope;
    saveError=null;savedNotice=null;reviewId=null;
    return ()=>{if(pending?.scope===scope)pending=undefined;};
  });
  const reviewCoach=$derived(page?.coaches.find(row=>row.id===reviewId));
  let coachSearch=$state('');
  let includeOtherCoaches=$state(false);
  const focusedGroup=$derived(groups.find(group=>group.id===focusGroupId));
  let assigned=$state('all'),order=$state(-1);
  const locked=$derived(saving||editing!==null);
  const inScope=$derived((page?.coaches??[]).filter(coach=>
    !focusGroupId||includeOtherCoaches||coach.group_ids.includes(focusGroupId)));
  const visibleCoaches=$derived(orderRecords(inScope.filter(coach=>
    assigned==='all'||(coach.group_ids.length>0)===(assigned==='yes')),orders[order],coachSearch,
    coach=>[coach.name,roleNames.get(coach.job_role),...coach.group_ids.map(id=>groups.find(g=>g.id===id)?.name)].join(' ')));
  $effect(()=>{
    void owner;void actorId;void focusGroupId;
    coachSearch='';assigned='all';order=-1;includeOtherCoaches=false;offset=0;
    editing=null;selectedGroups=[];
  });

  async function findUpdatedCoach(){
    const coach=reviewCoach,origin=assignmentScope;
    if(!coach||loading||locked)return;
    coachSearch=coach.name;assigned='all';
    if(focusGroupId&&!coach.group_ids.includes(focusGroupId))includeOtherCoaches=true;
    await tick();
    if(assignmentScope!==origin||reviewCoach!==coach)return;
    const index=visibleCoaches.findIndex(row=>row.id===coach.id);
    const button=coachList?.children[index]?.querySelector<HTMLElement>('[data-edit-coach]');
    button?.focus({preventScroll:true});
    button?.scrollIntoView({block:'center',behavior:'instant'});
  }
  function editCoach(coach:Coach,button:HTMLElement) {
    if(editing!==null || saving || loading || (focusGroupId&&!focusedGroup)) return;
    editing=coach.id;reviewId=null;
    selectedGroups=focusGroupId&&!coach.group_ids.includes(focusGroupId)?[...coach.group_ids,focusGroupId]:[...coach.group_ids];
    saveError=null;
    savedNotice=null;
    const row=button.closest('li');
    void tick().then(()=>{
      const editor=row?.querySelector('fieldset.coach-editor');
      editor?.querySelector<HTMLElement>('input:enabled,button:enabled')?.focus({preventScroll:true});
      editor?.scrollIntoView({block:'center',behavior:'instant'});
    });
  }
  function cancelEdit(event:MouseEvent){
    const row=(event.currentTarget as HTMLElement).closest('li');
    if(saving)return;
    editing=null;
    selectedGroups=[];
    saveError=null;
    void tick().then(()=>row?.querySelector<HTMLButtonElement>('[data-edit-coach]')?.focus());
  }
  function toggleGroup(id:string,checked:boolean){
    if(saving||(focusGroupId&&id!==focusGroupId))return;
    selectedGroups=checked?[...selectedGroups,id].sort():
      selectedGroups.filter(group=>group!==id);
  }
  async function saveCoach(coach:Coach){
    if(!browser || saving || loading || editing!==coach.id || !page?.coaches.includes(coach))return;
    const selectedOwner=owner;
    const origin=assignmentScope;
    const previous=[...coach.group_ids];
    const desired=[...selectedGroups].sort();
    if(desired.length>20 || new Set(desired).size!==desired.length || desired.some(id=>!groups.some(g=>g.id===id)) ||
      (focusGroupId&&(!focusedGroup||previous.filter(id=>id!==focusGroupId).sort().join('|')!==desired.filter(id=>id!==focusGroupId).sort().join('|')))){
      saveError='Μη έγκυρη ανάθεση τμήματος.';
      return;
    }
    if(desired.length===previous.length&&desired.every(id=>previous.includes(id)))return;
    const operation={scope:origin};
    pending=operation;
    const current=()=>pending===operation&&assignmentScope===origin;
    saveError=null;savedNotice=null;reviewId=null;
    function reportFailure(message:string,reviewAssignments=true){
      editing=null;selectedGroups=[];
      reviewId=reviewAssignments?coach.id:null;
      saveError=message;
      if(reviewAssignments)assignmentRevision++;
      void tick().then(()=>{
        if(assignmentScope===origin&&saveError===message&&errorAlert?.isConnected){
          errorAlert.focus({preventScroll:true});
          errorAlert.scrollIntoView({block:'center',behavior:'instant'});
        }
      });
    }
    try{
      const query=new URLSearchParams({organization_id:selectedOwner});
      const response=await fetch('/api/admin/football/coach-assignments?'+query.toString(),{
        method:'PUT',credentials:'same-origin',cache:'no-store',signal:AbortSignal.timeout(20000),
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({staff_id:coach.id,expected_group_ids:previous,group_ids:desired})
      });
      if(!current())return;
      if(response.status===401){onExpired();return;}
      if(response.status===403){
        reportFailure('Δεν επιτρέπεται η αλλαγή αυτής της ανάθεσης. Η αλλαγή δεν αποθηκεύτηκε.',false);
        onRevoked();
        return;
      }
      if(response.status===409){
        reportFailure('Η αλλαγή δεν αποθηκεύτηκε. Η ανάθεση άλλαξε ή το τμήμα έχει ήδη βασικό προπονητή. Έλεγξε ξανά τις αναθέσεις.');
        return;
      }
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();
      if(!current())return;
      if(!raw || typeof raw!=='object' || Array.isArray(raw))throw Error();
      const saved=raw as Record<string,unknown>;
      const returnedGroups=saved.group_ids;
      if(saved.staff_id!==coach.id || saved.organization_id!==selectedOwner ||
        !Array.isArray(returnedGroups) || returnedGroups.length!==desired.length ||
        new Set(returnedGroups).size!==desired.length ||
        !returnedGroups.every((id:unknown)=>typeof id==='string' && desired.includes(id)))throw Error();
      editing=null;selectedGroups=[];
      savedNotice='Οι αναθέσεις προπονητή αποθηκεύτηκαν. Ανανέωση καταλόγου.';
      assignmentRevision++;
    }catch{
      if(current())reportFailure('Η αποθήκευση δεν επιβεβαιώθηκε. Έλεγξε τις τρέχουσες αναθέσεις πριν δοκιμάσεις ξανά.');
    }finally{
      if(pending===operation)pending=undefined;
    }
  }

  function verified(raw:unknown,expected:Owner,wantedOffset:number):raw is Page {
    if(!raw || typeof raw!=='object' || Array.isArray(raw))return false;
    const r=raw as Record<string,unknown>;
    if(r.organization_id!==expected || r.ready!==true || r.offset!==wantedOffset ||
      r.limit!==pageSize || !Number.isSafeInteger(r.total) ||
      (r.total as number)<0 || (r.total as number)>25000 ||
      !Array.isArray(r.coaches) || r.coaches.length>pageSize ||
      r.coaches.length>(r.total as number))return false;
    const ids=new Set<string>();
    return r.coaches.every((entry:unknown)=>{
      if(!entry || typeof entry!=='object' || Array.isArray(entry))return false;
      const c=entry as Record<string,unknown>;
      if(typeof c.id!=='string' || c.id.length<1 || c.id.length>128 || ids.has(c.id) ||
        typeof c.name!=='string' || c.name.length<1 || c.name.length>200 ||
        typeof c.job_role!=='string' || !roleNames.has(c.job_role) ||
        !Array.isArray(c.group_ids) || c.group_ids.length>150 ||
        !c.group_ids.every((g:unknown)=>typeof g==='string' && g.length>0 && g.length<=128) ||
        new Set(c.group_ids).size!==c.group_ids.length)return false;
      ids.add(c.id);
      return true;
    });
  }

  $effect(()=>{
    const selectedOwner=owner;
    const selectedActor=actorId;
    const selectedOffset=offset;
    const generation=refresh,sourceRevision=revision;
    void selectedActor;void generation;void sourceRevision;void assignmentRevision;
    page=null;loading=false;unavailable=false;editing=null;selectedGroups=[];
    if(!browser)return;
    const controller=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const query=new URLSearchParams({organization_id:selectedOwner,
          offset:String(selectedOffset),limit:String(pageSize)});
        const response=await fetch('/api/admin/football/coaches?'+query.toString(),{
          method:'GET',credentials:'same-origin',cache:'no-store',signal:controller.signal
        });
        if(controller.signal.aborted)return;
        if(response.status===401){onExpired();return;}
        if(response.status===403){onRevoked();return;}
        if(!response.ok)throw new Error('Coach directory unavailable');
        const raw:unknown=await response.json();
        if(!verified(raw,selectedOwner,selectedOffset))
          throw new Error('Unverified coach directory');
        if(!controller.signal.aborted)page=raw;
      }catch{
        if(!controller.signal.aborted)unavailable=true;
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return ()=>controller.abort();
  });
</script>

<section class="admin-panel coach-directory" data-testid="admin-coach-directory"
  aria-labelledby="admin-coaches-heading">
  <div class="coach-heading">
    <div>
      <p class="admin-eyebrow">ΠΡΟΠΟΝΗΤΕΣ · ΕΠΑΛΗΘΕΥΜΕΝΕΣ ΑΝΑΘΕΣΕΙΣ</p>
      <div class="admin-with-hint"><h2 id="admin-coaches-heading">{focusedGroup?'Προπονητές · '+focusedGroup.name:'Προπονητές & τμήματα'}</h2><ContextHint label="Ποιος μπορεί να αλλάξει τις αναθέσεις;" text="Εμφανίζονται μόνο οι προπονητές και οι αναθέσεις των ομάδων ή τοποθεσιών που επιτρέπεται να διαχειρίζεστε. Για προπονητή με επιπλέον αναθέσεις σε άλλη τοποθεσία, η συνολική αλλαγή γίνεται από εξουσιοδοτημένο Super Admin. Οι αλλαγές ελέγχονται και καταγράφονται."/></div>
    </div>
    <button type="button" class="admin-secondary" disabled={loading||saving||editing!==null}
      onclick={()=>refresh++}>Ανανέωση</button>
  </div>
  {#if saveError}
    <p role="alert" bind:this={errorAlert} tabindex="-1" data-testid="admin-coach-assignment-error">{saveError}</p>
    {#if reviewCoach && !loading}
      <button type="button" class="admin-secondary review-coach" disabled={locked}
        onclick={()=>void findUpdatedCoach()}>Εμφάνιση προπονητή · {reviewCoach.name}</button>
    {/if}
  {/if}
  {#if loading}
    <p role="status">Φόρτωση προπονητών…</p>
  {:else if unavailable || !page}
    <div role="alert" data-testid="admin-coach-directory-unavailable">
      <p>Ο κατάλογος προπονητών δεν είναι διαθέσιμος.</p>
      <button type="button" class="admin-secondary" onclick={()=>refresh++}>Δοκιμή ξανά</button>
    </div>
  {:else}
    {#if savedNotice}<p role="status" data-testid="admin-coach-assignment-success">{savedNotice}</p>{/if}
    {#if focusedGroup}
      <div class="coach-filter" role="group" aria-label="Επιλογή προπονητών">
        <button type="button" class="admin-secondary" aria-pressed={!includeOtherCoaches} disabled={saving||editing!==null} onclick={()=>{includeOtherCoaches=false;assigned='all';}}>Προπονητές τμήματος</button>
        <button type="button" class="admin-secondary" aria-pressed={includeOtherCoaches} disabled={saving||editing!==null} onclick={()=>includeOtherCoaches=true}>Προσθήκη υπάρχοντος προπονητή</button>
      </div>
      <p class="admin-muted">Η αλλαγή αφορά μόνο το επιλεγμένο τμήμα. Οι υπόλοιπες αναθέσεις διατηρούνται.</p>
    {/if}
    <div class="coach-tools">
      <AdminListControls label="Φίλτρα προπονητών στη σελίδα" searchLabel="Όνομα, ρόλος ή τμήμα"
        bind:query={coachSearch} {orders} bind:order disabled={locked} filtered={assigned!=='all'} reset={()=>assigned='all'}>
        {#if !focusGroupId||includeOtherCoaches}
          <label>Ανάθεση<select bind:value={assigned} disabled={locked}>
            <option value="all">Όλοι</option><option value="yes">Με τμήμα</option><option value="no">Χωρίς ανάθεση</option>
          </select></label>
        {/if}
      </AdminListControls>
      <p class="coach-count" role="status"><strong>{visibleCoaches.length}</strong> από {inScope.length} στην τρέχουσα σελίδα · {page.total} στον κατάλογο</p>
    </div>
    {#if !visibleCoaches.length}
      <p class="admin-muted">Δεν βρέθηκαν προπονητές σε αυτή τη σελίδα.</p>
    {:else}
      <ul class="coach-list" bind:this={coachList} data-testid="admin-coaches-list">
        {#each visibleCoaches as coach (coach.id)}
          <li>
            <div><strong>{coach.name}</strong><span>{roleNames.get(coach.job_role)}</span></div>
            <div class="coach-actions">
              <span>{coach.group_ids.length
                ? coach.group_ids.map(id=>groups.find(g=>g.id===id)?.name??'Μη διαθέσιμο τμήμα').join(' · ')
                : 'Χωρίς ανάθεση'}</span>
              {#if owner==='lefteria_fc_academy'}
                {#key JSON.stringify([actorId,owner,coach.id])}
                  <AdminAcademyCoachPhotoPanel staffId={coach.id} {actorId} {onExpired} {onRevoked}/>
                {/key}
              {/if}
              {#if editing===coach.id}
                {@const added=groups.filter(g=>selectedGroups.includes(g.id)&&!coach.group_ids.includes(g.id))}
                {@const removed=groups.filter(g=>coach.group_ids.includes(g.id)&&!selectedGroups.includes(g.id))}
                <fieldset class="coach-editor" disabled={saving} data-testid="admin-coach-assignment-editor">
                  <legend>Τμήματα προπονητή · {selectedGroups.length} / 20</legend>
                  {#each (focusedGroup?[focusedGroup]:groups) as group (group.id)}
                    <label>
                      <input type="checkbox" checked={selectedGroups.includes(group.id)}
                        disabled={saving || (!selectedGroups.includes(group.id) && selectedGroups.length>=20)}
                        onchange={event=>toggleGroup(group.id,event.currentTarget.checked)}/>
                      {group.name}
                    </label>
                  {/each}
                  <div class="assignment-changes" role="status" data-testid="coach-assignment-changes">
                    {#if added.length}<strong>Προσθήκη · {added.map(group=>group.name).join(', ')}</strong>{/if}
                    {#if removed.length}<strong>Αφαίρεση · {removed.map(group=>group.name).join(', ')}</strong>{/if}
                    {#if !added.length&&!removed.length}Δεν υπάρχουν αλλαγές.{/if}
                  </div>
                  <div class="coach-editor-buttons">
                    <button type="button" class="admin-secondary" disabled={saving||(!added.length&&!removed.length)}
                      onclick={()=>void saveCoach(coach)}>{saving?'Αποθήκευση…':'Αποθήκευση'}</button>
                    <button type="button" class="admin-secondary" disabled={saving}
                      onclick={cancelEdit}>Ακύρωση</button>
                  </div>
                </fieldset>
              {:else}
                <RecordActions label={'Ενέργειες προπονητή: '+coach.name} context={JSON.stringify([actorId,owner,coach.id,focusGroupId,coach.group_ids,revision])}>
                  {#snippet primary()}
                    {#if !focusGroupId||coach.group_ids.includes(focusGroupId)}
                      <IconAction action="edit" label={focusGroupId?'Επεξεργασία ανάθεσης':'Αλλαγή ανάθεσης'} type="button" class="admin-secondary" disabled={editing!==null || saving || loading || groups.length===0} data-edit-coach onclick={event=>editCoach(coach,event.currentTarget)}/>
                    {:else}
                      <button type="button" class="admin-primary" disabled={editing!==null || saving || loading || groups.length===0} data-edit-coach onclick={event=>editCoach(coach,event.currentTarget)}>Προσθήκη στο τμήμα</button>
                    {/if}
                  {/snippet}
                </RecordActions>
              {/if}
            </div>
          </li>
        {/each}
      </ul>
    {/if}
    <nav class="coach-paging" aria-label="Σελίδες προπονητών">
      <span>{page.total===0?0:offset+1}–{Math.min(offset+pageSize,page.total)} / {page.total}</span>
      <button type="button" class="admin-secondary" disabled={loading || saving || editing!==null || offset===0}
        onclick={()=>offset=Math.max(0,offset-pageSize)}>Προηγούμενη</button>
      <button type="button" class="admin-secondary" disabled={loading || saving || editing!==null || offset+pageSize>=page.total}
        onclick={()=>offset+=pageSize}>Επόμενη</button>
    </nav>
  {/if}
</section>

<style>
  .coach-directory{margin:16px 0}
  .coach-heading{display:flex;align-items:start;justify-content:space-between;flex-wrap:wrap;gap:12px}
  .coach-heading h2{margin:0 0 7px}
  .coach-tools{display:grid;min-width:0;gap:8px;margin:14px 0}
  .coach-count{margin:0 0 6px;font-size:.925rem;color:var(--admin-muted)}
  .coach-count strong{font:700 1.375rem var(--admin-display);color:var(--admin-gold)}
  .coach-list{padding:0;margin:0;list-style:none}
  .coach-list li{display:grid;grid-template-columns:1fr 1.5fr;gap:16px;align-items:center;min-height:62px;border-top:1px solid var(--admin-line);padding:12px 0}
  .coach-list li>div{min-width:0;display:grid;gap:5px}
  .coach-list strong{font-size:14px;overflow-wrap:anywhere}
  .coach-list span{font-size:12px;color:var(--admin-muted);overflow-wrap:anywhere}
  .coach-actions{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:10px}
  .coach-editor{min-inline-size:0;overflow-wrap:anywhere;border:1px solid var(--admin-line);border-radius:10px;padding:12px;display:grid;gap:8px;width:100%;max-height:320px;overflow-y:auto}
  .coach-editor legend{font-size:12px;color:var(--admin-accent)}
  .coach-editor label{display:flex;align-items:center;gap:9px;font-size:14px;min-height:44px}
  .assignment-changes{display:grid;gap:6px;border-inline-start:3px solid var(--admin-accent);padding:10px;background:var(--admin-soft);font-size:.875rem}
  .review-coach{min-height:44px;max-width:100%;white-space:normal;overflow-wrap:anywhere}
  .coach-editor-buttons{display:flex;gap:8px;flex-wrap:wrap}
  .coach-paging{display:flex;justify-content:flex-end;align-items:center;gap:9px;flex-wrap:wrap;padding-top:14px}
  .coach-paging span{margin-right:auto}
  @media(max-width:600px){.coach-list li{grid-template-columns:1fr}.coach-heading{display:grid}}
.coach-filter{display:flex;flex-wrap:wrap;gap:8px;margin:12px 0}
.coach-filter [aria-pressed=true]{border-color:var(--admin-accent-border);color:var(--admin-accent)}
</style>
