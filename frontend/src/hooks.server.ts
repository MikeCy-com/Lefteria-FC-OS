import { FOOTVERS_APP_ORIGIN, FOOTVERS_STANDALONE } from '$app/env/private';
type IndexingHook = (input:{event:{url:URL};resolve:(event:{url:URL})=>Promise<Response>})=>Promise<Response>;
import {indexingHeaders} from './lib/server/indexing-policy.ts';

// Independent of Caddy and page-specific <meta> tags. Include redirects,
// errors and SvelteKit data requests. No authentication behavior changes.
export const handle:IndexingHook=async({event,resolve})=>{
 const { pathname, origin } = event.url;
 if (FOOTVERS_STANDALONE) {
   if (!FOOTVERS_APP_ORIGIN || origin !== FOOTVERS_APP_ORIGIN) return new Response(null,{status:503});
   if (pathname === '/') return new Response(null,{status:307,headers:{location:'/app','cache-control':'no-store'}});
   // The separate edge proxies API and static assets. No OS, CMS or admin routes here.
   if (pathname !== '/app' && !pathname.startsWith('/app/')) return new Response(null,{status:404});
 }
 const response=await resolve(event);
 if (FOOTVERS_STANDALONE || pathname.startsWith('/app/footvers/')) {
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
