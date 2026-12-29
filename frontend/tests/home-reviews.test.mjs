import test from 'node:test';
import { installPublicSsr } from './public-ssr.mjs';
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { render } from 'svelte/server';
import { publishedHomeReviews, reviewRoleLabel, reviewSummary } from '../src/lib/public/home-reviews.ts';

const review = (overrides) => ({
  id: 'review-1',
  organization_id: 'lefteria_fc',
  author_name: 'Μαρία Παπαδοπούλου',
  author_role: 'parent',
  rating: 5,
  title: 'Ομάδα',
  body: 'Εξαιρετική δουλειά.',
  response: null,
  published_at: '2026-11-02T10:00:00Z',
  ...overrides
});

const sectionsResult = (organization_id, reviews) => ({
  academy_groups: [], academy_stats: null, archived_seasons: [], branding: null,
  events: [], fixtures: [], gallery: [], generated_at: '2026-11-29T00:00:00Z',
  modules: [], organization_id, partners: [], players: [],
  potm: { id: 'potm-empty', month_key: '2026-11', organization_id, results: [], total_votes: 0 },
  products: [], reviews, seasons: [], snapshot_at: '2026-11-29T00:00:00Z',
  sponsors: [], staff: [], standings: [], tickets: [], time_zone: 'Europe/Nicosia',
  trial_settings: null, venues: []
});

test('homepage reviews keep approved public copies and drop conflicts', () => {
  assert.equal(reviewRoleLabel('parent'), 'Γονέας');
  assert.equal(reviewRoleLabel('player'), 'Παίκτης');
  assert.equal(reviewRoleLabel('supporter'), 'Οπαδός');
  assert.equal(reviewRoleLabel('Γονέας'), 'Γονέας');
  assert.equal(reviewRoleLabel('Αθλητής'), 'Αθλητής');
  assert.equal(reviewRoleLabel('coach'), null);
  assert.equal(reviewRoleLabel(null), null);

  const shared = review({ id: 'both', organization_id: 'lefteria_fc', published_at: '2026-11-03T10:00:00Z' });
  const academyCopy = review({ ...shared, organization_id: 'lefteria_fc_academy' });
  const academyOnly = review({
    id: 'academy-only', organization_id: 'lefteria_fc_academy', author_name: 'Νίκος',
    author_role: 'player', rating: 4, title: null, body: 'Καλή προπόνηση.',
    published_at: '2026-11-04T10:00:00Z'
  });
  const pendingShape = review({ id: 'bad-rating', rating: 0, body: 'Όχι' });
  const foreign = review({ id: 'foreign', organization_id: 'other', body: 'Ξένος οργανισμός' });
  const conflict = review({ id: 'conflict', body: 'Πρώτη έκδοση', published_at: '2026-10-01T10:00:00Z' });
  const selected = publishedHomeReviews(
    [shared, pendingShape, foreign, conflict, review({ id: 'unnamed', author_name: '  ', body: 'Κενό' })],
    [academyCopy, academyOnly, review({ ...conflict, organization_id: 'lefteria_fc_academy', body: 'Διαφορετική έκδοση' })]
  );
  assert.deepEqual(selected.map(row => row.id), ['academy-only', 'both']);
  assert.equal(selected[1].organization_id, 'lefteria_fc');
  assert.deepEqual(reviewSummary(selected), { count: 2, average: 4.5, stars: 5 });
  assert.equal(reviewSummary([]), null);
});

