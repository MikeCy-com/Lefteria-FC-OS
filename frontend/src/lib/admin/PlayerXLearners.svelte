<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {HubOrganization} from './hub-editorial.ts';
  import {directory,profile,enrollmentKinds,positions,pauseReasons,
    pageProgress,progressLabels,unitLabels,unitProgress,type ProgressFilter,type UnitFilter,
    type Directory,type LearnerSearch,type Profile} from './playerx-learners.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import AdminStatTile from './AdminStatTile.svelte';
  import AdminListControls from './AdminListControls.svelte';
  import {orderRecords,type ListOrder} from './records-table.ts';

  let {organization,canWrite,onExpired,onRevoked}:{
    organization:HubOrganization;canWrite:boolean;onExpired:()=>void;onRevoked:()=>void;
  }=$props();

  let page=$state.raw<Directory|null>(null),detail=$state.raw<Profile|null>(null);
  let term=$state(''),q=$state(''),kind=$state<LearnerSearch['kind']>('all'),offset=$state(0);
  let status=$state<LearnerSearch['status']>('all');
  let error=$state(''),notice=$state(''),busy=$state(false),loading=$state(true);
  let confirm=$state(false),reason=$state<keyof typeof pauseReasons|''>('');
  let heading=$state<HTMLHeadingElement>(),list=$state<HTMLUListElement>(),lastId='';
  let progress=$state<ProgressFilter>('all'),unitFilter=$state<UnitFilter>('all');
  const orders:ListOrder<Directory['items'][number]>[]=[
    {label:'Κωδικός · Α–Ω',by:r=>r.display_name},
    {label:'Νεότερες εγγραφές',by:r=>Date.parse(r.joined_at),descending:true},
    {label:'Λιγότερα μαθήματα',by:r=>r.completed_lessons},
    {label:'Περισσότερα μαθήματα',by:r=>r.completed_lessons,descending:true},
    {label:'Περισσότερες αξιολογήσεις',by:r=>r.assessments,descending:true}
  ];
  let order=$state(-1);
  const ordered=$derived(orderRecords(page?.items??[],orders[order]));
  const visible=$derived(pageProgress(ordered,progress,detail?.learner.learner_id));
  const study=$derived(unitProgress(detail?.units??[],unitFilter));
  let unitQuery=$state(''),unitOrder=$state(-1);
  const unitOrders:ListOrder<Profile['units'][number]>[]=[
    {label:'Περισσότερα σε εκκρεμότητα',by:u=>u.lesson_count-u.completed_lessons,descending:true},
    {label:'Πρόσφατη ανάθεση',by:u=>Date.parse(u.released_at),descending:true},
    {label:'Αριθμός ενότητας',by:u=>u.unit_number}
  ];
  const listedUnits=$derived(orderRecords(study.items,unitOrders[unitOrder],unitQuery,u=>u.unit_number+' '+u.title));
  const limit=20;
  const total=$derived(page?(status==='all'?page.total:page[status]):0);
  const statuses={all:'Όλοι',active:'Χωρίς παύση',paused:'Σε παύση'} as const;
  const dates=new Intl.DateTimeFormat('el-CY',{day:'numeric',month:'short',year:'numeric',timeZone:'Asia/Nicosia'});
  const date=(iso:string)=>dates.format(new Date(iso));
  const options={credentials:'same-origin',redirect:'error',headers:{'X-Lefteria-Admin':'1'}} as const;
  let request:AbortController|undefined;
  function start(){
    request?.abort();request=new AbortController();
    error='';notice='';confirm=false;reason='';
    return request;
  }
  function denied(code:number){
    if(code!==401&&code!==403)return false;
    detail=null;page=null;
    if(code===401)onExpired();
    else {error='Δεν έχετε πλέον πρόσβαση στους μαθητές της σχολής.';onRevoked();}
    return true;
  }
  async function search(at=0){
    if(busy)return;
    const current=start();
    const filter:LearnerSearch={organization_id:organization,q,kind,status,offset:at,limit};
    offset=at;page=null;detail=null;loading=true;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {data,response}=await api.POST('/api/admin/playerx/learners/search',{...options,body:filter,
        signal:AbortSignal.any([current.signal,AbortSignal.timeout(12000)])});
      if(current.signal.aborted||denied(response.status))return;
      const next=response.ok?directory(data,filter):null;
      if(!next)throw Error();
      if(!next.items.length&&at>0){void search(0);return;}
      page=next;
    }catch{if(!current.signal.aborted)error='Δεν φορτώθηκε ο κατάλογος μαθητών. Δοκιμάστε ξανά.';}
    finally{if(!current.signal.aborted)loading=false;}
  }
  async function inspect(id:string){
    if(busy||loading)return;
    lastId=id;
    const current=start();busy=true;unitFilter='all';unitQuery='';unitOrder=-1;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {data,response}=await api.GET('/api/admin/playerx/learners/{learner_id}',{
        ...options,params:{path:{learner_id:id},query:{organization_id:organization}},
        signal:AbortSignal.any([current.signal,AbortSignal.timeout(12000)])});
      if(current.signal.aborted||denied(response.status))return;
      const next=response.ok?profile(data,organization,id):null;
      if(!next)throw Error();
      detail=next;
      await tick();heading?.focus();
    }catch{if(!current.signal.aborted){
      detail=null;
      error='Δεν ήταν δυνατό το άνοιγμα του μαθητή. Ανανεώστε τον κατάλογο.';
    }}
    finally{if(!current.signal.aborted)busy=false;}
  }
  async function update(){
    if(!canWrite||busy||!confirm||!detail)return;
    const row=detail.learner,id=row.learner_id;
    const pause=row.access==='active',why=pause?reason:'resolved';
    if(why==='')return;
    const current=start();busy=true;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {data,response}=await api.POST('/api/admin/playerx/learners/{learner_id}/access',{
        ...options,params:{path:{learner_id:id}},signal:AbortSignal.any([current.signal,AbortSignal.timeout(15000)]),
        body:{organization_id:organization,action:pause?'pause':'resume',reason:why,expected_revision:row.revision}});
      if(current.signal.aborted||denied(response.status))return;
      const next=response.ok?profile(data,organization,id):null;
      if(!next||next.learner.access===row.access||next.learner.revision!==row.revision+1){
        error=response.status===409?'Η πρόσβαση άλλαξε ήδη. Ανοίξτε ξανά την καρτέλα.':'Η αλλαγή δεν επιβεβαιώθηκε. Ανοίξτε ξανά την καρτέλα.';
        page=null;detail=null;return;
      }
      detail=next;page=null;
      notice=pause?'Η πρόσβαση στο PlayerX τέθηκε σε παύση.':'Η παύση πρόσβασης στο PlayerX έληξε.';
    }catch{if(!current.signal.aborted){page=null;detail=null;error='Ελέγξτε την τρέχουσα πρόσβαση πριν δοκιμάσετε ξανά.';}}
    finally{if(!current.signal.aborted)busy=false;}
  }
  async function back(){
    if(busy)return;
    detail=null;confirm=false;reason='';notice='';error='';
    if(!page)await search(offset);
    await tick();
    const target=Array.from(list?.querySelectorAll('button')??[]).find(button=>button.dataset.learner===lastId);
    (target??heading)?.focus();
  }
  function apply(event:SubmitEvent){
    event.preventDefault();
    if(busy)return;
    q=term.trim().toUpperCase();progress='all';void search();
  }
  onMount(()=>{void search();return ()=>request?.abort();});
