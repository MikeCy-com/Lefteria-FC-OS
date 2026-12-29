import { error, redirect } from '@sveltejs/kit';
import { articleLink, articlePublicSlug } from '../../../lib/public/content';
import { loadPublicArticle } from '../../../lib/server/public-content';

export const load = async ({ url, params, depends }: { url: URL; depends?: (id:"public:football")=>void; params: { slug: string } }) => {
  depends?.('public:football');
  // Obtain the published article from the bounded public endpoint first.
  // A 404, unavailable API or wrong organization never creates a redirect.
  const data = await loadPublicArticle(url, params.slug);
  if (data.articleAvailable && data.article && data.newsScope &&
      data.article.organization_id !== data.newsScope) {
    error(404, 'Το άρθρο δεν βρέθηκε.');
  }
  if (!data.articleAvailable) error(503, 'Το περιεχόμενο δεν είναι προσωρινά διαθέσιμο.');
  if (data.articleAvailable && data.article &&
      (!data.newsScope || data.article.organization_id === data.newsScope)) {
    const canonical = articleLink(data.article, data.newsScope);
    const canonicalUrl = new URL(canonical, url.origin);
    if (url.pathname !== canonicalUrl.pathname) {
      redirect(articlePublicSlug(data.article) ? 301 : 307, canonicalUrl.pathname + canonicalUrl.search);
    }
  }
  return data;
};
