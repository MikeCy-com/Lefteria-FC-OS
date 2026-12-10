import type { components } from '../api/schema';

type WireTotals = components['schemas']['PublicAcademyOfficialTotals'];
type WireProfile = components['schemas']['PublicAcademySportingProfile'];

/** The API emits numeric JSON. Do not coerce untrusted strings, missing fields
 * or additional records into public statistics. */
export type AcademyOfficialTotals = { [K in keyof WireTotals]: Exclude<WireTotals[K], string> };
export type AcademySportingProfile = Omit<WireProfile, 'organization_id' | 'coverage' | 'all_verified' | 'current_season'> & {
  organization_id: 'lefteria_fc_academy';
  coverage: 'verified_native_official_only';
  all_verified: AcademyOfficialTotals;
  current_season: { id: string; name: string; statistics: AcademyOfficialTotals } | null;
};

const MAX_MATCHES = 1_000_000;
const totalsKeys = ['observed_matches', 'verified_matches', 'statistics_incomplete',
  'appearances', 'minutes_played', 'goals', 'assists', 'average_minutes', 'hat_tricks',
  'closed_award_matches', 'player_of_the_game'];
const profileKeys = ['organization_id', 'player_id', 'coverage', 'all_verified', 'current_season'];

function exact(value: unknown, keys: string[]): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    && Object.keys(value).length === keys.length
    && keys.every(key => Object.prototype.hasOwnProperty.call(value, key));
}

function count(value: unknown, max: number): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 0 && value <= max;
}

function cleanText(value: unknown, max: number): value is string {
  return typeof value === 'string' && value.length > 0 && value.length <= max
    && value.trim() === value && !/[\u0000-\u001f\u007f-\u009f]/.test(value);
}

function totals(value: unknown): AcademyOfficialTotals | null {
  if (!exact(value, totalsKeys)) return null;
  const observed = value.observed_matches, verified = value.verified_matches, closed = value.closed_award_matches;
  if (!count(observed, MAX_MATCHES) || !count(verified, observed) || !count(closed, observed)
    || value.statistics_incomplete !== (verified === 0 || verified !== observed)) return null;

  const awards = value.player_of_the_game;
  if (closed === 0 ? awards !== null : !count(awards, closed)) return null;

  const appearances = value.appearances, minutes = value.minutes_played, goals = value.goals;
  const assists = value.assists, average = value.average_minutes, hats = value.hat_tricks;
  if (verified === 0) {
    if ([appearances, minutes, goals, assists, average, hats].some(item => item !== null)) return null;
  } else {
    if (!count(appearances, verified) || !count(minutes, appearances * 180) || minutes < appearances
      || !count(goals, appearances * 50) || !count(assists, appearances * 50)
      || !count(hats, appearances) || hats > Math.floor(goals / 3)) return null;
    // Integer arithmetic matches the server's nonnegative decimal rounding
    // (one decimal place, half away from zero), including half-tenth cases.
    if (appearances === 0 ? average !== null
      : average !== Math.floor((20 * minutes + appearances) / (2 * appearances)) / 10) return null;
  }
  // All eleven fields have now been independently checked. Copy only those
  // fields, never an arbitrary object from the anonymous API.
  return {
    observed_matches: observed, verified_matches: verified, closed_award_matches: closed,
    statistics_incomplete: verified === 0 || verified !== observed,
    appearances: appearances as number | null, minutes_played: minutes as number | null,
    goals: goals as number | null, assists: assists as number | null,
    average_minutes: average as number | null, hat_tricks: hats as number | null,
    player_of_the_game: awards as number | null
  };
}

export function readAcademySportingProfile(value: unknown, expectedPlayer: string): AcademySportingProfile | null {
  if (!cleanText(expectedPlayer, 128) || !exact(value, profileKeys)
    || value.organization_id !== 'lefteria_fc_academy' || value.player_id !== expectedPlayer
    || value.coverage !== 'verified_native_official_only') return null;
  const all = totals(value.all_verified);
  if (!all) return null;
  let season: AcademySportingProfile['current_season'] = null;
  if (value.current_season !== null) {
    const row = value.current_season;
    if (!exact(row, ['id', 'name', 'statistics']) || !cleanText(row.id, 128) || !cleanText(row.name, 100)) return null;
    const scoped = totals(row.statistics);
    if (!scoped) return null;
    const subsetKeys = ['observed_matches', 'verified_matches', 'closed_award_matches', 'appearances',
      'minutes_played', 'goals', 'assists', 'hat_tricks', 'player_of_the_game'] as const;
    if (subsetKeys.some(key => scoped[key] !== null && (all[key] === null || scoped[key]! > all[key]!))) return null;
    season = { id: row.id, name: row.name, statistics: scoped };
  }
  return { organization_id: 'lefteria_fc_academy', player_id: expectedPlayer,
    coverage: 'verified_native_official_only', all_verified: all, current_season: season };
}
