<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {CoachFeedbackTarget} from '../coach-feedback-composer.ts';
  import type {CoachPlayerGoal,CoachGoalOwner} from '../coach-player-goals.ts';
  import MobileIcon from './MobileIcon.svelte';
  import './mobile-theme.css';

  let {controller,onOpenFeedback}:{
    controller:MobileAuthController;
    onOpenFeedback:()=>void|Promise<void>;
  }=$props();
  let targets=$state<CoachFeedbackTarget[]>([]);
  let search=$state('');
  let selectedOrganization=$state<CoachFeedbackTarget['organization_id'] | 'all'>('all');
  let loading=$state(true);
  let error=$state<string|null>(null);
  let alive=false,revision=0,goalRevision=0;
  let goalKey=$state('');
  let goals=$state<CoachPlayerGoal[]>([]);
  let goalsBusy=$state(false);
  let goalsError=$state<string|null>(null);
  const key=(target:CoachFeedbackTarget)=>target.organization_id+':'+target.id;
  const organizationName=(target:Pick<CoachFeedbackTarget,'organization_id'>)=>
    target.organization_id==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα';
  const normalized=(value:string)=>value.normalize('NFD')
    .replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR').replace(/ς/g,'σ');
  const scopes=$derived([...new Set(targets.map(target=>target.organization_id))].sort().map(organization_id=>({
    id:organization_id, name:organizationName({organization_id}),
    count:targets.filter(target=>target.organization_id===organization_id).length
  })));
  function selectOrganization(organization:typeof selectedOrganization){
    if(selectedOrganization===organization)return;
    selectedOrganization=organization;
    goalRevision++;goalKey='';goals=[];goalsBusy=false;goalsError=null;
  }
  const searchTerms=$derived(normalized(search.trim()).split(/\s+/).filter(Boolean));
  const visibleTargets=$derived(targets.filter(target=>{
    const label=normalized(target.name+' '+organizationName(target));
    return (selectedOrganization==='all'||target.organization_id===selectedOrganization) && searchTerms.every(term=>label.includes(term));
  }));
  const goalCategory:Record<CoachPlayerGoal['category'],string>={
    general:'Γενικός',physical:'Φυσική κατάσταση',technical:'Τεχνική',
    tactical:'Τακτική',mental:'Πνευματική ανάπτυξη',social:'Ομαδικότητα'
  };
  async function showGoals(target:CoachFeedbackTarget){
    const selected=key(target),request=++goalRevision;
    if(goalKey===selected){goalKey='';goals=[];goalsBusy=false;goalsError=null;return;}
    goalKey=selected;goals=[];goalsBusy=true;goalsError=null;
    try{
      const data=await controller.getCoachPlayerGoals(
        target.organization_id as CoachGoalOwner,target.id);
      if(alive&&request===goalRevision&&goalKey===selected)goals=data.goals;
    }catch{
      if(alive&&request===goalRevision&&goalKey===selected)
        goalsError='Δεν υπάρχει επιβεβαιωμένη πρόσβαση στους στόχους αυτού του παίκτη.';
    }finally{
      if(alive&&request===goalRevision&&goalKey===selected)goalsBusy=false;
    }
  }
  onMount(()=>{
    alive=true;void refresh();
    return()=>{alive=false;revision++;goalRevision++;targets=[];goals=[];};
  });
  async function refresh(){
    const request=++revision;
    targets=[];loading=true;error=null;
    goalRevision++;goalKey='';goals=[];goalsBusy=false;goalsError=null;
    try{
      const result=await controller.getCoachFeedbackTargets();
      if(!alive||request!==revision)return;
      targets=result.items;
      if(selectedOrganization!=='all' && !targets.some(target=>target.organization_id===selectedOrganization)) selectOrganization('all');
    }catch{
      if(alive&&request===revision)error='Δεν είναι διαθέσιμος ο επαληθευμένος κατάλογος παικτών.';
    }finally{if(alive&&request===revision)loading=false;}
  }
