const PLATFORMS = ['facebook', 'instagram', 'youtube', 'twitter', 'tiktok'];

/**
 * @param {unknown} value
 * @returns {value is string}
 */
export function isPublicHttps(value) {
  if (typeof value !== 'string' || value.length > 2048 || value !== value.trim() || /[\u0000-\u001f]/.test(value)) return false;
  try {
    const url = new URL(value);
    return url.protocol === 'https:' && !url.username && !url.password;
  } catch {
    return false;
  }
}

/**
 * @param {unknown} rows
 * @param {string} prefix
 * @returns {{ platform: string, url: string, testId: string }[]}
 */
function clean(rows, prefix) {
  if (!Array.isArray(rows)) return [];
  /** @type {Set<string>} */
  const seen = new Set();
  /** @type {{ platform: string, url: string, testId: string }[]} */
  const links = [];
  for (const row of rows) {
    if (!row || typeof row !== 'object') continue;
    const platform = /** @type {{ platform?: unknown, url?: unknown }} */ (row).platform;
    const url = /** @type {{ platform?: unknown, url?: unknown }} */ (row).url;
    if (typeof platform !== 'string' || typeof url !== 'string' || !PLATFORMS.includes(platform) || seen.has(platform) || !isPublicHttps(url)) continue;
    seen.add(platform);
    links.push({ platform, url, testId: `footer-${prefix}${platform}` });
  }
  return links.sort((left, right) => PLATFORMS.indexOf(left.platform) - PLATFORMS.indexOf(right.platform));
}

/**
 * @param {{ social_links?: Record<string, unknown> | null } | null | undefined} club
 */
function clubLinks(club) {
  const links = club?.social_links;
  if (!links || typeof links !== 'object' || Array.isArray(links)) return [];
  return clean(PLATFORMS.map(platform => ({ platform, url: links[platform] })), '');
}

/** Original footer groups. A page without imported branding keeps the single edited club profile. */
/**
 * @param {{
 *   first_team_socials?: unknown,
 *   academy_socials?: unknown,
 *   legacy_socials?: unknown,
 *   club?: { social_links?: Record<string, unknown> | null } | null
 * } | null | undefined} site
 */
export function footerSocialGroups(site) {
  const grouped = [
    { id: 'first_team_', label: 'Πρώτη ομάδα', links: clean(site?.first_team_socials, 'first_team_') },
    { id: 'academy_', label: 'Ακαδημία', links: clean(site?.academy_socials, 'academy_') },
    { id: '', label: 'Λευτεριά FC', links: clean(site?.legacy_socials, '') }
  ].filter(group => group.links.length > 0);
  if (grouped.length) return grouped;
  const links = clubLinks(site?.club);
  return links.length ? [{ id: '', label: 'Λευτεριά FC', links }] : [];
}
