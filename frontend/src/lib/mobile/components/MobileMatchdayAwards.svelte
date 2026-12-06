<script lang="ts">
  import {onMount,tick} from 'svelte';
  import AchievementIcon from './AchievementIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {achievementDefinitions,collectionKey,attendanceAchievementKey,attendanceAchievementTitle,type AchievementCode,type AchievementCollectionEntry,type MatchdayAward,type AttendanceAchievement,type PlayerVerifiedMatchStatistics} from '../matchday.ts';
  let {controller,focusCode=null}:{controller:MobileAuthController;focusCode?:string|null}=$props();
  let sectionElement=$state<HTMLElement>();
  let items=$state<MatchdayAward[]>([]),selected=$state<MatchdayAward|null>(null);
  let achievements=$state<AttendanceAchievement[]>([]),selectedAchievement=$state<AttendanceAchievement|null>(null);
  let collection=$state<AchievementCollectionEntry[]>([]),selectedCollection=$state<AchievementCollectionEntry|null>(null);
  let verifiedStats=$state<PlayerVerifiedMatchStatistics[]>([]);
  let busy=$state(true),error=$state(''),hasMore=$state(false);
  let alive=false,generation=0;
  async function load(append=false){
    const sequence=++generation;busy=true;error='';
    if(!append){items=[];selected=null;achievements=[];selectedAchievement=null;collection=[];selectedCollection=null;verifiedStats=[];hasMore=false;}
    try{
      const data=await controller.getMatchdayAwards(append?items.length:0);
      if(!alive||sequence!==generation)return;
      const combined=append?[...items,...data.items]:data.items;
      if(new Set(combined.map(x=>x.organization_id+':'+x.match_id+':'+x.player_id)).size!==combined.length)
        throw Error('Η λίστα βραβείων άλλαξε. Ανανέωσε.');
      items=combined;hasMore=data.has_more;if(!append){achievements=data.attendance_achievements;collection=data.collection;verifiedStats=data.verified_statistics;}
    }catch{if(alive&&sequence===generation){items=[];selected=null;achievements=[];selectedAchievement=null;collection=[];selectedCollection=null;verifiedStats=[];hasMore=false;error='Τα βραβεία δεν είναι διαθέσιμα.';}}
    finally{if(alive&&sequence===generation)busy=false;}
  }
  onMount(()=>{alive=true;void load();return()=>{alive=false;generation++;};});
  $effect(()=>{
    const code=focusCode,data=collection;
    if(!code||!data.length)return;
    if(code!=='all'){selectedCollection=data.find(a=>a.code===code)??null;selected=null;selectedAchievement=null;}
    void tick().then(()=>{if(alive)sectionElement?.scrollIntoView({block:'start'});});
  });
