import { contactRoute, publishedReference } from '../public/enquiry';
import { enquiryNavigation, type ShopEnquiry, type EnquiryView } from '../mobile/shop-enquiry';
import { loadScopedMobileShop } from './public-shop';

export async function resolveShopEnquiry(item:ShopEnquiry,url:URL):Promise<EnquiryView|null> {
  const navigation=enquiryNavigation(item);
  const request=new URL(navigation.href,url.origin);
  const catalog=await loadScopedMobileShop(request,item.organization);
  const reference=publishedReference(request.searchParams,item.organization,[],catalog);
  if (!reference) return null;
  return {...navigation,reference,initialSubject:contactRoute(request.searchParams).initialSubject};
}
