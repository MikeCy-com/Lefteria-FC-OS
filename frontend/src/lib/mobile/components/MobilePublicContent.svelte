<script lang="ts">
  import type {Snippet} from 'svelte';
  import type {MobilePublicView} from '../../server/mobile-public-content';
  import {TAB_NAMES,publicAppHref,type PublicAppTab} from '../navigation';
  import {guestLoginHref,guestMatchLoginHref} from '../guest-navigation';
  import {articleSegment,greekDate,markdownBlocks,inlineTokens,fixtureStatus} from '../../public/content';
  import {formatShopPrice,type ShopOrganization,type ShopTab} from '../../public/shop';
  import type { PublicFixture } from '../../public/types';
  import type {FanMatchEntry} from '../../public/fan-match-entry';
  import {fixtureSegment} from '../../public/public-urls';
  import PublicImage from '../../public/PublicImage.svelte';
  import PublicContactForm from '../../public/PublicContactForm.svelte';
  import { privacyIntroduction, privacySections } from '../../public/privacy-policy.svelte';
  let privacyDialog = $state<HTMLDialogElement>();
  let {tab,view,guest=false,memberMatch=false,matchId=null,matchActions}:{tab:PublicAppTab;view:MobilePublicView;guest?:boolean;memberMatch?:boolean;matchId?:string|null;matchActions?:Snippet<[PublicFixture,FanMatchEntry]>}=$props();
  const matches=$derived(view.kind==='football'?view.fixtures.filter(item=>tab==='matches'?item.status==='Completed':tab==='fixtures'?item.status!=='Completed':true):[]);
  const featuredMatch=$derived(matches[0]);
  const selectedMatch=$derived(view.kind==='football'?view.selectedMatch??null:null);
  const showingMatch=$derived(view.kind==='football'&&view.matchSelector!==undefined || matchId!==null);
  function matchHref(row:PublicFixture){const match=fixtureSegment(row);return match?publicAppHref('matches',{match}):null;}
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
  const shopOwner=$derived(view.kind==='shop'?view.organization:view.kind==='unavailable'?view.shopRetry?.organization:null);
  const shopScopeLabel=$derived(shopOwner==='lefteria_fc_academy'?'Ακαδημία':shopOwner==='lefteria_fc'?'Πρώτη ομάδα':null);
  const newsScopes=[{id:null,label:'Όλα'},{id:'lefteria_fc',label:'Πρώτη ομάδα'},{id:'lefteria_fc_academy',label:'Ακαδημία'}] as const;
  const academyFootball=$derived(view.kind==='football'&&
    (selectedMatch?.organization_id==='lefteria_fc_academy'||view.organization==='lefteria_fc_academy'));
  const academyRetry=$derived(view.kind==='unavailable'&&view.organization==='lefteria_fc_academy');
  const footballTabs=$derived(academyFootball ? ['matches','fixtures'] as const : ['matches','fixtures','standings','team'] as const);
  function footballHref(section:'matches'|'fixtures'|'standings'|'team'){
    return publicAppHref(section,scopeParams(academyFootball?'lefteria_fc_academy':null));
  }
