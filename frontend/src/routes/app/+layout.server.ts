import type { LayoutServerLoad } from './$types';
import { distribution } from '../../lib/server/footvers-distribution';
import { clubLauncher } from '../../lib/server/footvers-launch';

// App launch carries no identity. Player consent has its own server load.
export const load: LayoutServerLoad = ({url}) => ({
  footVersClient: null,
  footVersLaunch: clubLauncher(url.origin, distribution())
});
