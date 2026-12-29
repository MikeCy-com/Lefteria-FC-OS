import { clubDay, validMatchDate, type FixtureClockFields } from './fixture-clock.ts';
import type {PublicFixture} from './types';
const ordinal=(a:string,b:string)=>a<b?-1:a>b?1:0;
export function latestCompletedFirstTeamFixtures(rows:readonly PublicFixture[]):PublicFixture[]{
  return rows.filter(row=>row.organization_id==='lefteria_fc'&&row.status==='Completed'&&/^\d{4}-\d{2}-\d{2}$/.test(row.match_date))
    .sort((a,b)=>ordinal(b.match_date,a.match_date)||ordinal(b.match_time??'',a.match_time??'')||ordinal(a.id,b.id));
}
export function displayedFinalScore(fixture:Pick<PublicFixture,'home_score'|'away_score'>):string|null{
  const valid=(value:unknown)=>typeof value==='number'?Number.isSafeInteger(value)&&value>=0:
    typeof value==='string'&&/^\d{1,3}$/.test(value);
  return valid(fixture.home_score)&&valid(fixture.away_score)?Number(fixture.home_score)+' : '+Number(fixture.away_score):null;
}

// A live state must come from football operations. Only keep today's
// confirmed result in the featured slot, with upcoming matches still reachable.
export function featuredMatches<T extends PublicFixture & FixtureClockFields>(
  rows: readonly T[], scheduled: readonly T[], now: number | null
): T[] {
  const today = now === null ? null : clubDay(now);
  const local = rows.filter(row => row.organization_id === 'lefteria_fc' && !row.academy_group_id && validMatchDate(row.match_date));
  const live = local.filter(row => row.status === 'Live' || row.status === 'Half Time');
  const results = local.filter(row => row.status === 'Completed' && row.match_date === today && displayedFinalScore(row) !== null)
    .sort((a,b) => ordinal(b.match_time ?? '', a.match_time ?? '') || ordinal(a.id,b.id));
  const laterToday = scheduled.some(row => row.match_date === today);
  return [...live, ...(!laterToday && !live.length ? results.slice(0, 1) : []), ...scheduled];
}
