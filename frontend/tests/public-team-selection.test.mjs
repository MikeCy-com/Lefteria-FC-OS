import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import { defaultPublicClubTeam, matchesPublicClubTeam, publishedClubTeams } from '../src/lib/public/team-scope.ts';

const root=new URL('../../',import.meta.url);
const read=p=>readFileSync(new URL(p,root),'utf8');
const page=read('frontend/src/routes/team/+page.svelte');
const loader=read('frontend/src/lib/server/public-sections.ts');

test('public team pages keep published team context across tabs and scoped records',()=>{
  assert.ok(compile(page,{filename:'routes/team/+page.svelte',generate:'server'}).js.code.length>100);
  assert.match(loader,/url\.searchParams\.get\('team_id'\)/);
  assert.match(loader,/teams\.some\(team => team\.id === requestedTeam\)/);
  assert.match(loader,/selectedTeamId: requestedTeam/);
  assert.match(page,/data-testid="public-team-selector"/);
  assert.match(page,/data-testid="public-team-select"/);
  assert.match(page,/aria-current=\{team\.id === data\.selectedTeamId/);
  assert.match(page,/matchesTeam\(item\.team_id\)/);
  assert.match(page,/matchesTeam\(row\.team_id\)/);
  assert.match(page,/row\.team_ids\.includes\(data\.selectedTeamId\)/);
  assert.match(page,/filter\(team => team\.id === data\.selectedTeamId\)/);
  assert.match(page,/withTeam\(tabPath\(id\)\)/);
  assert.match(page,/withTeam\(tabPath\(data\.tab\), team\.id\)/);
  assert.match(page,/withTeam\('\/team\?tab=roster'\)/);
});

test('homepage and team schedule share published team selection and legacy fixture ownership',()=>{
  const teams=publishedClubTeams([
    {id:'academy',organization_id:'lefteria_fc_academy',level:'First Team'},
    {id:'women',organization_id:'lefteria_fc',level:'Women'},
    {id:'first',organization_id:'lefteria_fc',level:'Πρώτη ομάδα'}
  ]);
  assert.equal(defaultPublicClubTeam(teams).id,'first');
  assert.equal(defaultPublicClubTeam(teams.slice(0,1)).id,'women');
  assert.equal(matchesPublicClubTeam('women','first',teams.length),false);
  assert.equal(matchesPublicClubTeam('first','first',teams.length),true);
  assert.equal(matchesPublicClubTeam(null,'first',teams.length),false);
  assert.equal(matchesPublicClubTeam(null,'first',1),true);
  assert.equal(matchesPublicClubTeam(null,null,0),true);
  const hero=read('frontend/src/lib/public/HomeHero.svelte');
  assert.match(hero,/matchesPublicClubTeam\(row\.team_id,defaultTeamId,clubTeams\.length\)/);
  assert.match(loader,/defaultPublicClubTeam\(teams\)/);
  assert.match(page,/matchesPublicClubTeam\(teamId,data\.selectedTeamId,teamsCount\)/);
});
