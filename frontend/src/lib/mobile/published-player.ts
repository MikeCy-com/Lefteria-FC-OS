import {preloadData} from '$app/navigation';
import {clubRouteSegment} from '../public/public-urls.ts';
import {publicAppHref} from './navigation.ts';
import type {MobilePublicView} from '../server/mobile-public-content';

// Use the same published projection as the destination. An authorized target ID
// is only a comparison key and must never be copied into an arbitrary URL.
export async function publishedPlayerHref(target:string):Promise<string>{
  const result=await preloadData(publicAppHref('team'));
  const view:MobilePublicView|undefined=result.type==='loaded'?result.data.publicView:undefined;
  const matches=view?.kind==='football'&&view.tab==='team'
    ?view.players.filter(row=>row.organization_id==='lefteria_fc'&&row.id===target):[];
  const slug=matches.length===1&&clubRouteSegment('player',matches[0]);
  if(!slug)throw Error('Το δημόσιο προφίλ δεν είναι διαθέσιμο.');
  return publicAppHref('team',{player:slug});
}
