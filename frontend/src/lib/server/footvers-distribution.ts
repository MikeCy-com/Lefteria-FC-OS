import { FOOTVERS_APP_ORIGIN, FOOTVERS_ISSUER_ORIGIN, FOOTVERS_APP_STORE_ID, FOOTVERS_APP_STORE_PUBLISHED, FOOTVERS_PLAY_PUBLISHED } from '$app/env/private';
import type { Distribution } from './footvers-launch';

export function distribution(): Distribution {
  return {
    app: FOOTVERS_APP_ORIGIN, club: FOOTVERS_ISSUER_ORIGIN,
    appleId: FOOTVERS_APP_STORE_ID, applePublished: FOOTVERS_APP_STORE_PUBLISHED,
    playPublished: FOOTVERS_PLAY_PUBLISHED
  };
}
