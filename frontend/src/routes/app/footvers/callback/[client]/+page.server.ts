import { error } from '@sveltejs/kit';
import { FOOTVERS_STANDALONE } from '$app/env/private';
import { clientId } from '../../../../../lib/mobile/footvers/client';
import type { PageServerLoad } from './$types';

export const load:PageServerLoad = ({ params,setHeaders }) => {
  if (!FOOTVERS_STANDALONE || !clientId(params.client)) error(404,'Μη διαθέσιμη σελίδα.');
  setHeaders({'Content-Security-Policy':"frame-ancestors 'none'; base-uri 'none'"});
  return { callbackClient:params.client };
};
