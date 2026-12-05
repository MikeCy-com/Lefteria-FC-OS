<script lang="ts">
  import type {MobilePublicView} from '../../server/mobile-public-content';
  import {TAB_NAMES,publicAppHref,type PublicAppTab} from '../navigation';
  import {guestLoginHref} from '../guest-navigation';
  import {greekDate,markdownBlocks,inlineTokens,fixtureStatus} from '../../public/content';
  import {formatShopPrice} from '../../public/shop';
  import PublicImage from '../../public/PublicImage.svelte';
  let {tab,view,guest=false}:{tab:PublicAppTab;view:MobilePublicView;guest?:boolean}=$props();
  const matches=$derived(view.kind==='football'?view.fixtures.filter(item=>tab==='matches'?item.status==='Completed':tab==='fixtures'?item.status!=='Completed':true):[]);
  const scopeParams=(scope:string|null):Record<string,string>=>scope?{organization_id:scope}:{};
  const newsScopes=[{id:null,label:'Όλα'},{id:'lefteria_fc',label:'Πρώτη ομάδα'},{id:'lefteria_fc_academy',label:'Ακαδημία'}] as const;
  const footballTabs=['matches','fixtures','standings','team'] as const;
</script>
{#snippet text(value:string)}
  {#each inlineTokens(value) as token}
    {#if token.kind==='strong'}<strong>{token.text}</strong>{:else}{token.text}{/if}
  {/each}
{/snippet}
<section class="in-app-public" data-testid="mobile-public-screen" data-public-tab={tab}>
  <header><p>ΛΕΥΤΕΡΙΑ FC</p><h1>{TAB_NAMES[tab]}</h1></header>
  {#if view.kind==='none'||view.kind==='unavailable'}
    <div class="panel" role="status"><p>Το περιεχόμενο δεν είναι διαθέσιμο αυτή τη στιγμή.</p><a href={publicAppHref(tab)} data-sveltekit-reload>Δοκίμασε ξανά</a></div>
  {:else if view.kind==='news'}
    <nav aria-label="Νέα ανά οργανισμό">
      {#each newsScopes as scope}
        <a href={publicAppHref('news',scopeParams(scope.id))} aria-current={view.scope===scope.id?'page':undefined}>{scope.label}</a>
      {/each}
    </nav>
    <div class="cards">
      {#each view.news.items as article (article.id)}
        <a class="panel news-card" href={publicAppHref('news',{article:article.id,organization_id:article.organization_id})} data-testid="mobile-public-article-link">
          {#if article.image_url}<PublicImage src={article.image_url} alt=""/>{/if}
          <small>{article.category} · {greekDate(article.created_at)}</small><h2>{article.title}</h2><p>{article.excerpt}</p>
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
      <small>{view.article.category} · {greekDate(view.article.created_at)}</small><h2>{view.article.title}</h2>
      {#if view.article.excerpt}<p>{view.article.excerpt}</p>{/if}
      {#each markdownBlocks(view.article.content) as block}
        {#if block.kind==='heading'}<h3>{@render text(block.text)}</h3>
        {:else if block.kind==='list'}<ul>{#each block.items??[] as item}<li>{@render text(item)}</li>{/each}</ul>
        {:else if block.kind==='quote'}<blockquote>{@render text(block.text)}</blockquote>
        {:else}<p>{@render text(block.text)}</p>{/if}
      {/each}
    </article>
  {:else if view.kind==='football'}
    <nav aria-label="Ποδόσφαιρο">
      {#each footballTabs as section}
        <a href={publicAppHref(section)} aria-current={tab===section?'page':undefined}>{TAB_NAMES[section]}</a>
      {/each}
    </nav>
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
      {:else}<div class="cards">{#each view.players as player (player.id)}<article class="panel">
        {#if player.image_url}<PublicImage src={player.image_url} alt=""/>{/if}
        <h3>#{player.number} · {player.name}</h3><p>{player.position??''}</p>
      </article>{:else}<p>Δεν έχουν δημοσιευτεί παίκτες.</p>{/each}</div>{/if}
    {:else}
      <div class="cards">{#each matches as match (match.id)}<article class="panel match">
        <small>{greekDate(match.match_date)} · {fixtureStatus(match)}</small>
        <h2>{match.home_team} <span>{match.home_score!==null&&match.away_score!==null?match.home_score+' – '+match.away_score:'–'}</span> {match.away_team}</h2>
      </article>{:else}<p>Δεν υπάρχουν δημοσιευμένοι αγώνες.</p>{/each}</div>
    {/if}
  {:else if view.kind==='shop'}
    <nav aria-label="Κατάστημα"><a href={publicAppHref('shop')} aria-current={view.catalog.tab==='tickets'?'page':undefined}>Εισιτήρια</a><a href={publicAppHref('shop',{catalog:'merchandise'})} aria-current={view.catalog.tab==='merchandise'?'page':undefined}>Προϊόντα</a></nav>
    <p>Δημοσιευμένος κατάλογος. Οι ηλεκτρονικές αγορές δεν είναι ακόμη διαθέσιμες.</p>
    <div class="cards">
      {#if view.catalog.tab==='tickets'}
        {#each view.catalog.tickets as ticket (ticket.id)}<article class="panel"><h2>{ticket.name}</h2><p>{ticket.description??''}</p><strong>{formatShopPrice(ticket.price)}</strong><small>{ticket.available?'Διαθέσιμο':'Μη διαθέσιμο'}</small></article>{:else}<p>Δεν υπάρχουν δημοσιευμένα εισιτήρια.</p>{/each}
      {:else}
        {#each view.catalog.products as product (product.id)}<article class="panel"><PublicImage src={product.image_url} alt={product.name}/><h2>{product.name}</h2><p>{product.description??''}</p><strong>{formatShopPrice(product.price)}</strong><small>{product.in_stock?'Σε απόθεμα':'Εξαντλήθηκε'} · {product.sizes.join(' · ')}</small></article>{:else}<p>Δεν υπάρχουν δημοσιευμένα προϊόντα.</p>{/each}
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
    <nav aria-label="Οργανισμός"><a href={publicAppHref(view.kind,{organization_id:'lefteria_fc'})} aria-current={view.organization==='lefteria_fc'?'page':undefined}>Πρώτη ομάδα</a><a href={publicAppHref(view.kind,{organization_id:'lefteria_fc_academy'})} aria-current={view.organization==='lefteria_fc_academy'?'page':undefined}>Ακαδημία</a></nav>
    {#if view.club}<article class="panel">
      <h2>{view.club.name}</h2><p>{view.club.description??''}</p>
      {#if view.club.address}<p>{view.club.address}</p>{/if}
      {#if view.club.email}<p>{view.club.email}</p>{/if}
      {#if view.club.phone}<p>{view.club.phone}</p>{/if}
    </article>{:else}<p>Δεν υπάρχουν δημοσιευμένα στοιχεία.</p>{/if}
  {:else if view.kind==='potm'}
    {#if view.result.status==='published'}
      <div class="cards">{#each view.result.candidates as player (player.id)}<article class="panel"><h2>{player.name}</h2><p>{player.votes} ψήφοι</p></article>{/each}</div>
    {:else}<p>Δεν έχουν δημοσιευτεί επιβεβαιωμένα αποτελέσματα.</p>{/if}
    {#if guest}<a href={guestLoginHref('potm')} data-testid="guest-potm-sign-in">Σύνδεση για ψηφοφορία ›</a>{/if}
  {/if}
</section>
<style>
  .in-app-public{display:grid;gap:16px;min-width:0;width:100%;color:var(--lf-text,#fff)}
  header p{margin:0;color:var(--lf-gold,#f6bb38);font-size:12px;letter-spacing:.08em}
  header h1{font-size:clamp(28px,3vw,40px);margin:3px 0}
  nav{display:flex;flex-wrap:wrap;gap:7px}
  a{color:inherit;text-decoration:none}
  nav a,.in-app-public>a,.article>a,.panel>a{display:inline-flex;align-items:center;min-height:44px;padding:9px 13px;border:1px solid #474747;border-radius:7px;color:var(--lf-gold-light,#ffca46)}
  nav a[aria-current=page]{background:#f6bb38;color:#111;border-color:#f6bb38;font-weight:700}
  .cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:12px;min-width:0}
  .panel{min-width:0;display:grid;align-content:start;gap:8px;padding:16px;border:1px solid #383838;border-radius:10px;background:#151515;overflow-wrap:anywhere}
  .panel :global(img){width:100%;max-height:300px;object-fit:contain;border-radius:6px}
  .panel h2,.panel h3,.panel p{margin:0}.panel h2{font-size:23px}
  .panel small{color:#bcbcbc}.panel p{white-space:pre-line;line-height:1.55}
  .article{gap:16px}.article p{max-width:80ch;font-size:15px}
  .table-wrap{overflow-x:auto}table{width:100%;border-collapse:collapse}th,td{text-align:left;padding:9px;border-bottom:1px solid #383838}
  .match h2{display:flex;flex-wrap:wrap;gap:10px;justify-content:space-between}.match h2 span{color:#f6bb38}
  @media(max-width:599px){.cards{grid-template-columns:1fr}}
</style>
