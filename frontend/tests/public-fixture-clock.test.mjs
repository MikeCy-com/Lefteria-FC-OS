import test from 'node:test';
import assert from 'node:assert/strict';
import { clubDay, nextPublicFixture, upcomingPublicFixtures, fixtureCountdown, snapshotInstant } from '../src/lib/public/fixture-clock.ts';
const fixture = (id,date,time,kickoff,extra={}) => ({id,status:'Scheduled',match_date:date,match_time:time,kickoff_at:kickoff,...extra});

test('next fixture uses Cyprus midnight while UTC and viewer date may still be yesterday', () => {
  const dated = fixture('day-only','2026-10-31',null,null);
  assert.equal(clubDay(Date.parse('2026-10-31T21:59:59Z')),'2026-10-31');
  assert.equal(nextPublicFixture([dated],Date.parse('2026-10-31T21:59:59Z')),dated);
  assert.equal(clubDay(Date.parse('2026-10-31T22:00:00Z')),'2026-11-01');
  assert.equal(nextPublicFixture([dated],Date.parse('2026-10-31T22:00:00Z')),undefined);
  assert.equal(clubDay(Date.parse('2026-07-01T21:00:00Z')),'2026-07-02');
});

test('known kickoff is strictly future with stable same-day time/id order and no false completed match', () => {
  const late = fixture('late','2026-11-01','18:00','2026-11-01T16:00:00Z');
  const early = fixture('b','2026-11-01','14:30:00','2026-11-01T12:30:00Z');
  const equal = {...early,id:'a'};
  const dayOnly = fixture('unknown','2026-11-01',null,null);
  assert.equal(nextPublicFixture([late,early,dayOnly,equal],Date.parse('2026-11-01T12:29:59Z')).id,'a');
  assert.equal(nextPublicFixture([early],Date.parse('2026-11-01T12:30:00Z')),undefined);
  assert.equal(nextPublicFixture([late,early],Date.parse('2026-11-01T12:30:00Z')),late);
  const cancelled=fixture('cancelled','2026-11-01','14:35','2026-11-01T12:35:00Z',{status:'Cancelled'});
  assert.deepEqual(upcomingPublicFixtures([early,cancelled,dayOnly,late],Date.parse('2026-11-01T12:30:00Z')), [late,dayOnly]);
  assert.deepEqual(upcomingPublicFixtures([late],null),[]);
  for (const status of ['Live','Half Time','Completed','Postponed','Cancelled'])
    assert.equal(nextPublicFixture([{...late,status}],Date.parse('2026-11-01T00:00:00Z')),undefined);
});

test('missing time stays date-only with no countdown; invalid/ambiguous kickoff metadata never guesses an offset', () => {
  const dayOnly = fixture('day','2026-11-01',null,null);
  assert.equal(nextPublicFixture([dayOnly],Date.parse('2026-11-01T21:59:59Z')),dayOnly);
  assert.equal(fixtureCountdown(dayOnly,Date.parse('2026-11-01T12:00:00Z')),null);
  for (const bad of [fixture('fold','2026-10-25','03:30',null),fixture('gap','2026-03-29','03:30',null),fixture('empty','2026-11-01','',null),fixture('unaware','2026-11-01','14:30','2026-11-01T14:30:00'),fixture('invalid','2026-11-01','bad',null),fixture('bad-metadata','2026-11-01',null,'invalid')])
    assert.equal(nextPublicFixture([bad],Date.parse('2026-03-01T00:00:00Z')),undefined);
  assert.equal(snapshotInstant({time_zone:'UTC',generated_at:'2026-11-01T00:00:00Z'}),null);
  assert.equal(snapshotInstant({time_zone:'Asia/Nicosia',generated_at:'invalid'}),null);
});

test('countdown follows authoritative UTC instant across DST and is independent of viewer timezone', () => {
  const match = fixture('match','2026-11-01','14:30','2026-11-01T12:30:00Z');
  const now = Date.parse('2026-10-31T12:00:00Z');
  assert.deepEqual(fixtureCountdown(match,now),[1,0,30,0]);
  assert.equal(fixtureCountdown(match,Date.parse('2026-11-01T12:30:00Z')),null);
  const old = process.env.TZ;
  try { for(const zone of ['Pacific/Honolulu','Asia/Nicosia','Pacific/Kiritimati']) { process.env.TZ=zone;
    assert.equal(nextPublicFixture([match],now),match);
    assert.deepEqual(fixtureCountdown(match,now),[1,0,30,0]);
    assert.equal(clubDay(Date.parse('2026-10-31T22:00:00Z')),'2026-11-01');
  } } finally { if(old===undefined)delete process.env.TZ;else process.env.TZ=old; }
  assert.equal(snapshotInstant({time_zone:'Asia/Nicosia',generated_at:'2026-11-01T00:00:00Z'}),Date.parse('2026-11-01T00:00:00Z'));
});

