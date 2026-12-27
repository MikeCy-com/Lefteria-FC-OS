import { FOOTVERS_APP_ORIGIN, FOOTVERS_ISSUER_ORIGIN } from '$app/env/private';
import { owners } from '../mobile/fan-feed-mix';
import type { PublicOrganization } from '../public/types';
import { publicApi } from './public-content';
import type { ClientId, FootVersClient } from '../mobile/footvers/client';

// The public-content adapter has a bounded vocabulary. Do not silently
// substitute the first team if a new club has no matching adapter yet.
function registeredSources(values:string[], club:string): values is PublicOrganization[] {
  return Array.isArray(values) && values.includes(club) && values.length === new Set(values).size &&
    values.every(source => owners.some(known => known === source));
}

// Server configuration pins both ends. Never infer them from Host, a return URL,
// an organization selected in the UI or a callback supplied by the browser.
export async function registeredClient(id: ClientId, origin: string, standalone: boolean): Promise<FootVersClient|null> {
  const app = FOOTVERS_APP_ORIGIN, issuer = FOOTVERS_ISSUER_ORIGIN;
  if (!app || !issuer || app === issuer || origin !== (standalone ? app : issuer)) return null;
  try {
    if (![app,issuer].every(value => new URL(value).origin === value && value.startsWith('https://'))) return null;
    const { response, data } = await publicApi().GET('/api/mobile/footvers/clients/{clientId}', {
      params: { path: { clientId: id } }, redirect:'error'
    });
    const callback = app + '/app/footvers/callback/' + id;
    if (response.status !== 200 || response.redirected || !data || data.client_id !== id ||
        data.redirect_uri !== callback || data.issuer_origin !== issuer ||
        !data.club_id || !/^[a-z][a-z0-9_]{1,63}$/.test(data.club_id) || !data.club_name?.trim() ||
        !registeredSources(data.public_organizations,data.club_id)) return null;
    return { client_id:id, club_id:data.club_id, club_name:data.club_name,
      public_organizations:data.public_organizations,
      issuer_origin:issuer, redirect_uri:callback };
  } catch { return null; }
}
