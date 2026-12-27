<script lang="ts">
  import type {Snippet} from 'svelte';
  import ProductPhoto from '../../public/ProductPhoto.svelte';
  import MatchCountdown from '../../public/MatchCountdown.svelte';
  import MobileShopFinder from './MobileShopFinder.svelte';
  import MobileAcademyFinder from './MobileAcademyFinder.svelte';
  import AcademyFamilyCosts from '../../public/AcademyFamilyCosts.svelte';
  import { groupEnquiryHref } from '../../public/academy-enquiries';
  import { currentEnquiry, shopEnquiryHref } from '../shop-enquiry';
  import type {PublicMatchReturn} from '../public-card-return';
  import type {MobilePublicView} from '../../server/mobile-public-content';
  import {TAB_NAMES,publicAppHref,type PublicAppTab} from '../navigation';
  import {guestLoginHref,guestMatchLoginHref} from '../guest-navigation';
  import {articleSegment,greekDate,markdownBlocks,inlineTokens,fixtureStatus} from '../../public/content';
  import {formatShopPrice,type ShopOrganization,type ShopTab} from '../../public/shop';
  import type { PublicFixture } from '../../public/types';
  import type {FanMatchEntry} from '../../public/fan-match-entry';
  import {fixtureSegment} from '../../public/public-urls';
  import { potmMonthLabel } from '../../public/potm';
  import { safeContactEmail } from '../../public/contact-email';
  import { CLUB_TIME_ZONE, followSnapshot, kickoffInstant, scheduledPhase } from '../../public/fixture-clock';
  import { displayedFinalScore } from '../../public/home-match-showcase';
  import { publicReadTab, refreshFootball } from '../../public/refresh-football';
  import MobileIcon from './MobileIcon.svelte';
  import PublicImage from '../../public/PublicImage.svelte';
  import PublicContactForm from '../../public/PublicContactForm.svelte';
  import { privacyIntroduction, privacySections } from '../../public/privacy-policy.svelte';
  let privacyDialog = $state<HTMLDialogElement>();
  let {tab,view,guest=false,fan=false,memberMatch=false,matchId=null,matchReturn=null,matchActions}:{tab:PublicAppTab;view:MobilePublicView;guest?:boolean;fan?:boolean;memberMatch?:boolean;matchId?:string|null;matchReturn?:PublicMatchReturn|null;matchActions?:Snippet<[PublicFixture,FanMatchEntry]>}=$props();
  const matches=$derived(view.kind==='football'?view.fixtures.filter(item=>tab==='matches'?item.status==='Completed':tab==='fixtures'?item.status!=='Completed':true):[]);
  const clock=new Intl.DateTimeFormat('el-GR',{timeZone:CLUB_TIME_ZONE,hour:'2-digit',minute:'2-digit',hourCycle:'h23'});
  function eventTime(value:string|null){
    if(!value||!value.includes('T')||!/(Z|[+-]\d\d:\d\d)$/.test(value)||!Number.isFinite(Date.parse(value)))return '';
    return clock.format(new Date(value));
  }
  function phoneNumber(value:string|null){
    const digits=value?.replace(/[\s()-]/g,'');
    return digits&&/^\+?[0-9]{6,15}$/.test(digits)?digits:null;
  }
  const ownerName=(organization:string)=>organization==='lefteria_fc_academy'?'Ακαδημία':'Πρώτη ομάδα';
  const footballLabels={matches:'Αποτελέσματα',fixtures:'Πρόγραμμα',standings:'Βαθμολογία',team:'Ομάδα'};
  const featuredMatch=$derived(matches[0]);
  const selectedMatch=$derived(view.kind==='football'?view.selectedMatch??null:null);
  const showingMatch=$derived(view.kind==='football'&&view.matchSelector!==undefined || matchId!==null);
  const matchSection=$derived(selectedMatch?.status==='Completed'?'matches':'fixtures');
  const returnTab=$derived(matchReturn?.tab ?? matchSection);
  const matchPage=$derived(view.kind==='football'?view.fixturePage:undefined);
  const missingPage=$derived(!!matchPage && !matchPage.complete && matchPage.requested>matchPage.pageCount);
  const kickoffs=$derived(new Map(view.kind==='football'?view.kickoffs?.map(row=>[row.id,row.kickoff_at]):[]));
  const snapshot=$derived(view.kind==='football'?view.snapshot??null:null);
  let clockValue=$state<number|null>(null);
  $effect(()=>followSnapshot(snapshot,value=>clockValue=value));
  const now=$derived(snapshot===null?null:clockValue??snapshot);
  const kickoff=(row:PublicFixture)=>kickoffs.get(row.id)??null;
  function localTime(row:PublicFixture){
    const instant=kickoffInstant({...row,kickoff_at:kickoff(row)});
    return instant===null?row.match_time:clock.format(instant);
  }
  const invite=$derived(selectedMatch && (selectedMatch.status!=='Scheduled' ||
    scheduledPhase({...selectedMatch,kickoff_at:kickoff(selectedMatch)},now)==='upcoming'));
  $effect(()=>{
    // Never refresh a signed-in ballot or prediction form underneath its user.
    if (publicReadTab(tab) && view.kind!=='none' && !memberMatch && (guest || !showingMatch))
      return refreshFootball();
  });
  function archiveParams():Record<string,string>{
    if(memberMatch)return {};
    const page=showingMatch ? matchReturn?.page : matchPage?.page;
    const source=showingMatch ? matchReturn?.tab : tab;
    return page && page>1 && (source==='matches'||source==='fixtures') ? {page:String(page),list_tab:source} : {};
  }
  function matchHref(row:PublicFixture){
    const match=fixtureSegment(row);
    if(!match)return null;
    // The member calendar accepts only tab and match. Public Academy links
    // also carry the owner so an expired detail keeps its navigation.
    return !memberMatch&&row.organization_id==='lefteria_fc_academy'
      ?publicAppHref('matches',{match,organization_id:row.organization_id,...archiveParams()})
      :publicAppHref('matches',{match,...archiveParams()});
  }
  $effect(()=>{
    // Canonicalize the published match within the public app detail.
    const canonical=selectedMatch&&matchHref(selectedMatch);
    const current=window.location.pathname+window.location.search;
    if(!canonical||current===canonical)return;
    let active=true;
    void import('$app/navigation').then(({goto})=>{
      if(active&&window.location.pathname+window.location.search===current)
        return goto(canonical,{replace:true,reset:false});
    }).catch(()=>{ /* The already verified match remains readable without canonical navigation. */ });
    return ()=>{active=false;};
  });
  const scopeParams=(scope:string|null):Record<string,string>=>scope?{organization_id:scope}:{};
  function shopHref(organization:ShopOrganization|null,section:ShopTab){
    return publicAppHref('shop',{...scopeParams(organization),...(section==='merchandise'?{catalog:'merchandise'}:{})});
  }
  const groupContact=$derived(view.kind==='contact'?view.group:undefined);
  const enquiry=$derived(view.kind==='contact'?view.enquiry:undefined);
  const shopOwner=$derived(view.kind==='shop'?view.organization:view.kind==='unavailable'?view.shopRetry?.organization:null);
  const shopScopeLabel=$derived(shopOwner==='lefteria_fc_academy'?'Ακαδημία':shopOwner==='lefteria_fc'?'Πρώτη ομάδα':null);
  const newsScopes=[{id:null,label:'Όλα'},{id:'lefteria_fc',label:'Πρώτη ομάδα'},{id:'lefteria_fc_academy',label:'Ακαδημία'}] as const;
  const academyFootball=$derived(view.kind==='football'&&
    (selectedMatch?.organization_id==='lefteria_fc_academy'||view.organization==='lefteria_fc_academy'));
  const title=$derived.by(()=>{
    if(view.kind==='news')return view.scope?'Νέα · '+ownerName(view.scope):'Τελευταία νέα';
    if(view.kind==='shop')return 'Κατάλογος συλλόγου';
    if(view.kind==='football'&&tab==='matches')return showingMatch?'Στοιχεία αγώνα':'Αποτελέσματα αγώνων';
    if(view.kind==='events')return 'Ημερολόγιο εκδηλώσεων';
    if(view.kind==='potm')return 'Αποτελέσματα μήνα';
    if(groupContact)return 'Επικοινωνία με την Ακαδημία';
    if(enquiry)return enquiry.tab==='merchandise'?'Ερώτηση για προϊόν':'Ερώτηση για εισιτήριο';
    if(view.kind==='contact')return view.organization==='lefteria_fc_academy'?'Επικοινωνία με την Ακαδημία':'Επικοινωνία με τον σύλλογο';
    return TAB_NAMES[tab];
  });
  const academyRetry=$derived(view.kind==='unavailable'&&view.organization==='lefteria_fc_academy');
  const footballTabs=$derived(academyFootball ? ['matches','fixtures'] as const : ['matches','fixtures','standings','team'] as const);
  function footballHref(section:'matches'|'fixtures'|'standings'|'team',page=1){
    if(showingMatch && matchReturn?.tab===section)return matchReturn.href;
    return publicAppHref(section,{...scopeParams(academyFootball?'lefteria_fc_academy':null),
      ...(page>1?{page:String(page)}:{})});
  }
  $effect(()=>{
    // This component runs for the guest and fan lists. Keep private calendar
    // deep links and forms untouched if the archive shrinks during a refresh.
    if(memberMatch || showingMatch || !matchPage?.complete || matchPage.page===matchPage.requested ||
      (tab!=='fixtures' && tab!=='matches'))return;
    const url=new URL(window.location.href);
    if(url.pathname!=='/app' || url.searchParams.get('tab')!==tab ||
      [...url.searchParams.keys()].some(key=>!['tab','organization_id','page'].includes(key)))return;
    const href=footballHref(tab,matchPage.page);
    let active=true;
    void import('$app/navigation').then(({goto})=>{
      if(active && location.href===url.href)return goto(href,{replace:true,reset:false});
    }).catch(()=>{ /* The current last page remains readable. */ });
    return ()=>{active=false;};
  });
  function newsPage(scope:string|null,page:number){
    return publicAppHref('news',{...scopeParams(scope),...(page>1?{page:String(page)}:{})});
  }