test('homepage renders three published reviews and hides the strip when sections are absent', async () => {
  const clubReview = review({ id: 'club-new', published_at: '2026-11-05T10:00:00Z', author_role: 'supporter', title: '<script>club</script>' });
  const older = review({ id: 'older', published_at: '2026-10-01T10:00:00Z', rating: 2, author_role: 'other', title: null, body: 'Παλαιότερη κριτική που δεν χωρά στις τρεις.' });
  const fourth = review({ id: 'fourth', published_at: '2026-09-01T10:00:00Z', body: 'Τέταρτη κριτική' });
  const third = review({ id: 'third', published_at: '2026-11-01T10:00:00Z', body: 'Τρίτη κριτική' });
  const academyReview = review({
    id: 'academy-mail', organization_id: 'lefteria_fc_academy', author_name: 'Ελένη',
    author_role: 'parent', published_at: '2026-11-06T10:00:00Z', body: 'Ακαδημία',
    author_email: 'eleni@example.test'
  });
  const emptySite = { organization_id: 'lefteria_fc', club: null, teams: [], academy_groups: [], fixtures: [], news: [] };
  const requests = [];
  let sectionsAvailable = true;
  const server = createServer((request, response) => {
    const url = new URL(request.url, 'http://fixture.test');
    requests.push({ url, cookie: request.headers.cookie, authorization: request.headers.authorization });
    response.setHeader('Connection', 'close');
    response.setHeader('content-type', 'application/json');
    if (url.pathname === '/api/public/site') {
      response.end(JSON.stringify(url.searchParams.get('organization_id') === 'lefteria_fc_academy'
        ? { ...emptySite, organization_id: 'lefteria_fc_academy' } : emptySite));
      return;
    }
    if (url.pathname === '/api/public/news') {
      response.end(JSON.stringify({ items: [], total: 0, offset: 0, limit: 100 }));
      return;
    }
    if (url.pathname === '/api/public/sections') {
      if (!sectionsAvailable) {
        response.statusCode = 503;
        response.end('{}');
        return;
      }
      const organization = url.searchParams.get('organization_id');
      const reviews = organization === 'lefteria_fc'
        ? [clubReview, older, fourth, third, review({ id: 'crossed', organization_id: 'lefteria_fc_academy', body: 'Ξένη γραμμή' })]
        : organization === 'lefteria_fc_academy' ? [academyReview] : [];
      response.end(JSON.stringify(sectionsResult(organization, reviews)));
      return;
    }
    response.statusCode = 404;
    response.end('{}');
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const hooks = installPublicSsr({ origin: 'http://127.0.0.1:' + server.address().port });
  try {
    const { loadPublicHome } = await import('../src/lib/server/public-content.ts');
    const home = await loadPublicHome(new URL('https://fixture.test/'));
    const approved = publishedHomeReviews([clubReview, older, fourth, third], [academyReview]);
    assert.deepEqual(approved.map(row => row.id), ['academy-mail', 'club-new', 'third', 'older', 'fourth']);
    assert.deepEqual(home.reviews, approved.slice(0, 3));
    assert.deepEqual(home.reviewStats, { count: 5, average: 4.4, stars: 4 });
    assert.equal(Object.hasOwn(home.reviews[0], 'author_email'), false);
    const { default: Home } = await import('../src/routes/+page.svelte');
    const html = render(Home, { props: { data: home } }).body;
    assert.match(html, /data-testid="reviews-strip"/);
    assert.match(html, /Μέση βαθμολογία 4,4 από 5, από 5 δημοσιευμένες κριτικές/);
    assert.match(html, /Τι λένε για εμάς/);
    assert.match(html, /data-testid="review-card-academy-mail"/);
    assert.match(html, /data-testid="review-card-club-new"/);
    assert.match(html, /data-testid="review-card-third"/);
    assert.doesNotMatch(html, /review-card-older|review-card-fourth|review-card-crossed/);
    assert.match(html, /Οπαδός/);
    assert.match(html, /Γονέας/);
    assert.match(html, /&lt;script&gt;club&lt;\/script&gt;|&lt;script>club&lt;\/script>/);
    assert.doesNotMatch(html, /<script>club|eleni@example\.test|Ξένη γραμμή/);
    assert.ok(requests.every(row => row.cookie === undefined && row.authorization === undefined));
    const sectionOwners = requests.filter(row => row.url.pathname === '/api/public/sections')
      .map(row => row.url.searchParams.get('organization_id'));
    assert.deepEqual(sectionOwners.sort(), ['lefteria_fc', 'lefteria_fc_academy']);

    sectionsAvailable = false;
    const unavailable = await loadPublicHome(new URL('https://fixture.test/'));
    assert.equal(unavailable.homeFootballAvailable, false);
    assert.equal(unavailable.homeAcademyAvailable, false);
    assert.deepEqual(unavailable.reviews, []);
    assert.equal(unavailable.reviewStats, null);
    const hidden = render(Home, { props: { data: unavailable } }).body;
    assert.doesNotMatch(hidden, /data-testid="reviews-strip"|Τι λένε για εμάς/);
  } finally {
    hooks.deregister();
    await new Promise(resolve => server.close(resolve));
  }
});
