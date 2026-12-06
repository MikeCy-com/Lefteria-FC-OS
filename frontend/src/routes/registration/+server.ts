import { redirect } from '@sveltejs/kit';

/**
 * The captured legacy /registration route has no page body. Keep the URL
 * usable by sending visitors to the real, Academy-scoped intake form.
 * Preserve only the published partner referral slug; never forward arbitrary
 * query state to the private form.
 */
export function GET({ url }: { url: URL }): Response {
  const target = new URL('/academy/registration', url.origin);
  const partner = url.searchParams.get('partner');
  if (partner && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(partner) && partner.length <= 120) {
    target.searchParams.set('partner', partner);
  }
  redirect(307, target.pathname + target.search);
}
