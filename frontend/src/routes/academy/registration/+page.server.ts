import { loadAcademyQuotes } from '../../../lib/server/academy-pricing';
import { loadPublicSite } from '../../../lib/server/public-content';
import type { PageServerLoad } from './$types';
import { canonicalAcademyLead } from '../../../lib/public/canonical-academy';
import { CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG } from '../../../lib/public/website-pages';

// Only explanatory copy is editorial; form submission and consent remain native.
export const load: PageServerLoad = async ({ url, parent, depends, setHeaders }) => {
  depends('academy:registration-pricing');
  setHeaders({ 'cache-control': 'private, no-store' });
  const [site, { websitePages }, quotes] = await Promise.all([
    loadPublicSite(url, 'lefteria_fc_academy'), parent(), loadAcademyQuotes()
  ]);
  const pages = websitePages.lefteria_fc_academy;
  return {...site,quotes,editorialLead:canonicalAcademyLead(pages,CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG)};
};
