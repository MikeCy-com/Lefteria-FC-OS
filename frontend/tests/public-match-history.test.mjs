import assert from 'node:assert/strict';
import test from 'node:test';
import { matchHistory } from '../src/lib/public/match-history.ts';

const current = {
  id: 'current', organization_id: 'lefteria_fc', team_id: 'first', academy_group_id: null,
  home_team: 'ΛΕΥΤΕΡΙΑ FC', away_team: 'ΑΕΚ', status: 'Scheduled',
  match_date: '2026-12-12', match_time: '15:00:00', home_score: null, away_score: null
};
const result = (id, fields = {}) => ({ ...current, id, status: 'Completed', match_date: '2025-11-02',
  home_score: 1, away_score: 0, ...fields });

test('head-to-head counts each side’s wins irrespective of venue and shows the latest first', () => {
  const first = result('previous');
  const second = result('reverse', { home_team: 'αεκ', away_team: ' Λευτερια  FC ',
    match_date: '2026-01-03', home_score: 2, away_score: 0 });
  const draw = result('draw', { home_score: 0, away_score: 0, match_date: '2026-05-01' });
  assert.deepEqual(matchHistory(current, [first, second, draw]), {
    results: [draw, second, first], homeWins: 1, draws: 1, awayWins: 1
  });
});

test('history excludes other squads, organizations, opponents, unscored and later fixtures', () => {
  const earlier = result('earlier', { match_date: current.match_date, match_time: '09:30' });
  const ignored = [result('otherTeam', { team_id: 'women' }), result('group', { academy_group_id: 'junior' }),
    result('organization', { organization_id: 'lefteria_fc_academy' }), result('other', { away_team: 'ΑΕΚ Β' }),
    result('future', { match_date: '2027-01-01' }), result('missing', { away_score: null }),
    result('live', { status: 'Live' }), result('unspecified', { match_date: current.match_date, match_time: null }),
    result('later', { match_date: current.match_date, match_time: '18:00' }), current];
  assert.deepEqual(matchHistory(current, [...ignored, earlier]).results, [earlier]);
  assert.deepEqual(matchHistory({ ...current, home_team: '' }, [earlier]).results, []);
});

test('numeric-string scores count correctly and invalid scores never become draws', () => {
  const valid = result('numeric', { home_score:'2', away_score:'1' });
  const invalid = [result('invalid', { home_score:'TBC',away_score:'1' }),result('empty', { home_score:'',away_score:'0' })];
  assert.deepEqual(matchHistory(current,[...invalid,valid]), {results:[valid],homeWins:1,awayWins:0,draws:0});
});
