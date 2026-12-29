import { loadPublicSite } from '../../lib/server/public-content';
import { readWebsitePages } from '../../lib/server/website-pages';
import { canonicalAboutIntro } from '../../lib/public/canonical-about';
import { canonicalAboutHistory } from '../../lib/public/canonical-about-history';

// The canonical layout stays native; only the explicitly approved introduction
// uses the published, organization-scoped CMS projection.
export async function load({url,depends}: {url:URL; depends?: (id:'public:football')=>void}) {
  depends?.('public:football');
  const site=await loadPublicSite(url);
  const pages=await readWebsitePages(site.organization);
  return {...site,aboutIntro:canonicalAboutIntro(pages,site.organization),
    aboutHistory:canonicalAboutHistory(pages,site.organization)};
}
