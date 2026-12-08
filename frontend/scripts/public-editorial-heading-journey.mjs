import assert from 'node:assert/strict';

const owner = 'lefteria_fc';
export const editorialClub = {
  id: 'editorial-team', name: 'Πρώτη ομάδα Λευτεριάς', organization_id: owner,
  level: 'First Team', public_slug: 'proti-omada', banner_url: null
};
export const editorialFixture = {
  id: 'editorial-home-game', public_slug: 'protos-agonas', organization_id: owner, team_id: editorialClub.id,
  home_team: editorialClub.name, away_team: 'Φιλοξενούμενοι', home_score: 2, away_score: 1,
  match_date: '2026-03-15', match_time: '16:00', status: 'Completed', competition: 'Κύπελλο Λεμεσού'
};
export const editorialNews = ['Παρουσίαση ομάδας', 'Προετοιμασία Κυριακής'].map((title, index) => ({
  id: 'story-' + index, title, organization_id: owner, is_featured: index === 0,
  category: 'Ομάδα', created_at: '2026-12-01T12:00:00Z', content: 'Κείμενο', excerpt: '', image_url: null
}));
export const editorialPublishedSections = {
  archived_seasons: [{ id: 'season-archive', public_slug: 'season-2024-25', season_id: 'registered-2024',
    season_name: '2024/25', archived_at: '2025-06-16T12:00:00Z', organization_id: owner, team_type: 'First Team',
    fixtures: [], standings: [], player_stats: [], top_scorer_name: null, top_scorer_goals: null }],
  sponsors: [{ id: 'editorial-sponsor', organization_id: owner, name: 'Χορηγός δοκιμής', level: 'gold',
    sponsor_type: 'first_team', display_order: 0, logo_url: null, website: null }],
  tickets: [{ id: 'editorial-ticket', organization_id: owner, name: 'Εισιτήριο εντός έδρας', ticket_type: 'match', price: 10, available: true }],
  products: [{ id: 'editorial-scarf', organization_id: owner, name: 'Κασκόλ ομάδας', category: 'Αξεσουάρ',
    price: 15, in_stock: true, image_url: null, sizes: [], delivery_options: [] }]
};

function inspectPair(heading) {
  const eyebrow = heading.previousElementSibling;
  const type = node => {
    const style = getComputedStyle(node);
    return [style.fontFamily, style.fontSize, style.fontWeight, style.lineHeight, style.letterSpacing, style.textTransform, style.color];
  };
  const title = heading.textContent.trim();
  if (!eyebrow?.matches('[data-section-eyebrow]')) return { title };
  const upper = eyebrow.getBoundingClientRect();
  const lower = heading.getBoundingClientRect();
  return {
    title, label: eyebrow.textContent.trim(),
    stacked: upper.height > 0 && lower.height > 0 && upper.bottom <= lower.top + 1,
    upper: type(eyebrow), lower: type(heading),
    duplicate: eyebrow.previousElementSibling?.matches('[data-section-eyebrow]') ?? false
  };
}

export async function verifyEditorialHeadings(page, origin) {
  const visit = async path => {
    const destination = new URL(path, origin);
    const previous = new URL(page.url());
    if (destination.pathname === previous.pathname && destination.hash && destination.search === previous.search) {
      await page.getByRole('navigation', { name: 'Ενότητες προφίλ' }).locator('a[href="' + destination.hash + '"]').click();
      await page.waitForURL(destination.href);
    } else {
      const response = await page.goto(destination.href, { waitUntil: 'networkidle' });
      assert.equal(response.status(), 200, path);
    }
    await page.evaluate(() => document.fonts.ready);
  };
  await visit('/');
  const reference = await page.locator('#home-potm-title').evaluate(inspectPair);
  assert.equal(reference.label, 'ΨΗΦΟΦΟΡΙΑ');
  assert.ok(reference.stacked);
  const cases = [
    { path: '/about', selector: '[data-testid=about-page] h2', minimum: 3 },
    { path: '/team', selector: '.team-overview-card-heading h2', minimum: 7 },
    { path: '/shop', selector: '#shop-tickets-heading', card: 'Εισιτήριο εντός έδρας' },
    { path: '/shop?tab=merchandise', selector: '#shop-products-heading', card: 'Κασκόλ ομάδας' },
    { path: '/news', selector: '.news-index-content h2[data-section-title]', card: editorialNews[0].title },
    { path: '/player/paiktis-12', selector: '#profile-overview-title' },
    { path: '/player/paiktis-12#player-statistics', selector: '#profile-statistics-title' },
    { path: '/player/paiktis-12#player-biography', selector: '#profile-bio-title' },
    { path: '/seasons/season-2024-25', selector: '.catalog-results-heading h2' },
    { path: '/partners?scope=first_team', selector: '.partners-directory h2', minimum: 2 },
    { path: '/sponsors/first-team', selector: '.sponsors-directory h2', minimum: 2, card: 'Χορηγός δοκιμής' }
  ];
  for (const { path, selector, minimum = 1, card } of cases) {
    await visit(path);
    const headings = page.locator(selector);
    assert.ok(await headings.count() >= minimum, 'Missing published sections on ' + path);
    for (const heading of await headings.all()) {
      const pair = await heading.evaluate(inspectPair);
      const where = path + ' — ' + pair.title;
      assert.ok(pair.label && pair.label !== pair.title, 'Missing distinct context on ' + where);
      assert.equal(pair.duplicate, false, where);
      assert.ok(pair.stacked, 'The context must sit above its section title on ' + where);
      assert.deepEqual(pair.upper, reference.upper, 'Eyebrow typography on ' + where);
      assert.deepEqual(pair.lower, reference.lower, 'Heading typography on ' + where);
    }
    if (path === '/team') {
      assert.equal(await page.getByTestId('team-last-match').locator('[data-section-eyebrow]').first().textContent(), editorialFixture.competition);
    }
    if (path.includes('/paiktis-12#')) {
      assert.equal(await headings.first().evaluate(heading => heading.previousElementSibling.textContent.trim()), 'Ανδρέας Δοκιμής');
    }
    if (path.startsWith('/seasons/')) {
      const archiveHeader = page.locator('.catalog-results-heading');
      const date = archiveHeader.locator(':scope > p').filter({ hasText: 'Αρχειοθετήθηκε' });
      assert.ok(await date.isVisible(), 'Archive date remains separate from the season title');
      assert.match(await date.textContent(), /2025/);
      assert.equal(await archiveHeader.locator('[data-section-eyebrow]').textContent(), '2024/25');
    }
    if (card) {
      const name = page.getByRole('heading', { name: card, exact: true });
      assert.equal(await name.count(), 1, 'One published card title on ' + path);
      assert.equal(await name.getAttribute('data-section-title'), null, path);
    }
    assert.equal(await page.locator('main h1[data-section-title]').count(), 0);
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false, path);
  }
}
