import { publicSlug } from './public-urls.ts';

type GroupIdentity = {
  id: string;
  name: string;
  public_slug?: string | null;
  public_slug_aliases?: readonly string[] | null;
};
const fixedPages = new Set(['groups', 'philosophy', 'registration']);

function validGroupSlug(value?: string | null): value is string {
  return typeof value === 'string' && value.length <= 80
    && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value) && !fixedPages.has(value);
}

export function academyGroupSegment(group: GroupIdentity): string {
  if (validGroupSlug(group.public_slug)) return group.public_slug;
  // Read legacy public projections during rolling API/frontend upgrades.
  const name = publicSlug(group.name);
  return (name ? name + '--' : '') + encodeURIComponent(group.id);
}

export function resolveAcademyGroup<T extends GroupIdentity>(value: string, groups: readonly T[]): T | undefined {
  if (fixedPages.has(value)) return undefined;
  const exactId = groups.find(group => group.id === value);
  if (exactId) return exactId;
  const separator = value.indexOf('--');
  if (separator > 0) return groups.find(group => group.id === value.slice(separator + 2));
  if (!validGroupSlug(value)) return undefined;

  const owners = groups.filter(group => validGroupSlug(group.public_slug) &&
    (group.public_slug === value || group.public_slug_aliases?.includes(value)));
  return owners.length === 1 ? owners[0] : undefined;
}
