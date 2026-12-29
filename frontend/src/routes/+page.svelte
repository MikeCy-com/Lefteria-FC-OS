<script lang="ts">
  import { flushSync, onMount } from 'svelte';
  import { watchPublicFootball, type PublicRefreshState } from '../lib/public/refresh-football';
  import { snapshotInstant } from '../lib/public/fixture-clock';
  import { page } from '$app/state';
  import PublicShell from '../lib/public/PublicShell.svelte';
  import PublicSectionLinks from '../lib/public/PublicSectionLinks.svelte';
  import HomeHero from '../lib/public/HomeHero.svelte';
  import HomeDestinations from '../lib/public/HomeDestinations.svelte';
  import HomeNews from '../lib/public/HomeNews.svelte';
  import HomeMatchShowcase from '../lib/public/HomeMatchShowcase.svelte';
  import HomeStandingsPreview from '../lib/public/HomeStandingsPreview.svelte';
  import HomeBirthdays from '../lib/public/HomeBirthdays.svelte';
  import HomePotmCallout from '../lib/public/HomePotmCallout.svelte';
  import SidelineBanner from '../lib/public/SidelineBanner.svelte';
  import HomeAcademySpotlight from '../lib/public/HomeAcademySpotlight.svelte';
  import HomeReviews from '../lib/public/HomeReviews.svelte';
  import OrganizationSponsorStrip from '../lib/public/OrganizationSponsorStrip.svelte';
  import '../lib/public/club-home.css';
  import type { PublicHomeData } from '../lib/public/types';
  import type { WebsiteNavigationData } from '../lib/public/website-pages';
  import WebsitePageBlocks from '../lib/public/WebsitePageBlocks.svelte';
  import { activeHomeSections, homepageHeroPage, homepageAcademySpotlightPage } from '../lib/public/homepage-editorial';
  import { nativeEditorialBlocks, nativeEditorialPageLayout } from '../lib/public/native-editorial-regions';
  import { shopPlacement } from '../lib/public/website-pages';
  let { data }: { data: PublicHomeData } = $props();
  const websitePages = $derived((page.data as {websitePages?: WebsiteNavigationData} | undefined)?.websitePages);
  const academyEditorial = $derived(homepageHeroPage(websitePages?.lefteria_fc_academy ?? [], 'lefteria_fc_academy'));
  const teamEditorial = $derived(homepageHeroPage(websitePages?.lefteria_fc ?? [], 'lefteria_fc'));
  const academySpotlight = $derived(homepageAcademySpotlightPage(websitePages?.lefteria_fc_academy ?? [], 'lefteria_fc_academy'));
  const homePageRecord = $derived(websitePages?.lefteria_fc?.find(item=>item.slug==='canonical-home-sections'));
  const promotion = $derived(shopPlacement(homePageRecord?.page.native_sections?.shop_window, data.site));
  const homeSections = $derived(activeHomeSections(websitePages?.lefteria_fc ?? [], data.homeCmsAvailable));
  const snapshot = $derived(data.site?.generated_at && data.site.time_zone
    ? snapshotInstant({generated_at:data.site.generated_at,time_zone:data.site.time_zone}) : null);
  let refreshState = $state<PublicRefreshState>('ready');
  let refresh: ReturnType<typeof watchPublicFootball> | undefined;
  const fresh = $derived(refreshState === 'ready');
  const pending = $derived(refreshState === 'loading' || refreshState === 'suspended');
  const sourceUnavailable = $derived(!data.available || data.homeCmsAvailable === false || data.academyCmsAvailable === false ||
    (!data.newsAvailable && homeSections.includes('news')) ||
    (!data.birthdaysAvailable && homeSections.includes('birthdays')) ||
    (!data.homeFootballAvailable && homeSections.some(key =>
      ['standings','sponsors','reviews','player-of-the-month','sideline-promo','destinations'].includes(key))) ||
    (data.homeAcademyAvailable === false && homeSections.some(key => key === 'sponsors' || key === 'reviews')));
  const jumpTargets = {
    news: { href: '#club-news-heading', label: 'Νέα', icon: 'news' },
    'match-center': { href: '#home-match-centre-title', label: 'Αγωνιστική δράση', icon: 'calendar' },
    standings: { href: '#home-standings-title', label: 'Βαθμολογία', icon: 'trophy' },
    birthdays: { href: '#home-birthday-heading', label: 'Γενέθλια', icon: 'heart' },
    'player-of-the-month': { href: '#home-potm-title', label: 'Παίκτης του μήνα', icon: 'star' },
    'academy-spotlight': { href: '#home-academy-title', label: 'Ακαδημία', icon: 'academy' }
  } as const;
  const sectionLinks = $derived(homeSections.flatMap(key =>
    key === 'news' || key === 'match-center' || key === 'standings' || key === 'birthdays' ||
    key === 'player-of-the-month' || (key === 'academy-spotlight' && data.available) ? [jumpTargets[key]] : []
  ));
  const centreIndex = $derived(homeSections.indexOf('match-center'));
  const standingsBesideMatches = $derived(centreIndex >= 0 && homeSections[centreIndex + 1] === 'standings');
  const homeEditorialBlocks = $derived(nativeEditorialBlocks(websitePages?.lefteria_fc ?? [],'lefteria_fc','canonical-home-sections'));
  const homeEditorialLayout = $derived(nativeEditorialPageLayout(websitePages?.lefteria_fc ?? [],'lefteria_fc','canonical-home-sections'));
  onMount(() => {
    refresh = watchPublicFootball({
      readId: () => data.homeReadId,
      change(state, immediate) {
        // Remove consent-sensitive markup before the browser freezes the page.
        if (immediate) flushSync(() => { refreshState = state; });
        else refreshState = state;
      }
    });
    return () => refresh?.stop();
  });