</script>
{#snippet text(value:string)}
  {#each inlineTokens(value) as token}
    {#if token.kind==='strong'}<strong>{token.text}</strong>{:else}{token.text}{/if}
  {/each}
{/snippet}
{#snippet matchCard(match: PublicFixture)}
  {#if match.competition}<small class="competition">{match.competition}</small>{/if}
  <h2>
    <span class="team-name">{#if match.home_team_logo}<PublicImage src={match.home_team_logo} alt="" />{/if}{match.home_team}</span>
    <strong>{match.home_score!==null && match.away_score!==null ? match.home_score+' – '+match.away_score : 'VS'}</strong>
    <span class="team-name">{#if match.away_team_logo}<PublicImage src={match.away_team_logo} alt="" />{/if}{match.away_team}</span>
  </h2>
  <small><time datetime={match.match_date}>{greekDate(match.match_date)} {match.match_time ?? ''}</time> <span>{fixtureStatus(match)}</span></small>
  {#if match.venue}<small>{match.venue}</small>{/if}
{/snippet}
<section class="in-app-public" data-testid="mobile-public-screen" data-public-tab={tab}>
  <header class="app-workspace-heading"><h1>{view.kind==='article'?view.article.title:TAB_NAMES[tab]}{academyFootball||academyRetry?' · Ακαδημία':shopScopeLabel?' · '+shopScopeLabel:''}</h1></header>
  {#if view.kind==='none'||view.kind==='unavailable'}
    <div class="panel" role="status"><p>Το περιεχόμενο δεν είναι διαθέσιμο αυτή τη στιγμή.</p>
      {#if view.kind==='unavailable'&&tab==='shop'&&view.shopRetry===null}
        <p>Μη έγκυρη επιλογή καταλόγου.</p>
      {:else if view.kind==='unavailable'&&tab==='shop'&&view.shopRetry}
        <a href={shopHref(view.shopRetry.organization,view.shopRetry.tab)} data-sveltekit-reload>Δοκίμασε ξανά</a>
      {:else}<a href={publicAppHref(tab,scopeParams(academyRetry?'lefteria_fc_academy':null))} data-sveltekit-reload>Δοκίμασε ξανά</a>{/if}
    </div>
  {:else if view.kind==='news'}
    <nav aria-label="Νέα ανά οργανισμό">
      {#each newsScopes as scope}
        <a href={publicAppHref('news',scopeParams(scope.id))} aria-current={view.scope===scope.id?'page':undefined}>{scope.label}</a>
      {/each}
    </nav>
    <div class="cards">
      {#each view.news.items as article, index (article.id)}
        <a class="panel news-card" class:news-lead={index===0&&view.page===1} href={publicAppHref('news',{article:articleSegment(article),organization_id:article.organization_id})} data-testid="mobile-public-article-link">
          {#if article.image_url}<PublicImage src={article.image_url} alt=""/>{/if}
          <div class="news-copy"><small>{article.category} · {greekDate(article.created_at)}</small><h2>{article.title}</h2><p>{article.excerpt}</p></div>
        </a>
      {:else}<p>Δεν υπάρχουν δημοσιευμένα νέα.</p>{/each}
    </div>
    <nav aria-label="Σελίδες ειδήσεων">
      {#if view.page>1}<a href={publicAppHref('news',{...scopeParams(view.scope),page:String(view.page-1)})}>‹ Προηγούμενη</a>{/if}
      {#if view.page*12<Number(view.news.total)}<a href={publicAppHref('news',{...scopeParams(view.scope),page:String(view.page+1)})}>Επόμενη ›</a>{/if}
    </nav>
  {:else if view.kind==='article'}
    <article class="panel article" data-testid="mobile-public-article">
      <a href={publicAppHref('news',scopeParams(view.scope))}>‹ Όλα τα νέα</a>
      {#if view.article.image_url}<PublicImage src={view.article.image_url} alt=""/>{/if}
      <small>{view.article.category} · {greekDate(view.article.created_at)}</small>
      {#if view.article.excerpt}<p>{view.article.excerpt}</p>{/if}
      {#each markdownBlocks(view.article.content) as block}
        {#if block.kind==='heading'}<h3>{@render text(block.text)}</h3>
        {:else if block.kind==='list'}<ul>{#each block.items??[] as item}<li>{@render text(item)}</li>{/each}</ul>
        {:else if block.kind==='quote'}<blockquote>{@render text(block.text)}</blockquote>
        {:else}<p>{@render text(block.text)}</p>{/if}
      {/each}
    </article>
  {:else if view.kind==='football'}
    {#if memberMatch}
      <nav aria-label="Πλοήγηση αγώνα"><a href={publicAppHref('matches')} data-testid="member-public-match-back">‹ Οι αγώνες μου</a></nav>
    {:else}
      <nav aria-label="Ποδόσφαιρο">
        {#each footballTabs as section}
          <a href={footballHref(section)} aria-current={tab===section?'page':undefined}>{TAB_NAMES[section]}</a>
        {/each}
      </nav>
    {/if}
    {#if tab==='standings'}
      {#if !view.sectionsAvailable}<p role="status">Η βαθμολογία δεν είναι διαθέσιμη.</p>
      {:else if view.standings.length}
        {#each [...new Set(view.standings.map(row=>row.competition))] as competition}
          <div class="panel table-wrap"><h2>{competition}</h2><table><thead><tr><th>Ομάδα</th><th>Αγ.</th><th>Ν</th><th>Ι</th><th>Η</th><th>Β.</th></tr></thead><tbody>
            {#each view.standings.filter(row=>row.competition===competition) as row (row.id)}
              <tr><th>{row.team_name}</th><td>{row.played}</td><td>{row.won}</td><td>{row.drawn}</td><td>{row.lost}</td><td>{row.points}</td></tr>
            {/each}
          </tbody></table></div>
        {/each}
      {:else}<p>Δεν έχει δημοσιευτεί βαθμολογία.</p>{/if}
    {:else if tab==='team'}
      <div class="cards">{#each view.teams as team (team.id)}<article class="panel">
        {#if team.banner_url}<PublicImage src={team.banner_url} alt=""/>{/if}<h2>{team.name}</h2><p>{team.description??''}</p>
      </article>{:else}<p>Δεν έχουν δημοσιευτεί ομάδες.</p>{/each}</div>
      <h2>Ρόστερ</h2>
      {#if !view.sectionsAvailable}<p>Το ρόστερ δεν είναι διαθέσιμο.</p>
      {:else}<div class="cards roster-cards">{#each view.players as player (player.id)}<article class="panel roster-card">
        {#if player.image_url}<PublicImage src={player.image_url} alt=""/>{/if}
        <h3>#{player.number} · {player.name}</h3><p>{player.position??''}</p>
      </article>{:else}<p>Δεν έχουν δημοσιευτεί παίκτες.</p>{/each}</div>{/if}
    {:else}
      {#if showingMatch}
        {#if selectedMatch}
          {@const backTab=selectedMatch.status==='Completed'?'matches':'fixtures'}
          <article class="panel public-match-detail" data-testid="public-match-detail">
            {#if !memberMatch}<a href={footballHref(backTab)} data-testid="public-match-back">‹ {backTab==='matches'?'Αποτελέσματα αγώνων':'Πρόγραμμα αγώνων'}</a>{/if}
            <small>{selectedMatch.competition??'ΛΕΥΤΕΡΙΑ FC'} · <time datetime={selectedMatch.match_date}>{greekDate(selectedMatch.match_date)}</time> · {fixtureStatus(selectedMatch)}</small>
            <div class="detail-scoreboard">
              <div class="detail-team">{#if selectedMatch.home_team_logo}<PublicImage src={selectedMatch.home_team_logo} alt=""/>{/if}<strong>{selectedMatch.home_team}</strong></div>
              <strong class="detail-score">{selectedMatch.home_score!==null&&selectedMatch.away_score!==null?selectedMatch.home_score+' – '+selectedMatch.away_score:'–'}</strong>
              <div class="detail-team">{#if selectedMatch.away_team_logo}<PublicImage src={selectedMatch.away_team_logo} alt=""/>{/if}<strong>{selectedMatch.away_team}</strong></div>
            </div>
            {#if selectedMatch.match_time}<p>Ώρα έναρξης · {selectedMatch.match_time}</p>{/if}
            {#if selectedMatch.venue}<p>Γήπεδο · {selectedMatch.venue}</p>{/if}
          </article>
          {@const slug=fixtureSegment(selectedMatch)}
          {#if guest && view.matchEntry && slug}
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
              <a href={guestMatchLoginHref(slug)} data-testid="guest-match-sign-in">Σύνδεση για τον αγώνα ›</a>
            </section>
          {:else if !guest && view.memberEntry}
            {@render matchActions?.(selectedMatch,view.memberEntry)}
          {/if}
        {:else}<p class="panel" role="status" data-testid="public-match-unavailable">Ο αγώνας δεν είναι δημοσιευμένος ή δεν είναι διαθέσιμος.</p>{/if}
      {:else}
        <div class="cards match-cards">{#each matches as match (match.id)}
          {@const href=matchHref(match)}
          {#if href}<a class="panel match" class:featured-match={match===featuredMatch} href={href} data-testid="public-match-link">
            {@render matchCard(match)}
          </a>{:else}<article class="panel match">
            {@render matchCard(match)}
          </article>{/if}
        {:else}<p>Δεν υπάρχουν δημοσιευμένοι αγώνες.</p>{/each}</div>
      {/if}
    {/if}
  {:else if view.kind==='shop'}
    <nav aria-label="Κατάστημα"><a href={shopHref(view.organization,'tickets')} aria-current={view.catalog.tab==='tickets'?'page':undefined}>Εισιτήρια</a><a href={shopHref(view.organization,'merchandise')} aria-current={view.catalog.tab==='merchandise'?'page':undefined}>Προϊόντα</a></nav>
    {#if shopScopeLabel}<p data-testid="mobile-shop-scope">Κατάλογος: {shopScopeLabel}</p>{/if}
    <p>Δημοσιευμένος κατάλογος. Οι ηλεκτρονικές αγορές δεν είναι ακόμη διαθέσιμες.</p>
    <div class="cards catalog">
      {#if view.catalog.tab==='tickets'}
        {#each view.catalog.tickets as ticket (ticket.id)}
          <article class="panel catalog-item">
            <h2>{ticket.name}</h2>
            {#if ticket.description}<p>{ticket.description}</p>{/if}
            <div class="catalog-details"><strong>{formatShopPrice(ticket.price)}</strong><span class:available={ticket.available}>{ticket.available?'Διαθέσιμο':'Μη διαθέσιμο'}</span></div>
          </article>
        {:else}<p>Δεν υπάρχουν δημοσιευμένα εισιτήρια.</p>{/each}
      {:else}
        {#each view.catalog.products as product (product.id)}
          <article class="panel catalog-item">
            <PublicImage src={product.image_url} alt={product.name}/>
            <h2>{product.name}</h2>
            {#if product.description}<p>{product.description}</p>{/if}
            {#if product.sizes.length}<small>Μεγέθη: {product.sizes.join(' · ')}</small>{/if}
            <div class="catalog-details"><strong>{formatShopPrice(product.price)}</strong><span class:available={product.in_stock}>{product.in_stock?'Σε απόθεμα':'Εξαντλήθηκε'}</span></div>
          </article>
        {:else}<p>Δεν υπάρχουν δημοσιευμένα προϊόντα.</p>{/each}
      {/if}
    </div>
  {:else if view.kind==='academy'}
    {#if view.club?.description}<p>{view.club.description}</p>{/if}
    <div class="cards">{#each view.groups as group (group.id)}<article class="panel">
      {#if group.banner_url}<PublicImage src={group.banner_url} alt=""/>{/if}<h2>{group.name}</h2><small>{group.age_range??''}</small><p>{group.description??''}</p><p>{group.training_schedule??''}</p>
    </article>{:else}<p>Δεν υπάρχουν δημοσιευμένα τμήματα.</p>{/each}</div>
    <a href={publicAppHref('contact',{organization_id:'lefteria_fc_academy'})}>Επικοινωνία με την Ακαδημία ›</a>
  {:else if view.kind==='events'}
    <nav aria-label="Εκδηλώσεις">{#each ['upcoming','past','all'] as when}<a href={publicAppHref('events',{when})} aria-current={view.when===when?'page':undefined}>{when==='upcoming'?'Προσεχείς':when==='past'?'Προηγούμενες':'Όλες'}</a>{/each}</nav>
    <div class="cards">{#each view.cards as event (event.id)}<article class="panel">
      {#if event.image}<PublicImage src={event.image} alt=""/>{/if}<h2>{event.title}</h2><small>{greekDate(event.meta)} · {event.event?.location??''}</small><p>{event.summary??''}</p>
    </article>{:else}<p>Δεν υπάρχουν δημοσιευμένες εκδηλώσεις.</p>{/each}</div>
  {:else if view.kind==='about'||view.kind==='contact'}
    {#if view.kind==='about'}
      <nav aria-label="Οργανισμός"><a href={publicAppHref('about',{organization_id:'lefteria_fc'})} aria-current={view.organization==='lefteria_fc'?'page':undefined}>Πρώτη ομάδα</a><a href={publicAppHref('about',{organization_id:'lefteria_fc_academy'})} aria-current={view.organization==='lefteria_fc_academy'?'page':undefined}>Ακαδημία</a></nav>
    {/if}
    {#if view.club}<article class="panel">
      <h2>{view.club.name}</h2><p>{view.club.description??''}</p>
      {#if view.club.address}<p>{view.club.address}</p>{/if}
      {#if view.club.email}<p>{view.club.email}</p>{/if}
      {#if view.club.phone}<p>{view.club.phone}</p>{/if}
    </article>{:else}<p>Δεν υπάρχουν δημοσιευμένα στοιχεία.</p>{/if}
    {#if view.kind==='contact'}
      {#key view.organization}
        <section class="panel contact-enquiry">
          <h2>Στείλτε μήνυμα</h2>
          <PublicContactForm organization={view.organization} email={view.club?.email}>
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
  {:else if view.kind==='potm'}
    {#if view.result.status==='published'}
      <div class="cards">{#each view.result.candidates as player (player.id)}<article class="panel"><h2>{player.name}</h2><p>{player.votes} ψήφοι</p></article>{/each}</div>
    {:else}<p>Δεν έχουν δημοσιευτεί επιβεβαιωμένα αποτελέσματα.</p>{/if}
    {#if guest}<a href={guestLoginHref('potm')} data-testid="guest-potm-sign-in">Σύνδεση για ψηφοφορία ›</a>{/if}
  {/if}
</section>
<style>
  .match-engagement [data-section-eyebrow] { margin:0 0 7px; color:var(--lf-accent); font:700 11px/1.2 var(--lf-body); letter-spacing:.08em; }
  .match-engagement h2[data-section-title] { font:700 clamp(22px,2.4vw,32px)/1.04 var(--lf-heading); text-transform:uppercase; }
  .contact-enquiry { display:grid; gap:12px; }
  .contact-enquiry :global(.public-button) { min-height:44px; padding:9px 14px; border:1px solid var(--lf-line); border-radius:7px; background:var(--lf-surface); color:var(--lf-text); }
  .contact-enquiry :global(.contact-send-button) { background:var(--lf-accent); color:var(--lf-on-accent); }
  .privacy-link { display:inline; padding:0; border:0; background:none; color:var(--lf-accent); text-decoration:underline; cursor:pointer; }
  .privacy-dialog { box-sizing:border-box; width:min(680px,calc(100% - 32px)); max-height:85dvh; padding:0 18px 18px; color:var(--lf-text); background:var(--lf-surface); border:1px solid var(--lf-line); overscroll-behavior:contain; }
  .privacy-dialog::backdrop { background:rgb(0 0 0 / 75%); }
  .privacy-dialog header { position:sticky;top:0;z-index:1;display:flex;align-items:center;justify-content:space-between;gap:12px;padding:12px 0;background:var(--lf-surface); }
  .privacy-dialog header button { min-height:44px;padding:6px 12px;color:var(--lf-text);background:var(--lf-bg);border:1px solid var(--lf-line);border-radius:6px;cursor:pointer; }
  .in-app-public { display:grid; gap:clamp(15px,2.4vw,27px); min-width:0; width:100%; color:var(--lf-text); }
  nav { display:flex; flex-wrap:wrap; gap:0 12px; border-bottom:1px solid var(--lf-line); }
  a { color:inherit; text-decoration:none; }
  nav a, .in-app-public > a, .article > a, .panel > a { display:inline-flex; align-items:center; justify-self:start; width:fit-content; min-height:44px; padding:8px 13px; border:1px solid var(--lf-line); border-radius:8px; color:var(--lf-text); font-weight:600; }
  nav a:hover, .in-app-public > a:hover, .article > a:hover, .panel > a:hover { border-color:var(--lf-brand-edge); color:var(--lf-accent-bright); }
  nav a { border:0; border-radius:0; border-bottom:3px solid transparent; }
  nav a[aria-current='page'] { border-bottom-color:var(--lf-accent); color:var(--lf-accent-bright); }
  .cards { display:grid; grid-template-columns:repeat(auto-fill,minmax(min(100%,240px),1fr)); gap:14px; min-width:0; }
  .panel { display:grid; align-content:start; gap:9px; min-width:0; padding:16px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); overflow-wrap:anywhere; }
  .panel :global(img) { display:block; width:100%; max-height:310px; object-fit:contain; border-radius:7px; }
  .panel h2, .panel h3, .panel p { margin:0; }
  .panel h2 { font-size:25px; }
  .panel small { color:var(--lf-muted); }
  .panel p { white-space:pre-line; line-height:1.55; }
  .news-card { overflow:hidden; padding:0; gap:0; background:var(--lf-paper); color:var(--lf-bg); }
  .news-copy { display:grid; align-content:center; gap:9px; padding:16px; }
  .news-card small { color:#4b4b50; }
  .news-card:hover h2 { text-decoration:underline; }
  .news-card :global(img) { aspect-ratio:16/9; object-fit:cover; border-radius:0; }
  .news-lead { grid-column:1/-1; border-top:3px solid var(--lf-accent); }
  .news-lead h2 { font-size:clamp(30px,5vw,58px); line-height:.97; }
  .news-lead .news-copy { padding:clamp(17px,3vw,34px); }
  .article { gap:16px; max-width:860px; }
  .article p { max-width:72ch; font-size:16px; }
  .table-wrap { overflow-x:auto; }
  table { width:100%; border-collapse:collapse; }
  th, td { padding:9px; border-bottom:1px solid var(--lf-line); text-align:left; }
  .match-cards { grid-template-columns:repeat(auto-fill,minmax(min(100%,320px),1fr)); }
  .match-cards a { color:inherit; transition:border-color .18s ease,transform .18s ease; }
  .match-cards a:hover { border-color:var(--lf-brand-edge); transform:translateY(-2px); }
  .public-match-detail { max-width:860px; padding:clamp(20px,5vw,46px); border-top:3px solid var(--lf-accent); }
  .public-match-detail>a { min-height:44px; color:var(--lf-accent-bright); }
  .detail-scoreboard { display:grid; grid-template-columns:minmax(0,1fr) auto minmax(0,1fr); align-items:center; gap:clamp(12px,4vw,36px); padding:clamp(20px,4vw,40px) 0; border-block:1px solid var(--lf-line); }
  .detail-team { display:grid; justify-items:center; gap:12px; text-align:center; }
  .detail-team :global(img) { width:clamp(54px,10vw,90px); height:clamp(54px,10vw,90px); object-fit:contain; }
  .detail-team strong { font-size:clamp(15px,3vw,26px); }
  .detail-score { padding:7px 12px; background:var(--lf-bg); color:var(--lf-accent-bright); font-size:clamp(23px,6vw,48px); font-variant-numeric:tabular-nums; white-space:nowrap; }
  .match-cards>a:hover h2 { color:var(--lf-accent-bright); }
  .match small { display:flex; align-items:start; justify-content:space-between; gap:12px; }
  .match small span { color:var(--lf-accent-bright); }
  .match h2 { display:grid; grid-template-columns:minmax(0,1fr) auto minmax(0,1fr); align-items:center; gap:9px; text-align:center; font-size:clamp(18px,4vw,26px); }
  .match h2 strong { padding:5px 9px; background:var(--lf-bg); color:var(--lf-accent); font-variant-numeric:tabular-nums; white-space:nowrap; }
  .featured-match { grid-column:1/-1; gap:19px; padding:clamp(18px,4vw,40px); border-top:3px solid var(--lf-accent); background:linear-gradient(130deg,#2c2619,var(--lf-surface)); }
  .featured-match h2 { font-size:clamp(23px,5.3vw,58px); }
  .team-name { display:grid; justify-items:center; align-content:center; gap:6px; }
  .team-name :global(img) { width:36px; height:36px; object-fit:contain; }
  .roster-cards { grid-template-columns:repeat(auto-fill,minmax(min(100%,150px),1fr)); }
  .roster-card :global(img) { aspect-ratio:1; object-fit:cover; }
  .catalog-item { align-content:stretch; }
  .catalog-item :global(img) { aspect-ratio:4/3; background:var(--lf-bg); }
  .catalog-details { align-self:end; display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:7px; padding-top:9px; border-top:1px solid var(--lf-line); }
  .catalog-details strong { color:var(--lf-accent-bright); font-size:19px; font-variant-numeric:tabular-nums; }
  .catalog-details span { padding:3px 6px; border:1px solid var(--lf-line); border-radius:6px; color:var(--lf-muted); font-size:12px; }
  .catalog-details .available { border-color:var(--lf-brand-edge); color:var(--lf-text); }
  @media(max-width:767px) {
    .in-app-public { gap:12px; }
    .in-app-public[data-public-tab='matches'] { padding-top:12px; }
    .panel { gap:8px; border-radius:12px; }
    .panel h2, .news-lead h2, .featured-match h2 { font-size:16px; line-height:1.2; }
    .news-card { padding:16px; border:1px solid var(--lf-line); background:var(--lf-surface); color:var(--lf-text); }
    .news-copy, .news-lead .news-copy { gap:6px; padding:0; }
    .news-card :global(img) { max-height:240px; border-radius:8px; }
    .news-card small { color:var(--lf-muted); }
    nav { gap:6px; border:0; }
    nav a { padding:8px 10px; border:1px solid var(--lf-line); border-radius:8px; background:var(--lf-surface); font-size:12px; }
    nav a[aria-current='page'] { border-color:var(--lf-accent); background:var(--lf-accent); color:var(--lf-on-accent); }
    .article p { font-size:14px; }
    .public-match-detail, .featured-match { padding:16px; gap:9px; border:1px solid var(--lf-line); background:var(--lf-surface); }
    .match h2 { padding:8px 0; font:600 13px/1.3 var(--lf-body); }
    .match h2 strong { background:transparent; color:var(--lf-text); font:700 26px/1 var(--lf-heading); }
    .match small { font-size:12px; }
    .competition { text-transform:uppercase; letter-spacing:.04em; }
  }
  @media(min-width:730px) and (max-width:1023px), (min-width:1180px) {
    .news-lead:has(:global(img)) { grid-template-columns:minmax(0,1.2fr) minmax(0,1fr); align-items:stretch; }
    .news-lead :global(img) { height:100%; max-height:430px; }
  }
</style>
