import { publicAppHref } from './navigation.ts';
import type { ShopOrganization, ShopTab } from '../public/shop';

type Kind = 'product_id'|'ticket_id';
export type ShopEnquiry = {
  organization:ShopOrganization;
  key:Kind;
  id:string;
  combined:boolean;
};
export type EnquiryView = { reference:string; initialSubject:string; href:string; backHref:string; tab:ShopTab };

function validId(id:string) {
  return !!id && id.length<=128 && id.trim()===id && !/[\p{Cc}]/u.test(id);
}

export function shopEnquiryHref(item:{id:string;organization_id:string}, key:Kind, scope:ShopOrganization|null) {
  const owner=item.organization_id;
  if ((owner!=='lefteria_fc' && owner!=='lefteria_fc_academy') ||
      (scope!==null && scope!==owner) || !validId(item.id)) return null;
  const query=new URLSearchParams({tab:'contact',organization_id:owner,[key]:item.id});
  if (scope===null) query.set('list_scope','all');
  return '/app?'+query;
}

// The original shop scope selects only the return destination. It cannot
// select a recipient, supply a subject or inject text into the enquiry.
export function readShopEnquiry(query:URLSearchParams):ShopEnquiry|null {
  const organization=query.get('organization_id');
  const combined=query.get('list_scope')==='all';
  const key=query.has('product_id')?'product_id':'ticket_id';
  const id=query.get(key);
  if (query.size!==(combined?4:3) || query.get('tab')!=='contact' ||
      (organization!=='lefteria_fc' && organization!=='lefteria_fc_academy') || !id || !validId(id)) return null;
  return {organization,key,id,combined};
}

export function enquiryNavigation(item:ShopEnquiry) {
  const tab:ShopTab=item.key==='product_id'?'merchandise':'tickets';
  const parameters:Record<string,string>={};
  if (!item.combined) parameters.organization_id=item.organization;
  if (tab==='merchandise') parameters.catalog=tab;
  return {
    tab,backHref:publicAppHref('shop',parameters),
    href:shopEnquiryHref({id:item.id,organization_id:item.organization},item.key,item.combined?null:item.organization)!
  };
}

export async function currentEnquiry(view:EnquiryView) {
  const query=new URL(view.href,location.origin).searchParams;
  if (!readShopEnquiry(query)) return false;
  try {
    const response=await fetch('/app/shop-reference.json?'+query,{
      mode:'same-origin',credentials:'omit',cache:'no-store',redirect:'error',
      referrerPolicy:'no-referrer',signal:AbortSignal.timeout(8000)
    });
    if (response.status!==200 || !response.headers.get('content-type')?.startsWith('application/json')) return false;
    const value=await response.json();
    return value?.reference===view.reference && value?.initialSubject===view.initialSubject;
  } catch { return false; }
}
