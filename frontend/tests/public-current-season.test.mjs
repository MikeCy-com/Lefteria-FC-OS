import test from 'node:test';
import assert from 'node:assert/strict';
import { publishedCurrentSeason } from '../src/lib/public/current-season.ts';

const season = (overrides) => ({
  id: 'current', organization_id: 'lefteria_fc', name: '2026/27',
  is_current: true, is_archived: false, ...overrides
});

test('one published current season is shown for its organization', () => {
  const current = season({});
  assert.equal(publishedCurrentSeason([
    current,
    season({ id: 'old', name: '2024/25', is_current: false, is_archived: true }),
    season({ id: 'academy', organization_id: 'lefteria_fc_academy', name: 'Academy sentinel' })
  ], 'lefteria_fc'), current);
});

test('ambiguous, archived, blank, or foreign seasons are not shown as current', () => {
  assert.equal(publishedCurrentSeason([
    season({ id: 'a', name: 'One' }),
    season({ id: 'b', name: 'Two' })
  ], 'lefteria_fc'), null);
  assert.equal(publishedCurrentSeason([
    season({ is_current: true, is_archived: true, name: 'Archived' })
  ], 'lefteria_fc'), null);
  assert.equal(publishedCurrentSeason([
    season({ name: '   ' })
  ], 'lefteria_fc'), null);
  assert.equal(publishedCurrentSeason([
    season({ organization_id: 'lefteria_fc_academy', name: 'Academy' })
  ], 'lefteria_fc'), null);
  assert.equal(publishedCurrentSeason(null, 'lefteria_fc'), null);
});
