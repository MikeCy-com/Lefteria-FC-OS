import { loadPublicSite } from '../../../lib/server/public-content';
import type { PageServerLoad } from './$types';
import { canonicalAcademyLead } from '../../../lib/public/canonical-academy';
import { CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG } from '../../../lib/public/website-pages';

// Only explanatory copy is editorial; form submission and consent remain native.
export const load: PageServerLoad = async ({ url, parent }) => {
  const [site, { websitePages }] = await Promise.all([
    loadPublicSite(url, 'lefteria_fc_academy'), parent()
  ]);
  const pages = websitePages.lefteria_fc_academy;
  return {...site,editorialLead:canonicalAcademyLead(pages,CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG)};
};