import { fixtureStatus } from '../src/lib/public/content.ts';
import { featuredMatches } from '../src/lib/public/home-match-showcase.ts';
import { clubFixtureDirectory } from '../src/lib/public/fixture-directory.ts';
const club='lefteria_fc';
const now=Date.parse('2026-12-27T13:00:00Z');
const published=(id,team='first',status='Scheduled')=>({
  ...fixture(id,'2026-12-27','15:00','2026-12-27T13:00:00Z'),status,
  home_team:'ΛΕΥΤΕΡΙΑ',away_team:'Φιλοξενούμενοι',organization_id:club,team_id:team
});

test('one status rule handles elapsed, unresolved, date-only and changed fixtures without inventing match events',()=>{
  const game=published('x');
  assert.equal(fixtureStatus(game,now-1,game.kickoff_at),'Προσεχής αγώνας');
  assert.equal(fixtureStatus(game,now,game.kickoff_at),'Αναμένεται ενημέρωση');
  assert.equal(fixtureStatus(game,null,game.kickoff_at),'Προγραμματισμένος');
  assert.equal(fixtureStatus(game,now,null),'Προγραμματισμένος');
  assert.equal(fixtureStatus({...game,match_time:null},now,null),'Προσεχής αγώνας');
  assert.equal(fixtureStatus({...game,match_date:'2026-12-26'},now,null),'Αναμένεται ενημέρωση');
  assert.equal(fixtureStatus({...game,match_date:'2026-02-31'},now,null),'Προγραμματισμένος');
  for(const [status,label] of [['Postponed','Αναβλήθηκε'],['Cancelled','Ακυρώθηκε'],['Completed','Τελικό'],['Live','Ζωντανά']])
    assert.equal(fixtureStatus({...game,status},now,game.kickoff_at),label);
});

test('home features verified live and scoreless finals without promoting overdue games or incomplete scores',()=>{
  const game=published('x');
  const next={...published('y'),match_date:'2026-12-28',kickoff_at:'2026-12-28T13:00:00Z'};
  const final={...game,status:'Completed',home_score:0,away_score:0};
  const live={...game,status:'Half Time'};
  assert.deepEqual(featuredMatches([game,next],[next],now),[next]);
  assert.deepEqual(featuredMatches([live,next],[next],now),[live,next]);
  assert.deepEqual(featuredMatches([final,next],[next],now),[final,next]);
  for (const bad of [{...final,home_score:null},{...final,organization_id:'lefteria_fc_academy'},{...final,match_date:'2026-12-26'}])
    assert.deepEqual(featuredMatches([bad,next],[next],now),[next]);
});

test('published archive supersedes the compact window, stays team scoped and never resurrects deleted matches',()=>{
  const site={ fixtures:[published('stale'),published('moved')],fixture_clock:[] };
  const rows=Array.from({length:83},(_,i)=>published('game-'+i,'first','Completed'));
  const directory={ organization_id:club,modules:[{organization_id:club,id:'fixture',status:'ready',quarantined_count:0}],
    fixtures:[...rows, published('moved','second'),{...published('foreign'),organization_id:'lefteria_fc_academy'},
      {...published('group'),team_type:'Academy'},published('ambiguous',null)] };
  const result=clubFixtureDirectory(site,directory,'first',2);
  assert.equal(result.fixtureHistoryComplete,true);
  assert.deepEqual(result.site.fixtures.map(row=>row.id),rows.map(row=>row.id));
  assert.equal(result.site.fixture_clock.length,83);
  assert.deepEqual(clubFixtureDirectory(site,{...directory,fixtures:[]},'first',2).site.fixtures,[]);
  assert.deepEqual(clubFixtureDirectory(site,directory,'second',2).site.fixtures.map(row=>row.id),['moved']);
  const partial=clubFixtureDirectory(site,{...directory,modules:[],fixtures:[...directory.fixtures,rows[0]]},'first',2);
  assert.equal(partial.fixtureHistoryComplete,false);
  assert.ok(partial.site.fixtures.some(row=>row.id==='stale'));
  assert.ok(!partial.site.fixtures.some(row=>['game-0','moved'].includes(row.id)));
});
