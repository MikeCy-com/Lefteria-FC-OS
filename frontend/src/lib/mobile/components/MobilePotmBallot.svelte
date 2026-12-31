<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {normalizeSearch} from '../../public/navigation.ts';
  import {positionLabel} from '../../player-position.ts';
  import type {MobileAuthController} from '../controller.ts';
  import type {PotmBallot,PotmBallotCandidate} from '../potm-ballot.ts';
  import {potmMonthLabel} from '../../public/potm.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import './mobile-theme.css';

  let {controller}:{controller:MobileAuthController}=$props();
  let ballot=$state<PotmBallot|null>(null);
  let candidates=$state<PotmBallotCandidate[]>([]);
  let draft=$state<string|null>(null);
  let confirmation=$state<'save'|'withdraw'|null>(null);
  let busy=$state(true),error=$state<string|null>(null),success=$state<string|null>(null);
  let alive=false,epoch=0;
  const id=$props.id();
  const currentName=$derived(candidates.find(p=>p.id===ballot?.my_vote_player_id)?.name??null);
  const selected=$derived(candidates.find(p=>p.id===draft)??null);
  const canSave=$derived(!!ballot?.voting_open&&!!selected&&draft!==ballot.my_vote_player_id&&!busy&&!confirmation);
  const canWithdraw=$derived(!!ballot?.voting_open&&ballot.my_vote_player_id!==null&&!busy&&!confirmation);
  let search=$state('');
  const term=$derived(normalizeSearch(search));
  const visible=$derived(candidates.filter(p=>!term||
    normalizeSearch(p.name+' #'+p.number+' '+(p.position?positionLabel(p.position):'')).includes(term)));
  let activation:HTMLButtonElement|null=null;
  async function review(action:'save'|'withdraw',button:HTMLButtonElement){
    if(action==='save'?!canSave:!canWithdraw)return;
    activation=button;confirmation=action;
    await tick();
    document.getElementById(id+'-confirm')?.focus();
  }
  async function cancelReview(){
    confirmation=null;
    await tick();
    activation?.focus();
  }

  onMount(()=>{
    alive=true;void refresh();
    return()=>{alive=false;epoch++;ballot=null;candidates=[];draft=null;confirmation=null;};
  });
  async function refresh(){
    const op=++epoch;
    busy=true;error=null;success=null;ballot=null;candidates=[];draft=null;confirmation=null;
    search='';
    try{
      const data=await controller.getPotmBallot();
      if(!alive||epoch!==op)return;
      const options=data.voting_open?await controller.getPotmCandidates(data.month_key):[];
      if(!alive||epoch!==op)return;
      ballot=data;candidates=options;draft=data.my_vote_player_id;
    }catch{
      if(alive&&epoch===op)error='Δεν επαληθεύτηκε η ψηφοφορία. Ανανέωσε για να προσπαθήσεις ξανά.';
    }finally{if(alive&&epoch===op)busy=false;}
  }
  async function submit(){
    if(!ballot?.voting_open||busy||!confirmation)return;
    const previous=ballot,choice=confirmation==='withdraw'?null:selected?.id;
    if(choice===undefined||choice===previous.my_vote_player_id)return;
    const op=++epoch;
    busy=true;confirmation=null;error=null;success=null;
    try{
      const updated=await controller.savePotmBallot(previous,choice);
      if(!alive||epoch!==op)return;
      ballot=updated;draft=updated.my_vote_player_id;search='';
      success=choice===null?'Η ψήφος σου αποσύρθηκε.':'Η ψήφος σου αποθηκεύτηκε.';
    }catch{
      if(!alive||epoch!==op)return;
      // The response may have been lost after a committed write. Do not retry
      // automatically or keep a stale revision available for a second submit.
      ballot=null;candidates=[];draft=null;
      error='Δεν επιβεβαιώθηκε η αλλαγή. Ανανέωσε την κατάσταση της ψήφου σου πριν ξαναπροσπαθήσεις.';
    }finally{
      if(alive&&epoch===op){
        busy=false;
        await tick();
        document.getElementById(id+'-outcome')?.focus();
      }
    }
  }
</script>

