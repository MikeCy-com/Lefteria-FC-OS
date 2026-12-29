import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
const matches=read('lib/public/PublicTeamMatchOverview.svelte');
const team=read('routes/team/+page.svelte');
const server=read('lib/server/public-sections.ts');
const fixtures=read('lib/public/Fixtures.svelte');

test('first team match overview presents reference next game, upcoming and standings panels',()=>{
  for(const [name,source] of [['PublicTeamMatchOverview',matches],['team/+page',team]])
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  for(const id of ['team-matches-overview','team-featured-next-match','team-upcoming-match-list','team-first-team-standings'])
    assert.ok(matches.includes('data-testid="'+id+'"'));
  assert.ok(matches.includes('grid-template-columns:minmax(0,1.2fr) minmax(0,1fr) minmax(0,.9fr)'));
  assert.match(matches,/upcomingPublicFixtures\(fixtureRows,snapshot===null\?null:clock\?\?snapshot\)/);
  assert.match(matches,/site\?\.fixture_clock\?\.map\(instant=>\[instant\.id,instant\.kickoff_at\]\)/);
  assert.match(matches,/kickoff_at:kickoffs\.get\(fixture\.id\)/);
  assert.ok(matches.includes('nearest=$derived(upcoming.slice(0,4))'));
  assert.ok(matches.includes('href={fixturePublicLink(next)}'));
  assert.ok(matches.includes('@media(max-width:780px)'));
});
test('selected team scope stays on all match pages and individual fixtures',()=>{
  assert.ok(team.includes('item.organization_id === \'lefteria_fc\' && matchesTeam(item.team_id)'));
  assert.ok(team.includes('<PublicTeamMatchOverview {fixtures} standings={firstTeamStandings}'));
  assert.ok(team.includes('site={data.site} team={selectedTeam}'));
  assert.ok(team.includes('firstTeamStandings = $derived(isSelectedFirstTeam'));
  assert.ok(team.includes('isPublishedFirstTeam(selectedTeam)'));
  assert.ok(team.includes("row.organization_id==='lefteria_fc'"));
  assert.ok(matches.includes("withPublishedTeam('/team?tab=schedule',team)"));
  assert.ok(matches.includes("withPublishedTeam('/team/standings',team)"));
  assert.ok(server.includes("if (hasSelection && !requestedTeam)"));
  assert.ok(fixtures.includes('fixturePublicLink(fixture)'), 'Schedule rows use the registered public match URL');
  assert.ok(team.includes('<PublicMatchScheduleTable {fixtures}'),'full schedule uses the scoped schedule table');
  assert.ok(!matches.includes('lefteria_fc_academy'));
});
