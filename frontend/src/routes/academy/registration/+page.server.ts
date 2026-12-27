import { loadPublicSite, publicApi } from '../../../lib/server/public-content';
import type { PageServerLoad } from './$types';
import { canonicalAcademyLead } from '../../../lib/public/canonical-academy';
import { CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG } from '../../../lib/public/website-pages';

async function loadQuotes() {
  try {
    const { data, response } = await publicApi().GET('/api/public/academy/registration', { redirect: 'error' });
    if (response.status !== 200 || response.redirected || !Array.isArray(data) || data.length !== 5) return null;
    const amounts = ['monthly_eur','registration_fee_eur','kit_fee_eur','printing_fee_eur',
      'registration_total_eur','kit_total_eur','printing_total_eur','initial_total_eur'] as const;
    if (!data.every((quote, index) => quote && quote.players === index + 1 &&
      typeof quote.version === 'string' && /^[a-zA-Z0-9._-]{1,100}$/.test(quote.version) &&
      Object.keys(quote).length === amounts.length + 2 &&
      amounts.every(field => {
        const amount = quote[field];
        return typeof amount === 'number' && Number.isSafeInteger(amount) && amount >= 0;
      }))) return null;
    return data;
  } catch { return null; }
}

// Only explanatory copy is editorial; form submission and consent remain native.
export const load: PageServerLoad = async ({ url, parent, depends, setHeaders }) => {
  depends('academy:registration-pricing');
  setHeaders({ 'cache-control': 'private, no-store' });
  const [site, { websitePages }, quotes] = await Promise.all([
    loadPublicSite(url, 'lefteria_fc_academy'), parent(), loadQuotes()
  ]);
  const pages = websitePages.lefteria_fc_academy;
  return {...site,quotes,editorialLead:canonicalAcademyLead(pages,CANONICAL_ACADEMY_REGISTRATION_LEAD_SLUG)};
};
