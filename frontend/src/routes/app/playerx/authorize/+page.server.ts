import {error} from '@sveltejs/kit';
import {WEB_APPROVAL} from '../../../../lib/playerx/access';
import {playerXOrigins} from '../../../../lib/server/playerx';

export function load({url,setHeaders}:{url:URL;setHeaders:(headers:Record<string,string>)=>void}){
  const registered=playerXOrigins();
  setHeaders({'Cache-Control':'private, no-store','Referrer-Policy':'no-referrer'});
  if(!registered||registered.club!==url.origin)error(404);
  return {school:registered.school,web:url.pathname===WEB_APPROVAL};
}