</script>
{#snippet text(value:string)}
  {#each inlineTokens(value) as token}
    {#if token.kind==='strong'}<strong>{token.text}</strong>{:else}{token.text}{/if}
  {/each}
{/snippet}
{#snippet matchBack()}
  {#if !memberMatch}
    <a class="back" href={footballHref(returnTab)} data-testid="public-match-back">
      <MobileIcon name="back" size={18}/>{returnTab==='matches'?'Αποτελέσματα αγώνων':'Πρόγραμμα αγώνων'}
      {#if matchReturn && matchReturn.page>1} · Σελίδα {matchReturn.page}{/if}
    </a>
  {/if}
{/snippet}
{#snippet scoreboard(match:PublicFixture)}
  {@const score=['Completed','Live','Half Time'].includes(match.status)?displayedFinalScore(match):null}
  <span class="scoreboard">
    <span class="team-name">
      {#if match.home_team_logo}<PublicImage src={match.home_team_logo} alt="" />{/if}
      <strong>{match.home_team}</strong>
    </span>
    <strong class="detail-score">{score?.replace(' : ',' – ')??'–'}</strong>
    <span class="team-name">
      {#if match.away_team_logo}<PublicImage src={match.away_team_logo} alt="" />{/if}
      <strong>{match.away_team}</strong>
    </span>
  </span>
{/snippet}
{#snippet matchMeta(match:PublicFixture)}
  <div class="match-meta">
    <span>{match.competition??'ΛΕΥΤΕΡΙΑ FC'}</span>
    <strong class:live={match.status==='Live'||match.status==='Half Time'}>{fixtureStatus(match,now,kickoff(match))}</strong>
  </div>
{/snippet}
{#snippet matchCard(match:PublicFixture,linked:boolean)}
  {@render matchMeta(match)}
  <h2>{@render scoreboard(match)}</h2>
  <div class="match-info">
    <div>
      <time datetime={match.match_date}>{greekDate(match.match_date)}{localTime(match)?' · '+localTime(match):''}</time>
      {#if match.venue}<span>{match.venue}</span>{/if}
    </div>
    {#if linked}<MobileIcon name="arrow" size={19}/>{/if}
  </div>
{/snippet}
{#snippet noContent(message:string)}
  <p class="empty" role="status">{message}</p>
{/snippet}

<section class="in-app-public" data-testid="mobile-public-screen" data-public-tab={tab}>
  {#if view.kind!=='article'}
    <header class="app-workspace-heading" class:shell-title={!showingMatch && ((view.kind==='football' && (tab==='fixtures'||tab==='matches')) ||
      (view.kind==='unavailable' && (tab==='fixtures'||tab==='matches') && !!view.organization) ||
      view.kind==='news' || (title===TAB_NAMES[tab] && !academyFootball && !academyRetry && !shopScopeLabel))}>
      <h1>{title}{academyFootball||academyRetry?' · Ακαδημία':shopScopeLabel?' · '+shopScopeLabel:''}</h1>
    </header>
  {/if}
  {#if !memberMatch && !showingMatch && (tab==='matches'||tab==='fixtures') &&
      (view.kind==='football'||(view.kind==='unavailable'&&view.organization))}
    <nav class="football-owner" aria-label="Αγώνες ανά τμήμα">
      <a href={publicAppHref(tab)} aria-current={!academyFootball&&!academyRetry?'true':undefined}>ΛΕΥΤΕΡΙΑ FC</a>
      <a href={publicAppHref(tab,{organization_id:'lefteria_fc_academy'})} aria-current={academyFootball||academyRetry?'true':undefined}>Ακαδημία</a>
    </nav>
  {/if}
  {#if view.kind==='none'||view.kind==='unavailable'}
    <div class="panel unavailable" role="status">
      {#if view.kind==='unavailable' && view.academyReturn}
        <p>Το τμήμα δεν είναι διαθέσιμο ή δεν μπόρεσε να επιβεβαιωθεί.</p>
        <a class="back" href={publicAppHref('academy')} data-sveltekit-replacestate>
          <MobileIcon name="back" size={18}/> Επιστροφή στα τμήματα
        </a>
      {:else if view.kind==='unavailable' && view.shopReturn}
        <p>Το είδος δεν είναι διαθέσιμο ή δεν μπόρεσε να επιβεβαιωθεί. Δεν στάλθηκε μήνυμα.</p>
        <a class="back" href={view.shopReturn} data-sveltekit-replacestate><MobileIcon name="back" size={18}/> Επιστροφή στον κατάλογο</a>
      {:else}
        <p>Το περιεχόμενο δεν είναι διαθέσιμο αυτή τη στιγμή.</p>
      {/if}
      {#if view.kind==='unavailable'&&view.newsReturn}
        {@const list=view.newsReturn}
        <a class="back" data-testid="news-return" href={newsPage(list.scope,list.page)}>
          <MobileIcon name="back" size={18}/>{list.scope?'Νέα · '+ownerName(list.scope):'Όλα τα νέα'}{list.page>1?' · Σελίδα '+list.page:''}
        </a>
      {/if}
      {#if view.kind==='unavailable'&&tab==='shop'&&view.shopRetry===null}
        <p>Μη έγκυρη επιλογή καταλόγου.</p>
      {:else if view.kind==='unavailable'&&tab==='shop'&&view.shopRetry}
        <a href={shopHref(view.shopRetry.organization,view.shopRetry.tab)} data-sveltekit-reload>Δοκίμασε ξανά</a>
      {:else if view.kind!=='unavailable' || (view.shopReturn!==view.retryHref && (!view.academyReturn || view.retryHref!==publicAppHref('academy')))}
        <a class="action" href={view.kind==='unavailable'?view.retryHref:publicAppHref(tab)} data-sveltekit-reload>
        <MobileIcon name="refresh" size={18}/> Δοκίμασε ξανά
        </a>
      {/if}
    </div>
  {:else if view.kind==='news'}
    <nav class="tabs" aria-label="Νέα ανά οργανισμό">
      {#each newsScopes as scope}
        <a href={publicAppHref('news',scopeParams(scope.id))} aria-current={view.scope===scope.id?'page':undefined}>{scope.label}</a>
      {/each}
    </nav>
    <div class="cards stories">
      {#each view.news.items as article, index (article.organization_id+':'+article.id)}
        {@const lead=index===0&&view.page===1}
        {@const href=publicAppHref('news',{article:articleSegment(article),organization_id:article.organization_id,
          ...(view.page>1?{page:String(view.page)}:{}),...(!view.scope?{list_scope:'all'}:{})})}
        <a class="panel news-card" class:news-lead={lead} {href} data-testid="mobile-public-article-link" data-mobile-public-card>
          {#if article.image_url}<PublicImage src={article.image_url} alt="" eager={lead}/>{/if}
          <div class="news-copy">
            <div class="metadata">
              <strong>{article.category||ownerName(article.organization_id)}</strong>
              <time datetime={article.created_at}>{greekDate(article.created_at)}</time>
            </div>
            <h2>{article.title}</h2>
            {#if article.excerpt}<p>{article.excerpt}</p>{/if}
            <span class="read">Διάβασε το άρθρο <MobileIcon name="arrow" size={17}/></span>
          </div>
        </a>
      {:else}{@render noContent('Δεν υπάρχουν δημοσιευμένα νέα.')}{/each}
    </div>
    {#if view.page>1||view.page*12<Number(view.news.total)}
      <nav class="pagination" aria-label="Σελίδες ειδήσεων">
        {#if view.page>1}<a href={newsPage(view.scope,view.page-1)}><MobileIcon name="back" size={16}/> Προηγούμενη</a>{/if}
        <span aria-current="page">Σελίδα {view.page}</span>
        {#if view.page<1667&&view.page*12<Number(view.news.total)}
          <a href={newsPage(view.scope,view.page+1)}>Επόμενη <MobileIcon name="arrow" size={16}/></a>
        {/if}
      </nav>
    {/if}
  {:else if view.kind==='article'}
    <article class="article" data-testid="mobile-public-article">
      <a class="back" href={newsPage(view.listScope,view.page)}>
        <MobileIcon name="back" size={18}/>
        {view.listScope?'Νέα · '+ownerName(view.listScope):'Όλα τα νέα'}{view.page>1?' · Σελίδα '+view.page:''}
      </a>
      <div class="metadata">
        <strong>{view.article.category||ownerName(view.article.organization_id)}</strong>
        <time datetime={view.article.created_at}>{greekDate(view.article.created_at)}</time>
      </div>
      <h1>{view.article.title}</h1>
      {#if view.article.excerpt}<p class="intro">{view.article.excerpt}</p>{/if}
      {#if view.article.image_url}<PublicImage src={view.article.image_url} alt="" eager/>{/if}
      <div class="article-content">
        {#each markdownBlocks(view.article.content) as block}
          {#if block.kind==='heading'}<h2>{@render text(block.text)}</h2>
          {:else if block.kind==='list'}<ul>{#each block.items??[] as item}<li>{@render text(item)}</li>{/each}</ul>
          {:else if block.kind==='quote'}<blockquote>{@render text(block.text)}</blockquote>
          {:else}<p>{@render text(block.text)}</p>{/if}
        {/each}
      </div>
    </article>
  {:else if view.kind==='football'}
    {#if memberMatch}
      <nav aria-label="Πλοήγηση αγώνα">
        <a class="back" href={publicAppHref('matches')} data-testid="member-public-match-back"><MobileIcon name="back" size={18}/> Οι αγώνες μου</a>
      </nav>
    {:else}
      <nav class="tabs" class:football-tabs={!academyFootball} aria-label="Ποδόσφαιρο">
        {#each footballTabs as section}
          <a href={footballHref(section)} aria-current={(selectedMatch?matchSection:tab)===section?'page':undefined}>{footballLabels[section]}</a>
        {/each}
      </nav>
    {/if}
    {#if tab==='standings'}
      {#if !view.sectionsAvailable}{@render noContent('Η βαθμολογία δεν είναι διαθέσιμη.')}
      {:else if view.standings.length}
        {#each [...new Set(view.standings.map(row=>row.competition))] as competition}
          <div class="table-wrap">
            <table>
              <caption>{competition}</caption>
              <thead>
                <tr>
                  <th scope="col">Ομάδα</th><th scope="col" aria-label="Αγώνες">Αγ.</th>
                  <th scope="col" aria-label="Νίκες">Ν</th><th scope="col" aria-label="Ισοπαλίες">Ι</th>
                  <th scope="col" aria-label="Ήττες">Η</th><th scope="col" aria-label="Βαθμοί">Β.</th>
                </tr>
              </thead>
              <tbody>
                {#each view.standings.filter(row=>row.competition===competition) as row (row.id)}
                  <tr>
                    <th scope="row">{row.team_name}</th>
                    <td>{row.played}</td><td>{row.won}</td><td>{row.drawn}</td><td>{row.lost}</td><td>{row.points}</td>
                  </tr>
                {/each}
              </tbody>
            </table>
          </div>
        {/each}
      {:else}{@render noContent('Δεν έχει δημοσιευτεί βαθμολογία.')}{/if}
    {:else if tab==='team'}
      <div class="cards">
        {#each view.teams as team (team.id)}
          <article class="panel team-card">
            {#if team.banner_url}<PublicImage src={team.banner_url} alt=""/>{/if}
            <h2>{team.name}</h2>
            {#if team.description}<p>{team.description}</p>{/if}
          </article>
        {:else}{@render noContent('Δεν έχουν δημοσιευτεί ομάδες.')}{/each}
      </div>
      <h2 class="section-title">Ρόστερ</h2>
      {#if !view.sectionsAvailable}{@render noContent('Το ρόστερ δεν είναι διαθέσιμο.')}
      {:else}
        <div class="cards roster-cards">
          {#each view.players as player (player.id)}
            <article class="panel roster-card">
              {#if player.image_url}<PublicImage src={player.image_url} alt=""/>{/if}
              <span class="shirt">#{player.number}</span>
              <h3>{player.name}</h3>
              {#if player.position}<p>{player.position}</p>{/if}
            </article>
          {:else}{@render noContent('Δεν έχουν δημοσιευτεί παίκτες.')}{/each}
        </div>
      {/if}
      <a class="action" href={publicAppHref('academy')}>Τμήματα Ακαδημίας <MobileIcon name="arrow" size={18}/></a>
    {:else if showingMatch}
      {#if selectedMatch}
        <article class="panel public-match-detail" data-testid="public-match-detail">
          {@render matchBack()}
          {@render matchMeta(selectedMatch)}
          <h2>{@render scoreboard(selectedMatch)}</h2>
          <MatchCountdown fixture={{...selectedMatch,kickoff_at:kickoff(selectedMatch)}} {now}/>
          <div class="match-info">
            <div>
              <time datetime={selectedMatch.match_date}>{greekDate(selectedMatch.match_date)}</time>
              {#if selectedMatch.venue}<span>Γήπεδο · {selectedMatch.venue}</span>{/if}
            </div>
            {#if localTime(selectedMatch)}<strong>Ώρα Κύπρου · {localTime(selectedMatch)}</strong>
            {:else if selectedMatch.status==='Scheduled'}<strong>Η ώρα θα ανακοινωθεί</strong>{/if}
          </div>
        </article>
        {@const slug=fixtureSegment(selectedMatch)}
        {#if guest && view.matchEntry && slug && invite}
          <section class="panel match-engagement">
            <header>
              <p data-section-eyebrow>{view.matchEntry==='mvp'?'ΨΗΦΟΦΟΡΙΑ':'ΠΡΟΒΛΕΨΕΙΣ'}</p>
              <h2 data-section-title>{view.matchEntry==='mvp'?'Παίκτης του αγώνα':'Πρόβλεψη σκορ'}</h2>
            </header>
            <p>{view.matchEntry==='mvp'
              ? 'Συνδέσου ως φίλαθλος για να δεις την ψηφοφορία και το αποτέλεσμά της.'
              : selectedMatch.status==='Scheduled'
                ? 'Συνδέσου ως φίλαθλος για να δεις την πρόβλεψή σου ή να δώσεις σκορ όσο οι προβλέψεις είναι ανοιχτές.'
                : 'Οι προβλέψεις έκλεισαν. Συνδέσου ως φίλαθλος για να δεις αν είχες δώσει σκορ.'}</p>
            <a class="action" href={guestMatchLoginHref(slug)} data-testid="guest-match-sign-in">Σύνδεση για τον αγώνα <MobileIcon name="arrow" size={18}/></a>
          </section>
        {:else if !guest && view.memberEntry && (!memberMatch || invite)}
          {@render matchActions?.(selectedMatch,view.memberEntry)}
        {/if}
      {:else}
        <div class="empty" role="status" data-testid="public-match-unavailable">
          <p>Ο αγώνας δεν είναι δημοσιευμένος ή δεν είναι διαθέσιμος.</p>
          {@render matchBack()}
          {#if view.retryMatch}
            <div class="links">
              <a class="action" data-sveltekit-reload data-testid="public-match-retry"
                href={publicAppHref('matches',{match:view.retryMatch,...scopeParams(view.organization??null),...archiveParams()})}>
                <MobileIcon name="refresh" size={18}/> Δοκίμασε ξανά
              </a>
            </div>
          {/if}
        </div>
      {/if}
    {:else}
      {@const listTab=tab==='matches'?'matches':'fixtures'}
      {#if matchPage && !matchPage.complete}
        <div class="panel unavailable" role="status">
          <p>{missingPage?'Η σελίδα '+matchPage.requested+' δεν είναι προσωρινά διαθέσιμη.':
            matches.length?'Εμφανίζεται μέρος των αγώνων.':'Δεν φορτώθηκε η λίστα αγώνων.'}</p>
          {#if missingPage}
            <a class="back" href={footballHref(listTab)}><MobileIcon name="back" size={18}/> Πρώτη σελίδα</a>
          {/if}
          <a class="action" href={footballHref(listTab,matchPage.requested)} data-sveltekit-reload>
            <MobileIcon name="refresh" size={18}/> Δοκίμασε ξανά
          </a>
        </div>
      {/if}
      <div class="cards match-cards">
        {#each matches as match (match.id)}
          {@const href=matchHref(match)}
          {#if href}
            <a class="panel match" class:featured-match={match===featuredMatch} {href} data-testid="public-match-link" data-mobile-public-card>
              {@render matchCard(match,true)}
            </a>
          {:else}
            <article class="panel match" class:featured-match={match===featuredMatch}>
              {@render matchCard(match,false)}
            </article>
          {/if}
        {:else}
          {#if matchPage?.complete!==false}
            {@render noContent(tab==='matches'?'Δεν υπάρχουν δημοσιευμένα αποτελέσματα.':'Δεν υπάρχουν δημοσιευμένοι αγώνες.')}
          {/if}
        {/each}
      </div>
      {#if matchPage && !missingPage && matchPage.pageCount>1}
        <nav class="pagination" aria-label="Σελίδες αγώνων">
          {#if matchPage.page>1}
            <a href={footballHref(listTab,matchPage.page-1)} rel="prev"><MobileIcon name="back" size={16}/> Προηγούμενη</a>
          {/if}
          <span aria-current="page">Σελίδα {matchPage.page} από {matchPage.pageCount}</span>
          {#if matchPage.page<matchPage.pageCount}
            <a href={footballHref(listTab,matchPage.page+1)} rel="next">Επόμενη <MobileIcon name="arrow" size={16}/></a>
          {/if}
        </nav>
      {/if}
    {/if}
  {:else if view.kind==='shop'}
    <nav class="tabs" aria-label="Κατάστημα">
      <a href={shopHref(view.organization,'tickets')} aria-current={view.catalog.tab==='tickets'?'page':undefined}>Εισιτήρια</a>
      <a href={shopHref(view.organization,'merchandise')} aria-current={view.catalog.tab==='merchandise'?'page':undefined}>Προϊόντα</a>
    </nav>
    {#if shopScopeLabel}<p data-testid="mobile-shop-scope">Κατάλογος: {shopScopeLabel}</p>{/if}
    <p class="shop-note"><MobileIcon name="bag" size={18}/> Δημοσιευμένος κατάλογος. Οι ηλεκτρονικές αγορές δεν είναι ακόμη διαθέσιμες.</p>
    {@const catalog = view.catalog}
    {@const shopOwnerId = view.organization}
    {#key (shopOwnerId ?? 'all') + '/' + catalog.tab}
      <MobileShopFinder {catalog}>
        {#snippet children(products,tickets,selectedSize)}
          <div class="cards catalog">
            {#if catalog.tab==='tickets'}
              {#each tickets as ticket (ticket.id)}
                <article class="panel catalog-item ticket">
                  <strong class="category">{ownerName(ticket.organization_id)}</strong>
                  <h2>{ticket.name}</h2>
                  {#if ticket.description}<p>{ticket.description}</p>{/if}
                  <div class="catalog-details">
                    <strong>{formatShopPrice(ticket.price)}</strong>
                    <span class:available={ticket.available}>{ticket.available?'Διαθέσιμο':'Μη διαθέσιμο'}</span>
                  </div>
                  {#if guest || fan}
                    {@const href=shopEnquiryHref(ticket,'ticket_id',shopOwnerId)}
                    {#if href}<a class="catalog-enquiry" {href} data-mobile-public-card aria-label={'Ρώτησε για το εισιτήριο ' + ticket.name}>
                      Ρώτησε για το εισιτήριο <MobileIcon name="arrow" size={17}/>
                    </a>{/if}
                  {/if}
                </article>
              {:else}{@render noContent('Δεν υπάρχουν δημοσιευμένα εισιτήρια.')}{/each}
            {:else}
              {#each products as product (product.id)}
                <article class="panel catalog-item">
                  {#if product.image_url}
                    <div class="product-image">
                      {#key product.image_url}<ProductPhoto src={product.image_url} name={product.name}/>{/key}
                    </div>
                  {/if}
                  <strong class="category">{ownerName(product.organization_id)}</strong>
                  <h2>{product.name}</h2>
                  {#if product.description}<p>{product.description}</p>{/if}
                  {#if product.sizes.length}
                    <div class="sizes">Μεγέθη {#each product.sizes as size}<span class:chosen-size={selectedSize === size}>{size}</span>{/each}</div>
                  {/if}
                  <div class="catalog-details">
                    <strong>{formatShopPrice(product.price)}</strong>
                    <span class:available={product.in_stock}>{product.in_stock?'Σε απόθεμα':'Εξαντλήθηκε'}</span>
                  </div>
                  {#if guest || fan}
                    {@const href=shopEnquiryHref(product,'product_id',shopOwnerId)}
                    {#if href}<a class="catalog-enquiry" {href} data-mobile-public-card aria-label={'Ρώτησε για το προϊόν ' + product.name}>
                      Ρώτησε για το προϊόν <MobileIcon name="arrow" size={17}/>
                    </a>{/if}
                  {/if}
                </article>
              {:else}{@render noContent('Δεν υπάρχουν δημοσιευμένα προϊόντα.')}{/each}
            {/if}
          </div>
        {/snippet}
      </MobileShopFinder>
    {/key}
  {:else if view.kind==='academy'}
    {#if view.club?.description}<p class="intro">{view.club.description}</p>{/if}
    <nav class="links" aria-label="Ακαδημία">
      <a class="action" href={publicAppHref('contact',{organization_id:'lefteria_fc_academy'})}>
        Επικοινωνία με την Ακαδημία <MobileIcon name="arrow" size={17}/>
      </a>
      <a href={publicAppHref('fixtures',{organization_id:'lefteria_fc_academy'})}>Πρόγραμμα αγώνων</a>
      <a href={publicAppHref('news',{organization_id:'lefteria_fc_academy'})}>Νέα Ακαδημίας</a>
    </nav>
    {#if view.groups.length}
      <details class="academy-costs">
        <summary>Κόστος και δοκιμαστικά</summary>
        <AcademyFamilyCosts quotes={view.quotes} schedule={view.schedule} compact/>
      </details>
    {/if}
    <h2 class="section-title">Τμήματα Ακαδημίας</h2>
    {@const schedule = view.schedule}
    <MobileAcademyFinder groups={view.groups}>
      {#snippet children(visible)}
        <div class="cards">
          {#each visible as group (group.id)}
            <article class="panel team-card academy-team">
              {#if group.banner_url}<PublicImage src={group.banner_url} alt=""/>{/if}
              <div class="metadata">
                <h3>{group.name}</h3>
                {#if group.age_range}<strong>{group.age_range}</strong>{/if}
              </div>
              {#if group.location_name||group.city||group.season}
                <p class="group-place">{[group.location_name, group.city !== group.location_name ? group.city : null, group.season].filter(Boolean).join(' · ')}</p>
              {/if}
              {#if group.training_schedule}<p class="training"><MobileIcon name="clock" size={18}/>{group.training_schedule}</p>{/if}
              {#if group.description}<p>{group.description}</p>{/if}
              {#if guest || fan}
                {@const href=groupEnquiryHref(group,schedule,true)}
                {@const action=schedule.status==='open'?'Ζήτησε δοκιμαστικό':'Ρώτησε για το τμήμα'}
                {#if href}<a class="catalog-enquiry" {href} data-mobile-public-card aria-label={action+' · '+group.name}>
                  {action}<MobileIcon name="arrow" size={17}/>
                </a>{/if}
              {/if}
            </article>
          {:else}{@render noContent('Δεν υπάρχουν δημοσιευμένα τμήματα.')}{/each}
        </div>
      {/snippet}
    </MobileAcademyFinder>
  {:else if view.kind==='events'}
    <nav class="tabs" aria-label="Εκδηλώσεις">
      {#each ['upcoming','past','all'] as when}
        <a href={publicAppHref('events',{when})} aria-current={view.when===when?'page':undefined}>
          {when==='upcoming'?'Προσεχείς':when==='past'?'Προηγούμενες':'Όλες'}
        </a>
      {/each}
    </nav>
    <div class="cards events">
      {#each view.cards as event (event.id)}
        {@const localTime=eventTime(event.meta)}
        <article class="panel event">
          {#if event.image}<PublicImage src={event.image} alt=""/>{/if}
          <div class="event-copy">
            <time datetime={event.meta??undefined}>
              <MobileIcon name="calendar" size={18}/> {greekDate(event.meta)}{localTime?' · '+localTime:''}
            </time>
            <h2>{event.title}</h2>
            {#if event.event?.location}<strong>{event.event.location}</strong>{/if}
            {#if event.summary}<p>{event.summary}</p>{/if}
          </div>
        </article>
      {:else}{@render noContent('Δεν υπάρχουν δημοσιευμένες εκδηλώσεις.')}{/each}
    </div>
  {:else if view.kind==='about'||view.kind==='contact'}
    {#if view.kind==='about'}
      <nav class="tabs" aria-label="Οργανισμός">
        <a href={publicAppHref('about',{organization_id:'lefteria_fc'})} aria-current={view.organization==='lefteria_fc'?'page':undefined}>Πρώτη ομάδα</a>
        <a href={publicAppHref('about',{organization_id:'lefteria_fc_academy'})} aria-current={view.organization==='lefteria_fc_academy'?'page':undefined}>Ακαδημία</a>
      </nav>
    {/if}
    {#if groupContact}
      <a class="back" href={publicAppHref('academy')} data-sveltekit-replacestate>
        <MobileIcon name="back" size={18}/> Επιστροφή στα τμήματα
      </a>
    {:else if enquiry}
      <a class="back" href={enquiry.backHref} data-sveltekit-replacestate data-testid="shop-enquiry-back"><MobileIcon name="back" size={18}/>
        {enquiry.tab==='merchandise'?'Επιστροφή στα προϊόντα':'Επιστροφή στα εισιτήρια'}
      </a>
    {/if}
    <div class="club" class:contact={view.kind==='contact'}>
      {#if view.club && !enquiry && !groupContact}
        {@const info=view.club}
        {@const email=safeContactEmail(info.email)}
        {@const phone=phoneNumber(info.phone)}
        <article class="panel club-info">
          {#if view.kind==='about'&&info.stadium_image_url}
            <PublicImage src={info.stadium_image_url} alt="" class="stadium" eager/>
          {/if}
          <div class="identity">
            {#if info.logo_url}<PublicImage src={info.logo_url} alt=""/>{/if}
            <div>
              <strong class="category">{ownerName(view.organization)}</strong>
              <h2>{info.name}</h2>
            </div>
          </div>
          {#if view.kind==='about'}
            {#if info.motto}<blockquote>{info.motto}</blockquote>{/if}
            {#if info.description}<p>{info.description}</p>{/if}
            {#if info.history&&info.history!==info.description}<p>{info.history}</p>{/if}
          {/if}
          <address>
            {#if info.address}<span>{info.address}</span>{/if}
            {#if email}<a href={'mailto:'+email}>{email}</a>{:else if info.email}<span>{info.email}</span>{/if}
            {#if phone}<a href={'tel:'+phone}><MobileIcon name="phone" size={16}/> {info.phone}</a>{:else if info.phone}<span>{info.phone}</span>{/if}
          </address>
        </article>
      {:else if !enquiry && !groupContact}{@render noContent('Δεν υπάρχουν δημοσιευμένα στοιχεία.')}{/if}
      {#if view.kind==='about'}
        <a class="action" href={publicAppHref('contact',scopeParams(view.organization))}>
          {view.organization==='lefteria_fc_academy'?'Επικοινωνία με την Ακαδημία':'Επικοινωνία με τον σύλλογο'}
          <MobileIcon name="arrow" size={18}/>
        </a>
      {:else}
        {@const item=enquiry}
        {#key item?.href ?? groupContact?.slug ?? view.organization}
          <section class="panel contact-enquiry">
            <h2>Στείλτε μήνυμα</h2>
            <PublicContactForm organization={view.organization} email={view.club?.email}
              reference={item?.reference} group={groupContact} initialSubject={item?.initialSubject}
              confirmReference={item ? () => currentEnquiry(item) : undefined}>
              {#snippet privacyLink()}<a class="privacy-link" href="#app-contact-privacy" aria-haspopup="dialog" onclick={(event)=>{event.preventDefault();privacyDialog?.showModal();}}>πολιτική απορρήτου</a>{/snippet}
            </PublicContactForm>
          </section>
          <dialog class="privacy-dialog" bind:this={privacyDialog} aria-labelledby="app-contact-privacy">
            <header><h2 id="app-contact-privacy">Πολιτική Απορρήτου</h2><button type="button" onclick={()=>privacyDialog?.close()}>Κλείσιμο</button></header>
            {@render privacyIntroduction()}
            {@render privacySections()}
          </dialog>
        {/key}
      {/if}
    </div>
  {:else if view.kind==='potm'}
    {#if view.result.status==='published'}
      <section class="panel vote-results">
        <div class="metadata">
          <h2>{potmMonthLabel(view.result.monthKey)}</h2>
          <strong>Σύνολο ψήφων · {view.result.totalVotes}</strong>
        </div>
        <ol>
          {#each view.result.candidates as player (player.id)}
            <li>
              <span class="number">#{player.number}</span>
              <div>
                <h3>{player.name}</h3>
                {#if view.result.totalVotes&&player.votes!==null}
                  <meter min="0" max={view.result.totalVotes} value={player.votes} aria-label={'Ψήφοι για '+player.name}></meter>
                {/if}
              </div>
              <strong>{player.votes} {player.votes===1?'ψήφος':'ψήφοι'}</strong>
            </li>
          {/each}
        </ol>
      </section>
    {:else}{@render noContent('Δεν έχουν δημοσιευτεί επιβεβαιωμένα αποτελέσματα.')}{/if}
    {#if guest}
      <a class="action" href={guestLoginHref('potm')} data-testid="guest-potm-sign-in">Σύνδεση για ψηφοφορία <MobileIcon name="arrow" size={18}/></a>
    {/if}
  {/if}
</section>
<style>
  .in-app-public {
    --pad:clamp(14px,2vw,24px);
    display:grid; grid-template-columns:minmax(0,1fr); gap:clamp(14px,1.8vw,22px);
    min-width:0; width:100%; overflow-wrap:anywhere; color:var(--lf-text); font-size:15px;
  }
  h1,h2,h3,p,blockquote,ul,ol { margin:0; }
  h2 { font-size:var(--lf-workspace-section); }
  h3 { font-size:18px; }
  p { line-height:1.55; white-space:pre-line; }
  a { color:inherit; text-decoration:none; }
  .in-app-public :global(svg) { flex-shrink:0; }
  .football-owner { display:flex; flex-wrap:wrap; gap:4px; justify-self:start; }
  .football-owner a { display:inline-flex; align-items:center; min-height:44px; padding:6px 12px; font-size:14px; font-weight:700; color:var(--lf-muted); border-radius:var(--lf-radius); }
  .football-owner a[aria-current] { color:var(--lf-accent-bright); background:var(--lf-accent-wash); }
  [data-mobile-public-card]:focus-visible,.football-owner a:focus-visible,.pagination a:focus-visible,.back:focus-visible,.action:focus-visible { outline:2px solid var(--lf-accent); outline-offset:2px; }
  .tabs { display:flex; background:var(--lf-surface); border:1px solid var(--lf-line); flex-wrap:wrap; }
  .tabs a,.links a,.action,.back,.pagination a,address a {
    display:inline-flex; align-items:center; justify-content:center; gap:8px;
    min-height:44px; padding:8px 16px; font-weight:700; border-radius:var(--lf-radius);
  }
  .tabs a { flex:0 1 auto;min-width:0;min-height:48px; color:var(--lf-muted);text-wrap:balance; }
  .tabs a:focus-visible,.links a:focus-visible {outline:2px solid currentColor;outline-offset:-4px}
  .tabs a[aria-current] {font-weight:800;}
  .tabs.football-tabs { display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:1px;background:var(--lf-line); }
  .football-tabs a { background:var(--lf-surface);border-radius:0;text-align:center; }
  .football-tabs a[aria-current] {background:var(--lf-accent);color:var(--lf-on-accent);}
  .tabs a:hover,.links a:not(.action):hover { color:var(--lf-accent-bright); background:var(--lf-elevated); }
  .tabs a[aria-current] { color:var(--lf-text); background:var(--lf-accent-wash); box-shadow:inset 0 -3px var(--lf-accent); }
  .links,.pagination,.metadata,.match-meta,.match-info,.catalog-details,.sizes,address {
    display:flex; flex-wrap:wrap; align-items:center; gap:8px 14px;
  }
  .metadata,.pagination,.match-meta,.match-info,.catalog-details { justify-content:space-between; }
  .pagination,.back,.metadata,.category,.read,.match-meta { font-size:14px; }
  .pagination,.back,.metadata,.match-meta,.match-info,.sizes,.catalog-details span { color:var(--lf-muted); }
  .metadata strong,.read,.category,.match-meta strong,.match-info strong,.match-info :global(svg),.back,.pagination a,address a { color:var(--lf-accent-bright); }
  .action { justify-self:start; background:var(--lf-accent); color:var(--lf-on-accent); text-align:center; }
  .action:hover { background:var(--lf-accent-bright); }
  .back,.pagination a,address a { justify-self:start; padding-inline:0; }
  .back:hover,.pagination a:hover,address a:hover,.news-card:hover h2 { text-decoration:underline; text-underline-offset:4px; }
  .empty,.unavailable { padding:var(--pad); background:var(--lf-surface); border-inline-start:3px solid var(--lf-brand-edge); }
  .empty { grid-column:1/-1; color:var(--lf-muted); }
  .panel,.news-copy,.event-copy,.club,.article,.article-content {
    display:grid; grid-template-columns:minmax(0,1fr); align-content:start; min-width:0; gap:12px;
  }
  .panel { padding:var(--pad); border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); }
  .panel p { color:var(--lf-muted); }
  .panel :global(img),.article :global(img) { display:block; width:100%; object-fit:cover; }
  .cards { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,290px),1fr)); gap:16px; min-width:0; }
  .section-title { margin-top:8px; padding-left:12px; border-left:3px solid var(--lf-accent); }
  .news-card,.event { padding:0; gap:0; }
  .news-copy,.event-copy { padding:var(--pad); gap:10px; }
  .news-card :global(img),.event :global(img),.team-card :global(img) { aspect-ratio:16/9; max-height:330px; }
  .news-lead { grid-column:1/-1; background:var(--lf-paper); color:var(--lf-bg); border:0; border-top:4px solid var(--lf-accent); }
  .news-lead .metadata,.news-lead .metadata strong,.news-lead .read,.news-lead p { color:inherit; }
  .news-lead h2,.article h1 { font:800 clamp(26px,3.8vw,44px)/1.07 var(--lf-heading); text-wrap:balance; }
  .news-lead .news-copy { align-content:center; }
  .read,.event time,.shop-note,.training,.identity { display:flex; align-items:center; gap:10px; }
  .news-lead .read { justify-self:start; border-bottom:2px solid var(--lf-accent); padding-bottom:3px; }
  .article { width:min(100%,900px); margin-inline:auto; gap:18px; }
  .article .metadata { justify-content:start; }
  .article :global(img) { object-fit:contain; max-height:60svh; }
  .article-content { max-width:72ch; gap:18px; font-size:17px; }
  .article-content ul { padding-inline-start:22px; }
  .article-content h2 { margin-top:8px; }
  .intro { font-size:clamp(16px,1.55vw,20px); max-width:76ch; color:var(--lf-muted); }
  blockquote { border-inline-start:3px solid var(--lf-accent); padding-left:16px; font:700 var(--lf-workspace-section)/1.25 var(--lf-heading); }
  .table-wrap { min-width:0; overflow-x:auto; background:var(--lf-surface); border-top:3px solid var(--lf-accent); }
  table { width:100%; border-collapse:collapse; font-variant-numeric:tabular-nums; }
  caption { text-align:left; font:700 var(--lf-workspace-section)/1.2 var(--lf-heading); padding:var(--pad); }
  td,th { text-align:center; padding:12px clamp(6px,1.6vw,22px); border-bottom:1px solid var(--lf-line); }
  thead th,td { white-space:nowrap; overflow-wrap:normal; }
  th:first-child { text-align:left; padding-inline-start:var(--pad); width:55%; }
  thead { background:var(--lf-elevated); color:var(--lf-muted); }
  tr>:last-child { font-weight:800; color:var(--lf-accent-bright); background:var(--lf-accent-wash); }
  .match-cards { grid-template-columns:repeat(auto-fit,minmax(min(100%,350px),1fr)); }
  .match,.public-match-detail { gap:16px; }
  .match { grid-template-rows:auto 1fr auto; }
  .match h2 { align-self:center; font-size:clamp(17px,2.4vw,22px); }
  .match-cards a:hover,.news-card:not(.news-lead):hover { border-color:var(--lf-brand-edge); }
  .featured-match,.public-match-detail { grid-column:1/-1; border-top:3px solid var(--lf-accent); background:linear-gradient(120deg,var(--lf-elevated),var(--lf-surface) 70%); }
  .featured-match .scoreboard,.public-match-detail .scoreboard {
    background:radial-gradient(circle at center,transparent 46px,var(--lf-line) 47px 48px,transparent 49px),
      linear-gradient(90deg,transparent calc(50% - 1px),var(--lf-line) calc(50% - 1px) calc(50% + 1px),transparent calc(50% + 1px));
    min-height:112px;
  }
  .team-name {min-width:0;text-wrap:balance}
  .featured-match h2,.public-match-detail h2 { font-size:clamp(19px,3.1vw,36px); }
  .scoreboard { display:grid; grid-template-columns:minmax(0,1fr) auto minmax(0,1fr); align-items:center; gap:clamp(7px,2vw,24px); text-align:center; padding:12px 0; }
  .team-name { display:grid; justify-items:center; gap:10px; }
  .team-name :global(img) { width:clamp(44px,6vw,76px); aspect-ratio:1; object-fit:contain; }
  .detail-score { display:block; background:var(--lf-bg); color:var(--lf-accent-bright); font-size:1.35em; font-variant-numeric:tabular-nums; white-space:nowrap; padding:6px 10px; }
  .match-meta .live { padding:3px 8px; background:var(--lf-accent); color:var(--lf-on-accent); }
  .match-info { padding-top:12px; border-top:1px solid var(--lf-line); font-size:14px; }
  .match-info div { display:grid; gap:3px; }
  .match-info time { color:var(--lf-text); }
  .match-engagement [data-section-eyebrow] { color:var(--lf-accent); font-weight:700; font-size:13px; }
  .roster-cards { grid-template-columns:repeat(auto-fill,minmax(min(100%,182px),1fr)); }
  .roster-card { gap:6px; padding:12px; }
  .roster-card :global(img) { aspect-ratio:1; object-position:top; }
  .shirt { color:var(--lf-accent-bright); font:800 22px/1.1 var(--lf-heading); }
  .shop-note,.training { color:var(--lf-muted); font-size:14px; }
  .catalog,.events { grid-template-columns:repeat(auto-fill,minmax(min(100%,310px),1fr)); }
  .academy-team {display:flex;flex-direction:column;gap:12px;}
  .academy-team .metadata {align-items:baseline;}
  .academy-team .metadata h3 {font:700 clamp(1.25rem,2vw,1.625rem)/1.15 var(--lf-heading);text-wrap:balance;}
  .academy-team .metadata strong {font-variant-numeric:tabular-nums;}
  .academy-team .training {
    align-items:flex-start;padding:12px;border:0;border-inline-start:3px solid var(--lf-accent);
    background:var(--lf-accent-wash);color:var(--lf-text);font-size:.9375rem;font-variant-numeric:tabular-nums;
  }
  .academy-team .training :global(svg) {margin-top:2px;color:var(--lf-accent);}
  .academy-team .group-place {font-size:.9375rem;}
  .academy-costs summary {min-height:44px;padding-block:12px;cursor:pointer;color:var(--lf-accent-bright);font-weight:700}
  .academy-costs summary:focus-visible {outline:2px solid var(--lf-accent);outline-offset:2px}
  .contact-enquiry :global(.contact-reference button) {color:var(--lf-accent-bright)}
  .catalog-enquiry { display:flex; align-items:center; justify-content:space-between; gap:10px;
    min-height:44px; margin-top:auto; padding-top:8px; border-top:1px solid var(--lf-line);
    color:var(--lf-accent-bright); font-weight:700; font-size:14px; }
  .contact-enquiry :global(.contact-reference) { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-text); }
  .contact-enquiry :global(.contact-reference p) { color:var(--lf-muted); }
  .catalog-item { display:flex; flex-direction:column; }
  .catalog-item .product-image {aspect-ratio:4/3;min-width:0;min-height:0;overflow:hidden;}
  .catalog-item .product-image :global(img) {object-fit:contain;}
  .catalog-item .sizes .chosen-size {background:var(--lf-accent);color:var(--lf-on-accent);border-color:transparent}
  .catalog-item:focus-within {border-color:var(--lf-accent);}
  .catalog-details,.training { padding-top:12px; border-top:1px solid var(--lf-line); }
  .catalog-details { margin-top:auto; }
  .catalog-details strong { font:800 24px/1.1 var(--lf-heading); font-variant-numeric:tabular-nums; }
  .catalog-details .available { color:var(--lf-accent-bright); }
  .ticket { border-inline-start:3px solid var(--lf-accent); }
  .ticket .catalog-details { border-top-style:dashed; }
  .sizes { gap:6px; font-size:14px; }
  .sizes span { min-width:30px; text-align:center; padding:4px; background:var(--lf-bg); border:1px solid var(--lf-line); color:var(--lf-text); }
  .team-card h3 { font-size:var(--lf-workspace-section); color:var(--lf-text); }
  .event time,.shop-note :global(svg),.training :global(svg) { font-weight:700; color:var(--lf-accent-bright); }
  .club { justify-items:start; gap:18px; }
  .club-info,.contact-enquiry { width:100%; min-width:0; }
  .club-info { border-top:3px solid var(--lf-accent); }
  .club-info p { max-width:76ch; font-size:16px; }
  .identity :global(img) { width:60px; height:60px; object-fit:contain; }
  .club-info :global(.stadium) { max-height:320px; aspect-ratio:16/7; }
  address { font-style:normal; gap:0 20px; }
  address span { flex-basis:100%; }
  .contact-enquiry :global(.contact-message-form) { padding-top:0; }
  .vote-results { max-width:820px; }
  .vote-results h2 { color:var(--lf-text); text-transform:capitalize; }
  .vote-results ol { list-style:none; padding:0; }
  .vote-results li { display:grid; grid-template-columns:auto minmax(0,1fr) auto; gap:12px; align-items:center; padding:16px 0; border-top:1px solid var(--lf-line); }
  .number { width:42px; padding:10px 0; text-align:center; color:var(--lf-accent-bright); background:var(--lf-accent-wash); font:800 18px/1 var(--lf-heading); }
  meter { display:block; appearance:none; border:none; width:100%; height:6px; margin-top:8px; background:var(--lf-line); }
  meter::-webkit-meter-bar { border:0; background:var(--lf-line); }
  meter::-webkit-meter-optimum-value { background:var(--lf-accent); }
  meter::-moz-meter-bar { background:var(--lf-accent); }
  .contact-enquiry :global(.public-button) { min-height:44px; padding:9px 14px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-text); }
  .contact-enquiry :global(.contact-send-button) { background:var(--lf-accent); color:var(--lf-on-accent); }
  .privacy-link { display:inline; padding:0; border:0; background:none; color:var(--lf-accent); text-decoration:underline; cursor:pointer; }
  .privacy-dialog { box-sizing:border-box; width:min(680px,calc(100% - 32px)); max-height:85dvh; padding:0 18px 18px; color:var(--lf-text); background:var(--lf-surface); border:1px solid var(--lf-line); overscroll-behavior:contain; }
  .privacy-dialog::backdrop { background:rgb(0 0 0 / 75%); }
  .privacy-dialog header { position:sticky;top:0;z-index:1;display:flex;align-items:center;justify-content:space-between;gap:12px;padding:12px 0;background:var(--lf-surface); }
  .privacy-dialog header button { min-height:44px;padding:6px 12px;color:var(--lf-text);background:var(--lf-bg);border:1px solid var(--lf-line);border-radius:var(--lf-radius);cursor:pointer; }
  @media(min-width:850px) {
    .news-lead:has(:global(img)) { grid-template-columns:minmax(0,1.15fr) minmax(0,1fr); align-content:stretch; }
    .news-lead :global(img) { height:100%; max-height:480px; }
    .contact:has(.club-info) { grid-template-columns:minmax(240px,1fr) minmax(0,2fr); align-items:start; }
    .contact address { display:grid; }
  }
  @media(max-width:767px) {
    .in-app-public { font-size:14px; }
    .cards { gap:12px; }
    .tabs a { flex:1 1 0; padding:8px 5px; text-align:center; min-height:44px; }
    .metadata,.pagination,.back,.match-meta,.match-info { gap:6px 10px; font-size:13px; }
    .roster-cards { grid-template-columns:repeat(2,minmax(0,1fr)); }
    .match-meta { gap:6px; }
    .detail-score { padding:5px 7px; }
    .article-content { font-size:16px; }
    .links { gap:4px 8px; }
    .links a { padding-inline:10px; }
    .club { gap:12px; }
    table { font-size:14px; }
    td,th { padding:12px 6px; }
    th:first-child { padding-left:10px; }
  }
  @media(max-width:560px) {
    .tabs.football-tabs {grid-template-columns:repeat(2,minmax(0,1fr));}
    .football-owner { display:grid;grid-template-columns:repeat(2,minmax(0,1fr));justify-self:stretch; }
    .football-owner a {justify-content:center;text-align:center;min-width:0;}
    .news-card:not(.news-lead):has(:global(img)) {
      grid-template-columns:minmax(80px,28%) minmax(0,1fr);align-content:stretch;
    }
    .news-card:not(.news-lead) :global(img) {
      aspect-ratio:1;max-height:none;align-self:start;margin:12px 0 0 12px;width:calc(100% - 12px);border-radius:var(--lf-radius);
    }
    .news-card:not(.news-lead) .news-copy {padding:12px;gap:8px;}
    .news-card:not(.news-lead) h2 {font:700 1.25rem/1.15 var(--lf-heading);text-wrap:pretty;}
    .news-card:not(.news-lead) p {display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:3;line-clamp:3;overflow:hidden;}
  }
  @media(max-width:440px) {
    td,th { padding-inline:4px; }
    .team-name :global(img) { width:40px; }
    .sizes { gap:4px; }
    .vote-results li { gap:9px; }
    .number { width:36px; }
  }
</style>
