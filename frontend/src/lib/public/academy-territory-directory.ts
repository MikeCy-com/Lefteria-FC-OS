import { normalizeSearch } from './navigation.ts';
import type { PublicGroup } from './types';

/**
 * Public directory hierarchy is keyed ONLY by backend-verified IDs/slugs.
 * Legacy imported free-text city/location labels must never create a
 * geographic node, even when their text happens to match a real city.
 */
export type AcademyDirectoryLocation = {
  id: string; name: string; slug: string; groups: PublicGroup[];
};
export type AcademyDirectoryCity = {
  id: string; name: string; slug: string; locations: AcademyDirectoryLocation[];
};
export type AcademyTerritoryDirectory = {
  cities: AcademyDirectoryCity[]; unassigned: PublicGroup[];
};

const validSlug = (value: unknown): value is string =>
  typeof value === 'string' && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value);

export function buildAcademyTerritoryDirectory(
  groups: readonly PublicGroup[]
): AcademyTerritoryDirectory {
  const cities: AcademyDirectoryCity[] = [];
  const unassigned: PublicGroup[] = [];
  const seenCities = new Map<string, AcademyDirectoryCity>();
  const seenLocations = new Map<string, AcademyDirectoryLocation>();

  for (const group of groups) {
    // Defence in depth: a mixed public response never appears in Academy UI,
    // not even in the unassigned legacy section.
    if (group.organization_id !== 'lefteria_fc_academy') continue;
    const cityId = group.city_id, locationId = group.location_id;
    if (typeof cityId !== 'string' || !cityId ||
        typeof locationId !== 'string' || !locationId ||
        !validSlug(group.city_slug) || !validSlug(group.location_slug) ||
        typeof group.city !== 'string' || !group.city.trim() ||
        typeof group.location_name !== 'string' || !group.location_name.trim()) {
      unassigned.push(group);
      continue;
    }
    let city = seenCities.get(cityId);
    if (!city) {
      city = { id:cityId, name:group.city, slug:group.city_slug, locations:[] };
      seenCities.set(cityId,city); cities.push(city);
    }
    const key = cityId + '/' + locationId;
    let location = seenLocations.get(key);
    if (!location) {
      location = { id:locationId, name:group.location_name,
        slug:group.location_slug, groups:[] };
      seenLocations.set(key,location); city.locations.push(location);
    }
    location.groups.push(group);
  }
  return { cities, unassigned };
}

/** Filter the verified tree, never imported location labels or person records. */
export function filterAcademyDirectory(directory: AcademyTerritoryDirectory, query: string) {
  const words = normalizeSearch(query).split(/\s+/).filter(Boolean);
  if (!words.length) return directory;
  const matches = (group: PublicGroup, place = '') => {
    const text = normalizeSearch([group.name, group.age_range, place].join(' '));
    return words.every(word => text.includes(word));
  };
  return {
    cities: directory.cities.map(city => ({
      ...city,
      locations: city.locations.map(location => ({
        ...location,
        groups: location.groups.filter(group => matches(group, city.name + ' ' + location.name))
      })).filter(location => location.groups.length)
    })).filter(city => city.locations.length),
    unassigned: directory.unassigned.filter(group => matches(group))
  };
}
