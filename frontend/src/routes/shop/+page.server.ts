import { loadPublicShop } from '../../lib/server/public-shop';
import { readWebsitePages } from '../../lib/server/website-pages';
import { canonicalShopLead } from '../../lib/public/canonical-shop';
import { merchandiseFilter, ticketFilter } from '../../lib/public/shop';

export async function load({url}: {url:URL}) {
  const shop=await loadPublicShop(url);
  const pages=await readWebsitePages('lefteria_fc');
  return {
    ...shop,
    editorialLead:canonicalShopLead(pages),
    ticketSelection:shop.tab==='tickets' ? ticketFilter(shop.tickets,url.searchParams) : null,
    merchandise:shop.tab==='merchandise' ? merchandiseFilter(shop.products,url.searchParams) : null
  };
}