</script>
<section class="awards" bind:this={sectionElement} id="player-achievements" data-testid="mobile-matchday-awards" aria-label="Player achievements">
  <header><div><h2>Achievements</h2><p>Τα τρόπαια και οι διακρίσεις μου</p></div><button type="button" class="refresh" disabled={busy} onclick={()=>void load()}>Ανανέωση</button></header>
  {#if verifiedStats.length&&!error}
    <h3>Επιβεβαιωμένα στατιστικά αγώνων</h3>
    {#each verifiedStats as player (player.organization_id+':'+player.player_id)}
      <article class="award-detail" data-testid="verified-player-match-statistics">
        <h4>{player.player_name}</h4>
        {#if player.statistics.verified_matches>0}
          <div class="stats totals"><div><strong>{player.statistics.appearances}</strong><span>Συμμετοχές</span></div><div><strong>{player.statistics.minutes_played}′</strong><span>Λεπτά</span></div><div><strong>{player.statistics.goals}</strong><span>Γκολ</span></div><div><strong>{player.statistics.assists}</strong><span>Ασίστ</span></div></div>
          <p>{player.statistics.verified_matches} εγκεκριμένες καταχωρίσεις · {player.statistics.first_match_date} – {player.statistics.last_match_date}</p>
        {:else}<p>Δεν υπάρχουν ακόμη εγκεκριμένα στατιστικά αγώνων.</p>{/if}
        <p>Μόνο επαληθευμένες καταχωρίσεις στο Lefteria FC OS. Δεν περιλαμβάνονται μη συμφωνημένα ιστορικά σύνολα.</p>
      </article>
    {/each}
  {/if}
  {#if collection.length&&!error}
    <h3>Achievement Collection</h3>
    <p>{collection.filter(a=>a.earned).length} / {collection.length} ξεκλειδωμένα</p>
    <div class="trophies" data-testid="achievement-collection">
      {#each collection as award (collectionKey(award))}
        {@const definition=achievementDefinitions[award.code]}
        <button type="button" class="trophy" class:locked={!award.earned} class:earned={award.earned}
          aria-label={definition.title+' · '+award.player_name+' · '+(award.earned?'Ξεκλειδωμένο':'Κλειδωμένο')}
          aria-pressed={selectedCollection!==null&&collectionKey(selectedCollection)===collectionKey(award)}
          onclick={()=>{selected=null;selectedAchievement=null;selectedCollection=award;}}>
          <span class="award-symbol" aria-hidden="true">
            <AchievementIcon code={award.code} size={52}/>
          </span>
          <strong>{definition.title}</strong><span>{award.player_name}</span>
          <small>{award.earned?'Ξεκλειδωμένο':'Κλειδωμένο'} · {Math.min(award.progress,award.target)}/{award.target}</small>
        </button>
      {/each}
    </div>
  {/if}
  {#if selectedCollection}
    {@const definition=achievementDefinitions[selectedCollection.code]}
    <article class="award-detail" data-testid="achievement-unlock-detail">
      <header><div><h3>{definition.title}</h3><strong>{selectedCollection.player_name}</strong></div><button type="button" class="refresh" onclick={()=>selectedCollection=null}>Κλείσιμο</button></header>
      <div class="detail-symbol" class:detail-locked={!selectedCollection.earned}><AchievementIcon code={selectedCollection.code} size={76}/></div>
      <p>{selectedCollection.earned?'Το βραβείο ξεκλειδώθηκε!':'Πώς ξεκλειδώνεται'}</p>
      <p>{definition.instruction}</p>
      <label>Επιβεβαιωμένη πρόοδος <progress max={selectedCollection.target} value={Math.min(selectedCollection.progress,selectedCollection.target)}></progress></label>
      <p>{selectedCollection.progress} / {selectedCollection.target} · {definition.unit}</p>
      {#if !selectedCollection.earned}<p>Απομένουν {selectedCollection.target-selectedCollection.progress} για τον στόχο. Για εβδομαδιαίους, μηνιαίους και εποχικούς στόχους οι παρουσίες πρέπει να είναι στην ίδια περίοδο.</p>{/if}
      {#if definition.category==='attendance'}<p>Εμφανίζεται η καλύτερη καταγεγραμμένη περίοδος των δύο τελευταίων ακαδημαϊκών σεζόν. Δεν αποτελεί πιστοποίηση 100% παρουσίας.</p>{/if}
      {#if selectedCollection.match_evidence}
        <h4>Καλύτερος εγκεκριμένος αγώνας</h4>
        <p>{selectedCollection.match_evidence.title} · {selectedCollection.match_evidence.match_date}</p>
        <div class="stats"><div><strong>{selectedCollection.match_evidence.statistics.minutes_played}′</strong><span>Λεπτά</span></div><div><strong>{selectedCollection.match_evidence.statistics.goals}</strong><span>Γκολ</span></div><div><strong>{selectedCollection.match_evidence.statistics.assists}</strong><span>Ασίστ</span></div></div>
      {/if}
      <p>Παίζουμε για την ομάδα και τη βελτίωση. Τα βραβεία αναγνωρίζουν την προσπάθεια, όχι την αξία ενός παιδιού.</p>
    </article>
  {/if}
  {#if error}<p role="alert">{error}</p>{:else if busy&&!items.length}<p role="status">Φόρτωση…</p>
  {:else if !items.length}<p>Δεν υπάρχουν ακόμη βραβεία Player of the Game.</p>{:else}
    <h3>Player of the Game</h3>
    <div class="trophies">
      {#each items as award (award.organization_id+':'+award.match_id+':'+award.player_id)}
        <button type="button" class="trophy" aria-pressed={selected?.match_id===award.match_id&&selected?.player_id===award.player_id} onclick={()=>{selected=award;selectedAchievement=null;selectedCollection=null;}}>
          <AchievementIcon code="mvp" size={52}/>
          <strong>{award.player_name}</strong><span>{award.match_date}</span><small>{award.shared_award?'Κοινή διάκριση':'MVP'}</small>
        </button>
      {/each}
    </div>
    {#if hasMore}<button type="button" class="refresh" disabled={busy} onclick={()=>void load(true)}>Περισσότερα τρόπαια</button>{/if}
  {/if}
  {#if achievements.length}
    <h3>Consistency &amp; commitment</h3>
    <div class="trophies" data-testid="attendance-achievements">
      {#each achievements as award (attendanceAchievementKey(award))}
        <button type="button" class="trophy" aria-pressed={selectedAchievement!==null&&attendanceAchievementKey(selectedAchievement)===attendanceAchievementKey(award)}
          onclick={()=>{selected=null;selectedAchievement=award;selectedCollection=null;}}>
          <AchievementIcon code={(award.activity+'_'+award.period) as AchievementCode} size={52}/>
          <strong>{attendanceAchievementTitle(award)}</strong><span>{award.player_name}</span>
          <small>{award.attended} {award.activity==='training'?'προπονήσεις':'αγώνες'} · {award.start_date}</small>
        </button>
      {/each}
    </div>
  {:else if !busy&&!error}<p>Δεν υπάρχουν ακόμη διακρίσεις συμμετοχής.</p>{/if}
  {#if selectedAchievement}
    <article class="award-detail" data-testid="attendance-achievement-detail">
      <header><div><h3>{attendanceAchievementTitle(selectedAchievement)}</h3><strong>{selectedAchievement.player_name}</strong></div><button type="button" class="refresh" onclick={()=>selectedAchievement=null}>Κλείσιμο</button></header>
      <p>{selectedAchievement.start_date} – {selectedAchievement.end_date} · {selectedAchievement.period_closed?'Ολοκληρωμένη περίοδος':'Τρέχουσα περίοδος'}</p>
      <div class="stats"><div><strong>{selectedAchievement.attended}</strong><span>Επιβεβαιωμένες παρουσίες</span></div><div><strong>{selectedAchievement.threshold}</strong><span>Στόχος διάκρισης</span></div></div>
      <p>Η διάκριση βασίζεται στις καταγεγραμμένες παρουσίες, όχι σε δηλώσεις συμμετοχής. Δεν πιστοποιεί 100% παρουσία.</p>
    </article>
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
  .trophy{display:grid;justify-items:center;gap:4px;padding:12px 8px;min-width:0;color:var(--lf-accent-bright);border:1px solid var(--lf-line);background:var(--lf-surface);border-radius:8px;cursor:pointer;text-align:center;overflow-wrap:anywhere}
  .trophy[aria-pressed=true]{border-color:var(--lf-accent-bright);background:#312719}.trophy strong{color:white;font-size:13px}
  .detail-symbol{display:flex;justify-content:center}.detail-locked{filter:grayscale(1) blur(1px);opacity:.55}
  .award-symbol{display:grid;place-items:center;min-height:44px;color:var(--lf-accent-bright)}
  .locked{background:#1b1b1b;border-color:#494949;color:#a8a8a8}
  .locked .award-symbol{filter:grayscale(1) blur(1.3px);opacity:.48}
  .earned{border-color:#d6a743;background:linear-gradient(155deg,#433319,var(--lf-surface) 65%);box-shadow:inset 0 0 14px #c99d3622}
  .earned .award-symbol{filter:drop-shadow(0 0 7px #ffc44d88)}
  .award-detail progress{width:100%;height:12px;accent-color:var(--lf-accent-bright);display:block;margin-top:8px}
  .refresh{padding:9px 12px;min-height:44px;background:transparent;color:var(--lf-accent-bright);border:1px solid var(--lf-line);border-radius:6px;cursor:pointer}
  .award-detail{display:grid;gap:12px;background:#0d0d0d;border:1px solid var(--lf-line);border-radius:8px;padding:12px}
  .stats{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:6px}.totals{grid-template-columns:repeat(2,minmax(0,1fr))}.stats>div{display:grid;gap:3px;justify-items:center;background:#222;padding:8px}.stats strong{font-size:20px;color:var(--lf-accent-bright)}
</style>
