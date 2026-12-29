import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';

export function academyFixtures(group) {
  const fixture = {
    organization_id: group.organization_id, academy_group_id: group.id, home_team: group.name,
    away_team: 'Αντίπαλη ομάδα', match_date: '2026-12-20', match_time: '10:00', status: 'Scheduled',
    competition: 'Πρωτάθλημα', home_score: null, away_score: null, venue: 'Γήπεδο'
  };
  return [
    { ...fixture, id: 'group-upcoming' },
    { ...fixture, id: 'known-friendly', match_date:'2026-11-21', status: 'Completed', home_score: 4, away_score: 1 },
    { ...fixture, id: 'other-upcoming', academy_group_id: 'other-group' }
  ];
}

const seasonName = '2026/27';

// The site fixture window above and the full published sections feed deliberately contain different matches.
function seasonFixtures(group) {
  const played = {
    organization_id: group.organization_id, academy_group_id: group.id, team_type: 'Academy',
    home_team: 'Ομάδα Α', away_team: 'Ομάδα Β', match_time: '10:00', competition: 'Διοργάνωση',
    status: 'Completed', home_score: 4, away_score: 1, season: '2025/26', recorded_season: seasonName,
    recorded_match_category: 'competitive', club_is_home: true
  };
  return [
    { ...played, id:'group-upcoming', match_date:'2026-12-20', status:'Scheduled', home_score:null, away_score:null },
    { ...played, id:'later-upcoming', match_date:'2027-06-10', status:'Scheduled', home_score:null, away_score:null,
      away_team:'Επόμενος αντίπαλος εκτός αρχικής' },
    { ...played, id: 'known-friendly', match_date: '2026-11-21', public_slug: 'agwnas-tmimatos',
      recorded_match_category: 'friendly' },
    { ...played, id: 'known-away', match_date: '2026-11-20', home_score: 3, away_score: 2,
      club_is_home: false },
    { ...played, id: 'known-draw', match_date: '2026-11-19', home_score: 0, away_score: 0,
      recorded_match_category: 'other' },
    { ...played, id: 'missing-side', match_date: '2026-11-24', club_is_home: null,
      home_team: 'ΛΕΥΤΕΡΙΑ FC', home_score: 10 },
    { ...played, id: 'missing-season', match_date: '2026-11-26', recorded_season: null, season: seasonName },
    { ...played, id: 'earlier-season', match_date: '2025-11-25', recorded_season: '2025/26',
      away_team:'Αντίπαλος προηγούμενης σεζόν', public_slug:'paichnidi-proigoumenis-sezon' },
    { ...played, id: 'other-squad', match_date: '2026-11-25', academy_group_id: 'other-squad' },
    { ...played, id: 'another-team', match_date: '2026-11-25', team_type: 'First Team' },
    { ...played, id: 'foreign-owner', match_date: '2026-11-25', organization_id:'lefteria_fc' }
  ];
}

export function publicSections(owner, group, mode) {
  const player = { organization_id: owner, name: 'Νέος Αθ.', team_type: 'Academy', number: 8,
    academy_group_ids: [group.id], position: 'Defender', statistics: { appearances: 2, goals: 0, assists: 1, minutes_played: 65 } };
  const photo = { organization_id: owner, title: 'Φωτογραφία τμήματος', academy_group_id: group.id,
    image_url: '/club/academy-training.webp' };
  const isAcademy = owner === group.organization_id;
  return {
    organization_id: owner, players: isAcademy ? [
      { ...player, id: 'group-player' }, { ...player, id: 'other-player', academy_group_ids: ['another-group'] }
    ] : [],
    gallery: isAcademy ? [
      { ...photo, id: 'group-picture' }, { ...photo, id: 'other-picture', academy_group_id: 'another-group' }
    ] : [],
    staff: isAcademy ? [
      {id:'header-coach', organization_id:owner, academy_group_ids:[group.id],
        name:'Προπονητής δοκιμής', public_slug:'proponitis-dokimis'},
      {id:'header-coach-without-page', organization_id:owner, academy_group_ids:[group.id],
        name:'Προπονητής δοκιμής'},
      {id:'different-group-coach', organization_id:owner, academy_group_ids:['different-group'],
        name:'Δοκιμή άλλου τμήματος'}
    ] : [], sponsors: [], events: [], partners: [], reviews: [], venues: [],
    fixtures: isAcademy ? seasonFixtures(group).filter(row =>
      mode !== 'unknown-season' || row.id === 'missing-season') : [],
    seasons: isAcademy ? [{ id: 'published-season', organization_id: owner, name: seasonName,
      is_current: true, is_archived: false }] : [],
    modules: ['fixture','season','player','gallery'].map(id => ({ id, organization_id: owner,
      quarantined_count: mode === 'partial-fixtures' && id === 'fixture' ? 1 : 0,
      status: mode === 'partial-fixtures' && id === 'fixture' ? 'partial' : 'ready' }))
  };
}

