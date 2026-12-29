<script lang="ts">
  import {onMount} from 'svelte';
  import {matchTopic,topicHref} from '../fan-social-text.ts';
  import {greekDate} from '../../public/content.ts';
  import {publicAppHref} from '../navigation.ts';
  import type {ClubHomePreview} from '../club-home.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {match,member=false}:{match:NonNullable<ClubHomePreview['next']>;member?:boolean}=$props();
  const topic=$derived(member?matchTopic(match.slug):null);
  let now=$state(0);
  const remaining=$derived(match.status==='Scheduled'&&match.kickoff&&now&&match.kickoff>now
    ?Math.ceil((match.kickoff-now)/60000):null);
  const kickoff=$derived(match.kickoff?new Intl.DateTimeFormat('el-CY',{
    timeZone:'Asia/Nicosia',hour:'2-digit',minute:'2-digit',hourCycle:'h23'
  }).format(match.kickoff):null);
  onMount(()=>{
    now=Date.now();
    const timer=setInterval(()=>now=Date.now(),30000);
    return()=>clearInterval(timer);
  });
</script>
<article data-feed-item data-testid="mobile-club-next-match">
  <div class="status">
    <MobileIcon name="crest" size={36}/>
    {match.status==='Live'?'Ζωντανά':match.status==='Half Time'?'Ημίχρονο':'Επόμενος αγώνας'}
  </div>
  <div class="score">
    <time datetime={match.date}>{greekDate(match.date)}{kickoff?' · '+kickoff:''}</time>
    <h2>{match.home}<span>{match.score??'VS'}</span>{match.away}</h2>
    {#if remaining}
      <p>Σέντρα σε {Math.floor(remaining/1440)?Math.floor(remaining/1440)+' ημ. ':''}{Math.floor(remaining/60)%24} ώρ. {remaining%60} λ.</p>
    {/if}
  </div>
  <div>
    <a class="open" href={match.slug?publicAppHref('matches',{match:match.slug}):publicAppHref('fixtures')}>Όλα για τον αγώνα <MobileIcon name="arrow" size={18}/></a>
    {#if member}
      <nav aria-label="Συμμετοχή φιλάθλου">
        {#if topic}<a href={topicHref(topic)}><MobileIcon name="messages" size={18}/>Συζήτηση αγώνα</a>{/if}
        <a href="/app?tab=predict"><MobileIcon name="target" size={18}/>Πρόβλεψη</a>
        <a href="/app?tab=potm"><MobileIcon name="star" size={18}/>Ψηφοφορία</a>
      </nav>
    {/if}
  </div>
</article>
<style>
  article{display:flex;flex-direction:column;align-items:center;text-align:center;justify-content:space-between;overflow:auto;gap:12px;padding:clamp(16px,4vw,36px);background:repeating-linear-gradient(110deg,transparent 0 56px,var(--lf-accent-wash) 56px 58px),radial-gradient(ellipse at top,var(--lf-accent-wash),transparent 75%),var(--lf-surface);border-block:3px solid var(--lf-accent)}
  .status,a,nav{display:flex;align-items:center;justify-content:center;gap:10px}
  .status{color:var(--lf-accent);font:800 21px/1 var(--lf-heading)}
  .score{width:100%;overflow-wrap:anywhere}
  h2{margin:16px 0;font:800 clamp(30px,min(7.5vw,5dvh),54px)/1.04 var(--lf-heading);text-wrap:balance}
  h2 span{display:block;color:var(--lf-accent);font-variant-numeric:tabular-nums;margin:12px 0;font-size:1.15em}
  time,p{font-size:15px;margin:0;font-variant-numeric:tabular-nums}
  a{min-height:44px;color:var(--lf-accent);font-weight:700;font-size:14px;text-decoration:none}
  .open{padding:10px 24px;color:var(--lf-on-accent);background:var(--lf-accent);border-radius:var(--lf-radius)}
  nav{flex-wrap:wrap;gap:0 16px}
</style>
