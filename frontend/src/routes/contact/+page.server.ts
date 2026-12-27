import type { PageServerLoad } from './$types';
import { loadPublicSite, publicOrganization } from '../../lib/server/public-content';
import { loadScopedMobileShop } from '../../lib/server/public-shop';
import { canonicalContactLead } from '../../lib/public/canonical-contact';
import { contactRoute, hasReference, publishedReference } from '../../lib/public/enquiry';

export const load: PageServerLoad = async ({ url, parent }) => {
  const params = url.searchParams;
  const { organization, initialSubject } = contactRoute(params);
  const scopedUrl = new URL(url);
  scopedUrl.searchParams.set('organization_id', organization);
  const owner = publicOrganization(scopedUrl);
  const [site, { websitePages }, catalog] = await Promise.all([
    loadPublicSite(scopedUrl, owner), parent(),
    params.has('product_id') || params.has('ticket_id') ? loadScopedMobileShop(url, owner) : null
  ]);
  const pages = websitePages[site.organization];
  const reference = site.available && hasReference(params)
    ? publishedReference(params, owner, site.site?.academy_groups ?? [], catalog) : null;
  return { ...site, contactLead:canonicalContactLead(pages,site.organization), initialSubject,
    reference, referenceUnavailable: hasReference(params) && !reference };
};