async function verifySectionHeadings(page) {
  const sections = await page.locator('main h2[data-section-title]').evaluateAll(headings => headings.map(heading => {
    const label = heading.previousElementSibling;
    return {
      title: heading.textContent.trim(),
      label: label?.matches('[data-section-eyebrow]') && label.getBoundingClientRect().height > 0 ? label.textContent.trim() : ''
    };
  }));
  assert.ok(sections.length, 'Expected at least one Academy editorial section on ' + page.url());
  for (const { title, label } of sections) assert.ok(label, 'Missing visible eyebrow above ' + title + ' on ' + page.url());
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false, page.url());
}

async function verifySeasonRecord(page, groupPath, origin, setMode) {
  const record = page.getByTestId('group-season-record');
  assert.ok(await record.isVisible(), 'Published group statistics include a team season record');
  assert.match(await record.innerText(), /2026\/27/);
  const categories = record.getByRole('group', { name: 'Κατηγορία αγώνων' });
  const stat = name => record.locator('[data-stat="' + name + '"]');
  const select = async (label, values) => {
    const button = categories.getByRole('button', { name: label, exact: true });
    await button.click();
    assert.equal(await button.getAttribute('aria-pressed'), 'true');
    assert.equal(await categories.getByRole('button', { pressed: true }).count(), 1);
    for (const [key, value] of Object.entries(values))
      assert.equal((await stat(key).innerText()).trim(), String(value), label + ' · ' + key);
  };
  await select('Σύνολο', { played: 4, wins: 1, draws: 1, losses: 1, goalsFor: 6, goalsAgainst: 4 });
  assert.match(await record.getByTestId('season-unrecorded').innerText(), /3 από 4/);
  assert.match(await record.getByTestId('season-unassigned').innerText(), /1/);
  assert.equal(await record.getByTestId('season-source-partial').count(), 0);
  const artifacts = process.env.LEFTERIA_UI_ARTIFACTS;
  if (artifacts) {
    await mkdir(artifacts, { recursive: true });
    const consent = page.getByTestId('consent-decline');
    if (await consent.isVisible()) await consent.click();
    await page.evaluate(() => document.fonts.ready);
    await record.evaluate(section => window.scrollBy({ top: section.getBoundingClientRect().top - 170, behavior: 'instant' }));
    await page.screenshot({ path: join(artifacts, 'academy-season-record-' + page.viewportSize().width + '.png'), animations: 'disabled' });
  }
  await select('Επίσημα', { played: 2, wins: 0, losses: 1, goalsFor: 2, goalsAgainst: 3 });
  await select('Άλλοι αγώνες', { played: 1, draws: 1, goalsFor: 0, goalsAgainst: 0 });
  assert.equal(await record.getByRole('link').count(), 0, 'Unrouted published results stay readable without a fabricated link');
  await select('Φιλικά', { played: 1, wins: 1, losses: 0, goalsFor: 4, goalsAgainst: 1 });
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false);
  const matchLink = record.getByRole('link');
  assert.equal(await matchLink.count(), 1);
  assert.equal(await matchLink.getAttribute('href'), '/match/agwnas-tmimatos');
  await matchLink.click();
  await page.waitForURL(origin + '/match/agwnas-tmimatos');
  await page.getByTestId('public-match-detail').getByRole('heading', { name: 'Ομάδα Α – Ομάδα Β' }).waitFor();
  setMode('partial-fixtures');
  try {
    await page.goto(origin + groupPath + '/statistics', { waitUntil: 'networkidle' });
    assert.ok(await record.isVisible());
    assert.ok(await record.getByTestId('season-source-partial').isVisible(),
      'The season view must communicate when the published collection is partial');
    setMode('unknown-season');
    await page.goto(origin + groupPath + '/statistics', { waitUntil: 'networkidle' });
    assert.equal((await stat('played').innerText()).trim(), '—');
    assert.equal((await stat('wins').innerText()).trim(), '—');
    assert.ok(await record.getByTestId('season-unassigned').isVisible());
  } finally {
    setMode('current');
    await page.goto(origin + groupPath + '/statistics', { waitUntil: 'networkidle' });
  }
}

