import { error } from '@sveltejs/kit';
import { FOOTVERS_STANDALONE } from '$app/env/private';
import { registeredClient } from '../../../../lib/server/footvers';
import { authorizationRequest } from '../../../../lib/mobile/footvers/handoff';
import type { PageServerLoad } from './$types';

export const load:PageServerLoad = async ({ url, setHeaders }) => {
  if (FOOTVERS_STANDALONE) error(404,'Μη διαθέσιμη σελίδα.');
  setHeaders({'Content-Security-Policy':"frame-ancestors 'none'; base-uri 'none'"});
  const request = authorizationRequest(url.searchParams);
  if (!request) error(400,'Άνοιξε ξανά τη σύνδεση από το FootVers.');
  const client = await registeredClient(request.client_id,url.origin,false);
  if (!client || client.club_id!==request.club_id)
    error(403,'Δεν είναι διαθέσιμη η σύνδεση με αυτόν τον σύλλογο.');
  return { request, client };
};
