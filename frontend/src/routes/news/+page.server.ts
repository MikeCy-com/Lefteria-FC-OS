import { loadPublicNews } from '../../lib/server/public-content';
import { readWebsitePages } from '../../lib/server/website-pages';
import { nativeEditorialBlocks, nativeEditorialPageLayout } from '../../lib/public/native-editorial-regions';

import type { PageServerLoad } from './$types';

export const load:PageServerLoad = async ({ url, parent, depends }) => {
  depends?.('public:football');
  // The page and the native section layout must reflect the same publication.
  const [news,layout]=await Promise.all([loadPublicNews(url),parent?.()]);
  const pages=layout?.websitePages?.[news.organization] ?? await readWebsitePages(news.organization);
  return {...news,editorialBlocks:nativeEditorialBlocks(pages,news.organization,'canonical-news-sections'),editorialLayout:nativeEditorialPageLayout(pages,news.organization,'canonical-news-sections')};
};
