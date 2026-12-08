import assert from 'node:assert/strict';

export function academyFixtures(group) {
  const fixture = {
    organization_id: group.organization_id, academy_group_id: group.id, home_team: group.name,
    away_team: 'Αντίπαλη ομάδα', match_date: '2026-12-20', match_time: '10:00', status: 'Scheduled',
    competition: 'Πρωτάθλημα', home_score: null, away_score: null, venue: 'Γήπεδο'
  };
  return [
    { ...fixture, id: 'group-upcoming' },
    { ...fixture, id: 'group-completed', status: 'Completed', home_score: 2, away_score: 1 },
    { ...fixture, id: 'other-upcoming', academy_group_id: 'other-group' }
  ];
}

export function publicSections(owner, group) {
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
    staff: [], fixtures: [], sponsors: [], modules: [], events: [], partners: [], seasons: [], reviews: [], venues: []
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

async function submitContact(page, expectedOwner) {
  const academy = expectedOwner === 'lefteria_fc_academy';
  const details = page.getByTestId('contact-details');
  await details.getByRole('heading', { name: academy ? 'Πληροφορίες Ακαδημίας' : 'Πληροφορίες συλλόγου' }).waitFor();
  const email = academy ? 'academy@example.test' : 'club@example.test';
  assert.equal(await details.getByRole('link', { name: email }).getAttribute('href'), 'mailto:' + email);
  assert.equal(await details.getByRole('combobox').count(), 1, 'Only the message subject needs a selector');
  assert.equal(await details.getByRole('radio').count(), 0);
  const form = page.getByTestId('contact-form');
  await form.getByTestId('contact-name').fill('Δοκιμή επαφής');
  await form.getByTestId('contact-email').fill('journey@example.test');
  await form.getByTestId('contact-subject').selectOption({ label: 'Γενική Ερώτηση' });
  await form.getByTestId('contact-message').fill('Ποιο είναι το πρόγραμμα προπόνησης;');
  await form.getByRole('checkbox').check();
  const capture = page.waitForRequest(request =>
    new URL(request.url()).pathname === '/api/public/contact' && request.method() === 'POST');
  await form.getByTestId('contact-submit').click();
  assert.equal((await capture).postDataJSON().organization_id, expectedOwner);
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
  await page.getByTestId('academy-group-card').filter({ hasText: group.name }).click();
  const nav = page.getByTestId('group-page-navigation');
  const tabPath = section => section === 'roster' ? groupPath : groupPath + '/' + section;
  const tab = section => nav.locator('a[href="' + tabPath(section) + '"]');
  for (const section of ['roster', 'statistics', 'gallery', 'matches', 'results', 'training']) {
    if (section !== 'roster') await tab(section).click();
    await page.waitForURL(origin + tabPath(section));
    await verifySectionHeadings(page);
    assert.equal(await tab(section).getAttribute('aria-current'), 'page');
    for (const name of ['matches', 'results']) assert.match(await tab(name).innerText(), /\(1\)/, section + ' → ' + name);
    for (const name of ['roster', 'gallery']) {
      const projectsCounts = ['roster', 'statistics', 'gallery'].includes(section);
      assert.equal(/\(\d+\)/.test(await tab(name).innerText()), projectsCounts, section + ' → ' + name);
      if (projectsCounts) assert.match(await tab(name).innerText(), /\(1\)/);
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
  assert.equal(await localContact.getAttribute('href'), academyContact);
  await localContact.click();
  await page.waitForURL(origin + academyContact);
  await submitContact(page, group.organization_id);

  await visit('/about');
  const clubMenu = await menuContact();
  assert.equal(await clubMenu.getAttribute('href'), '/contact');
  await clubMenu.click();
  await page.waitForURL(origin + '/contact');
  assert.equal(await footer.getAttribute('href'), '/contact');
  await submitContact(page, 'lefteria_fc');

  setMode('sections-unavailable');
  try {
    await visit(groupPath);
    assert.equal(await nav.count(), 1);
    for (const name of ['roster','gallery']) assert.doesNotMatch(await tab(name).innerText(), /\(\d+\)/);
    for (const name of ['matches','results']) assert.match(await tab(name).innerText(), /\(1\)/);
  } finally {
    setMode('current');
  }
}