</script>
<svelte:head>
  <title>ΛΕΥΤΕΡΙΑ FC | Ποδοσφαιρική ομάδα &amp; ακαδημία στην Κύπρο</title>
  <meta name="description" content="Η επίσημη ιστοσελίδα της ομάδας ΛΕΥΤΕΡΙΑ FC. Γνωρίστε την πρώτη ομάδα και την ακαδημία ποδοσφαίρου, δείτε αγώνες, αποτελέσματα, νέα και πληροφορίες εγγραφής." />
  <meta property="og:title" content="ΛΕΥΤΕΡΙΑ FC | Ποδοσφαιρική ομάδα &amp; ακαδημία στην Κύπρο" />
  <meta property="og:description" content="Η επίσημη ιστοσελίδα της ομάδας ΛΕΥΤΕΡΙΑ FC. Γνωρίστε την πρώτη ομάδα και την ακαδημία ποδοσφαίρου, δείτε αγώνες, αποτελέσματα, νέα και πληροφορίες εγγραφής." />
  <meta property="og:type" content="website" />
  <meta property="og:site_name" content="ΛΕΥΤΕΡΙΑ FC" />
  <meta property="og:locale" content="el_CY" />
  <meta property="og:url" content="https://lefteriafc.cy/" />
  <meta property="og:image" content="https://lefteriafc.cy/club/logo512.png" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="ΛΕΥΤΕΡΙΑ FC | Ποδοσφαιρική ομάδα &amp; ακαδημία στην Κύπρο" />
  <meta name="twitter:description" content="Η επίσημη ιστοσελίδα της ομάδας ΛΕΥΤΕΡΙΑ FC. Γνωρίστε την πρώτη ομάδα και την ακαδημία ποδοσφαίρου, δείτε αγώνες, αποτελέσματα, νέα και πληροφορίες εγγραφής." />
  <meta name="twitter:image" content="https://lefteriafc.cy/club/logo512.png" />
  <script type="application/ld+json">{"@context":"https://schema.org","@graph":[{"@type":"WebSite","@id":"https://lefteriafc.cy/#website","url":"https://lefteriafc.cy/","name":"ΛΕΥΤΕΡΙΑ FC","alternateName":"Lefteria FC","inLanguage":"el-CY","publisher":{"@id":"https://lefteriafc.cy/#club"}},{"@type":"SportsOrganization","@id":"https://lefteriafc.cy/#club","name":"ΛΕΥΤΕΡΙΑ FC","alternateName":"Lefteria FC","url":"https://lefteriafc.cy/","logo":"https://lefteriafc.cy/club/logo512.png","sport":"Football"}]}</script>