async function submitContact(page, expectedOwner, group = null) {
  const academy = expectedOwner === 'lefteria_fc_academy';
  const details = page.getByTestId('contact-details');
  await details.getByRole('heading', { name: academy ? 'Πληροφορίες Ακαδημίας' : 'Πληροφορίες συλλόγου' }).waitFor();
  const email = academy ? 'academy@example.test' : 'club@example.test';
  assert.equal(await details.getByRole('link', { name: email }).getAttribute('href'), 'mailto:' + email);
  assert.equal(await details.getByRole('combobox').count(), group ? 1 : 2);
  assert.equal(await details.getByTestId('contact-recipient').inputValue(), expectedOwner);
  assert.equal(await details.getByRole('radio').count(), 0);
  const form = page.getByTestId('contact-form');
  await form.getByTestId('contact-name').fill('Δοκιμή επαφής');
  await form.getByTestId('contact-email').fill('journey@example.test');
  const subject = form.getByTestId('contact-subject');
  if (group) {
    const reference = form.getByTestId('group-reference');
    assert.match(await reference.innerText(), /Πληροφορίες τμήματος/);
    assert.ok((await reference.locator('strong').innerText()).includes(group.name));
    assert.equal(await subject.count(), 0);
  } else {
    assert.equal(await form.getByTestId('group-reference').count(), 0);
    await subject.selectOption({ label: 'Γενική Ερώτηση' });
  }
  await form.getByTestId('contact-message').fill('Ποιο είναι το πρόγραμμα προπόνησης;');
  await form.getByRole('checkbox').check();
  const capture = page.waitForRequest(request =>
    new URL(request.url()).pathname === '/api/public/contact' && request.method() === 'POST');
  await form.getByTestId('contact-submit').click();
  const payload = (await capture).postDataJSON();
  assert.equal(payload.organization_id, expectedOwner);
  assert.equal(payload.subject, group ? 'academy' : 'general');
  assert.equal(payload.group_slug, group?.public_slug);
  assert.equal(payload.group_intent, group ? 'information' : undefined);
  assert.equal(payload.message, 'Ποιο είναι το πρόγραμμα προπόνησης;');
  await form.getByTestId('contact-received').waitFor();
}

