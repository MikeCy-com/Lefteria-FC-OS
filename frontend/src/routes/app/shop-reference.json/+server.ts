import { json } from '@sveltejs/kit';
import { readShopEnquiry } from '../../../lib/mobile/shop-enquiry';
import { resolveShopEnquiry } from '../../../lib/server/shop-enquiry';

// Re-read only the published item immediately before a visitor submits.
// No form fields, session credentials, or contact addresses enter this read.
export async function GET({url}:{url:URL}) {
  const headers={'cache-control':'private, no-store'};
  const item=readShopEnquiry(url.searchParams);
  if (!item) return json(null,{status:400,headers});
  const result=await resolveShopEnquiry(item,url);
  return result ? json({reference:result.reference,initialSubject:result.initialSubject},{headers})
    : json(null,{status:503,headers});
}
