import test from 'node:test';
import assert from 'node:assert/strict';
import { clubFixtureDirectory, teamFixtureProjection, fixturePageSize } from '../src/lib/public/fixture-directory.ts';
import { fixtureHistoryHref, readFixtureQuery } from '../src/lib/public/fixture-history.ts';

const owner='lefteria_fc';
const fixture=(index, overrides={})=>({
  id:'fixture-'+String(index).padStart(3,'0'), organization_id:owner, team_type:'First Team',
  team_id:'first', home_team:'ΛΕΥΤΕΡΙΑ', away_team:'Opponent '+index, home_score:1, away_score:0,
  match_date:'2026-03-16', match_time:null, kickoff_at:null, public_slug:'match-'+index,
  competition:'Πρωτάθλημα', season:'Χειμερινή περίοδος', status:'Completed', ...overrides
});
const site={organization_id:owner,generated_at:'2026-01-11T08:00:00Z',time_zone:'Asia/Nicosia',
  fixture_clock:[],fixtures:[fixture('stale')]};
const feed=fixtures=>({organization_id:owner,fixtures,seasons:[],
  modules:[{organization_id:owner,id:'fixture',status:'ready',quarantined_count:0}]});
const project=(source,query='',view='results',team='first')=>teamFixtureProjection(
  clubFixtureDirectory(site,source,team,2),view,new URLSearchParams(query));

test('calendar, filters, stable ordering and totals apply to all scoped rows before paging',()=>{
  const results=Array.from({length:83},(_,i)=>fixture(i));
  const special=fixture('cup',{match_date:'2025-03-01',venue:'Βόρειο Γήπεδο',competition:'Κύπελλο',
    season:'Other',recorded_season_id:'reviewed'});
  const source=feed([...results.toReversed(),special,fixture('women',{team_id:'women'}),
    fixture('foreign',{organization_id:'lefteria_fc_academy'}),fixture('academy',{academy_group_id:'other'}),
    fixture('no-scope',{team_id:null}),fixture('upcoming',{status:'Scheduled'})]);
  source.seasons=[{id:'reviewed',organization_id:owner,name:'Ειδική περίοδος'},
    {id:'reviewed',organization_id:'lefteria_fc_academy',name:'Wrong scope'}];
  const first=project(source),second=project(source,'page=2');
  assert.equal(first.fixtureHistoryComplete,true);
  assert.equal(first.fixturePage.total,84);
  assert.equal(first.fixturePage.pageCount,Math.ceil(84/fixturePageSize));
  assert.equal(first.site.fixtures.length,fixturePageSize);
  assert.equal(first.site.fixture_clock.length,fixturePageSize);
  assert.doesNotMatch(JSON.stringify(first),/Βόρειο Γήπεδο|fixture-cup|stale|Wrong scope|fixture-foreign/);
  assert.equal(first.site.fixtures[0].id,results[0].id);
  assert.equal(second.site.fixtures[0].id,results[fixturePageSize].id);
  assert.equal(project(source,'page=999').site.fixtures.at(-1).id,special.id);
  assert.equal(project(source,'page=-1').fixturePage.page,1);
  assert.equal(project(source,'page=1&page=2').fixturePage.page,1);
  assert.equal(project(source,'','results','women').fixturePage.total,1);
  const selected=project(source,'q=βορειο&cup=1&competition=Κύπελλο&season=Ειδική+περίοδος&page=9');
  assert.equal(selected.fixturePage.page,1);
  assert.equal(selected.fixturePage.visible,1);
  assert.equal(selected.site.fixtures[0].public_slug,special.public_slug);
  assert.equal(project(source,'season=Other').fixturePage.visible,0);
  assert.deepEqual(selected.fixturePage.competitions,first.fixturePage.competitions);
  const calendar=project(source,'view=calendar&day=2026-03-16&page=3');
  assert.equal(calendar.fixturePage.dayCounts['2026-03-16'],83);
  assert.equal(calendar.fixturePage.visible,83);
  assert.equal(calendar.fixturePage.previousMonth,'2025-03');
  assert.equal(calendar.fixturePage.nextMonth,null);
  assert.equal(calendar.fixturePage.offset,2*fixturePageSize);
  const previous=project(source,'view=calendar&month=2025-03');
  assert.deepEqual(previous.fixturePage.dayCounts,{'2025-03-01':1});
  assert.equal(previous.fixturePage.nextMonth,'2026-03');
  assert.equal(project(source,'view=calendar&cup=1').fixturePage.matched,1);
});

test('schedule previews and overview stay compact and use authoritative kickoffs outside the visible page',()=>{
  const played=Array.from({length:33},(_,i)=>fixture(i,{home_score:i>=25?null:1}));
  const scheduled=Array.from({length:37},(_,i)=>fixture(i+50,{
    status:'Scheduled',match_date:i<24?'2025-12-01':'2026-01-12', match_time:'15:00',
    kickoff_at:i<24?'2025-12-01T13:00:00Z':'2026-01-12T13:00:00Z'
  }));
  const cup=fixture('cup',{status:'Scheduled',match_date:'2026-01-15',competition:'Cup'});
  const source=feed([...played,...scheduled,cup]);
  const schedule=project(source,'','schedule');
  assert.equal(schedule.fixturePage.total,38);
  assert.equal(schedule.site.fixtures.length,fixturePageSize);
  assert.ok(schedule.site.fixtures.every(row=>row.match_date==='2025-12-01'));
  assert.equal(schedule.fixturePage.upcoming[0].id,scheduled[24].id);
  assert.equal(schedule.fixturePage.upcoming.length,5);
  assert.equal(schedule.site.fixture_clock.length,fixturePageSize+5);
  assert.equal(project(source,'cup=1','schedule').fixturePage.upcoming[0].id,cup.id);
  const overview=project(source,'cup=1&page=2','overview');
  assert.equal(overview.fixturePage,undefined);
  assert.equal(overview.site.fixtures.length,10);
  assert.ok(overview.site.fixtures.some(row=>row.id===played[24].id));
  assert.ok(overview.site.fixtures.some(row=>row.id===scheduled[24].id));
});

test('partial projections report incompleteness, preserve the scoped fallback and respect deletions',()=>{
  const partial=project({...feed([fixture(0,{season:null})]),modules:[]});
  assert.equal(partial.fixtureHistoryComplete,false);
  assert.equal(partial.fixturePage.total,2);
  assert.ok(partial.fixturePage.seasons.includes('2025/26'));
  assert.equal(project(feed([])).fixturePage.total,0);
  assert.equal(project(feed([fixture(12),fixture(12)])).fixtureHistoryComplete,false);
  assert.equal(project(null).fixtureHistoryComplete,false);
});

test('team links preserve safe filter values and encode special characters without carrying unrelated URL state',()=>{
  const base='/team?tab=results&team=first-team';
  const parsed=readFixtureQuery(new URLSearchParams('cup=1&q=Κύπελλο+%26+FC&season=2025%2F26&view=calendar&day=2025-12-21&month=2025-12&page=3&redirect=other'));
  const link=fixtureHistoryHref(base,parsed.filters,parsed.page);
  const next=new URL(link,'https://fixture.invalid');
  assert.equal(next.searchParams.get('team'),'first-team');
  assert.equal(next.searchParams.get('redirect'),null);
  assert.equal(next.searchParams.get('q'),'Κύπελλο & FC');
  assert.deepEqual(readFixtureQuery(next.searchParams),parsed);
  assert.equal(fixtureHistoryHref(base,readFixtureQuery(new URLSearchParams()).filters),base);
});
