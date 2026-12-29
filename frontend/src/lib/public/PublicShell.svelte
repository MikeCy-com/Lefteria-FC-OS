<script lang="ts">
  import { page } from '$app/state';
  import type { Snippet } from 'svelte';
  import type { PublicClub, PublicGroup, PublicOrganization, PublicSite } from './types';
  import PublicNavigation from './PublicNavigation.svelte';
  import PublicFooter from './PublicFooter.svelte';
  import CookieConsent from './CookieConsent.svelte';
  import WebsitePageBlocks from './WebsitePageBlocks.svelte';
  import { nativeEditorialRoute, nativeEditorialBlocks, nativeEditorialPageLayout } from './native-editorial-regions';
  import { publicCanonicalHref } from './public-urls';
  import { isIndexablePublicOrigin } from './seo';
  import { publishedGlobalDesign, globalDesignCssVars } from './global-design';
  import { legacyWebsiteAnchorDestination, withWebsitePages } from './website-pages';
  import { publicNavigation } from './navigation';
  import { publishedNavigationDesign, withNavigationDesign } from './navigation-design';
  import './fonts';
  import './public.css';
  import './club-polish.css';
  import './global-design.css';
  import './ui-refresh.css';
  import './club-site.css';
  import './public-desktop-frame.css';
  import './public-section-type.css';
  let { site, branding, organization = 'lefteria_fc', navigationGroups = [], canonicalPath, inlineSections = false, children }: { site: PublicSite | null; branding?: PublicClub | null; organization?: PublicOrganization; navigationGroups?: PublicGroup[]; canonicalPath?: string; inlineSections?: boolean; children: Snippet } = $props();
  const club = $derived(branding === undefined ? site?.club ?? null : branding);
  const publishedPages = $derived(page.data?.websitePages?.[organization] ?? []);
  const websiteNavigation = $derived(withNavigationDesign(
    withWebsitePages(publicNavigation, publishedPages, organization),
    publishedNavigationDesign(publishedPages, organization), site?.teams ?? []
  ));
  const globalTheme = $derived(publishedGlobalDesign(page.data?.websitePages?.[organization] ?? [], organization));
  const routeEditorial = $derived(inlineSections ? undefined : nativeEditorialRoute(page.route?.id ?? page.url?.pathname, organization));
  const routeBlocks = $derived(routeEditorial ? nativeEditorialBlocks(publishedPages, organization, routeEditorial) : []);
  const routeLayout = $derived(routeEditorial && routeBlocks.length
    ? nativeEditorialPageLayout(publishedPages, organization, routeEditorial)
    : null);
  // Old bookmarks with a native CMS hash open the same independently
  // published page. New menu links never use hashes.
  $effect(()=>{
    const destination=legacyWebsiteAnchorDestination(page.data?.websitePages?.[organization]??[],organization,page.url);
    if(destination)window.location.replace(destination);
  });
</script>
<svelte:head>
  <link rel="canonical" href={publicCanonicalHref(canonicalPath ?? page.url.pathname)} />
  {#if !isIndexablePublicOrigin(page.url)}<meta name="robots" content="noindex,nofollow" />{/if}
</svelte:head>
<div class="public-site" lang="el" data-ui-refresh="2026" data-experience="club" data-organization={organization} data-global-design={globalTheme ? "true" : undefined} style={globalTheme ? globalDesignCssVars(globalTheme) : undefined} data-route={page.route?.id ?? page.url?.pathname} data-testid="public-site">
  <PublicNavigation {club} {organization} {websiteNavigation} groups={navigationGroups} teams={site?.teams ?? []} />
  <div class="public-content">
    <main id="public-main" class="public-main" tabindex="-1" data-testid="public-main">
      <CookieConsent />
      {@render children()}
      {#if routeBlocks.length}
        <section aria-label="Δημοσιευμένες ενότητες σελίδας" data-testid="native-page-editorial">
          <WebsitePageBlocks blocks={routeBlocks} pageLayout={routeLayout} editorial/>
        </section>
      {/if}
    </main>
  </div>
  <PublicFooter {club} {site} {organization} {websiteNavigation} groups={navigationGroups} />
</div>

