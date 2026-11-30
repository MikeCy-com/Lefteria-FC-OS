<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MatchdayAward} from '../matchday.ts';
  let {controller}:{controller:MobileAuthController}=$props();
  let items=$state<MatchdayAward[]>([]),selected=$state<MatchdayAward|null>(null);
  let busy=$state(true),error=$state(''),hasMore=$state(false);
  let alive=false,generation=0;
  async function load(append=false){
    const sequence=++generation;busy=true;error='';
    if(!append){items=[];selected=null;hasMore=false;}
    try{
      const data=await controller.getMatchdayAwards(append?items.length:0);
      if(!alive||sequence!==generation)return;
      const combined=append?[...items,...data.items]:data.items;
      if(new Set(combined.map(x=>x.organization_id+':'+x.match_id+':'+x.player_id)).size!==combined.length)
        throw Error('Η λίστα βραβείων άλλαξε. Ανανέωσε.');
      items=combined;hasMore=data.has_more;
    }catch{if(alive&&sequence===generation){items=[];selected=null;hasMore=false;error='Τα βραβεία δεν είναι διαθέσιμα.';}}
    finally{if(alive&&sequence===generation)busy=false;}
  }
  onMount(()=>{alive=true;void load();return()=>{alive=false;generation++;};});
</script>
<section class="awards" data-testid="mobile-matchday-awards" aria-label="Player of the Game">
  <header><div><h2>Player of the Game</h2><p>Τα τρόπαια των αγώνων</p></div><button type="button" class="refresh" disabled={busy} onclick={()=>void load()}>Ανανέωση</button></header>
  {#if error}<p role="alert">{error}</p>{:else if busy&&!items.length}<p role="status">Φόρτωση…</p>
  {:else if !items.length}<p>Δεν υπάρχουν ακόμη τρόπαια.</p>{:else}
    <div class="trophies">
      {#each items as award (award.organization_id+':'+award.match_id+':'+award.player_id)}
        <button type="button" class="trophy" aria-pressed={selected?.match_id===award.match_id&&selected?.player_id===award.player_id} onclick={()=>selected=award}>
          <svg width="40" height="40" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M8 3h8v7a4 4 0 0 1-8 0V3ZM8 5H4v2a4 4 0 0 0 4 4m8-6h4v2a4 4 0 0 1-4 4M12 14v5m-4 2h8m-6-2h4"/></svg>
          <strong>{award.player_name}</strong><span>{award.match_date}</span><small>{award.shared_award?'Κοινή διάκριση':'MVP'}</small>
        </button>
      {/each}
    </div>
    {#if hasMore}<button type="button" class="refresh" disabled={busy} onclick={()=>void load(true)}>Περισσότερα τρόπαια</button>{/if}
  {/if}
  {#if selected}
    <article class="award-detail" data-testid="matchday-award-detail">
      <header><div><p>PLAYER OF THE GAME · {selected.match_date}</p><h3>{selected.title}</h3><strong>{selected.player_name}</strong></div><button type="button" class="refresh" onclick={()=>selected=null}>Κλείσιμο</button></header>
      <p>{selected.votes} ψήφοι{selected.shared_award?' · Κοινή διάκριση':''}</p>
      <h4>Στατιστικά αγώνα</h4>
      {#if selected.statistics}
        <div class="stats"><div><strong>{selected.statistics.minutes_played}′</strong><span>Λεπτά</span></div><div><strong>{selected.statistics.goals}</strong><span>Γκολ</span></div><div><strong>{selected.statistics.assists}</strong><span>Ασίστ</span></div></div>
      {:else}<p>Δεν υπάρχουν ακόμη εγκεκριμένα στατιστικά για αυτόν τον παίκτη.</p>{/if}
    </article>
  {/if}
</section>
<style>
  .awards{display:grid;gap:12px;padding:16px;margin-block:16px;background:#141414;color:#fff;border:1px solid #554729;border-radius:12px;min-width:0}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:10px;flex-wrap:wrap}
  h2,h3,h4,p{margin:0}h2{font-size:19px}h3{font-size:17px}p,small,span{font-size:12px;color:#c5c5c5}
  .trophies{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,108px),1fr));gap:8px}
  .trophy{display:grid;justify-items:center;gap:4px;padding:12px 8px;min-width:0;color:#ffcb61;border:1px solid #63512c;background:#1a1814;border-radius:8px;cursor:pointer;text-align:center;overflow-wrap:anywhere}
  .trophy[aria-pressed=true]{border-color:#ffcb61;background:#312719}.trophy strong{color:white;font-size:13px}
  .refresh{padding:9px 12px;min-height:44px;background:transparent;color:#ffcb61;border:1px solid #63512c;border-radius:6px;cursor:pointer}
  .award-detail{display:grid;gap:12px;background:#0d0d0d;border:1px solid #63512c;border-radius:8px;padding:12px}
  .stats{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:6px}.stats>div{display:grid;gap:3px;justify-items:center;background:#222;padding:8px}.stats strong{font-size:20px;color:#ffcb61}
</style>
