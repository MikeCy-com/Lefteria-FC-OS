import {PLAYERX_ENABLED,PLAYERX_WEB_ORIGIN,PLAYERX_CLUB_ORIGIN} from '$app/env/private';
import {registeredOrigin} from '../playerx/access';

export function playerXOrigins(){
  const school=registeredOrigin(PLAYERX_WEB_ORIGIN);
  const club=registeredOrigin(PLAYERX_CLUB_ORIGIN);
  return PLAYERX_ENABLED===true&&club&&school&&school!==club?{club,school}:null;
}
