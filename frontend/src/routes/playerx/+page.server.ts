import {error,redirect} from '@sveltejs/kit';
import {ACADEMY_MOBILE_AGE_PATHWAY_ENABLED} from '$app/env/private';
import {playerXOrigins} from '../../lib/server/playerx';

export function load({url,setHeaders}:{url:URL;setHeaders:(headers:Record<string,string>)=>void}){
  setHeaders({'Cache-Control':'private, no-store','Referrer-Policy':'no-referrer'});
  const origins=playerXOrigins();
  if(origins&&url.origin===origins.club)
    redirect(303,origins.school+'/playerx',{external:[origins.school]});
  if(origins&&url.origin!==origins.school)error(404);
  return {origins,agePathway:ACADEMY_MOBILE_AGE_PATHWAY_ENABLED===true};
}
