import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {latestCompletedFirstTeamFixtures,displayedFinalScore} from '../src/lib/public/home-match-showcase.ts';
test('home results use only completed published first team fixtures and preserve unknown scores',()=>{
 const rows=[{id:'early',organization_id:'lefteria_fc',status:'Completed',match_date:'2026-10-10',match_time:null},
 {id:'late',organization_id:'lefteria_fc',status:'Completed',match_date:'2026-11-10',match_time:null},
 {id:'scheduled',organization_id:'lefteria_fc',status:'Scheduled',match_date:'2026-11-20'},
 {id:'academy',organization_id:'lefteria_fc_academy',status:'Completed',match_date:'2026-11-25'}];
 assert.deepEqual(latestCompletedFirstTeamFixtures(rows).map(f=>f.id),['late','early']);
 assert.equal(displayedFinalScore({home_score:null,away_score:0}),null);
 assert.equal(displayedFinalScore({home_score:0,away_score:'2'}),'0 : 2');
});
test('original-style match showcase uses the existing public snapshot, links and global design palette',()=>{
 const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
 const component=read('src/lib/public/HomeMatchShowcase.svelte');
 assert.doesNotThrow(()=>compile(component,{filename:'HomeMatchShowcase.svelte',generate:'server'}));
 for(const marker of ['upcomingPublicFixtures(timed','matchesPublicClubTeam(match.team_id, teamId, teams.length)','latestCompletedFirstTeamFixtures(firstTeam)','fixturePublicLink(match)','displayedFinalScore(match)','--lf-color-accent','--lf-layout-card-gap'])assert.ok(component.includes(marker),marker);
 assert.doesNotMatch(component,/fetch\(|localStorage|Math\.random/);
 const page=read('src/routes/+page.svelte');
 assert.match(page,/<HomeHero/);
 assert.match(page,/section==='match-center'[\s\S]*?<HomeMatchShowcase site=\{data\.site\} available=\{data\.available\} standings=\{standingsBesideMatches \? standings : undefined\}/);
 assert.ok(page.includes("homeSections[centreIndex + 1] === 'standings'"));
 assert.match(page,/homeSections = \$derived\(activeHomeSections\(websitePages\?\.lefteria_fc \?\? \[\], data\.homeCmsAvailable\)\)/);
 const editorial=read('src/lib/public/homepage-editorial.ts');
 assert.match(editorial,/row\.organization_id === 'lefteria_fc' && row\.slug === 'canonical-home-sections'/);
 assert.match(editorial,/resolveNativeSectionLayout\('canonical-home-sections', home\?\.page\.native_sections\)/);
 assert.doesNotMatch(page,/<Fixtures/);
 const frame=read('src/lib/admin/AdminFrame.svelte');
 assert.ok(frame.indexOf('data-testid="admin-crm-navigation"')<frame.indexOf('data-testid="admin-pos-link"'));
 assert.ok(frame.indexOf('data-testid="admin-academy-navigation"')<frame.indexOf('data-testid="admin-pos-link"'));
 assert.ok(frame.indexOf('data-testid="admin-crm-navigation"')<frame.indexOf('data-testid="admin-first-team-navigation"'));
});
