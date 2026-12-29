import { clubDay, snapshotInstant } from './fixture-clock.ts';
import { shopPlacement, validSponsorWindow, type NativeSectionLayout } from './website-pages.ts';
import type { PublicOrganization, HomeSponsorCard } from './types';
import type { PublicSections } from './sections-types';

export type CreativeChoice = {key:string;id:string;name:string;image:string};
type Feed = Pick<PublicSections,'organization_id'|'sponsors'|'products'|'generated_at'|'time_zone'>;

// No third-party pixels, private uploads, arbitrary destinations or signed-in
// fan placements. The CMS retains only a fingerprint of a public source.
function localArtwork(path:unknown,kind:'product'|'sponsor'):path is string {
  if(typeof path!=='string'||path.length>2048)return false;
  return /^\/api\/media\/[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\/(?:original|large|medium|small)$/.test(path) ||
    (path.startsWith('/api/uploads/'+kind+'s/') && /^\/api\/uploads\/(?:products|sponsors)\/[\w.-]+\.(?:jpe?g|png|webp|avif)$/i.test(path));
}
export async function publishedChoices(feed:Feed,owner:PublicOrganization,kind:'sponsor'|'product'):Promise<CreativeChoice[]> {
  if (feed?.organization_id!==owner || (kind==='product' && owner!=='lefteria_fc'))return [];
  const rows=kind==='product'?feed.products:feed.sponsors;
  if(!Array.isArray(rows))return [];
  const choices=await Promise.all(rows.map(async row=>{
    if(row?.organization_id!==owner||!row.id||typeof row.id!=='string'||typeof row.name!=='string'||
      !row.name.trim()||row.name.length>200||row.name.trim()!==row.name)return null;
    const product='image_url' in row;
    if(product!==(kind==='product') || (product && row.in_stock!==true))return null;
    const image=product?row.image_url:row.logo_url;
    if(!localArtwork(image,kind))return null;
    const slug=product?null:row.public_slug;
    if(!product && (!slug || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slug)))return null;
    const fields=JSON.stringify(['public-home',owner,kind,row.id,row.name,image,slug]);
    const digest=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(fields));
    const key=Array.from(new Uint8Array(digest),byte=>byte.toString(16).padStart(2,'0')).join('');
    return {key,id:row.id,name:row.name,image};
  }));
  return choices.filter((choice):choice is CreativeChoice=>choice!==null);
}

export async function homepagePlacements(feed:Feed,owner:PublicOrganization,layout:NativeSectionLayout|null|undefined,
  directory:HomeSponsorCard[]) {
  const snapshot=snapshotInstant(feed);
  const day=snapshot===null?null:clubDay(snapshot);
  const sponsor=layout?.sponsor_window;
  const shop=layout?.shop_window;
  let sponsors=sponsor==null?directory:[];
  let product:Pick<CreativeChoice,'name'|'image'>|null=null;
  if(sponsor && day && validSponsorWindow(sponsor) && sponsor.starts_on<=day && day<=sponsor.ends_on) {
    const choices=await publishedChoices(feed,owner,'sponsor');
    const exact=choices.filter(row=>row.key===sponsor.sponsor.key);
    if(exact.length===1 && choices.filter(row=>row.id===exact[0].id).length===1)
      sponsors=directory.filter(row=>row.organization_id===owner&&row.id===exact[0].id&&
        row.logo_url===exact[0].image && row.name===exact[0].name);
  }
  if(shop?.artwork==='product' && shopPlacement(shop,feed)==='product'){
    const choices=await publishedChoices(feed,owner,'product');
    const exact=choices.filter(row=>row.key===shop.product?.key);
    if(exact.length===1 && choices.filter(row=>row.id===exact[0].id).length===1)
      product={name:exact[0].name,image:exact[0].image};
  }
  return {sponsors,product};
}
