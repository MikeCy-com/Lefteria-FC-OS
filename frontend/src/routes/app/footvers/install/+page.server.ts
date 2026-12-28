import { error } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';
import { distribution } from '../../../../lib/server/footvers-distribution';
import { installation } from '../../../../lib/server/footvers-install';

// A public OS download choice needs no account bootstrap, consent or OTP.
export const load: PageServerLoad = ({url}) => {
  const links = url.search ? null : installation(url.origin, distribution());
  if (!links) error(404,'Η εγκατάσταση δεν είναι διαθέσιμη.');
  return links;
};
