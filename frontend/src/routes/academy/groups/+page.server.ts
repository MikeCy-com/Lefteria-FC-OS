import { loadAcademyQuotes } from '../../../lib/server/academy-pricing';
import { trialSchedule } from '../../../lib/public/academy-enquiries';
import { error } from '@sveltejs/kit';
import { loadSectionPage } from '../../../lib/server/public-sections';
import type { PageServerLoad } from './$types';
import { canonicalAcademyLead } from '../../../lib/public/canonical-academy';
import { CANONICAL_ACADEMY_GROUPS_LEAD_SLUG } from '../../../lib/public/website-pages';

// The public site owns publication visibility; the Academy projection is only
// used to enrich cards whose exact group IDs are already published.
export const load: PageServerLoad = async ({ url, parent, depends, setHeaders }) => {
  depends('public:football');
  depends('academy:registration-pricing');
  setHeaders({'cache-control':'private, no-store'});
  const [data, { websitePages,websiteAvailability }, quotes] = await Promise.all([
    loadSectionPage(url, 'lefteria_fc_academy'), parent(), loadAcademyQuotes()
  ]);
  if (!data.available || !data.site)
    error(503, 'Τα τμήματα της ακαδημίας δεν είναι προσωρινά διαθέσιμα.');
  const pages = websitePages.lefteria_fc_academy;
  return {...data, quotes, schedule:trialSchedule(data.site, websiteAvailability?.lefteria_fc_academy===false?null:pages),
    editorialLead:canonicalAcademyLead(pages,CANONICAL_ACADEMY_GROUPS_LEAD_SLUG)};
};
