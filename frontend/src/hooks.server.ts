import { FOOTVERS_APP_ORIGIN, FOOTVERS_STANDALONE } from '$app/env/private';
type IndexingHook = (input:{event:{url:URL};resolve:(event:{url:URL})=>Promise<Response>})=>Promise<Response>;
import {indexingHeaders} from './lib/server/indexing-policy.ts';

// Independent of Caddy and page-specific <meta> tags. Include redirects,
// errors and SvelteKit data requests. No authentication behavior changes.
export const handle:IndexingHook=async({event,resolve})=>{
 const { pathname, origin } = event.url;
 if (FOOTVERS_STANDALONE) {
   if (!FOOTVERS_APP_ORIGIN || origin !== FOOTVERS_APP_ORIGIN) return new Response(null,{status:503});
   // The separate host serves the native clients' public JSON only.
   if (pathname !== '/app/fan-feed.json') return new Response(null,{status:410,headers:{'Cache-Control':'no-store'}});
 }
 const response=await resolve(event);
 if (FOOTVERS_STANDALONE || pathname.startsWith('/app/footvers/') || pathname === '/footvers-admin' || pathname.startsWith('/footvers-admin/')) {
   const headers = new Headers(response.headers);
   headers.set('Cache-Control','private, no-store');
   headers.set('Referrer-Policy','no-referrer');
   headers.set('X-Robots-Tag','noindex, nofollow, noarchive');
   headers.set('X-Frame-Options','DENY');
   return new Response(response.body,{status:response.status,statusText:response.statusText,headers});
 }
 const policy=indexingHeaders(event.url,response.status);
 if(!Object.keys(policy).length)return response;
 const headers=new Headers(response.headers);
 for(const [name,value] of Object.entries(policy))headers.set(name,value);
 return new Response(response.body,{status:response.status,statusText:response.statusText,headers});
};
