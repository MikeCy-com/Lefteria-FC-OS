import type { AcademyTerritoryDirectory } from './academy-territory-directory';
import type { PublicGroup } from './types';

function distinctLabels(values: (string | null)[]) {
  return [...new Set(values.map(value => value?.trim() ?? '').filter(Boolean))]
    .sort((a,b) => a.localeCompare(b, 'el-CY', { numeric: true }));
}

// The public DTO has an editorial age_range, not a birth date or an
// eligibility rule. Only full years in that field can create year choices.
function publishedBirthYears(group: PublicGroup): string[] {
  const ageRange = group.age_range?.trim();
  if (!ageRange) return [];
  const years = ageRange.match(/^(?:(?:έτος γέννησης|έτη γέννησης|γεννημένοι|born|birth years?)\s*:?\s*)?((?:19|20)\d{2})(?:\s*[-–—]\s*((?:19|20)\d{2}))?$/iu);
  if (!years) return [];
  const start = Number(years[1]), end = Number(years[2] ?? years[1]);
  const season = group.season?.replace(/\s/g, '').replace(/[–—/]/g, '-');
  if (end < start || season === ageRange.replace(/\s/g, '').replace(/[–—]/g, '-')) return [];
  return Array.from({ length: end - start + 1 }, (_, index) => String(start + index));
}

export function groupChoices(directory: AcademyTerritoryDirectory) {
  const locations = directory.cities.flatMap(city => city.locations.map(location => ({
    value: city.slug + '/' + location.slug, label: city.name + ' · ' + location.name
  })));
  const groups = directory.unassigned.concat(directory.cities.flatMap(city =>
    city.locations.flatMap(location => location.groups)));
  return { locations, seasons: distinctLabels(groups.map(group => group.season)).reverse(),
    ages: distinctLabels(groups.map(group => group.age_range)),
    birthYears: distinctLabels(groups.flatMap(publishedBirthYears)) };
}

export function selectGroups(directory: AcademyTerritoryDirectory, season: string, age: string, place: string, birthYear = '') {
  if (!season && !age && !place && !birthYear) return directory;
  const matches = (group: PublicGroup) => (!season || group.season?.trim() === season) &&
    (!age || group.age_range?.trim() === age) && (!birthYear || publishedBirthYears(group).includes(birthYear));
  return {
    cities: directory.cities.map(city => ({
      ...city, locations: city.locations.filter(location => !place || city.slug + '/' + location.slug === place)
        .map(location => ({ ...location, groups: location.groups.filter(matches) }))
        .filter(location => location.groups.length)
    })).filter(city => city.locations.length),
    unassigned: place ? [] : directory.unassigned.filter(matches)
  };
}
