import type { HomeSponsorCard, PublicOrganization } from './types';

export type { HomeSponsorCard };

function publicSponsorLogo(value: unknown): string | null {
  if (typeof value !== 'string' || value.length > 2048 || value !== value.trim()) return null;
  if (value.startsWith('/') && !value.startsWith('//') && !value.includes('\\') &&
    !/[\u0000-\u001f]/.test(value)) return value;
  try {
    const url = new URL(value);
    return url.protocol === 'https:' && !url.username && !url.password ? value : null;
  } catch {
    return null;
  }
}

type SponsorSource = {
  organization_id?: unknown;
  sponsors?: unknown;
};

export function publishedHomeSponsors(
  sections: SponsorSource | null | undefined,
  organization: PublicOrganization
): HomeSponsorCard[] {
  if (!sections || sections.organization_id !== organization || !Array.isArray(sections.sponsors)) return [];
  const cards: HomeSponsorCard[] = [];
  for (const item of sections.sponsors) {
    if (!item || typeof item !== 'object') continue;
    const row = item as Record<string, unknown>;
    if (row.organization_id !== organization) continue;
    if (typeof row.id !== 'string' || row.id.length < 1 || row.id.length > 200 ||
      row.id !== row.id.trim() || /[\u0000-\u001f]/.test(row.id)) continue;
    if (typeof row.name !== 'string') continue;
    const name = row.name.trim();
    if (name.length < 1 || name.length > 200 || /[\u0000-\u001f]/.test(name)) continue;
    const orderValue = row.display_order;
    const display_order = typeof orderValue === 'number' && Number.isFinite(orderValue)
      ? orderValue
      : typeof orderValue === 'string' && /^-?\d+$/.test(orderValue) ? Number(orderValue) : 0;
    cards.push({
      id: row.id,
      organization_id: organization,
      name,
      logo_url: publicSponsorLogo(row.logo_url),
      display_order,
      ...(typeof row.public_slug === 'string' ? {public_slug:row.public_slug} : {}),
      ...(Array.isArray(row.public_slug_aliases) ? {public_slug_aliases:row.public_slug_aliases.filter((alias): alias is string => typeof alias === 'string')} : {})
    });
  }
  return cards;
}
