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
