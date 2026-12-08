import test from 'node:test';
import assert from 'node:assert/strict';
import { academySeasonRecord } from '../src/lib/public/academy-season-record.ts';

const academy = 'lefteria_fc_academy';
const club = 'lefteria_fc';
const groupId = 'group-12';
const season = { id: 's26', organization_id: academy, name: '2026/27', is_current: true, is_archived: false };
const modules = ['fixture', 'season'].map(id => ({ id, organization_id: academy, status: 'ready' }));
const fixture = (id, fields = {}) => ({
  id, organization_id: academy, academy_group_id: groupId, team_type: 'Academy', status: 'Completed',
  recorded_season: season.name, recorded_match_category: 'friendly', club_is_home: true,
  home_team: 'Ομάδα Α', away_team: 'Ομάδα Β', home_score: 2, away_score: 1, match_date: '2026-09-01',
  match_time: '10:00', ...fields
});
const source = (fixtures, extra = {}) => ({
  organization_id: academy, fixtures, seasons: [season], modules, ...extra
});
const record = (fixtures, extra) => academySeasonRecord(source(fixtures, extra), groupId);

test('only the current unambiguous Academy season can label a group record', () => {
  assert.equal(academySeasonRecord(null, groupId), null);
  assert.equal(record([], { organization_id: club }), null);
  assert.equal(record([], { seasons: [] }), null);
  assert.equal(record([], { seasons: [{ ...season, organization_id: club }] }), null);
  assert.equal(record([], { seasons: [{ ...season, is_archived: true }] }), null);
  assert.equal(record([], { seasons: [season, { ...season, id: 's27', name: '2027/28' }] }), null);
  assert.equal(record([], { seasons: [season, { ...season, id: 'duplicate', is_current: false, name: '2026-27' }] }), null);
  const result = record([], { seasons: [season, { ...season, id: 'club', organization_id: club }] });
  assert.equal(result.season, '2026/27');
  assert.equal(result.records.total.played, 0);
  assert.equal(result.partial, false);
  const crossover = record([fixture('century', { recorded_season: '1999-2000' })], {
    seasons: [{ ...season, name: '1999/00' }]
  });
  assert.equal(crossover.records.total.played, 1);
});

test('known season and side set the record even when name, date and group banner would disagree', () => {
  const result = record([
    fixture('win', { match_date: '2021-02-10', home_team: 'Αντίπαλος', away_team: 'ΛΕΥΤΕΡΙΑ FC' }),
    fixture('loss', { recorded_season: '2026-2027', recorded_match_category: 'competitive',
      club_is_home: false, home_score: 5, away_score: 3 }),
    fixture('draw', { recorded_match_category: 'other', home_score: 0, away_score: 0 }),
    fixture('uncategorized', { recorded_match_category: null, home_score: null }),
    fixture('missing-side', { home_team: 'ΛΕΥΤΕΡΙΑ FC', club_is_home: null }),
    fixture('untagged', { season: season.name, recorded_season: null }),
    fixture('old', { recorded_season: '2025/26', match_date: '2026-09-01' }),
    fixture('different-full-end-year', { recorded_season: '2026/1927' }),
    fixture('other-group', { academy_group_id: 'group-14' }),
    fixture('other-owner', { organization_id: club }),
    fixture('other-type', { team_type: 'First Team' }),
    fixture('scheduled', { status: 'Scheduled' })
  ]);
  const { recent, ...counts } = result.records.total;
  assert.deepEqual(counts, { played: 5, wins: 1, draws: 1, losses: 1, goalsFor: 5, goalsAgainst: 6, unrecorded: 2 });
  assert.equal(recent.length, 3);
  assert.equal(result.records.friendly.played, 2);
  assert.equal(result.records.competitive.losses, 1);
  assert.equal(result.records.other.draws, 1);
  assert.equal(result.uncategorized, 1);
  assert.equal(result.unassigned, 1);
});

test('recent form uses five latest recorded scores for each category and links only published slugs', () => {
  const fixtures = Array.from({ length: 8 }, (_, index) => fixture('match-' + index, {
    match_date: '2026-09-0' + (index + 1), public_slug: 'agwnas-' + index,
    recorded_match_category: index < 3 ? 'competitive' : 'friendly'
  }));
  delete fixtures[7].public_slug;
  fixtures.push(fixture('newer-unrecorded', { match_date: '2026-09-21', club_is_home: null }));
  const result = record(fixtures.reverse());
  assert.deepEqual(result.records.total.recent.map(row => row.date),
    ['2026-09-08', '2026-09-07', '2026-09-06', '2026-09-05', '2026-09-04']);
  assert.deepEqual(result.records.competitive.recent.map(row => row.date),
    ['2026-09-03', '2026-09-02', '2026-09-01']);
  assert.equal(result.records.total.recent[0].href, undefined);
  assert.equal(result.records.total.recent[1].href, '/match/agwnas-6');
  assert.ok(result.records.total.recent.every(row => row.outcome === 'W'));
});

test('partial or unverified collections never advertise a complete season', () => {
  assert.equal(record([], { modules: [] }).partial, true);
  for (const kind of ['fixture', 'season']) {
    for (const status of ['partial', 'unavailable']) {
      const result = record([fixture('ok')], {
        modules: modules.map(module => module.id === kind ? { ...module, status } : module)
      });
      assert.ok(result === null || result.partial);
    }
  }
  assert.equal(record([fixture('bad-side', { club_is_home: 'false' }),
    fixture('broken-score', { home_score: -1 }), fixture('fraction', { away_score: 1.5 })]).records.total.unrecorded, 3);
});

test('native season identity survives a rename and cannot be borrowed by a different season with the same name', () => {
  const seasons = [season, { ...season, id: 'prior', name: season.name, is_current: false }];
  const renamed = fixture('renamed', { recorded_season_id: season.id, recorded_season: 'Παλαιό όνομα' });
  const duplicateName = fixture('earlier-season', { recorded_season_id: 'prior', recorded_season: season.name });
  const unstampedImport = fixture('source-name-only', { recorded_season: season.name });
  const result = record([renamed, duplicateName, unstampedImport], { seasons });
  assert.equal(result.records.total.played, 1, 'Only the fixture with the exact current native ID is attributable');
  assert.equal(result.unassigned, 1, 'The imported label shared by two seasons stays unresolved');
  const separate = record([renamed, duplicateName, fixture('another-exact-id', { recorded_season_id: 'expired', recorded_season: season.name })]);
  assert.equal(separate.records.total.played, 1, 'An exact but different ID must never fall back to the current season label');
  assert.equal(record([unstampedImport]).records.total.played, 1, 'Unique explicit legacy labels remain supported');
});