</svelte:head>
<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  <div class="club-home" data-testid="home-page">
    <HomeHero site={data.site} report={fresh ? data.report : null} groups={data.navigationGroups}
      academyEditorial={fresh ? academyEditorial : null} teamEditorial={fresh ? teamEditorial : null} />
    <div class="club-home-inner">
      {#if sourceUnavailable || refreshState === 'offline' || refreshState === 'failed'}
        <div class="home-public-feed-unavailable" data-testid="home-source-unavailable">
          <p role="status">{refreshState === 'offline' ? 'Δεν υπάρχει σύνδεση. Η σελίδα θα ενημερωθεί μόλις συνδεθείς.'
            : pending ? 'Ενημέρωση περιεχομένου…' : 'Μερικές ενότητες δεν φορτώθηκαν.'}</p>
          <button type="button" class="public-button public-button-outline" disabled={pending || refreshState === 'offline'}
            onclick={() => refresh?.retry()}>Δοκίμασε ξανά <span aria-hidden="true">↻</span></button>
        </div>
      {/if}
      {#each homeSections as section (section)}
        {#if section==='destinations'}
          <div data-native-section="destinations">
            <HomeDestinations site={data.site} groups={data.navigationGroups} shopImage={fresh ? data.homeProductImage : null} />
            {#if sectionLinks.length > 1}
              <PublicSectionLinks label="Ενότητες αρχικής σελίδας" links={sectionLinks} />
            {/if}
          </div>
        {:else if section==='editorial' && homeEditorialBlocks.length}
          <section aria-label="Δημοσιευμένες ενότητες αρχικής σελίδας" data-testid="native-home-editorial" data-native-section="editorial">
            <WebsitePageBlocks blocks={homeEditorialBlocks} pageLayout={homeEditorialLayout} editorial/>
          </section>
        {:else if section==='sideline-promo' && fresh}
          {#if promotion==='sideline'}
            <div data-native-section="sideline-promo"><SidelineBanner /></div>
          {:else if promotion==='product' && data.featuredProduct}
            <a data-native-section="sideline-promo" class="home-catalog-promo"
              href={'/shop?tab=merchandise&q='+encodeURIComponent(data.featuredProduct.name.slice(0,80))}>
              <img src={data.featuredProduct.image} alt="" loading="lazy" />
              <span>{data.featuredProduct.name} · Δες το στο κατάστημα ↗</span>
            </a>
          {:else if promotion==='catalog' && data.homeProductImage}
            <a data-native-section="sideline-promo" class="home-catalog-promo" href="/shop?tab=merchandise">
              <img src={data.homeProductImage} alt="" loading="lazy" />
              <span>Δες το επίσημο κατάστημα ↗</span>
            </a>
          {/if}
        {:else if section==='news'}
          <div data-native-section="news">
            <HomeNews articles={data.news?.items ?? []} available={data.newsAvailable}
              counts={data.news?.categories} total={Number(data.news?.total ?? 0)} />
          </div>
        {:else if section==='match-center'}
          <div data-native-section="match-center">
            {#snippet standings()}
              <div data-native-section="standings"><HomeStandingsPreview standings={data.homeStandings} available={data.homeFootballAvailable} compact /></div>
            {/snippet}
            <HomeMatchShowcase site={data.site} available={data.available} standings={standingsBesideMatches ? standings : undefined} />
          </div>
        {:else if section==='birthdays'}
          <div data-native-section="birthdays"><HomeBirthdays {pending} {snapshot} birthdays={fresh ? data.birthdays : []} available={fresh && data.birthdaysAvailable} /></div>
        {:else if section==='player-of-the-month'}
          <div data-native-section="player-of-the-month"><HomePotmCallout potm={data.homePotm} available={fresh && data.homeFootballAvailable} /></div>
        {:else if section==='standings' && !standingsBesideMatches}
          <div data-native-section="standings"><HomeStandingsPreview standings={data.homeStandings} available={data.homeFootballAvailable} /></div>
        {:else if section==='academy-spotlight' && data.available}
          <div data-native-section="academy-spotlight"><HomeAcademySpotlight site={data.site} groups={data.navigationGroups} editorial={academySpotlight} /></div>
        {:else if section==='reviews' && fresh}
          <div data-native-section="reviews"><HomeReviews reviews={data.reviews} stats={data.reviewStats} /></div>
        {:else if section==='sponsors' && fresh && data.homeSponsors?.length}
          <div class="home-sponsor-bands" data-testid="home-sponsor-bands" data-native-section="sponsors">
            <OrganizationSponsorStrip organization="lefteria_fc" sponsors={data.homeSponsors} />
            <OrganizationSponsorStrip organization="lefteria_fc_academy" sponsors={data.homeSponsors} />
          </div>
        {/if}
      {/each}
    </div>
  </div>
</PublicShell>

<style>
  .home-public-feed-unavailable {
    display:flex; align-items:center; justify-content:space-between; flex-wrap:wrap; gap:10px 20px;
    margin-block:18px; padding:12px clamp(14px,2.4vw,24px); background:var(--lf-color-surface);
    border-inline-start:3px solid var(--lf-color-accent); color:var(--lf-color-text);
  }
  .home-public-feed-unavailable p { margin:0; font-size:15px; line-height:1.45; }
  .home-public-feed-unavailable button { margin:0; min-height:44px; }
  .home-public-feed-unavailable button:disabled { opacity:.65; cursor:wait; }
  .home-catalog-promo {display:flex;align-items:center;justify-content:center;gap:4%;padding:20px;
    background:var(--lf-color-surface);color:var(--lf-color-accent);font:700 clamp(20px,3vw,40px)/1.1 var(--club-display)}
  .home-catalog-promo img {width:40%;object-fit:contain;max-height:300px}
  .club-home :global(:is(#club-news-heading, #home-match-centre-title, #home-standings-title)) {
    scroll-margin-top:calc(var(--public-header,64px) + 52px);
  }
</style>
