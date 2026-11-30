type IndexingHook = (input:{event:{url:URL};resolve:(event:{url:URL})=>Promise<Response>})=>Promise<Response>;
import {indexingHeaders} from './lib/server/indexing-policy.ts';

// Independent of Caddy and page-specific <meta> tags. Include redirects,
// errors and SvelteKit data requests. No authentication behavior changes.
export const handle:IndexingHook=async({event,resolve})=>{
 const response=await resolve(event);
 const policy=indexingHeaders(event.url,response.status);
 if(!Object.keys(policy).length)return response;
 const headers=new Headers(response.headers);
 for(const [name,value] of Object.entries(policy))headers.set(name,value);
 return new Response(response.body,{status:response.status,statusText:response.statusText,headers});
};
