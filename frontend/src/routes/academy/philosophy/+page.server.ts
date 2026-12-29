import { loadPublicSite } from '../../../lib/server/public-content';
import type { PageServerLoad } from './$types';
import { canonicalAcademyLead } from '../../../lib/public/canonical-academy';
import { CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG } from '../../../lib/public/website-pages';

export const load: PageServerLoad = async ({ url, parent, depends }) => {
  depends?.('public:football');
  const [site, { websitePages }] = await Promise.all([
    loadPublicSite(url, 'lefteria_fc_academy'), parent()
  ]);
  const pages = websitePages.lefteria_fc_academy;
  return {...site, editorialLead: canonicalAcademyLead(pages, CANONICAL_ACADEMY_PHILOSOPHY_LEAD_SLUG)};
};
