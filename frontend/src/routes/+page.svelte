<script lang="ts">
  import { onMount } from 'svelte';
  import { refreshFootball } from '../lib/public/refresh-football';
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
  import Unavailable from '../lib/public/Unavailable.svelte';
  import '../lib/public/club-home.css';
  import type { PublicHomeData } from '../lib/public/types';
  import type { WebsiteNavigationData } from '../lib/public/website-pages';
  import WebsitePageBlocks from '../lib/public/WebsitePageBlocks.svelte';
  import { homepageHeroPage, homepageAcademySpotlightPage } from '../lib/public/homepage-editorial';
  import { nativeEditorialBlocks, nativeEditorialPageLayout } from '../lib/public/native-editorial-regions';
  import { resolveNativeSectionLayout, shopPlacement } from '../lib/public/website-pages';
  let { data }: { data: PublicHomeData } = $props();
  const websitePages = $derived((page.data as {websitePages?: WebsiteNavigationData} | undefined)?.websitePages);
  const academyEditorial = $derived(homepageHeroPage(websitePages?.lefteria_fc_academy ?? [], 'lefteria_fc_academy'));
  const teamEditorial = $derived(homepageHeroPage(websitePages?.lefteria_fc ?? [], 'lefteria_fc'));
  const academySpotlight = $derived(homepageAcademySpotlightPage(websitePages?.lefteria_fc_academy ?? [], 'lefteria_fc_academy'));
  const homePageRecord = $derived(websitePages?.lefteria_fc?.find(item=>item.slug==='canonical-home-sections'));
  const promotion = $derived(shopPlacement(homePageRecord?.page.native_sections?.shop_window, data.site));
  const homeSections = $derived(resolveNativeSectionLayout('canonical-home-sections',homePageRecord?.page.native_sections)
    ?.placements.filter(item=>item.enabled&&item.id!=='hero').map(item=>item.id) ?? ['news','match-center','standings','destinations','editorial','birthdays','player-of-the-month','academy-spotlight','sideline-promo','reviews','sponsors']);
  const jumpTargets = {
    news: { href: '#club-news-heading', label: 'Νέα', icon: 'news' },
    'match-center': { href: '#home-match-centre-title', label: 'Αγωνιστική δράση', icon: 'calendar' },
    standings: { href: '#home-standings-title', label: 'Βαθμολογία', icon: 'trophy' }
  } as const;
  const sectionLinks = $derived(homeSections.flatMap(key =>
    key === 'news' || key === 'match-center' || key === 'standings' ? [jumpTargets[key]] : []
  ));
  const centreIndex = $derived(homeSections.indexOf('match-center'));
  const standingsBesideMatches = $derived(centreIndex >= 0 && homeSections[centreIndex + 1] === 'standings');
  const homeEditorialBlocks = $derived(nativeEditorialBlocks(websitePages?.lefteria_fc ?? [],'lefteria_fc','canonical-home-sections'));
  const homeEditorialLayout = $derived(nativeEditorialPageLayout(websitePages?.lefteria_fc ?? [],'lefteria_fc','canonical-home-sections'));
  onMount(refreshFootball);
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
    <HomeHero site={data.site} report={data.report} groups={data.navigationGroups} {academyEditorial} {teamEditorial} />
    <div class="club-home-inner">
      {#each homeSections as section (section)}
        {#if section==='destinations'}
          <div data-native-section="destinations">
            <HomeDestinations site={data.site} groups={data.navigationGroups} shopImage={data.homeProductImage} />
            {#if sectionLinks.length > 1}
              <PublicSectionLinks label="Ενότητες αρχικής σελίδας" links={sectionLinks} />
            {/if}
          </div>
        {:else if section==='editorial' && homeEditorialBlocks.length}
          <section aria-label="Δημοσιευμένες ενότητες αρχικής σελίδας" data-testid="native-home-editorial" data-native-section="editorial">
            <WebsitePageBlocks blocks={homeEditorialBlocks} pageLayout={homeEditorialLayout} editorial/>
          </section>
        {:else if section==='sideline-promo'}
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
          {#if !data.available && data.newsAvailable}<div class="home-public-feed-unavailable" role="status" data-testid="home-source-unavailable"><Unavailable /></div>{/if}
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
          <div data-native-section="birthdays"><HomeBirthdays birthdays={data.birthdays} available={data.birthdaysAvailable} /></div>
        {:else if section==='player-of-the-month'}
          <div data-native-section="player-of-the-month"><HomePotmCallout potm={data.homePotm} available={data.homeFootballAvailable} /></div>
        {:else if section==='standings' && !standingsBesideMatches}
          <div data-native-section="standings"><HomeStandingsPreview standings={data.homeStandings} available={data.homeFootballAvailable} /></div>
        {:else if section==='academy-spotlight' && data.available}
          <div data-native-section="academy-spotlight"><HomeAcademySpotlight site={data.site} groups={data.navigationGroups} editorial={academySpotlight} /></div>
        {:else if section==='reviews'}
          <div data-native-section="reviews"><HomeReviews reviews={data.reviews} /></div>
        {:else if section==='sponsors' && data.homeSponsors?.length}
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
  .home-catalog-promo {display:flex;align-items:center;justify-content:center;gap:4%;padding:20px;
    background:var(--lf-color-surface);color:var(--lf-color-accent);font:700 clamp(20px,3vw,40px)/1.1 var(--club-display)}
  .home-catalog-promo img {width:40%;object-fit:contain;max-height:300px}
  .club-home :global(:is(#club-news-heading, #home-match-centre-title, #home-standings-title)) {
    scroll-margin-top:calc(var(--public-header,64px) + 52px);
  }
</style>
