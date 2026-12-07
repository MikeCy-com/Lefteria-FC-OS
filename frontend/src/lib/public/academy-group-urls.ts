import type { PublicGroup } from './types';
import { publicSlug } from './public-urls.ts';

type GroupIdentity = {
  id: string;
  name: string;
  public_slug?: string | null;
  transitional_slug?: string;
  public_slug_aliases?: readonly string[] | null;
};
const fixedPages = new Set(['groups', 'philosophy', 'registration']);

export function validGroupSlug(value?: string | null): value is string {
  return typeof value === 'string' && value.length <= 80
    && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value) && !fixedPages.has(value)
    && !/[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}/i.test(value);
}

function availableName(group: GroupIdentity, reserved: ReadonlySet<string>): string {
  const name = group.name.replace(/[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}/gi, '');
  const basis = publicSlug(name) || 'academy-group';
  let candidate = basis;
  let ordinal = 2;
  while (fixedPages.has(candidate) || reserved.has(candidate)) {
    const suffix = '-' + ordinal++;
    candidate = basis.slice(0, 80 - suffix.length).replace(/-+$/, '') + suffix;
  }
  return candidate;
}

/** Older API instances may be serving during rollout. Allocate readable links from
 * the complete published directory, in the same ID order as the database backfill. */
export function withAcademyGroupSlugs(groups: readonly PublicGroup[]): PublicGroup[] {
  const published = groups.filter(group => group.organization_id === 'lefteria_fc_academy');
  const reserved = new Set(published.map(group => group.id));
  for (const group of published) {
    if (validGroupSlug(group.public_slug)) reserved.add(group.public_slug);
    for (const alias of group.public_slug_aliases ?? []) reserved.add(alias);
  }
  const temporary = new Map<string, string>();
  for (const group of [...published].sort((a, b) => a.id < b.id ? -1 : a.id > b.id ? 1 : 0)) {
    if (validGroupSlug(group.public_slug)) continue;
    const slug = availableName(group, reserved);
    reserved.add(slug);
    temporary.set(group.id, slug);
  }
  return published.map(group => {
    const slug = temporary.get(group.id);
    return slug ? { ...group, transitional_slug: slug } : group;
  });
}

export function academyGroupSegment(group: GroupIdentity): string {
  if (validGroupSlug(group.public_slug)) return group.public_slug;
  if (validGroupSlug(group.transitional_slug)) return group.transitional_slug;
  return availableName(group, new Set([group.id]));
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
  if (owners.length) return owners.length === 1 ? owners[0] : undefined;
  const temporary = groups.filter(group => !validGroupSlug(group.public_slug) && academyGroupSegment(group) === value);
  return temporary.length === 1 ? temporary[0] : undefined;
}
