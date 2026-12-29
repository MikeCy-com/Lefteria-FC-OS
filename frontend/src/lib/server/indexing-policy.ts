import {isIndexablePublicOrigin} from '../public/seo.ts';

// Match private routes case-insensitively and only at segment boundaries.
// Encoded paths are normalized conservatively for crawler/cache protection.
export function isPrivateIndexPath(pathname:string):boolean{
 let path=pathname;
 try{path=decodeURIComponent(path);}catch{return true;}
 return /^\/(?:admin|footvers-admin|app|auth|playerx|login|profile|register|checkout|cart|payments|api\/(?:admin|mobile|playerx|public\/academy\/registration))(?:\/|$)/i.test(path)
  || /^\/academy\/registration(?:\/|$)/i.test(path);
}
export function indexingHeaders(url:URL,status:number):Record<string,string>{
 if(!isIndexablePublicOrigin(url)||isPrivateIndexPath(url.pathname))
  return {'x-robots-tag':'noindex, nofollow, noarchive','cache-control':'private, no-store'};
 if(status>=400)return {'x-robots-tag':'noindex'};
 return {};
}
