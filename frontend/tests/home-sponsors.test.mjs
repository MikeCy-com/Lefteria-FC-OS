import test from 'node:test';
import assert from 'node:assert/strict';
import { publishedHomeSponsors } from '../src/lib/public/home-sponsors.ts';

test('homepage sponsor projection keeps one organization and drops private section fields', () => {
  const cards = publishedHomeSponsors({
    organization_id: 'lefteria_fc',
    sponsors: [
      { id: 'late', organization_id: 'lefteria_fc', name: '  Later sponsor  ', logo_url: 'https://cdn.example/logo.png', display_order: '4' },
      { id: 'academy-row', organization_id: 'lefteria_fc_academy', name: 'Academy only', logo_url: '/academy.png', display_order: 0 },
      { id: 'unsafe', organization_id: 'lefteria_fc', name: 'Unsafe logo', logo_url: 'javascript:alert(1)', display_order: 1 },
      { id: 'blank', organization_id: 'lefteria_fc', name: '   ', logo_url: null, display_order: 1 }
    ],
    players: [{ id: 'youth', name: 'Private youth' }]
  }, 'lefteria_fc');
  assert.deepEqual(cards, [
    { id: 'late', organization_id: 'lefteria_fc', name: 'Later sponsor', logo_url: 'https://cdn.example/logo.png', display_order: 4 },
    { id: 'unsafe', organization_id: 'lefteria_fc', name: 'Unsafe logo', logo_url: null, display_order: 1 }
  ]);
  assert.equal(publishedHomeSponsors({ organization_id: 'lefteria_fc_academy', sponsors: [] }, 'lefteria_fc').length, 0);
  assert.equal(publishedHomeSponsors(null, 'lefteria_fc').length, 0);
});