export async function verifyAcademyJourney({ page, origin, width, group, setMode }) {
  const groupPath = '/academy/' + group.public_slug;
  const academyContact = '/contact?organization_id=' + group.organization_id;
  const visit = path => page.goto(origin + path, { waitUntil: 'networkidle' });
  // The preview serves the SSR frontend. Capture the form's actual browser request at its normal API boundary.
  await page.route('**/api/public/contact', route =>
    route.fulfill({ status: 202, json: { code: 'received' } }));
  await visit('/academy/philosophy');
  await verifySectionHeadings(page);
  await visit('/academy');
  await verifySectionHeadings(page);
  await page.getByTestId('academy-hero-groups').click();
  await page.waitForURL(origin + '/academy/groups');
  await verifySectionHeadings(page);
  const search = page.getByTestId('group-search');
  const cards = page.getByTestId('academy-group-card');
  const originalCount = await cards.count();
  await search.fill('no-such-academy-group');
  await page.getByRole('button', { name:'Όλα τα τμήματα' }).click();
  assert.equal(await search.evaluate(field => field === document.activeElement), true);
  assert.equal(await cards.count(), originalCount);
  await search.fill(group.name);
  await search.press('Escape');
  assert.equal(await search.inputValue(), '');
  await search.fill(group.name.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase());
  await cards.filter({ hasText: group.name }).click();
  const nav = page.getByTestId('group-page-navigation');
  const tabPath = section => section === 'roster' ? groupPath : groupPath + '/' + section;
  const tab = section => nav.locator('a[href="' + tabPath(section) + '"]');
  await page.getByRole('link', { name:'Ώρες και τοποθεσία' }).click();
  await page.waitForURL(origin + tabPath('training'));
  await tab('roster').click();
  for (const section of ['roster', 'statistics', 'gallery', 'matches', 'results', 'training']) {
    if (section !== 'roster') await tab(section).click();
    await page.waitForURL(origin + tabPath(section));
    const header = page.locator('.group-metadata');
    const linkedCoach = header.getByRole('link', {name:'Προπονητής δοκιμής', exact:true});
    assert.equal(await linkedCoach.count(), 1, section);
    assert.equal(await linkedCoach.getAttribute('href'), '/staff/proponitis-dokimis');
    assert.equal(await header.getByText('Προπονητής δοκιμής', {exact:true}).count(), 2, section);
    assert.equal(await header.getByText('Δοκιμή άλλου τμήματος').count(), 0);
    if (section === 'statistics') {
      const table = page.getByTestId('group-stats-section').getByRole('table');
      const goals = table.getByRole('button', {name:'Γκολ'});
      for (const direction of ['descending', 'ascending', null]) {
        await goals.click();
        assert.equal(await goals.locator('..').getAttribute('aria-sort'), direction);
        assert.equal(await table.locator('tbody td').nth(1).innerText(), '0');
      }
      await verifySeasonRecord(page, groupPath, origin, setMode);
    }
    await verifySectionHeadings(page);
    assert.equal(await tab(section).getAttribute('aria-current'), 'page');
    for (const [name, count] of Object.entries({ roster: 1, matches: 2, results: 6, gallery: 1 })) {
      assert.ok((await tab(name).innerText()).includes('(' + count + ')'), section + ' → ' + name);
    }
    if (section === 'roster') {
      const row = page.getByTestId('group-public-player');
      assert.equal(await row.count(), 1);
      assert.equal(await row.getByRole('link').count(), 0, 'Unrouted youth identities stay readable without a link');
    }
    if (section === 'gallery') {
      const open = page.getByRole('button', {name:/Μεγέθυνση φωτογραφίας/});
      await open.click();
      const viewer = page.getByRole('dialog', {name:'Φωτογραφίες τμήματος ' + group.name});
      await viewer.waitFor();
      await page.keyboard.press('Escape');
      await viewer.waitFor({state:'hidden'});
      assert.ok(await open.evaluate(button => button === document.activeElement));
    }
    if (section === 'matches') {
      const matches = page.locator('#matches .fixture-row');
      assert.equal(await matches.count(), 2);
      assert.match(await matches.last().innerText(), /Επόμενος αντίπαλος εκτός αρχικής/);
      assert.equal(await matches.last().locator('a').count(), 0);
      const filters = page.getByTestId('group-filters');
      const search = filters.getByRole('searchbox');
      await search.fill('επομενος');
      assert.equal(await matches.count(), 1);
      await filters.getByRole('combobox').selectOption('2026-12');
      assert.equal(await matches.count(), 0);
      await filters.getByRole('button', {name:'Καθαρισμός'}).click();
      assert.equal(await matches.count(), 2);
      assert.ok(await search.evaluate(field => field === document.activeElement));
    }
    if (section === 'results') {
      const results = page.locator('#results .fixture-row');
      assert.equal(await results.count(), 6);
      const past = results.last();
      assert.match(await past.innerText(), /Αντίπαλος προηγούμενης σεζόν/);
      const link = past.locator('a:visible');
      assert.equal(await link.count(), 1);
      assert.equal(await link.getAttribute('href'), '/match/paichnidi-proigoumenis-sezon');
      await link.click();
      await page.waitForURL(origin + '/match/paichnidi-proigoumenis-sezon');
      await page.getByTestId('public-match-detail').getByRole('heading', { name:'Ομάδα Α – Αντίπαλος προηγούμενης σεζόν' }).waitFor();
      await visit(tabPath('results'));
    }
  }

  const footer = page.getByTestId('footer-nav-contact');
  assert.equal(await footer.getAttribute('href'), academyContact);
  const menuContact = async () => {
    if (width === 390) await page.getByTestId('public-menu-open').click();
    return page.getByTestId(width === 390 ? 'public-menu-contact' : 'public-rail-contact');
  };
  await footer.click();
  await page.waitForURL(origin + academyContact);
  await visit(tabPath('training'));
  const academyMenu = await menuContact();
  assert.equal(await academyMenu.getAttribute('href'), academyContact);
  await academyMenu.click();
  await page.waitForURL(origin + academyContact);
  await visit(tabPath('training'));
  const localContact = page.locator('#training a[href^="/contact"]');
  const enquiry = academyContact + '&topic=academy&group=' + encodeURIComponent(group.public_slug) + '&intent=information#contact-compose';
  assert.equal(await localContact.getAttribute('href'), enquiry);
  await localContact.click();
  await page.waitForURL(origin + enquiry);
  await submitContact(page, group.organization_id, group);

  await visit('/about');
  const clubMenu = await menuContact();
  assert.equal(await clubMenu.getAttribute('href'), '/contact');
  await clubMenu.click();
  await page.waitForURL(origin + '/contact');
  assert.equal(await footer.getAttribute('href'), '/contact');
  await submitContact(page, 'lefteria_fc');

  setMode('sections-unavailable');
  try {
    await visit(tabPath('statistics'));
    const missing = page.getByTestId('group-season-record');
    assert.equal(await page.locator('.group-metadata').getByText('Προπονητής δοκιμής').count(), 0);
    assert.ok(await missing.getByRole('status').isVisible());
    assert.equal(await missing.locator('[data-stat]').count(), 0);
    await visit(groupPath);
    assert.equal(await nav.count(), 1);
    for (const name of ['roster','gallery','matches','results']) assert.doesNotMatch(await tab(name).innerText(), /\(\d+\)/);
    for (const name of ['matches','results']) {
      await visit(tabPath(name));
      const list = page.locator('#' + name);
      assert.equal(await list.locator('.fixture-row').count(), 1, 'A published window row remains readable during a full-feed outage');
      assert.ok(await list.getByRole('status').isVisible());
      assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false);
    }
  } finally {
    setMode('current');
  }
}
