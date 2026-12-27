import type { PageServerLoad } from './$types';
import { loadPublicSite, publicOrganization } from '../../lib/server/public-content';
import { loadScopedMobileShop } from '../../lib/server/public-shop';
import { canonicalContactLead } from '../../lib/public/canonical-contact';
import { trialSchedule, groupRequest } from '../../lib/public/academy-enquiries';
import { contactRoute, hasReference, publishedReference } from '../../lib/public/enquiry';

export const load: PageServerLoad = async ({ url, parent, setHeaders }) => {
  setHeaders({'cache-control':'private, no-store'});
  const params = url.searchParams;
  const { organization, initialSubject } = contactRoute(params);
  const scopedUrl = new URL(url);
  scopedUrl.searchParams.set('organization_id', organization);
  const owner = publicOrganization(scopedUrl);
  const [site, { websitePages,websiteAvailability }, catalog] = await Promise.all([
    loadPublicSite(scopedUrl, owner), parent(),
    params.has('product_id') || params.has('ticket_id') ? loadScopedMobileShop(url, owner) : null
  ]);
  const pages = websitePages[site.organization];
  const groupSelected = params.has('group') || params.has('intent');
  const schedule = trialSchedule(site.site,websiteAvailability?.lefteria_fc_academy===false?null:pages);
  const group = groupSelected && site.available ? groupRequest(params,site.site,schedule) : null;
  const reference = !groupSelected && site.available && hasReference(params)
    ? publishedReference(params, owner, site.site?.academy_groups ?? [], catalog) : null;
  return { ...site, contactLead:canonicalContactLead(pages,site.organization), initialSubject,
    group, missingGroup:groupSelected && !group,
    reference, referenceUnavailable: !groupSelected && hasReference(params) && !reference };
};