<section class="ballot-panel app-destination" data-testid="mobile-potm-ballot" aria-labelledby={id+'-title'}>
  <header class="app-workspace-heading">
    <h1 id={id+'-title'} class="shell-title">Παίκτης του μήνα</h1>
    {#if ballot}<p class="month" data-testid="mobile-potm-month">{potmMonthLabel(ballot.month_key)}</p>{/if}
    <p>Μία ψήφος ανά μήνα. Μπορείς να την αλλάξεις ή να την αποσύρεις όσο η ψηφοφορία είναι ανοικτή.</p>
  </header>
  <div class="toolbar">
    <a href="/app?tab=potm&view=results" data-testid="mobile-potm-results">Δημοσιευμένα αποτελέσματα</a>
    <button type="button" class="secondary" data-testid="mobile-potm-refresh" disabled={busy||!!confirmation} onclick={()=>void refresh()}>Ανανέωση</button>
  </div>
  {#if busy}<p role="status" data-testid="mobile-potm-loading">Γίνεται ασφαλής επαλήθευση…</p>{/if}
  {#if error}<p id={id+'-outcome'} tabindex="-1" class="error" role="alert" data-testid="mobile-potm-error">{error}</p>{/if}
  {#if success}<p id={id+'-outcome'} tabindex="-1" class="success" role="status" data-testid="mobile-potm-success">{success}</p>{/if}
  {#if ballot}
    <div class="current" data-testid="mobile-potm-current">
      <div>
        <h2>Η ψήφος μου</h2>
        <strong>{ballot.my_vote_player_id===null?'Δεν έχεις ενεργή ψήφο.':currentName??'Έχεις καταχωρημένη ψήφο.'}</strong>
      </div>
      {#if ballot.voting_open&&ballot.my_vote_player_id!==null}
        <button type="button" class="secondary" data-testid="mobile-potm-withdraw" disabled={!canWithdraw}
          onclick={event=>void review('withdraw',event.currentTarget)}>Απόσυρση ψήφου</button>
      {/if}
    </div>
    {#if !ballot.voting_open}
      <p class="notice" role="status" data-testid="mobile-potm-closed">Η ψηφοφορία δεν είναι ανοικτή. Μπορείς να δεις τα δημοσιευμένα αποτελέσματα.</p>
    {:else}
      {#if confirmation}
        <section class="confirm" aria-labelledby={id+'-confirm'} data-testid="mobile-potm-confirmation">
          <h2 id={id+'-confirm'} tabindex="-1">Επιβεβαίωση</h2>
          <p>{confirmation==='withdraw'?'Θέλεις να αποσύρεις την καταχωρημένη ψήφο σου;':'Επιβεβαιώνεις την ψήφο σου για '+(selected?.name??'')+';'}</p>
          <div class="toolbar">
            <button type="button" class="primary" data-testid="mobile-potm-confirm" onclick={()=>void submit()}>{confirmation==='withdraw'?'Απόσυρση ψήφου':'Υποβολή ψήφου'}</button>
            <button type="button" class="secondary" onclick={cancelReview}>Ακύρωση</button>
          </div>
        </section>
      {/if}
      {#if candidates.length}
        <div class="search">
          <label>Αναζήτηση παίκτη
            <input type="search" bind:value={search} disabled={busy||!!confirmation} placeholder="Όνομα, αριθμός ή θέση"/>
          </label>
          {#if search}<button type="button" class="secondary" disabled={busy||!!confirmation} onclick={()=>search=''}>Καθαρισμός</button>{/if}
        </div>
      {/if}
      <fieldset disabled={busy||confirmation!==null} class="choices">
        <legend>Επίλεξε ποδοσφαιριστή · {visible.length} από {candidates.length}</legend>
        {#each visible as player (player.id)}
          <label class="candidate" class:chosen={draft===player.id}>
            <input type="radio" name={id+'-candidate'} value={player.id} checked={draft===player.id}
              onchange={()=>{draft=player.id;success=null;}} data-testid={'mobile-potm-candidate-'+player.id}/>
            <span class="portrait">
              {#if player.imageUrl}<PublicImage src={player.imageUrl} alt=""/>{:else}<span aria-hidden="true">{player.number}</span>{/if}
            </span>
            <span class="details"><strong>{player.name}</strong><small>#{player.number}{player.position?' · '+positionLabel(player.position):''}</small>
              {#if player.id===ballot.my_vote_player_id}<small class="saved">Καταχωρημένη ψήφος</small>{/if}
            </span>
          </label>
        {:else}
          {#if candidates.length}<p>Δεν βρέθηκε παίκτης. Δοκίμασε άλλη αναζήτηση.</p>
          {:else}<p data-testid="mobile-potm-no-candidates">Δεν υπάρχουν διαθέσιμοι επιλέξιμοι ποδοσφαιριστές.</p>{/if}
        {/each}
      </fieldset>
      <div class="toolbar decision">
        {#if selected&&draft!==ballot.my_vote_player_id}
          <p>Νέα επιλογή · <strong>{selected.name}</strong><br/>Δεν έχει καταχωριστεί ακόμη.</p>
        {/if}
        <button type="button" class="primary" data-testid="mobile-potm-save" disabled={!canSave}
          onclick={event=>void review('save',event.currentTarget)}>{ballot.my_vote_player_id===null?'Υποβολή ψήφου':'Αλλαγή ψήφου'}</button>
      </div>
    {/if}
  {/if}
</section>

<style>
  .ballot-panel{max-width:1180px;color:var(--lf-text);overflow-wrap:anywhere}
  h2{font:700 19px/1.2 var(--lf-heading);margin:0 0 4px}p{margin:0;line-height:1.45}
  .app-workspace-heading .month,.saved,.success{color:var(--lf-accent-bright);font-weight:700}
  .month{text-transform:capitalize}
  .toolbar,.current,.search{display:flex;flex-wrap:wrap;gap:8px;align-items:center}
  .toolbar a,button,input[type=search]{min-height:44px;padding:10px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);text-decoration:none;box-sizing:border-box;font:inherit;font-weight:600;overflow-wrap:anywhere}
  .toolbar a,.secondary,input[type=search]{color:var(--lf-text);background:var(--lf-elevated)}
  .primary{color:var(--lf-bg);background:var(--lf-gold);border-color:var(--lf-gold)}
  button:disabled{opacity:.55}
  .current,.confirm,.decision{justify-content:space-between;padding:14px;background:var(--lf-surface);border:1px solid var(--lf-line);border-inline-start:3px solid var(--lf-accent)}
  .current h2,legend{color:var(--lf-muted);font:500 14px/1.4 var(--lf-body)}
  .current strong{font:700 21px/1.2 var(--lf-heading)}
  .notice,.confirm{background:var(--lf-accent-wash);padding:12px}
  .confirm .toolbar{margin-top:12px}
  .search{align-items:end}
  .search label{display:grid;min-width:0;flex:1 1 190px;font-size:14px;gap:6px}
  .search input{width:100%;min-width:0;font-size:16px}
  .search input::placeholder{color:var(--lf-muted);opacity:1}
  .choices{margin:0;padding:0;border:0;min-width:0;display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,238px),1fr));gap:8px}
  legend{margin-bottom:8px}
  .candidate{display:grid;grid-template-columns:44px minmax(0,1fr) 22px;align-items:center;gap:10px;padding:10px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);min-width:0;background:var(--lf-surface);cursor:pointer}
  .candidate.chosen{border-color:var(--lf-accent);background:var(--lf-accent-wash)}
  .candidate:focus-within,:is(button,a,input[type=search]):focus-visible{outline:2px solid var(--lf-accent-bright);outline-offset:2px}
  input[type=radio]{grid-column:3;grid-row:1;accent-color:var(--lf-gold);width:18px;height:18px;margin:0}
  .portrait{display:grid;place-items:center;width:44px;height:44px;overflow:hidden;background:var(--lf-bg);color:var(--lf-accent-bright);font:700 22px/1 var(--lf-heading)}
  .portrait :global(img){width:100%;height:100%;object-fit:cover}
  .details{min-width:0;display:grid;gap:2px}
  .details small:not(.saved){color:var(--lf-muted)}
  .decision{border-inline-start-color:var(--lf-line)}
  .decision button{flex:1;max-width:320px}
  [tabindex="-1"]{scroll-margin-block:110px}
  .error{border:1px solid var(--lf-line);background:var(--lf-surface);padding:12px}
</style>
