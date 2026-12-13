<script lang="ts">
  import type {MobileCalendarResponses} from '../calendar.ts';
  import MobileIcon from './MobileIcon.svelte';
  import {matchAvailability,matchRosterSummary,filterMatchRoster,type MatchRosterFilter} from '../match-preparation.ts';
  let {responses,loadingMore=false,busy=false,onRefresh,onLoadMore}:{
    responses:MobileCalendarResponses;loadingMore?:boolean;busy?:boolean;
    onRefresh:()=>boolean|void|Promise<unknown>;onLoadMore:()=>boolean|void|Promise<unknown>;
  }=$props();
  let filter=$state<MatchRosterFilter>('all'),search=$state('');
  let searchBox:HTMLInputElement;
  function clear(){
    search='';filter='all';searchBox.focus();
  }
  const categories=[
    {id:'going',label:'Διαθέσιμοι'},
    {id:'maybe',label:'Ίσως'},
    {id:'not_going',label:'Μη διαθέσιμοι'},
    {id:'unanswered',label:'Χωρίς απάντηση'}
  ] as const;
  const summary=$derived(matchRosterSummary(responses.players));
  const visible=$derived(filterMatchRoster(responses.players,filter,search.trim().replace(/^#(?=\d)/,'')));
  const answered=$derived(summary.total-summary.counts.unanswered);
  const partial=$derived(responses.next_offset!==null||loadingMore);
  function label(status:MatchRosterFilter){
    return categories.find(item=>item.id===status)?.label??'Όλοι';
  }
</script>

<section class="preparation" aria-label="Προετοιμασία αγώνα" data-testid="mobile-match-preparation">
  <header>
    <div><h4>Διαθεσιμότητα για τον αγώνα</h4>
      <p>{partial?'Μερικός κατάλογος':'Κατάλογος παικτών'} · {summary.total} {partial?'φορτωμένοι':'παίκτες'}</p>
    </div>
    <button type="button" disabled={busy||loadingMore} onclick={()=>void onRefresh()}>Ανανέωση</button>
  </header>
  {#if summary.total}
    <div class="coverage">
      <span>Έχουν απαντήσει</span>
      <strong>{answered} / {summary.total}</strong>
      <progress aria-label="Απαντήσεις στον φορτωμένο κατάλογο" value={answered} max={summary.total}></progress>
    </div>
  {/if}
  {#if partial}<p class="hint" role="status">Οι αριθμοί και η αναζήτηση αφορούν μόνο τους φορτωμένους παίκτες.</p>{/if}
  <div class="summary" role="group" aria-label="Φίλτρα διαθεσιμότητας">
    {#each categories as category (category.id)}
      <button type="button" aria-pressed={filter===category.id} onclick={()=>filter=filter===category.id?'all':category.id}>
        <strong>{summary.counts[category.id]}</strong><span>{category.label}</span>
      </button>
    {/each}
  </div>
  <label class="search">Αναζήτηση στον κατάλογο
    <input type="search" bind:this={searchBox} bind:value={search} placeholder="Όνομα, θέση ή #αριθμός" maxlength="120"/>
  </label>
  <div class="list-heading">
    <span role="status">{label(filter)} · {visible.length} / {summary.total}</span>
    {#if filter!=='all'||search}<button type="button" onclick={clear}>Καθαρισμός</button>{/if}
  </div>
  {#if visible.length}
    <ul>{#each visible as player (player.id)}
      <li>
        {#if Number(player.number)>0}<span class="number">#{player.number}</span>{/if}
        <div class="player-details"><strong>{player.name}</strong>
        {#if player.position}<small>{player.position}</small>{/if}</div>
        <span class="availability-label" data-status={matchAvailability(player.status)} title={label(matchAvailability(player.status))}>{#if player.status==='going' || player.status==='not_going'}<span class="rsvp-sr-only">{label(matchAvailability(player.status))}</span><MobileIcon name={player.status==='going'?'check':'close'} size={20}/>{:else}{label(matchAvailability(player.status))}{/if}</span>
      </li>
    {/each}</ul>
  {:else}
    <p>{partial?'Δεν βρέθηκαν παίκτες στον φορτωμένο κατάλογο.':summary.total?'Δεν υπάρχουν παίκτες στο επιλεγμένο φίλτρο.':'Δεν υπάρχουν παίκτες στον κατάλογο.'}</p>
  {/if}
  {#if responses.next_offset!==null}
    <button class="more" type="button" disabled={busy||loadingMore} onclick={()=>void onLoadMore()}>{loadingMore?'Φόρτωση…':'Φόρτωση περισσότερων παικτών'}</button>
  {/if}
  <p class="hint">Οι δηλώσεις συμμετοχής δεν αποτελούν επιλογή αποστολής, ενδεκάδας ή καταγραφή παρουσίας.</p>
</section>
<style>
  .preparation{container-type:inline-size;display:grid;grid-template-columns:minmax(0,1fr);gap:10px;min-width:0;color:var(--lf-text);font-size:14px;overflow-wrap:anywhere;border-top:2px solid var(--lf-accent);padding-top:10px}
  header,.list-heading{display:flex;justify-content:space-between;align-items:center;gap:8px;flex-wrap:wrap}
  h4{font-size:17px;margin:0}p{margin:2px 0;line-height:1.45}.hint,header p,small{font-size:13px;color:var(--lf-muted)}
  .coverage{display:grid;grid-template-columns:1fr auto;align-items:center;gap:6px;padding:10px 12px;background:#1a1917}
  .coverage strong{color:var(--lf-accent)}
  progress{grid-column:1/-1;width:100%;height:6px;accent-color:var(--lf-accent)}
  button,input{min-height:44px;min-width:0;border:1px solid #444;border-radius:4px;background:#151515;color:var(--lf-text);padding:8px;font:inherit}
  button{cursor:pointer;color:var(--lf-accent);font-weight:700}button:disabled{opacity:.55;cursor:default}
  button:focus-visible,input:focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  .summary{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:7px}
  .summary button{display:grid;text-align:left;gap:4px;overflow-wrap:anywhere;align-content:start;color:var(--lf-text)}
  .summary button[aria-pressed=true]{border-color:var(--lf-accent);background:var(--lf-accent);color:#111}
  .summary strong{font-size:21px;font-variant-numeric:tabular-nums;line-height:1}
  .summary button[aria-pressed=false] strong,.number{color:var(--lf-accent)}
  .summary span{font-size:13px}.search{display:grid;gap:6px}.search input{width:100%;box-sizing:border-box;font-size:16px;background:#090909}
  .list-heading span{color:var(--lf-muted)}ul{list-style:none;padding:0;margin:0;display:grid}
  li{display:flex;align-items:center;gap:9px;border-top:1px solid var(--lf-line);padding:10px 0}
  .number{font-weight:700;font-variant-numeric:tabular-nums;min-width:30px}
  .player-details{display:grid;gap:3px;min-width:0}
  .availability-label{display:flex;align-items:center;justify-content:flex-end;margin-left:auto;max-width:34%;font-size:13px;color:var(--lf-muted);text-align:right}
  .availability-label[data-status=going]{color:#34d399}.availability-label[data-status=maybe]{color:var(--lf-accent)}.availability-label[data-status=not_going]{color:#f87171}
  .more{width:100%;border-color:var(--lf-accent)}
  .rsvp-sr-only{position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%);white-space:nowrap}
  @container (min-width:490px){.summary{grid-template-columns:repeat(4,minmax(0,1fr))}}
</style>
