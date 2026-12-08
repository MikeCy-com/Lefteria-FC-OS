import assert from 'node:assert/strict';
import test from 'node:test';
import { readClubHome } from '../src/lib/mobile/club-home.ts';

const owner = 'lefteria_fc';
const fixture = { organization_id: owner, match_date: '2026-12-09', home_team: 'Lefteria FC', away_team: 'Visitors', status: 'Scheduled' };
const story = { organization_id: owner, id: 'release-2', title: 'Training update', created_at: '2026-12-04T18:00:00Z', image_url: '/media/story.webp' };

test('club home projects the next published first-team match and two most recent first-team stories', () => {
  const preview = readClubHome({
    organization_id: owner,
    fixtures: [
      fixture,
      { ...fixture, match_date: '2026-12-01' },
      { ...fixture, match_date: '2026-12-06', organization_id: 'lefteria_fc_academy' },
      { ...fixture, match_date: '2026-12-06', status: 'Postponed' },
      { ...fixture, match_date: '2026-12-06', status: 'Live' }
    ],
    news: [
      story,
      { ...story, id: 'release-1', created_at: '2026-12-03T18:00:00Z' },
      { ...story, id: 'release-3', public_slug:'nea-proponisis', created_at: '2026-12-05T18:00:00Z', image_url: '//example.invalid/test' },
      { ...story, id: 'release-4', created_at: '2026-12-06T18:00:00Z', organization_id: 'lefteria_fc_academy' }
    ]
  }, '2026-12-05');

  assert.deepEqual(preview?.next, { date: '2026-12-06', home: 'Lefteria FC', away: 'Visitors', status: 'Live' });
  assert.deepEqual(preview?.recent.map(({ id, image }) => [id, image]), [
    ['release-3', null],
    ['release-2', '/media/story.webp']
  ]);
  assert.deepEqual(preview?.recent.map(item=>item.slug),['nea-proponisis','release-2']);
});

test('club home distinguishes unavailable projection from an empty verified publication', () => {
  assert.equal(readClubHome(null), null);
  assert.equal(readClubHome({ organization_id: 'lefteria_fc_academy', fixtures: [fixture], news: [story] }), null);
  assert.deepEqual(readClubHome({ organization_id: owner, fixtures: [], news: [] }), { next: undefined, recent: [] });
});

test('Fan stream keeps live score, a separate scheduled kickoff and only published social links', () => {
  const preview=readClubHome({organization_id:owner,news:[],fixtures:[
    {...fixture,id:'upcoming',kickoff_at:'2026-12-09T13:00:00Z',match_time:'15:00'},
    {...fixture,id:'live',status:'Live',home_score:0,away_score:2,match_date:'2026-12-08'}
  ],club:{social_links:{instagram:'https://www.instagram.com/lefteria/',facebook:'javascript:void(0)'}}},'2026-12-08');
  assert.equal(preview.next.score,'0 – 2');
  assert.equal(preview.scheduled.kickoff,Date.parse('2026-12-09T13:00:00Z'));
  assert.equal(preview.socials[0].links.length,1);
  assert.equal(preview.socials[0].links[0].platform,'instagram');
});
