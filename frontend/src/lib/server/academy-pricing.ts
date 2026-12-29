import { publicApi } from './public-content';

// Registration, the website finder and the app share the same validated
// published family quotes. A malformed tier makes the estimate unavailable.
export async function loadAcademyQuotes() {
  try {
    const { data, response } = await publicApi().GET('/api/public/academy/registration', { redirect: 'error', cache:'no-store' });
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
