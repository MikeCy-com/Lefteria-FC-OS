import { error } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';
import { distribution } from '../../../../lib/server/footvers-distribution';
import { clubLauncher } from '../../../../lib/server/footvers-launch';

// A public OS download choice needs no account bootstrap, consent or OTP.
export const load: PageServerLoad = ({url}) => {
  const links = clubLauncher(url.origin,distribution());
  if (!links || url.search) error(404,'Η εγκατάσταση δεν είναι διαθέσιμη.');
  return { ios: links.ios, android: links.android };
};
