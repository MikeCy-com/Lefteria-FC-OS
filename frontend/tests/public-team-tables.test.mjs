import test from 'node:test';
import assert from 'node:assert/strict';
import { standingsTables, previewTable, recordedNumber, statTotal, orderedPlayers, clubRow } from '../src/lib/public/team-tables.ts';
import { calendarMonths, monthGrid, matchesFixture, searchKey } from '../src/lib/public/fixture-month.ts';

const row = (id, season, competition = 'League', organization_id = 'lefteria_fc') =>
  ({id, season, competition, organization_id});
const rows = [
  row('a','2024/25'),row('b','2026/27'),row('c','2026/27','Cup'),
  row('d','2026/27',' League '),row('e','2026/27','League','lefteria_fc_academy'),
  row('f',null,'Cup'),row('g',null,'')
];

test('competition, owner and season are distinct, preserving the order of published rows', () => {
  const groups = standingsTables(rows);
  assert.deepEqual(groups.map(g => g.rows.map(r => r.id)), [['a'],['b','d'],['c'],['e'],['f'],['g']]);
  assert.equal(new Set(groups.map(g => g.key)).size,groups.length);
  assert.equal(clubRow('Λευτερία FC'),true);
  assert.equal(clubRow('Λευτερία FC Academy'),false);
});

test('match panels avoid substituting an unrelated published season or competition', () => {
  assert.deepEqual(previewTable(rows,null,'2026/27').rows.map(row=>row.id),['b','d']);
  assert.equal(previewTable(rows,'League','2026/27').rows[0].id,'b');
  assert.equal(previewTable(rows,'League','2027/28'),undefined);
  assert.equal(previewTable(rows,'Friendly'),undefined);
  assert.equal(previewTable(rows,'Cup','2027/28').rows[0].id,'f');
  assert.equal(previewTable([]),undefined);
});

const players = [null, '5', 12, 0, '0', undefined, '5'].map((goals,id) => ({id,statistics:{goals}}));

test('records preserve zero including numeric API strings and exclude invalid counts', () => {
  for (const value of [false,'',' ',[],null,undefined,-1,1.5,Infinity,'2e2','7 goals',Number.MAX_SAFE_INTEGER+1])
    assert.equal(recordedNumber(value),null);
  assert.equal(statTotal(players,'goals'),22);
  assert.equal(statTotal(players.slice(3,5),'goals'),0);
  assert.equal(statTotal(players,'assists'),null);
});

test('numeric ranking keeps ties stable, missing figures last and source roster intact', () => {
  const order = ascending => orderedPlayers(players,'goals',ascending).map(p=>p.id);
  assert.deepEqual(order(false),[2,1,6,3,4,0,5]);
  assert.deepEqual(order(true), [3,4,1,6,2,0,5]);
  assert.deepEqual(players.map(p=>p.id),[0,1,2,3,4,5,6]);
});

test('calendar uses Monday starts and validates actual date-only match days including leap years', () => {
  const dates = ['2024-02-29','2024-02-29','2026-03-01','2026-02-29','2026-03-00','2026-01-01T22:00:00Z',''];
  const months = calendarMonths(dates.map(match_date => ({match_date})));
  assert.deepEqual([...months.keys()],['2024-02','2026-03']);
  assert.equal(months.get('2024-02').get('2024-02-29'),2);
  assert.equal(monthGrid('2024-02').days.at(-1),'2024-02-29');
  assert.equal(monthGrid('2026-03').offset,6);
  assert.equal(monthGrid('2026-06').offset,0);
  assert.equal(monthGrid('2026-12').days.length,31);
});

test('fixture search folds Greek accents and both sigmas for names, grounds and competitions', () => {
  const fixture = {home_team:'Ένωση Νέων',away_team:'Λευτερία FC',venue:'Λεμεσός',competition:'Κύπελλο'};
  for (const input of ['  ΕΝΩΣΗ ', 'λευτερια', 'ΛΕΜΕΣΟΣ', 'λεμεσοσ', 'κυπελλο', ''])
    assert.ok(matchesFixture(fixture,searchKey(input)));
  assert.equal(matchesFixture({...fixture,venue:null},'λεμεσοσ'),false);
});
