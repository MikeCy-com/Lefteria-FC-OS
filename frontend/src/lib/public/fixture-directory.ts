import type {PublicFixture,PublicSectionFixture} from './types';
import {withFixtureRoutes} from './public-urls.ts';

// The sections schema allows absent inherited properties. Resolve only complete
// public match identities and keep recorded zero scores distinct from unknowns.
export function publishedSectionFixtures(rows: readonly PublicSectionFixture[], owner: string) {
  return rows.flatMap(row=>{
    const {id,organization_id,home_team,away_team,match_date,status}=row;
    if(!id || organization_id!==owner || !home_team || !away_team || !match_date || !status) return [];
    return [{...row,id,organization_id,home_team,away_team,match_date,status,
      home_team_logo:row.home_team_logo??null,away_team_logo:row.away_team_logo??null,
      home_score:row.home_score??null,away_score:row.away_score??null,match_time:row.match_time??null,
      competition:row.competition??null,venue:row.venue??null,team_id:row.team_id??null,academy_group_id:row.academy_group_id??null}];
  });
}

export function publishedFixtureDirectory(site: readonly PublicFixture[], sections: readonly PublicSectionFixture[], owner:string) {
  const rows=new Map(site.filter(row=>row.organization_id===owner).map(row=>[row.id,row]));
  for(const row of publishedSectionFixtures(sections,owner)) rows.set(row.id,row);
  return withFixtureRoutes([...rows.values()]);
}
