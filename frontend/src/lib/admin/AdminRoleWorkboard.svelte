<script lang="ts">
  import {tick} from 'svelte';
  import AdminProgress from './AdminProgress.svelte';
  import AdminFilterBar from './AdminFilterBar.svelte';
  import type {PublicIconName} from '../public/icon-types.ts';
  import type {WebAdminSession} from './controller.ts';
  import {adminRoleActions,adminRoleIntro,dashboardTasks} from './admin-role-workflows.ts';
  import {adminOrganizationsFor} from './admin-organization.ts';
  import {workspaceLinkReload} from './workspace-navigation.ts';
  import {firstTask,priorityContext,priorityScope,restorePriority,savePriority} from './workboard-priority.ts';
  import {academyCoachWeek} from './academy-schedule.ts';
  import {readReviews,writeReviews} from './daily-workspace.ts';
  import PublicIcon from '../public/PublicIcon.svelte';

  let {user,expiresAt='',today=academyCoachWeek().start}:{user:WebAdminSession['user'];expiresAt?:string;today?:string}=$props();
  const tasks=$derived(dashboardTasks(user,adminRoleActions(user)));
  const context=$derived(priorityContext(user,expiresAt,tasks));
  let preference=$state<{context:string;scope:string;id:string}|null>(null);
  const selected=$derived(preference?.context===context?preference.id:'');
  const actions=$derived(firstTask(tasks,selected));
  let editing=$state(false);
  $effect(()=>{
    const current=context,allowed=tasks;
    let active=true;
    preference=null;
    editing=false;
    void priorityScope(current).then(scope=>{
      if(active)preference={context:current,scope,id:restorePriority(scope,allowed)};
    });
    return ()=>{active=false;};
  });
  function choose(id:string) {
    if(preference?.context!==context)return;
    preference.id=savePriority(preference.scope,tasks,id);
  }
  let reviewing=$state(false);
  let review=$state<{context:string;day:string;ids:string[]}|null>(null);
  const reviewed=$derived(review?.context===context&&review.day===today?review.ids:[]);
  type ReviewFilter='all'|'pending'|'reviewed';
  let reviewFilter=$state<ReviewFilter>('all');
  let shortcuts=$state<HTMLUListElement>();
  const visibleActions=$derived(!reviewing||reviewFilter==='all'?actions:
    actions.filter(action=>reviewed.includes(action.id)===(reviewFilter==='reviewed')));
  $effect(()=>{
    const current=context,day=today,scope=preference?.scope;
    review=preference?.context===current&&scope!==undefined?
      {context:current,day,ids:readReviews(scope,day,tasks)}:null;
    reviewing=false;
    reviewFilter='all';
  });
  async function toggleReview(id:string,index:number){
    if(!review||review.context!==context||review.day!==today||preference?.context!==context)return;
    review.ids=reviewed.includes(id)?reviewed.filter(value=>value!==id):[...reviewed,id];
    writeReviews(preference.scope,today,tasks,review.ids);
    if(reviewFilter==='all')return;
    // The activated button has left the filtered list. Keep the keyboard in this workboard.
    await tick();
    const buttons=shortcuts?.querySelectorAll<HTMLButtonElement>('.review-task');
    if(buttons?.length)buttons[Math.min(index,buttons.length-1)].focus();
    else shortcuts?.querySelector('button')?.focus();
  }
  let descriptions=$state(false);
  const assigned=$derived(adminOrganizationsFor(user).map(id=>
    id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'));
  const icons: Record<string, PublicIconName> = {
    'first-team':'trophy',
    attendance:'users','family-reports':'mail','academy-methodology':'academy','site-finance':'scale',
    'supplier-bills':'file','supplier-payments':'clock',vat:'scale','pos-install':'download',
    campaigns:'zap',media:'eye','fan-reels':'play',published_fixtures:'trophy',registrations:'file',groups:'users',schedule:'calendar',drills:'target',
    assigned_groups:'calendar',territories:'pin',staff:'user',payabl:'scale',registers:'bag',
    communications:'mail',announcements:'bell',leads:'phone',pages:'pencil',news:'news',
    hub_editorial:'academy',sponsors:'heart',users:'lock',onboarding:'info',club:'shield'
  };
</script>

<section class="admin-role-workboard" data-testid="admin-role-workboard"
  aria-label="Επιτρεπόμενες εργασίες" data-role={user.role}>
  <header class="admin-workboard-header">
    <h2 class="admin-section-target" id="overview-actions" tabindex="-1">Γρήγορες ενέργειες</h2>
    {#if actions.length>0}
      <button type="button" class="task-help" aria-expanded={reviewing} aria-controls="admin-actions"
        disabled={!review} onclick={()=>{reviewFilter='all';reviewing=!reviewing;}}>
        Έλεγχος ημέρας{reviewed.length?' · '+reviewed.length+'/'+tasks.length:''}
      </button>
      <button type="button" class="task-help" aria-pressed={descriptions} aria-controls="admin-actions"
        onclick={()=>descriptions=!descriptions} data-testid="admin-action-hints">
        <PublicIcon name="info" size={17}/> Περιγραφές
      </button>
      {#if actions.length>1}
        <button type="button" class="task-help" aria-expanded={editing} aria-controls="admin-task-priority"
          disabled={!preference} onclick={()=>editing=!editing}>
          <PublicIcon name="pin" size={16}/> Πρώτη ενέργεια
        </button>
      {/if}
    {/if}
  </header>
  {#if actions.length>1}
    <div class="priority" id="admin-task-priority" hidden={!editing}>
      <label for="workboard-choice">Ποια ενέργεια θέλεις πρώτη σε αυτή την καρτέλα;</label>
      <select id="workboard-choice" value={selected} onchange={event=>choose(event.currentTarget.value)}>
        <option value="">Προεπιλογή ρόλου</option>
        {#each tasks as task (task.id)}
          <option value={task.id}>{task.title}</option>
        {/each}
      </select>
      <button type="button" class="task-help" disabled={!selected} onclick={()=>choose('')}>Επαναφορά</button>
      <span role="status">Πρώτη στη λίστα · {actions[0].title}</span>
    </div>
  {/if}
  {#if actions.length>0}
    {#if reviewing}
      <div class="daily-review" data-testid="admin-daily-review">
        <AdminProgress label="Σημερινός προσωπικός έλεγχος" value={reviewed.length} total={tasks.length}/>
        <span role="status">{reviewed.length===tasks.length?'Ολοκλήρωσες τον σημερινό έλεγχο':'Απομένουν για έλεγχο · '+(tasks.length-reviewed.length)}</span>
        <AdminFilterBar label="Προσωπική λίστα" selected={reviewFilter} onSelect={id=>reviewFilter=id}
          items={[{id:'all',label:'Όλες',count:tasks.length},
            {id:'pending',label:'Εκκρεμούν',count:tasks.length-reviewed.length},
            {id:'reviewed',label:'Ελέγχθηκαν',count:reviewed.length}] as const}/>
        <span>Μόνο για σήμερα σε αυτή την καρτέλα. Οι επιλογές σου δεν αλλάζουν τα στοιχεία του συλλόγου.</span>
      </div>
    {/if}
    <ul bind:this={shortcuts} class="admin-workboard-actions" id="admin-actions" class:expanded={descriptions} data-testid="admin-role-action-list">
      {#each visibleActions as action,index (action.id)}
        <li>
          <a class="admin-workboard-action" href={action.href} data-sveltekit-reload={workspaceLinkReload(action.href)||undefined}
            title={action.description} data-testid={'admin-role-action-'+action.id}>
            <span class="action-glyph"><PublicIcon name={icons[action.id]??'arrow'} size={21}/></span>
            <strong>{action.title}</strong>
            <span class="action-arrow"><PublicIcon name="arrow" size={16}/></span>
            {#if descriptions}<span class="task-hint">{action.description}</span>{/if}
          </a>
          {#if reviewing}
            <button type="button" class="review-task" aria-pressed={reviewed.includes(action.id)}
              aria-label={'Έλεγχος · '+action.title} onclick={()=>void toggleReview(action.id,index)}>
              {reviewed.includes(action.id)?'✓ Ελέγχθηκε':'Για έλεγχο'}
            </button>
          {/if}
        </li>
      {:else}
        <li class="review-empty">
          <span>{reviewFilter==='pending'?'Δεν εκκρεμεί άλλη ενέργεια.':'Δεν έχεις ελέγξει κάποια ενέργεια ακόμη.'}</span>
          <button type="button" class="task-help" onclick={()=>{reviewFilter='all';void tick().then(()=>shortcuts?.querySelector('a')?.focus());}}>Εμφάνιση όλων</button>
        </li>
      {/each}
    </ul>
  {:else}
    <div class="admin-workboard-notice" role="status" data-testid="admin-role-no-assigned-actions">
      {#if assigned.length===0}
        Δεν έχει οριστεί οργανισμός. Ζήτησε πρόσβαση από τον Super Admin.
      {:else}
        Δεν υπάρχουν διαθέσιμες ενέργειες. Έλεγξε τις αναθέσεις σου.
      {/if}
    </div>
  {/if}
  {#if descriptions && actions.length}
    <p class="role-hint">{adminRoleIntro(user.role)}</p>
  {/if}
  <a class="assignments" href="/admin/profile#access" data-testid="admin-workboard-access">
    <PublicIcon name="user" size={16}/> Οι αναθέσεις μου
    {#if assigned.length}<span>{assigned.join(' · ')}</span>{/if}
  </a>
</section>

<style>
  .role-hint {margin:0;color:var(--admin-muted);font-size:.875rem;line-height:1.5;}
  .admin-role-workboard { display:grid; min-width:0; gap:8px; }
  .admin-workboard-header { display:flex; align-items:center; justify-content:space-between; flex-wrap:wrap; gap:0 12px; }
  .admin-workboard-header h2 { margin:0; font:650 1.125rem/1.35 var(--admin-type); }
  .admin-workboard-header .task-help:first-of-type { margin-inline-start:auto; }
  .priority:not([hidden]) {
    display:flex; flex-wrap:wrap; align-items:center; gap:6px 12px; padding:12px;
    border:1px solid var(--admin-line); border-radius:var(--admin-radius); background:var(--admin-surface);
  }
  .priority label,.priority span { flex-basis:100%; font-size:.875rem; overflow-wrap:anywhere; }
  .priority span { color:var(--admin-muted); }
  .priority select {
    flex:1 1 14rem; min-width:0; max-width:100%; min-height:44px; padding:6px 10px;
    font:inherit; border:1px solid var(--admin-line); border-radius:6px; background:var(--admin-elevated); color:var(--admin-text);
  }
  .priority select:focus-visible { outline:2px solid var(--admin-gold); outline-offset:2px; }
  .task-help:disabled { opacity:.65; cursor:default; }
  .task-help,.assignments { display:inline-flex; align-items:center; gap:6px; min-height:44px; font-size:.875rem; font-weight:550; }
  .task-help { padding:6px 9px; border:1px solid transparent; background:transparent; color:var(--admin-muted); }
  .task-help[aria-pressed=true],.task-help[aria-expanded=true] { border-color:var(--admin-accent-border); color:var(--admin-gold); background:var(--admin-tint); }
  .assignments { justify-self:start; flex-wrap:wrap; color:var(--admin-muted); text-decoration:none; }
  .assignments span { color:var(--admin-text); }
  .assignments:focus-visible,.task-help:focus-visible { outline:2px solid var(--admin-gold); outline-offset:2px; }
  .assignments:hover,.task-help:hover { color:var(--admin-gold); }
  .admin-workboard-actions {
    display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,9.25rem),1fr));
    gap:10px; padding:0; margin:0; list-style:none;
  }
  .admin-workboard-actions li { display:grid; min-width:0; grid-template-rows:1fr auto; }
  .daily-review { display:grid; gap:8px; padding-block:4px; color:var(--admin-muted); font-size:.875rem; line-height:1.45; }
  .admin-workboard-actions li.review-empty { grid-column:1/-1; display:flex; flex-wrap:wrap; align-items:center; gap:8px; }
  .review-empty button { color:var(--admin-accent); text-decoration:underline; }
  .review-task { min-height:44px; margin-top:4px; padding:4px; font:600 .8125rem var(--admin-type); border:1px solid var(--admin-line); border-radius:var(--admin-radius); background:var(--admin-surface); color:var(--admin-muted); overflow-wrap:anywhere; cursor:pointer; }
  .review-task[aria-pressed=true] { color:var(--admin-gold); background:var(--admin-tint); }
  .review-task:focus-visible { outline:2px solid var(--admin-gold); outline-offset:2px; }
  .admin-workboard-action {
    display:grid; grid-template-columns:1fr auto; gap:8px 4px; padding:12px;
    background:var(--admin-surface); border:1px solid var(--admin-line); border-radius:var(--admin-radius);
    text-decoration:none; overflow-wrap:anywhere; align-content:start;
  }
  .action-glyph { display:grid; place-items:center; width:32px; height:32px; border-radius:var(--admin-radius); background:var(--admin-tint); }
  .action-arrow { grid-area:1/2; align-self:center; color:var(--admin-muted); }
  .admin-workboard-action strong { grid-column:1/-1; color:var(--admin-text); font:600 .9375rem/1.35 var(--admin-type); }
  .task-hint { grid-column:1/-1; color:var(--admin-muted); font:400 .875rem/1.45 var(--admin-type); }
  .admin-workboard-actions li:first-child a { background:var(--admin-tint); border-color:var(--admin-accent-border); }
  .admin-workboard-actions li:first-child .action-glyph { background:var(--admin-gold); color:var(--admin-ink); }
  .admin-workboard-actions li:first-child .action-arrow { color:var(--admin-gold); }
  .admin-workboard-action:is(:hover, :focus-visible) { border-color:var(--admin-accent-border); background:var(--admin-soft); }
  .admin-workboard-action:is(:hover, :focus-visible) .action-arrow { color:var(--admin-gold); transform:translateX(2px); }
  .admin-workboard-notice {
    margin:0; padding:16px; border:1px dashed var(--admin-border);
    color:var(--admin-muted); border-radius:var(--admin-radius); font-size:.875rem;
  }
  .admin-workboard-actions:not(:has(li:nth-child(3))) .admin-workboard-action {
    grid-template-columns:auto 1fr auto; align-items:center; gap:10px; min-height:68px; align-content:center;
  }
  .admin-workboard-actions:not(:has(li:nth-child(3))) strong { grid-column:2; font-size:1rem; }
  .admin-workboard-actions:not(:has(li:nth-child(3))) .action-arrow { grid-column:3; }
  .admin-workboard-actions.expanded { grid-template-columns:repeat(auto-fit,minmax(min(100%,18rem),1fr)); }
  .admin-workboard-actions.expanded .admin-workboard-action { align-content:start; }
  @media (min-width:601px) and (max-width:1250px) {
    .admin-workboard-actions:not(.expanded):has(li:nth-child(5)) { grid-template-columns:repeat(3,minmax(0,1fr)); }
  }
  .admin-role-workboard[data-role=coach] .admin-workboard-actions:not(.expanded):has(li:nth-child(4):last-child) {
    grid-template-columns:repeat(2,minmax(0,1fr));
  }
  @media (max-width:600px) {
    .admin-workboard-actions { grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
    .admin-workboard-actions.expanded,.admin-workboard-actions:not(:has(li:nth-child(3))) { grid-template-columns:1fr; }
    .admin-workboard-actions:not(:has(li:nth-child(3))) .admin-workboard-action { min-height:58px; }
    .admin-workboard-actions li:last-child:nth-child(odd) { grid-column:1/-1; }
    .admin-workboard-action { gap:6px; padding:9px; }
    .admin-workboard-action strong { font-size:.875rem; }
    .action-glyph { width:28px; height:28px; }
    .admin-workboard-header h2 { font-size:1rem; }
    .task-help,.assignments { font-size:.8125rem; }
  }
  /* Shortcuts stay compact. Descriptions keep the existing full-width rows. */
  @media (min-width:376px) and (max-width:600px) {
    .admin-workboard-actions:not(.expanded):is(:has(li:nth-child(6)),:has(li:nth-child(3):last-child)) {
      grid-template-columns:repeat(3,minmax(0,1fr));
    }
    .admin-workboard-actions:not(.expanded):has(li:nth-child(3):last-child) li:last-child { grid-column:auto; }
    .admin-workboard-actions:not(.expanded):has(li:nth-child(3)) .admin-workboard-action {
      grid-template-columns:minmax(0,1fr);
      place-items:center;
      align-content:center;
      gap:6px;
      min-height:82px;
      text-align:center;
      padding:8px 6px;
    }
    .admin-workboard-actions:not(.expanded):has(li:nth-child(3)) strong {
      font:600 .875rem/1.2 var(--admin-display);
      text-wrap:balance;
    }
    .admin-workboard-actions:not(.expanded):has(li:nth-child(3)) .action-arrow {display:none}
  }
  @media (prefers-reduced-motion:no-preference) {
    .admin-workboard-action, .action-arrow { transition:background-color .16s ease, border-color .16s ease, transform .16s ease; }
  }
</style>
