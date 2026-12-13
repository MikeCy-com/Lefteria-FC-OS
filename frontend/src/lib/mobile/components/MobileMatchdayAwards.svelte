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
  const filters=[['all','Όλα'],['earned','Κερδισμένα'],['locked','Κλειδωμένα']] as const;
  let filter=$state<'all'|'earned'|'locked'>('all');
  const earnedCount=$derived(collection.filter(award=>award.earned).length);
  const dateFormat=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeZone:'UTC'});
  function dateLabel(date:string){
    const value=new Date(date+'T00:00:00Z');
    return Number.isFinite(value.getTime())&&value.toISOString().slice(0,10)===date
      ?dateFormat.format(value):'Άγνωστη ημερομηνία';
  }
  const visible=$derived(collection.filter(award=>filter==='all'||award.earned===(filter==='earned')));
  let origin:HTMLButtonElement|null=null;
  async function reveal(button:HTMLButtonElement|null){
    origin=button;
    await tick();
    if(alive)sectionElement?.querySelector<HTMLElement>('.award-detail[tabindex]')?.focus();
  }
  async function closeDetail(){
    const target=origin?.isConnected?origin:sectionElement?.querySelector<HTMLElement>('.trophy[aria-pressed=true]');
    selected=null;selectedCollection=null;selectedAchievement=null;
    await tick();
    if(alive)(target?.isConnected?target:sectionElement)?.focus();
    origin=null;
  }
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
    filter='all';selected=null;selectedAchievement=null;
    const linked=code==='all'?null:data.find(a=>a.code===code)??null;
    selectedCollection=linked;
    if(linked)void reveal(null);
    else void tick().then(()=>{if(alive)sectionElement?.scrollIntoView({block:'start'});});
  });
