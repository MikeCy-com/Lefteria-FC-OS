import { withAcademyGroupSlugs } from './academy-group-urls.ts';
import type { PublicOrganization, PublicSite } from './types';

/** Never display public site data returned for a different organization. */
export function verifiedPublicSite(site: PublicSite | null, organization: PublicOrganization): PublicSite | null {
  if (site?.organization_id !== organization || (site.club && site.club.organization_id !== organization)) return null;
  if (organization !== 'lefteria_fc_academy' || !site.academy_groups?.length) return site;
  return { ...site, academy_groups: withAcademyGroupSlugs(site.academy_groups) };
}