</script>

<section class="learners" aria-label="Διαχείριση μαθητών" aria-busy={loading||busy}>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if detail}
    {@const row=detail.learner}
    <div class="bar">
      <button onclick={back} disabled={busy}><PublicIcon name="back" size={16}/> Μαθητές</button>
      {#if visible.index>=0}
        <div class="neighbors" role="group" aria-label="Μαθητές στη σελίδα">
          <button aria-label="Προηγούμενος μαθητής" disabled={busy||confirm||!visible.previous}
            onclick={()=>visible.previous&&inspect(visible.previous.learner_id)}><PublicIcon name="back" size={16}/></button>
          <span>{visible.index+1} / {visible.items.length}</span>
          <button aria-label="Επόμενος μαθητής" disabled={busy||confirm||!visible.next}
            onclick={()=>visible.next&&inspect(visible.next.learner_id)}><PublicIcon name="chevron" size={16}/></button>
        </div>
      {/if}
      <button onclick={()=>inspect(row.learner_id)} disabled={busy||confirm}>Ανανέωση</button>
    </div>
    <div class="box">
      <div class="bar">
        <h2 tabindex="-1" bind:this={heading}>{row.display_name}</h2>
        <span class:paused={row.access==='paused'} class="badge">{statuses[row.access]}</span>
      </div>
      <p>{enrollmentKinds[row.kind]}{row.age_band?' · '+row.age_band:''}{row.position?' · '+positions[row.position]:''} · Εγγραφή {date(row.joined_at)}</p>
      <dl>
        <div><dt>Αναθέσεις</dt><dd>{row.assigned_units}</dd></div>
        <div><dt>Μαθήματα</dt><dd>{study.completed} / {study.lessons}</dd></div>
        <div><dt>Αξιολογήσεις</dt><dd>{row.assessments}</dd></div>
      </dl>
      {#if study.lessons}
        <progress aria-label="Ολοκληρωμένα μαθήματα" max={study.lessons} value={study.completed}></progress>
        <p>{study.remaining===0?'Ολοκληρώθηκαν όλα τα μαθήματα.':study.remaining===1?'Απομένει 1 μάθημα.':'Απομένουν '+study.remaining+' μαθήματα.'}</p>
      {/if}
    </div>
    <div class="box">
      <div class="bar">
        <h3>Πρόοδος ανά ενότητα</h3>
        {#if detail.units.length}
          <label class="unit-filter">Φίλτρο ενοτήτων
          <select class="units" aria-label="Φίλτρο ενοτήτων" bind:value={unitFilter} disabled={busy}>
            {#each Object.entries(unitLabels) as [key,title]}
              <option value={key}>{title} ({study.counts[key as UnitFilter]})</option>
            {/each}
          </select>
          </label>
        {/if}
      </div>
      {#if detail.units.length}
        <AdminListControls label="Αναζήτηση ενοτήτων" searchLabel="Αριθμός ή τίτλος" orders={unitOrders}
          bind:order={unitOrder} bind:query={unitQuery} filtered={unitFilter!=='all'} reset={()=>unitFilter='all'} disabled={busy}/>
        <small role="status">{listedUnits.length} από {detail.units.length} ενότητες · Σύνολο μαθημάτων {study.completed} / {study.lessons}</small>
      {/if}
      {#each listedUnits as unit}
        <article>
          <strong>{unit.unit_number}. {unit.title}</strong>
          <span>{unit.completed_lessons} / {unit.lesson_count} {unit.lesson_count===1?'μάθημα':'μαθήματα'} · {unit.assessed?'Αξιολογήθηκε':'Χωρίς αξιολόγηση'}</span>
          {#if unit.lesson_count}<progress aria-label={unit.title} max={unit.lesson_count} value={unit.completed_lessons}></progress>{/if}
        </article>
      {:else}
        <p role="status">{detail.units.length?'Καμία ενότητα με αυτό το φίλτρο.':row.started_at?'Δεν έχουν ανατεθεί ενότητες.':'Δεν έχει ξεκινήσει το πρόγραμμα μαθημάτων.'}</p>
      {/each}
    </div>
    <div class="box">
      <h3>Πρόσβαση στο PlayerX</h3>
      {#if canWrite}
        {#if confirm}
          <div class="decision">
            <h3>{row.access==='active'?'Παύση':'Επαναφορά'} πρόσβασης για {row.display_name}</h3>
            <p>Η αλλαγή αφορά μόνο το PlayerX. Η συνδρομή και ο λογαριασμός του συλλόγου παραμένουν ως έχουν.</p>
            {#if row.access==='active'}
              <label>Αιτία παύσης<select bind:value={reason}>
                <option value="">Επιλέξτε αιτία</option>
                {#each Object.entries(pauseReasons) as [key,title]}<option value={key}>{title}</option>{/each}
              </select></label>
            {:else}<p>Επιβεβαιώστε ότι επιλύθηκε το θέμα. Εξακολουθούν να ισχύουν οι κανονικοί όροι πρόσβασης.</p>{/if}
            <div class="actions">
              <button onclick={()=>confirm=false} disabled={busy}>Ακύρωση</button>
              <button class="primary" disabled={busy||row.access==='active'&&reason===''} onclick={update}>{row.access==='active'?'Παύση πρόσβασης':'Επαναφορά πρόσβασης'}</button>
            </div>
          </div>
        {:else}
          <button class="access" onclick={()=>{reason='';confirm=true;}} disabled={busy}>{row.access==='active'?'Παύση πρόσβασης':'Επαναφορά πρόσβασης'}</button>
        {/if}
      {/if}
      <strong>Ιστορικό πρόσβασης</strong>
      {#each detail.history as event}
        <article><strong>{event.action==='pause'?'Παύση':'Επαναφορά'} · {date(event.occurred_at)}</strong>
          <span>{event.reason==='resolved'?'Το θέμα επιλύθηκε':pauseReasons[event.reason]}</span></article>
      {:else}<p>Δεν έχει αλλάξει η πρόσβαση.</p>{/each}
    </div>
  {:else}
    <div class="box">
      <div class="bar"><h2 tabindex="-1" bind:this={heading}>Κατάλογος μαθητών</h2><button disabled={busy||loading} onclick={()=>search(offset)}>Ανανέωση</button></div>
      <p>Ο κωδικός βρίσκεται στο προφίλ PlayerX. Τα εξωτερικά μέλη χρειάζονται ενεργή συνδρομή.</p>
      <form onsubmit={apply}>
        <label>Κωδικός μαθητή<input type="search" placeholder="PX-…" maxlength="15" autocomplete="off" spellcheck="false" disabled={busy}
          pattern={"[A-Za-z0-9\\-]{1,15}"} title="Γράμματα, αριθμοί και παύλα" bind:value={term}/></label>
        <label>Προέλευση<select bind:value={kind} disabled={busy} onchange={event=>{kind=event.currentTarget.value as LearnerSearch['kind'];progress='all';void search();}}>
          <option value="all">Όλες</option>
          {#each Object.entries(enrollmentKinds) as [key,title]}
            {#if (key==='first_team_player')===(organization==='lefteria_fc')}<option value={key}>{title}</option>{/if}
          {/each}
        </select></label>
        <button class="primary" type="submit" disabled={busy}>Αναζήτηση</button>
        {#if term||q||kind!=='all'||status!=='all'}
          <button type="button" disabled={busy} onclick={()=>{term=q='';kind=status=progress='all';order=-1;void search();}}>Καθαρισμός</button>
        {/if}
      </form>
      <div class="actions statuses" role="group" aria-label="Πρόσβαση στο PlayerX">
        {#each ['all','active','paused'] as value}
          {@const key=value as LearnerSearch['status']}
          <button aria-pressed={status===key} disabled={busy} onclick={()=>{status=key;progress='all';void search();}}>
            {statuses[key]}{#if page}<span>{page[key==='all'?'total':key]}</span>{/if}
          </button>
        {/each}
      </div>
      {#if loading}<p role="status">Φόρτωση μαθητών…</p>
      {:else if page}
        {#if busy}<p role="status">Άνοιγμα καρτέλας…</p>{/if}
        {#if page.items.length}
          <details class="report">
            <summary>Αναφορά σελίδας · {page.items.length} από {total} μαθητές</summary>
            <div class="admin-stat-grid" role="group" aria-label="Πρόοδος τρέχουσας σελίδας">
              {#each ['unassigned','untouched','studying','assessed'] as statusKey}
                {@const key=statusKey as ProgressFilter}
                <AdminStatTile icon={key==='assessed'?'shield':key==='studying'?'academy':'file'} label={progressLabels[key]}
                  value={visible.counts[key]} pressed={progress===key} disabled={busy}
                  onclick={()=>progress=progress===key?'all':key}/>
              {/each}
            </div>
          </details>
          <AdminListControls label="Σειρά μαθητών στη σελίδα" resetLabel="Καθαρισμός σελίδας" {orders} bind:order disabled={busy}
            filtered={progress!=='all'} reset={()=>progress='all'}>
            <label>Πρόοδος στη σελίδα
              <select bind:value={progress} disabled={busy}>
                {#each Object.entries(progressLabels) as [key,title]}
                  <option value={key}>{title} ({visible.counts[key as ProgressFilter]})</option>
                {/each}
              </select>
            </label>
          </AdminListControls>
          <small role="status">Σελίδα {offset/limit+1} / {Math.ceil(total/limit)} · Εμφάνιση {visible.items.length} από {page.items.length}</small>
        {/if}
        <ul bind:this={list}>
          {#each visible.items as row (row.learner_id)}
            <li><button class="member" data-learner={row.learner_id} disabled={busy} onclick={()=>inspect(row.learner_id)}>
              <span><strong>{row.display_name}</strong><small>{enrollmentKinds[row.kind]}{row.age_band?' · '+row.age_band:''}</small>
                {#if order===1}<small>Εγγραφή · {date(row.joined_at)}</small>{/if}
              </span>
              <span>{row.assigned_units?row.completed_lessons+' '+(row.completed_lessons===1?'μάθημα':'μαθήματα'):'Χωρίς ανάθεση'}
                {#if row.assigned_units}<small>{row.assessments} {row.assessments===1?'αξιολόγηση':'αξιολογήσεις'}</small>{/if}</span>
              <span class="badge" class:paused={row.access==='paused'}>{statuses[row.access]}</span>
              <PublicIcon name="chevron" size={17}/>
            </button></li>
          {:else}<li role="status">{page.items.length?'Κανένας μαθητής σε αυτή τη σελίδα με το επιλεγμένο φίλτρο.':q||kind!=='all'||status!=='all'?'Δεν βρέθηκαν μαθητές με αυτά τα φίλτρα.':'Δεν υπάρχουν ακόμη εγγραφές στο PlayerX.'}</li>{/each}
        </ul>
        {#if total>limit}
          <footer>
            <span>{offset+1}–{offset+page.items.length} από {total}</span>
            <button disabled={busy||!offset} onclick={()=>search(offset-limit)}>Προηγούμενοι</button>
            <button disabled={busy||offset+limit>=total} onclick={()=>search(offset+limit)}>Επόμενοι</button>
          </footer>
        {/if}
      {/if}
    </div>
  {/if}
</section>
<style>
  .learners,.box,.decision{display:grid;min-width:0;gap:16px}
  .box,.decision{background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:clamp(14px,2vw,24px)}
  .decision{border-radius:var(--admin-inner-radius);background:var(--admin-soft);border-color:var(--admin-border)}
  .bar,.actions,form,footer,article{display:flex;gap:10px;flex-wrap:wrap;align-items:center}
  .learners{container-type:inline-size}
  .report{min-width:0}
  .report summary{min-height:44px;cursor:pointer;font-weight:600;line-height:1.55;padding-block:10px}
  .report summary:focus-visible{outline:2px solid var(--playerx-green);outline-offset:2px}
  .box{grid-template-columns:minmax(0,1fr)}
  .neighbors{display:flex;align-items:center;gap:10px;font-variant-numeric:tabular-nums}
  .neighbors button{padding:8px;min-width:44px}
  .units{max-width:min(100%,360px)}
  .unit-filter{max-width:18rem}
  .access{justify-self:start}
  .bar,article{justify-content:space-between}
  h2,h3,p,dl,dd,ul{margin:0}h2{font-size:1.35rem}h3{font-size:1.125rem}
  p,small,dt,footer,article span{color:var(--admin-muted);line-height:1.55}
  [role=alert]{color:var(--admin-error-ink)}
  button,select,input{padding:10px 14px;min-height:44px;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:var(--admin-radius);font:inherit;min-width:0;max-width:100%}
  button{font-weight:600;display:inline-flex;align-items:center;justify-content:center;gap:8px;cursor:pointer}
  button:hover,button[aria-pressed=true]{color:var(--playerx-green);border-color:var(--playerx-edge)}
  button:disabled{opacity:.55;cursor:default}
  .primary,.primary:hover{color:var(--playerx-black);background:var(--playerx-green)}
  form{align-items:flex-end;gap:var(--admin-field-gap)}
  label{display:grid;flex:1 1 155px;gap:var(--admin-label-gap);min-width:0;font-size:.875rem}
  input,select{width:100%;border-radius:var(--admin-inner-radius);border-color:var(--admin-border);font-size:1rem}
  select{appearance:none;padding-right:32px;background-image:url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='8' viewBox='0 0 12 8'%3E%3Cpath d='m1 1 5 5 5-5' fill='none' stroke='white' stroke-width='1.7'/%3E%3C/svg%3E");background-position:right 12px center;background-repeat:no-repeat}
  .statuses span{font-variant-numeric:tabular-nums;font-weight:700}
  .statuses button[aria-pressed=true]{background:var(--playerx-wash,var(--admin-soft));box-shadow:inset 0 0 0 1px currentColor}
  ul{list-style:none;padding:0}
  .member{display:grid;grid-template-columns:1.4fr 1fr minmax(112px,auto) 24px;text-align:left;background:none;border-color:transparent;border-top-color:var(--admin-line);width:100%;padding:14px 6px;border-radius:0}
  strong{overflow-wrap:anywhere}small{display:block;font-weight:400;font-size:.875rem}
  .badge{color:var(--playerx-green);font-size:.875rem}
  .paused{color:var(--admin-warning-ink)}
  dl{display:flex;gap:24px;flex-wrap:wrap}dd{font:800 1.6rem/1.3 var(--admin-display)}
  article{border-top:1px solid var(--admin-line);padding-top:12px}
  progress{width:100%;accent-color:var(--playerx-green);height:8px}
  footer span{margin-right:auto}
  .member:focus-visible,button:focus-visible,input:focus-visible,select:focus-visible{outline:2px solid var(--playerx-green);outline-offset:2px}
  @container(max-width:680px){
    .neighbors{order:3;flex:0 0 100%;justify-content:space-between}
    select{font-size:.875rem}
    .statuses{display:grid;grid-template-columns: .8fr 1.28fr 1fr;gap:6px;align-items:stretch}
    .statuses button{flex-direction:column;gap:3px;padding:7px 4px;line-height:1.2}
    .statuses span{font-size:1.1rem}
    .badge{font-size:.875rem}
    .member{grid-template-columns:minmax(0,1fr) auto;font-size:.875rem}.member span:nth-child(2){grid-area:2/1}
    .member :global(svg){justify-self:end}.actions button{font-size:.875rem;padding:8px}
    dl{gap:12px}
  }
</style>
