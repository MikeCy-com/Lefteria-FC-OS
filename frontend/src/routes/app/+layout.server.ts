import { FOOTVERS_STANDALONE } from '$app/env/private';
import { error } from '@sveltejs/kit';
import { registeredClient } from '../../lib/server/footvers';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = async ({ url }) => {
  const client = await registeredClient('web', url.origin, FOOTVERS_STANDALONE);
  if (FOOTVERS_STANDALONE && !client)
    error(503,'Το FootVers δεν είναι διαθέσιμο αυτή τη στιγμή. Δοκίμασε ξανά σε λίγο.');
  return { footVersClient:client };
};