</script>
<section class="awards" bind:this={sectionElement} tabindex="-1" id="player-achievements" data-testid="mobile-matchday-awards" aria-label="Διακρίσεις αθλητή">
  <header><h2>Οι διακρίσεις μου</h2><button type="button" class="refresh" disabled={busy} onclick={()=>void load()}>Ανανέωση</button></header>
  {#if verifiedStats.length&&!error}
    <h3>Επιβεβαιωμένα στατιστικά αγώνων</h3>
    {#each verifiedStats as player (player.organization_id+':'+player.player_id)}
      <article class="award-detail" data-testid="verified-player-match-statistics">
        <h4>{player.player_name}</h4>
        {#if player.statistics.verified_matches>0}
          <div class="stats totals"><div><strong>{player.statistics.appearances}</strong><span>Συμμετοχές</span></div><div><strong>{player.statistics.minutes_played}′</strong><span>Λεπτά</span></div><div><strong>{player.statistics.goals}</strong><span>Γκολ</span></div><div><strong>{player.statistics.assists}</strong><span>Ασίστ</span></div></div>
          <p>Εγκεκριμένες καταχωρίσεις · {player.statistics.verified_matches}<br/>
            {#if player.statistics.first_match_date}{dateLabel(player.statistics.first_match_date)}{/if}
            {#if player.statistics.last_match_date&&player.statistics.first_match_date!==player.statistics.last_match_date} – {dateLabel(player.statistics.last_match_date)}{/if}
          </p>
        {:else}<p>Δεν υπάρχουν ακόμη εγκεκριμένα στατιστικά αγώνων.</p>{/if}
        <p>Μόνο επαληθευμένες καταχωρίσεις στο Lefteria FC OS. Δεν περιλαμβάνονται μη συμφωνημένα ιστορικά σύνολα.</p>
      </article>
    {/each}
  {/if}
  {#if collection.length&&!error}
    <header><h3>Συλλογή τροπαίων</h3><span>{earnedCount} από {collection.length} ξεκλειδωμένα</span></header>
    <progress aria-label="Ξεκλειδωμένα τρόπαια" value={earnedCount} max={collection.length}></progress>
    <div class="filters" role="group" aria-label="Προβολή τροπαίων">
      {#each filters as [value,label]}
        <button type="button" class="refresh" aria-pressed={filter===value} onclick={()=>{filter=value;selectedCollection=null;}}>
          {label}
        </button>
      {/each}
    </div>
    <div class="trophies" data-testid="achievement-collection">
      {#each visible as award (collectionKey(award))}
        {@const definition=achievementDefinitions[award.code]}
        <button type="button" class="trophy" class:locked={!award.earned} class:earned={award.earned}
          aria-label={definition.title+' · '+award.player_name+' · '+(award.earned?'Ξεκλειδωμένο':'Κλειδωμένο')}
          aria-pressed={selectedCollection!==null&&collectionKey(selectedCollection)===collectionKey(award)}
          onclick={event=>{selected=null;selectedAchievement=null;selectedCollection=award;void reveal(event.currentTarget);}}>
          <span class="award-symbol" aria-hidden="true">
            <AchievementIcon code={award.code} size={52}/>
          </span>
          <strong>{definition.title}</strong><span>{award.player_name}</span>
          <small>{award.earned?'Ξεκλειδωμένο':'Κλειδωμένο'} · {Math.min(award.progress,award.target)}/{award.target}</small>
        </button>
      {:else}
        <p>Δεν υπάρχουν τρόπαια σε αυτή την κατηγορία.</p>
      {/each}
    </div>
  {/if}
  {#if selectedCollection}
    {@const definition=achievementDefinitions[selectedCollection.code]}
    <article class="award-detail" tabindex="-1" data-testid="achievement-unlock-detail">
      <header><div><h3>{definition.title}</h3><strong>{selectedCollection.player_name}</strong></div><button type="button" class="refresh" onclick={closeDetail}>Κλείσιμο</button></header>
      <div class="detail-symbol" class:detail-locked={!selectedCollection.earned}><AchievementIcon code={selectedCollection.code} size={76}/></div>
      <p>{selectedCollection.earned?'Το βραβείο ξεκλειδώθηκε!':'Πώς ξεκλειδώνεται'}</p>
      <p>{definition.instruction}</p>
      <label>Επιβεβαιωμένη πρόοδος <progress max={selectedCollection.target} value={Math.min(selectedCollection.progress,selectedCollection.target)}></progress></label>
      <p>{selectedCollection.progress} / {selectedCollection.target} · {definition.unit}</p>
      {#if !selectedCollection.earned}<p>Απομένουν {selectedCollection.target-selectedCollection.progress} για τον στόχο. Για εβδομαδιαίους, μηνιαίους και εποχικούς στόχους οι παρουσίες πρέπει να είναι στην ίδια περίοδο.</p>{/if}
      {#if definition.category==='attendance'}<p>Εμφανίζεται η καλύτερη καταγεγραμμένη περίοδος των δύο τελευταίων ακαδημαϊκών σεζόν. Δεν αποτελεί πιστοποίηση 100% παρουσίας.</p>{/if}
      {#if selectedCollection.match_evidence}
        <h4>Καλύτερος εγκεκριμένος αγώνας</h4>
        <p>{selectedCollection.match_evidence.title} · {dateLabel(selectedCollection.match_evidence.match_date)}</p>
        <div class="stats"><div><strong>{selectedCollection.match_evidence.statistics.minutes_played}′</strong><span>Λεπτά</span></div><div><strong>{selectedCollection.match_evidence.statistics.goals}</strong><span>Γκολ</span></div><div><strong>{selectedCollection.match_evidence.statistics.assists}</strong><span>Ασίστ</span></div></div>
      {/if}
      <p>Παίζουμε για την ομάδα και τη βελτίωση. Τα βραβεία αναγνωρίζουν την προσπάθεια, όχι την αξία ενός παιδιού.</p>
    </article>
  {/if}
  {#if error}<p role="alert">{error}</p>{:else if busy&&!items.length}<p role="status">Φόρτωση…</p>
  {:else if !items.length}<p>Δεν υπάρχουν ακόμη βραβεία Player of the Game.</p>{:else}
    <h3>Παίκτης του αγώνα</h3>
    <div class="trophies">
      {#each items as award (award.organization_id+':'+award.match_id+':'+award.player_id)}
        <button type="button" class="trophy" aria-pressed={selected?.organization_id===award.organization_id&&selected.match_id===award.match_id&&selected.player_id===award.player_id} onclick={event=>{selected=award;selectedAchievement=null;selectedCollection=null;void reveal(event.currentTarget);}}>
          <AchievementIcon code="mvp" size={52}/>
          <strong>{award.player_name}</strong><span>{dateLabel(award.match_date)}</span><small>{award.shared_award?'Κοινή διάκριση':'MVP'}</small>
        </button>
      {/each}
    </div>
    {#if hasMore}<button type="button" class="refresh" disabled={busy} onclick={()=>void load(true)}>Περισσότερα τρόπαια</button>{/if}
  {/if}
  {#if achievements.length}
    <h3>Συνέπεια στις συμμετοχές</h3>
    <div class="trophies" data-testid="attendance-achievements">
      {#each achievements as award (attendanceAchievementKey(award))}
        <button type="button" class="trophy" aria-pressed={selectedAchievement!==null&&attendanceAchievementKey(selectedAchievement)===attendanceAchievementKey(award)}
          onclick={event=>{selected=null;selectedAchievement=award;selectedCollection=null;void reveal(event.currentTarget);}}>
          <AchievementIcon code={(award.activity+'_'+award.period) as AchievementCode} size={52}/>
          <strong>{attendanceAchievementTitle(award)}</strong><span>{award.player_name}</span>
          <small>{award.attended} {award.activity==='training'?'προπονήσεις':'αγώνες'} · {dateLabel(award.start_date)}</small>
        </button>
      {/each}
    </div>
  {:else if !busy&&!error}<p>Δεν υπάρχουν ακόμη διακρίσεις συμμετοχής.</p>{/if}
  {#if selectedAchievement}
    <article class="award-detail" tabindex="-1" data-testid="attendance-achievement-detail">
      <header><div><h3>{attendanceAchievementTitle(selectedAchievement)}</h3><strong>{selectedAchievement.player_name}</strong></div><button type="button" class="refresh" onclick={closeDetail}>Κλείσιμο</button></header>
      <p>{dateLabel(selectedAchievement.start_date)} – {dateLabel(selectedAchievement.end_date)} · {selectedAchievement.period_closed?'Ολοκληρωμένη περίοδος':'Τρέχουσα περίοδος'}</p>
      <div class="stats"><div><strong>{selectedAchievement.attended}</strong><span>Επιβεβαιωμένες παρουσίες</span></div><div><strong>{selectedAchievement.threshold}</strong><span>Στόχος διάκρισης</span></div></div>
      <p>Η διάκριση βασίζεται στις καταγεγραμμένες παρουσίες, όχι σε δηλώσεις συμμετοχής. Δεν πιστοποιεί 100% παρουσία.</p>
    </article>
  {/if}
  {#if selected}
    <article class="award-detail" tabindex="-1" data-testid="matchday-award-detail">
      <header><div><p>ΠΑΙΚΤΗΣ ΤΟΥ ΑΓΩΝΑ · {dateLabel(selected.match_date)}</p><h3>{selected.title}</h3><strong>{selected.player_name}</strong></div><button type="button" class="refresh" onclick={closeDetail}>Κλείσιμο</button></header>
      <p>{selected.votes} ψήφοι{selected.shared_award?' · Κοινή διάκριση':''}</p>
      <h4>Στατιστικά αγώνα</h4>
      {#if selected.statistics}
        <div class="stats"><div><strong>{selected.statistics.minutes_played}′</strong><span>Λεπτά</span></div><div><strong>{selected.statistics.goals}</strong><span>Γκολ</span></div><div><strong>{selected.statistics.assists}</strong><span>Ασίστ</span></div></div>
      {:else}<p>Δεν υπάρχουν ακόμη εγκεκριμένα στατιστικά για αυτόν τον παίκτη.</p>{/if}
    </article>
  {/if}
</section>
<style>
  .awards{display:grid;gap:12px;padding:clamp(10px,2vw,20px);margin-block:16px;background:var(--lf-surface);color:var(--lf-text);border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);border-radius:var(--lf-radius);min-width:0;overflow-wrap:anywhere}
  header,.filters{display:flex;justify-content:space-between;align-items:center;gap:8px;flex-wrap:wrap}
  h2,h3,h4,p{margin:0}h2{font-size:23px}h3{font-size:19px}h4{font-size:17px}
  p,small,span{font-size:14px;line-height:1.45;color:var(--lf-muted)}
  .filters{gap:4px}
  .filters button{flex:auto;font-weight:600;min-height:44px;padding:7px}
  .filters [aria-pressed=true]{color:var(--lf-bg);background:var(--lf-accent)}
  .trophies{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,125px),1fr));gap:8px}
  .trophies p{grid-column:1/-1}
  .trophy{display:grid;justify-items:center;align-content:start;gap:4px;padding:12px 8px;min-width:0;color:var(--lf-accent-bright);border:1px solid var(--lf-line);background:var(--lf-bg);border-radius:var(--lf-radius);cursor:pointer;text-align:center;overflow-wrap:anywhere}
  .trophy strong{color:var(--lf-text);font:700 16px/1.3 var(--lf-heading)}
  .trophy small{font-size:13px}
  .detail-symbol{display:flex;justify-content:center}
  .award-symbol{display:grid;place-items:center;min-height:44px;color:var(--lf-accent-bright)}
  .locked .award-symbol,.detail-locked{filter:grayscale(1);opacity:.62}
  .earned{border-color:var(--lf-brand-edge);background:linear-gradient(155deg,var(--lf-accent-wash),var(--lf-bg))}
  .earned small{color:var(--lf-accent-bright)}
  .trophy[aria-pressed=true]{border-color:var(--lf-accent);background:var(--lf-accent-wash)}
  progress{width:100%;height:10px;accent-color:var(--lf-accent-bright);display:block}
  .refresh{padding:9px 12px;min-height:44px;background:var(--lf-bg);color:var(--lf-accent-bright);border:1px solid var(--lf-line);border-radius:var(--lf-radius);cursor:pointer}
  .award-detail{display:grid;gap:12px;background:var(--lf-bg);border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:12px}
  .award-detail[tabindex]{border-top:3px solid var(--lf-accent)}
  .stats{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:6px}
  .totals{grid-template-columns:repeat(2,minmax(0,1fr))}
  .stats>div{display:grid;gap:3px;text-align:center;background:var(--lf-elevated);padding:8px 4px}
  .stats strong{font:700 24px/1 var(--lf-heading);color:var(--lf-accent-bright)}
  [tabindex],button{scroll-margin-block:110px}
  @media(min-width:640px){.totals{grid-template-columns:repeat(4,minmax(0,1fr))}}
  @media(min-width:720px){.trophies{grid-template-columns:repeat(4,minmax(0,1fr))}}
  @media(min-width:1190px){.trophies{grid-template-columns:repeat(6,minmax(0,1fr))}}
</style>
