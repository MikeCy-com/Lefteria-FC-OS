import { loadPublicSite, publicApi } from './public-content';
import type { PublicPageData } from '../public/types';
import type { PublicSections } from '../public/sections-types';
import {
  shopTab, uniquePublishedItems,
  type ShopProduct, type ShopTicket, type ShopTab, type ShopOrganization
} from '../public/shop';

export type PublicShopData = PublicPageData & {
  tab: ShopTab;
  catalogAvailable: boolean;
  products: ShopProduct[];
  tickets: ShopTicket[];
};

async function readPublishedShopSection(organization: ShopOrganization): Promise<PublicSections | null> {
  try {
    const result = await publicApi().GET('/api/public/sections', {
      params: { query: { organization_id: organization } }
    });
    if (result.response.status !== 200 || result.data?.organization_id !== organization) return null;
    return result.data;
  } catch {
    return null;
  }
}

// A selected catalog must not display an invented zero price, stock state,
// or partial row as if it were a verified public product.
function scopedCatalogRow(row:ShopProduct|ShopTicket, organization:ShopOrganization, product:boolean) {
  if(!row||typeof row!=='object')return false;
  if(row.organization_id!==organization)return true; // never rendered
  const price=typeof row.price==='number'?row.price:
    typeof row.price==='string'&&/^\d+(?:\.\d+)?$/.test(row.price.trim())?Number(row.price):NaN;
  if(typeof row.id!=='string'||row.id.length<1||row.id.length>128||
     typeof row.name!=='string'||!row.name.trim()||!Number.isFinite(price)||price<0||price>1_000_000||
     !(row.description===null||typeof row.description==='string'))return false;
  if(product){
    const item=row as ShopProduct;
    return typeof item.in_stock==='boolean'&&Array.isArray(item.sizes)&&item.sizes.every(size=>typeof size==='string')&&
      (item.image_url===null||typeof item.image_url==='string');
  }
  return typeof (row as ShopTicket).available==='boolean';
}

function distinctOwnerIds(rows:(ShopProduct|ShopTicket)[], owner:ShopOrganization) {
  const ids=rows.filter(row=>row.organization_id===owner).map(row=>row.id);
  return new Set(ids).size===ids.length;
}

/** Mobile explicit scope is a selected public section, not the combined website catalog. */
export async function loadScopedMobileShop(url: URL, organization: ShopOrganization): Promise<Pick<PublicShopData,'tab'|'products'|'tickets'> | null> {
  try {
    const result = await publicApi().GET('/api/public/sections', {
      params: { query: { organization_id: organization } }, redirect:'error'
    });
    const data=result.data;
    if (result.response.status !== 200 || result.response.redirected || data?.organization_id !== organization ||
        !Array.isArray(data.products) || !Array.isArray(data.tickets) ||
        !data.products.every(row=>scopedCatalogRow(row,organization,true)) ||
        !data.tickets.every(row=>scopedCatalogRow(row,organization,false)) ||
        !distinctOwnerIds(data.products,organization) || !distinctOwnerIds(data.tickets,organization)) return null;
    return {
      tab:shopTab(url),
      products:uniquePublishedItems([{organization,items:data.products}]),
      tickets:uniquePublishedItems([{organization,items:data.tickets}])
    };
  } catch { return null; }
}

export async function loadPublicShop(url: URL): Promise<PublicShopData> {
  const [site, fc, academy] = await Promise.all([
    loadPublicSite(url, 'lefteria_fc'),
    readPublishedShopSection('lefteria_fc'),
    readPublishedShopSection('lefteria_fc_academy')
  ]);
  const catalogAvailable = site.available && fc !== null && academy !== null;

  // On a public projection outage do not invent stock, prices or claim that
  // the catalog is empty. The UI renders the site's explicit unavailable state.
  return {
    ...site, tab: shopTab(url), catalogAvailable,
    products: catalogAvailable
      ? uniquePublishedItems([
        { organization: 'lefteria_fc', items: fc.products },
        { organization: 'lefteria_fc_academy', items: academy.products }
      ]) : [],
    tickets: catalogAvailable
      ? uniquePublishedItems([
        { organization: 'lefteria_fc', items: fc.tickets },
        { organization: 'lefteria_fc_academy', items: academy.tickets }
      ]) : []
  };
}