</script>
<section class="targets" data-testid="coach-home-feedback-targets" aria-labelledby="coach-roster-heading">
  <header class="heading">
    <div><p class="eyebrow">ΠΡΟΠΟΝΗΤΙΚΗ ΠΕΡΙΟΧΗ</p><h1 id="coach-roster-heading">Ρόστερ</h1></div>
    <button type="button" class="refresh" aria-label="Ανανέωση καταλόγου παικτών" title="Ανανέωση καταλόγου παικτών" data-testid="coach-player-directory-refresh" disabled={loading} onclick={()=>void refresh()}><MobileIcon name="refresh" size={17}/></button>
  </header>
  <p class="hint">Επίλεξε παίκτη για να δεις τους στόχους του.</p>
  <nav class="roster-tabs" aria-label="Ενότητες προπονητή">
    <span aria-current="page">Ρόστερ</span>
    <a href="/app?tab=calendar">Πρόγραμμα</a>
    <button type="button" data-testid="coach-player-directory-feedback" onclick={()=>void onOpenFeedback()}>Ιδιωτική ανατροφοδότηση</button>
  </nav>
  {#if loading}
    <p class="state" role="status">Επαλήθευση αναθέσεων…</p>
  {:else if error}
    <p class="state error" role="alert">{error}</p>
  {:else if targets.length===0}
    <p class="state">Δεν υπάρχουν αυτή τη στιγμή επιτρεπόμενοι παραλήπτες.</p>
  {:else}
    {#if scopes.length===1}
      <div class="scope-card"><strong>{scopes[0].name}</strong><small>{targets.length} {targets.length===1?'παίκτης':'παίκτες'}</small></div>
    {:else}
      <div class="scope-options" role="group" aria-label="Οργανισμός παικτών">
        <button type="button" aria-pressed={selectedOrganization==='all'} onclick={()=>selectOrganization('all')}>Όλοι ({targets.length})</button>
        {#each scopes as scope (scope.id)}
          <button type="button" aria-pressed={selectedOrganization===scope.id} onclick={()=>selectOrganization(scope.id)}>{scope.name} ({scope.count})</button>
        {/each}
      </div>
    {/if}
    <label class="directory-search">
      <MobileIcon name="search" size={16}/>
      <span class="visually-hidden">Αναζήτηση παικτών</span>
      <input type="search" bind:value={search} autocomplete="off" data-testid="coach-player-directory-search" placeholder="Αναζήτηση παίκτη ή ομάδας" />
    </label>
    <p class="state" class:visually-hidden={!search.trim() && selectedOrganization==='all'} role="status">
      {visibleTargets.length ? `Παίκτες: ${visibleTargets.length} / ${targets.length}` : 'Δεν βρέθηκαν παίκτες για αυτή την αναζήτηση.'}
    </p>
    {#if visibleTargets.length}
      <ul class="directory-list">
        {#each visibleTargets as target (target.organization_id+':'+target.id)}
          <li class="player-row">
            <button type="button" class="goal-toggle"
              data-testid="coach-player-goals-toggle" disabled={loading}
              aria-expanded={goalKey===key(target)}
              onclick={()=>void showGoals(target)}>
              <span class="avatar" aria-hidden="true"><MobileIcon name="user" size={18}/></span>
              <span class="player-name"><strong>{target.name}</strong><small>{organizationName(target)}</small></span>
              <span class="action">{goalKey===key(target)?'Κλείσιμο στόχων':'Στόχοι ανάπτυξης'}</span>
              <span class="chevron"><MobileIcon name="chevron" size={16}/></span>
            </button>
            {#if goalKey===key(target)}
              <div class="goal-summary" data-testid="coach-player-goal-summary">
                <p class="privacy-note">Προβολή μόνο · επαληθευμένοι στόχοι της ομάδας σου. Δεν εμφανίζονται αξιολογήσεις ή ιδιωτικές σημειώσεις.</p>
                {#if goalsBusy}
                  <p class="state" role="status">Επαλήθευση στόχων…</p>
                {:else if goalsError}
                  <p class="state error" role="alert">{goalsError}</p>
                {:else if goals.length===0}
                  <p class="state">Δεν υπάρχουν διαθέσιμοι στόχοι για προβολή.</p>
                {:else}
                  <ul class="goal-list">
                    {#each goals as goal (goal.id)}
                      <li class="goal-item">
                        <strong>{goal.title}</strong>
                        <small>{goalCategory[goal.category]} · {goal.status==='completed'?'Ολοκληρώθηκε':'Σε εξέλιξη'}
                          {goal.target_date?' · Έως '+goal.target_date:''}</small>
                        <label>Πρόοδος {goal.progress}%
                          <progress value={goal.progress} max="100"></progress>
                        </label>
                      </li>
                    {/each}
                  </ul>
                {/if}
              </div>
            {/if}
          </li>
        {/each}
      </ul>
    {/if}
  {/if}
</section>
<style>
  .targets {
    margin: 0 0 22px;
    color: var(--lf-text);
    font-family: var(--lf-body);
  }
  .heading { display:flex; align-items:flex-start; justify-content:space-between; gap:12px; }
  .eyebrow { margin:0 0 8px; color:var(--lf-accent); font-size:13px; line-height:1.45; }
  h1 { margin:0; font:700 16px/1.2 var(--lf-heading); }
  .hint, .state, .privacy-note { color:var(--lf-muted); font-size:13px; line-height:1.5; }
  .hint { margin:4px 0 16px; font-size:12px; line-height:1.45; }
  .visually-hidden { position:absolute; width:1px; height:1px; margin:-1px; padding:0; overflow:hidden; clip-path:inset(50%); white-space:nowrap; border:0; }
  .error { color:#ffb5af; }
  button, input { box-sizing:border-box; min-height:44px; font:inherit; }
  button { cursor:pointer; }
  button:disabled { cursor:wait; }
  .refresh { display:grid; place-items:center; width:44px; padding:0; background:none; border:0; color:var(--lf-accent); }
  .roster-tabs { display:flex; flex-wrap:wrap; gap:0 12px; margin:0 -16px 12px; padding:0 10px; border-bottom:1px solid var(--lf-line); }
  .roster-tabs :is(span,a,button) { display:inline-flex; align-items:center; min-height:44px; padding:0 6px; border:0; border-bottom:2px solid transparent; border-radius:0; background:none; color:var(--lf-muted); font:600 13px/1.5 var(--lf-heading); text-decoration:none; }
  .roster-tabs [aria-current] { color:var(--lf-accent); border-bottom-color:currentColor; }
  .scope-card,.scope-options button { border:1px solid var(--lf-line); border-radius:6px; background:#111; }
  .scope-card { display:grid; gap:2px; padding:8px 12px; border-color:color-mix(in srgb,var(--lf-accent) 28%,transparent); }
  .scope-card strong { font:600 14px/1.3 var(--lf-heading); }
  .scope-card small { color:var(--lf-muted); font-size:13px; }
  .scope-options { display:flex; flex-wrap:wrap; gap:6px; }
  .scope-options button { padding:6px 10px; color:var(--lf-text); }
  .scope-options button[aria-pressed='true'] { background:var(--lf-accent); border-color:var(--lf-accent); color:var(--lf-on-accent); }
  .directory-search { position:relative; display:flex; align-items:center; margin:12px 0; }
  .directory-search :global(svg) { position:absolute; inset-inline-start:12px; color:var(--lf-muted); pointer-events:none; }
  .directory-search input { width:100%; padding:8px 12px; padding-inline-start:38px; border:1px solid var(--lf-line); border-radius:5px; background:#111; color:var(--lf-text); }
  .directory-list, .goal-list { list-style:none; margin:0; padding:0; }
  .directory-list { display:grid; gap:8px; }
  .player-row { overflow:hidden; border:1px solid var(--lf-line); border-radius:8px; background:#101010; }
  .goal-toggle { display:grid; grid-template-columns:44px minmax(0,1fr) minmax(4rem,auto) 16px; align-items:center; gap:12px; width:100%; min-height:64px; padding:10px 12px; text-align:left; border:0; background:transparent; color:var(--lf-text); }
  .goal-toggle:focus-visible { outline:2px solid var(--lf-accent); outline-offset:-3px; }
  .goal-toggle:hover, .goal-toggle[aria-expanded='true'] { background: var(--lf-elevated); }
  .avatar {
    display: grid; place-items: center; width: 44px; height: 44px; border-radius: var(--lf-radius);
    background: var(--lf-elevated); color: var(--lf-muted);
  }
  .player-name { display: grid; gap: 1px; overflow-wrap: anywhere; }
  .player-name strong { font:700 16px/1.2 var(--lf-heading); }
  .player-name small, .goal-item small { color: var(--lf-muted); font-size: 12px; }
  .action { max-width:6rem; color:var(--lf-muted); font-size:12px; line-height:1.4; text-align:end; }
  .chevron { display: grid; color: var(--lf-accent); }
  .goal-toggle[aria-expanded='true'] .chevron { transform: rotate(180deg); }
  .goal-summary { padding: 0 12px 12px; border-inline-start: 2px solid var(--lf-accent); }
  .privacy-note { margin: 0; padding-top: 10px; }
  .goal-item { display: grid; gap: 4px; margin-top: 10px; overflow-wrap: anywhere; }
  .goal-item label { display: grid; gap: 4px; font-size: 12px; }
  .goal-item progress { width: 100%; height: 8px; accent-color: var(--lf-accent); }
  @media (max-width:359px) {
    .goal-toggle { grid-template-columns:40px minmax(0,1fr) minmax(3.5rem,4.25rem) 14px; gap:8px; padding:8px; }
    .avatar { width:40px; height:40px; }
  }
  @media (prefers-reduced-motion: no-preference) {
    .goal-toggle { transition: background-color 140ms ease; }
    .chevron { transition: transform 140ms ease; }
  }
</style>
