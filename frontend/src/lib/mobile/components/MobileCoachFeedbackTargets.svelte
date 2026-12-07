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
  let loading=$state(true);
  let error=$state<string|null>(null);
  let alive=false,revision=0,goalRevision=0;
  let goalKey=$state('');
  let goals=$state<CoachPlayerGoal[]>([]);
  let goalsBusy=$state(false);
  let goalsError=$state<string|null>(null);
  const key=(target:CoachFeedbackTarget)=>target.organization_id+':'+target.id;
  const organizationName=(target:CoachFeedbackTarget)=>
    target.organization_id==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα';
  const normalized=(value:string)=>value.normalize('NFD')
    .replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR').replace(/ς/g,'σ');
  const searchTerms=$derived(normalized(search.trim()).split(/\s+/).filter(Boolean));
  const visibleTargets=$derived(targets.filter(target=>{
    const label=normalized(target.name+' '+organizationName(target));
    return searchTerms.every(term=>label.includes(term));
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
    }catch{
      if(alive&&request===revision)error='Δεν είναι διαθέσιμος ο επαληθευμένος κατάλογος παικτών.';
    }finally{if(alive&&request===revision)loading=false;}
  }
</script>
<section class="targets" data-testid="coach-home-feedback-targets" aria-labelledby="coach-home-players-heading">
  <div class="heading">
    <h2 id="coach-home-players-heading">Παίκτες για ανατροφοδότηση</h2>
    <button type="button" class="refresh" data-testid="coach-player-directory-refresh" disabled={loading} onclick={()=>void refresh()}>Ανανέωση</button>
  </div>
  <p class="hint">Παίκτες που σου έχουν ανατεθεί και μπορούν να λάβουν ιδιωτική ανατροφοδότηση.</p>
  {#if loading}
    <p class="state" role="status">Επαλήθευση αναθέσεων…</p>
  {:else if error}
    <p class="state error" role="alert">{error}</p>
  {:else if targets.length===0}
    <p class="state">Δεν υπάρχουν αυτή τη στιγμή επιτρεπόμενοι παραλήπτες.</p>
  {:else}
    <label class="directory-search">
      <span>Αναζήτηση παικτών</span>
      <input type="search" bind:value={search} autocomplete="off" data-testid="coach-player-directory-search" placeholder="Όνομα ή ομάδα" />
    </label>
    <p class="state" role="status">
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
    <button type="button" class="open" data-testid="coach-player-directory-feedback" onclick={()=>void onOpenFeedback()}>
      Ιδιωτική ανατροφοδότηση <MobileIcon name="arrow" size={18}/>
    </button>
  {/if}
</section>
<style>
  .targets {
    margin: 0 14px 22px;
    padding: clamp(14px, 3vw, 24px);
    border-top: 3px solid var(--lf-accent);
    background: var(--lf-surface);
    color: var(--lf-text);
    font-family: var(--lf-body);
  }
  .heading, .open { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
  h2 { margin: 0; font: 800 clamp(22px, 3vw, 30px)/1.08 var(--lf-heading); }
  .hint, .state, .privacy-note { color: var(--lf-muted); font-size: 13px; line-height: 1.5; }
  .error { color: #ffb5af; }
  button, input { box-sizing: border-box; min-height: 44px; font: inherit; }
  button { cursor: pointer; }
  button:disabled { cursor: wait; }
  .refresh { border: 0; padding: 0 4px; background: transparent; color: var(--lf-accent-bright); }
  .directory-search { display: grid; gap: 4px; margin: 16px 0 8px; }
  .directory-search span { color: var(--lf-text); font-size: 13px; font-weight: 600; }
  .directory-search input {
    width: 100%; padding: 8px 12px; border: 1px solid var(--lf-brand-edge);
    border-radius: var(--lf-radius); background: var(--lf-bg); color: var(--lf-text);
  }
  .directory-list, .goal-list { list-style: none; margin: 0; padding: 0; }
  .player-row { border-top: 1px solid var(--lf-line); }
  .player-row:last-child { border-bottom: 1px solid var(--lf-line); }
  .goal-toggle {
    display: grid; grid-template-columns: 36px minmax(0, 1fr) auto 16px;
    align-items: center; gap: 8px; width: 100%; min-height: 58px; padding: 7px 4px;
    text-align: left; border: 0; background: transparent; color: var(--lf-text);
  }
  .goal-toggle:hover, .goal-toggle[aria-expanded='true'] { background: var(--lf-elevated); }
  .avatar {
    display: grid; place-items: center; width: 36px; height: 36px; border-radius: var(--lf-radius);
    background: var(--lf-elevated); color: var(--lf-muted);
  }
  .player-name { display: grid; gap: 1px; overflow-wrap: anywhere; }
  .player-name strong { font-size: 15px; }
  .player-name small, .goal-item small { color: var(--lf-muted); font-size: 12px; }
  .action { color: var(--lf-muted); font-size: 12px; }
  .chevron { display: grid; color: var(--lf-accent); }
  .goal-toggle[aria-expanded='true'] .chevron { transform: rotate(180deg); }
  .goal-summary { padding: 0 12px 12px; border-inline-start: 2px solid var(--lf-accent); }
  .privacy-note { margin: 0; padding-top: 10px; }
  .goal-item { display: grid; gap: 4px; margin-top: 10px; overflow-wrap: anywhere; }
  .goal-item label { display: grid; gap: 4px; font-size: 12px; }
  .goal-item progress { width: 100%; height: 8px; accent-color: var(--lf-accent); }
  .open {
    width: 100%; margin-top: 16px; padding: 10px 12px; border: 0; border-radius: var(--lf-radius);
    background: var(--lf-accent); color: var(--lf-on-accent); font-weight: 700;
  }
  @media (max-width: 430px) {
    .goal-toggle { grid-template-columns: 36px minmax(0, 1fr) 16px; column-gap: 10px; row-gap: 0; }
    .avatar, .chevron { grid-row: span 2; }
    .player-name { grid-column: 2; }
    .action { grid-column: 2; grid-row: 2; }
    .chevron { grid-column: 3; grid-row: 1 / 3; }
  }
  @media (prefers-reduced-motion: no-preference) {
    .goal-toggle { transition: background-color 140ms ease; }
    .chevron { transition: transform 140ms ease; }
  }
</style>
