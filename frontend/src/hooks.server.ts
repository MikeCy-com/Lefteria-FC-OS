import {playerXOrigins} from './lib/server/playerx';
import {boardRequest} from './lib/server/stadium-boards';
import { FOOTVERS_APP_ORIGIN, FOOTVERS_STANDALONE } from '$app/env/private';
import { distribution } from './lib/server/footvers-distribution';
import { footVersOpenPath, storeFallback } from './lib/server/footvers-launch';
import {indexingHeaders} from './lib/server/indexing-policy.ts';

// Independent of Caddy and page-specific <meta> tags. Include redirects,
// errors and SvelteKit data requests. No authentication behavior changes.
type SiteEvent = { url: URL; request: Request };
type SiteHook = (input: { event: SiteEvent; resolve: (event: SiteEvent) => Promise<Response> }) => Promise<Response>;
export const handle:SiteHook=async({event,resolve})=>{
 const { pathname, origin } = event.url;
 if (FOOTVERS_STANDALONE) {
   if (!FOOTVERS_APP_ORIGIN || origin !== FOOTVERS_APP_ORIGIN) return new Response(null,{status:503});
   // No browser session or sign-in callback is handled on this host.
   if (pathname === footVersOpenPath) return storeFallback(event.url, event.request, distribution());
   if (pathname !== '/app/fan-feed.json') return new Response(null,{status:410,headers:{'Cache-Control':'no-store'}});
 } else if (pathname === footVersOpenPath) {
   return new Response(null,{status:410,headers:{'Cache-Control':'no-store'}});
 }
 if(boardRequest(event.url,event.request)){
   if(playerXOrigins()?.school!==origin)return new Response(null,{status:404,headers:{'Cache-Control':'no-store',Vary:'Accept'}});
   const {playerXSigns}=await import('./lib/server/playerx-signs');
   return playerXSigns();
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
