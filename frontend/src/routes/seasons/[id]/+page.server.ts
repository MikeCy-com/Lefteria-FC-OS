import { error, redirect } from '@sveltejs/kit';
import { catalogCanonicalDetailLink, catalogCanonicalRedirect, registeredCatalogRoute } from '../../../lib/public/PublicCatalog';
import { loadPublicCatalogDetail } from '../../../lib/server/public-catalog';

export const load = async ({ url, params }: { url: URL; params: { id: string } }) => {
  // The actual published DTO resolves first. Guessing IDs, wrong organizations
  // and unverified previews still return the existing 404/503 responses.
  const data = await loadPublicCatalogDetail(url,'seasons',params.id);
  const row = data.archives[0];
  if (!row) error(404,'Η σελίδα δεν βρέθηκε.');
  const canonical = catalogCanonicalDetailLink('seasons',row,row.season_name);
  const redirectTo = catalogCanonicalRedirect(url,canonical);
  if(redirectTo) redirect(registeredCatalogRoute('seasons',row) ? 301 : 307,redirectTo);
  return data;
};
