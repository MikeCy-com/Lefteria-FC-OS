import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { navigationOwner } from '../src/lib/public/navigation.ts';
import { isClubPoll, isPollList } from '../src/lib/engagement/polls.ts';

const read = (path) => readFileSync(new URL('../' + path, import.meta.url), 'utf8');

test('public polls belong to First Team and reject unverified payloads', () => {
  assert.equal(navigationOwner('/polls'), 'matches');
  const poll = {
    id: '11111111-1111-4111-8111-111111111111',
    organization_id: 'lefteria_fc',
    question: 'Ποια φανέλα;',
    description: null,
    image_url: null,
    audience: 'all',
    allowed_roles: [],
    expires_at: null,
    is_active: true,
    multi_choice: false,
    created_at: '2026-11-29T00:00:00Z',
    total_votes: 0,
    user_vote: null,
    options: [
      { id: '22222222-2222-4222-8222-222222222222', label: 'Χρυσή', image_url: null, votes: 0, percent: 0 },
      { id: '33333333-3333-4333-8333-333333333333', label: 'Μαύρη', image_url: null, votes: 0, percent: 0 }
    ]
  };
  assert.equal(isClubPoll(poll, 'lefteria_fc'), true);
  assert.equal(isPollList([poll], 'lefteria_fc_academy'), false);
  assert.equal(isClubPoll({ ...poll, user_vote: ['not-a-vote-shape'] }, 'lefteria_fc'), true);
  assert.equal(isClubPoll({ ...poll, options: [poll.options[0]] }, 'lefteria_fc'), false);
  assert.match(read('src/routes/polls/+page.svelte'), /data-testid="public-polls"/);
  assert.match(read('src/routes/admin/polls/+page.svelte'), /data-testid="admin-polls"/);
  assert.match(read('src/lib/mobile/components/MobilePolls.svelte'), /votePoll/);
  const contract = JSON.parse(read('../contracts/openapi.json'));
  for (const path of ['/api/public/polls', '/api/mobile/polls', '/api/mobile/polls/{pollId}/vote', '/api/admin/polls', '/api/admin/polls/{pollId}'])
    assert.ok(contract.paths[path], path);
  assert.equal(contract.paths['/api/public/polls'].get.security, undefined);
  assert.deepEqual(contract.paths['/api/mobile/polls'].get.security, [{ Mobile: [] }]);
  assert.deepEqual(contract.paths['/api/admin/polls'].post.security, [{ WebAdmin: [] }]);
});
