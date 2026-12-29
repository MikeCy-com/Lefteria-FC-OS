import {error} from '@sveltejs/kit';
import {playerXOrigins} from '../../../lib/server/playerx';

export function load({url,setHeaders}:{url:URL;setHeaders:(headers:Record<string,string>)=>void}){
  setHeaders({'Cache-Control':'private, no-store','Referrer-Policy':'no-referrer'});
  if(url.origin!==playerXOrigins()?.school)error(404);
  return {};
}
