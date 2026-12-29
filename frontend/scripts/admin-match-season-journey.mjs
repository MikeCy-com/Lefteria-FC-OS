import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';

const owner = 'lefteria_fc_academy';
const id = n => '20000000-0000-4000-8000-' + String(n).padStart(12, '0');
const city = id(1), location = id(2), scope = id(3), group = id(4), opponent = id(5), field = id(6);
const published = [{ id: 'summer-cup-season', name: 'Σεζόν καλοκαιριού' }, { id: 's26', name: '2026/27' }];
const groupPath = '/admin/groups?organization_id=' + owner + '&group_id=' + group + '&tab=matches';

function directory(seasons, drafts) {
  const scoped = { organization_id: owner, scope_id: scope, is_active: true };
  return {
    organization_id: owner,
    cities: [{ id: city, name: 'Λεμεσός', slug: 'lemesos', is_active: true }],
    locations: [{ id: location, city_id: city, name: 'Γήπεδο Α', slug: 'gipedo-a', can_manage: true, is_active: true }],
    groups: [{ id: group, name: 'Ακαδημία U12', city_id: city, location_id: location, scope_id: scope }],
    scopes: [{ id: scope, organization_id: owner, academy_city_id: city, team_id: null, can_write_catalog: true }],
    opponents: [{ ...scoped, id: opponent, name: 'Ομάδα Β' }],
    playing_fields: [{ ...scoped, id: field, name: 'Γήπεδο Β' }],
    unassigned_groups: [], unscoped_teams: [], training_bases: [], match_drafts: drafts,
    ...(seasons === undefined ? {} : { match_seasons: seasons })
  };
}

async function fillGroupDraft(form, date) {
  await form.getByTestId('admin-match-opponent-picker').selectOption(opponent);
  await form.getByLabel(/Γήπεδο/).selectOption(field);
  await form.getByLabel('Ημερομηνία', { exact: true }).fill(date);
}

export async function verifyAdminMatchSeasons(page, origin) {
  let seasons = [...published];
  let withdrawAfterNextCreate = false;
  const drafts = [];
  const requests = [];
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.route('**/api/admin/**', async route => {
    const req = route.request();
    const url = new URL(req.url());
    const json = (body, status = 200) => route.fulfill({ status, json: body });
    if (url.pathname === '/api/admin/auth/me') return json({
      user: { id: id(10), username: 'visual-admin', name: 'Διαχείριση δοκιμής', role: 'super_admin',
        permissions: ['*:*'], organizations: [{ id: owner, name: 'Ακαδημία' }, { id: 'lefteria_fc', name: 'Σύλλογος' }] },
      expires_at: '2090-01-01T00:00:00Z'
    });
    if (url.pathname === '/api/admin/football/audiences') {
      const org = url.searchParams.get('organization_id');
      return json({ organization_id: org, ready: true, unassigned_players: 0,
        groups: org === owner ? [{ id: group, name: 'Ακαδημία U12', kind: 'academy_group', active_players: 2 }] : [] });
    }
    if (url.pathname !== '/api/admin/football/territories' || url.searchParams.get('organization_id') !== owner)
      return json({ code: 'isolated_backend_unavailable' }, 503);
    if (req.method() === 'GET') return json(directory(seasons, drafts));
    assert.equal(req.method(), 'POST');
    const body = req.postDataJSON();
    assert.equal(body.kind, 'match_draft');
    assert.equal(body.data.group_id, group);
    assert.equal(body.data.location_id, location);
    assert.equal(body.data.scope_id, scope);
    assert.ok(!Object.hasOwn(body.data, 'season_name'), 'The client sends a selection ID, not a season name');
    requests.push(body.data);
    const draftId = id(100 + requests.length);
    const season = seasons?.find(row => row.id === body.data.season_id);
    drafts.push({ ...body.data, id: draftId, academy_group_id: group,
      academy_location_id: location, club_team_id: null, organization_id: owner, status: 'draft',
      season_name: season?.name, publication: null });
    if (withdrawAfterNextCreate) {
      seasons = seasons.filter(row => row.id !== published[0].id);
      withdrawAfterNextCreate = false;
    }
    return json({ kind: 'match_draft', organization_id: owner, id: draftId }, 201);
  });
  const visit = path => page.goto(origin + path, { waitUntil: 'domcontentloaded' });
  const territoryPath = '/admin/territories?organization_id=' + owner + '&location_id=' + location + '&tab=matches';
  await visit(territoryPath);
  const territory = page.getByRole('region', { name: 'Πρόχειροι αγώνες' }).locator('form');
  await territory.waitFor();
  const territorySeason = territory.getByLabel('Σεζόν αγώνα');
  assert.equal(await territorySeason.inputValue(), '');
  await territory.getByLabel('Τμήμα της τοποθεσίας').selectOption(group);
  await territory.getByLabel('Αντίπαλος').selectOption(opponent);
  await territory.getByLabel('Γήπεδο αγώνα').selectOption(field);
  await territory.getByLabel('Ημερομηνία').fill('2026-10-10');
  await territorySeason.selectOption(published[1].id);
  await territory.getByLabel('Τύπος αγώνα').selectOption('official');
  await territory.getByLabel('Εντός έδρας').uncheck();
  await territory.getByRole('button', { name: 'Αποθήκευση προχείρου' }).click();
  const territoryDraft = page.getByRole('region', { name: 'Πρόχειροι αγώνες' }).locator('li').filter({ hasText: '2026-10-10' });
  await territoryDraft.waitFor();
  assert.match(await territoryDraft.innerText(), /2026\/27/);
  assert.deepEqual([requests[0].season_id, requests[0].match_type, requests[0].home_game], ['s26', 'official', false]);

  await visit(groupPath);
  const panel = page.getByTestId('admin-group-match-drafts');
  const form = panel.getByTestId('admin-group-match-form');
  const picker = form.getByLabel('Σεζόν αγώνα');
  const openGroupForm = async () => {
    await panel.getByTestId('admin-group-new-match').click();
    await form.waitFor();
  };
  await openGroupForm();
  assert.equal(await picker.inputValue(), '');
  await fillGroupDraft(form, '2026-10-11');
  await picker.selectOption(published[0].id);
  await form.getByLabel('Έδρα').selectOption('away');
  await form.getByLabel('Τύπος αγώνα').selectOption('official');
  const artifacts = process.env.LEFTERIA_UI_ARTIFACTS;
  if (artifacts && page.viewportSize().width === 1440) {
    await mkdir(artifacts, { recursive: true });
    await page.evaluate(() => document.fonts.ready);
    await picker.focus();
    await form.evaluate(node => node.scrollIntoView({ block: 'center', behavior: 'instant' }));
    assert.ok(await form.evaluate(node => {
      const box = node.getBoundingClientRect();
      return node.contains(document.elementFromPoint(box.x + 20, box.y + 12));
    }), 'The fixed management header must leave the group and ground side visible in the captured form');
    const box = await form.boundingBox();
    const margin = 12;
    const clip = { x: box.x - margin, y: box.y - margin, width: box.width + margin * 2, height: box.height + margin * 2 };
    await page.screenshot({ path: join(artifacts, 'native-academy-match-season.png'), clip, animations: 'disabled' });
  }
  await form.getByRole('button', { name: 'Αποθήκευση ιδιωτικού προχείρου' }).click();
  const groupDraft = panel.getByTestId('admin-group-private-drafts').locator('li').filter({ hasText: '2026-10-11' });
  await groupDraft.waitFor();
  assert.match(await groupDraft.innerText(), /Σεζόν καλοκαιριού/);
  assert.deepEqual([requests[1].season_id, requests[1].home_game, requests[1].match_type], [published[0].id, false, 'official']);

  await openGroupForm();
  const queue = panel.getByTestId('admin-bulk-match-queue');
  const add = form.getByRole('button', { name: 'Προσθήκη στη λίστα αγώνων' });
  const enqueue = async (date, selected) => {
    await fillGroupDraft(form, date);
    await picker.selectOption(selected);
    await add.click();
  };
  await enqueue('2026-10-12', 's26');
  await enqueue('2026-10-13', published[0].id);
  assert.equal(await queue.locator('li').count(), 2);
  assert.match(await queue.locator('li').first().innerText(), /2026\/27/);
  assert.match(await queue.locator('li').last().innerText(), /Σεζόν καλοκαιριού/);
  await queue.getByRole('checkbox').check();
  await queue.getByRole('button', { name: 'Δημιουργία 2 αγώνων' }).click();
  await panel.getByTestId('admin-group-private-drafts').getByText('2026-10-13', { exact: false }).waitFor();
  assert.deepEqual(requests.slice(2, 4).map(row => row.season_id), ['s26', published[0].id]);

  // The second choice disappears after the first queued match was saved.
  await openGroupForm();
  await enqueue('2026-10-15', 's26');
  await enqueue('2026-10-16', published[0].id);
  withdrawAfterNextCreate = true;
  await queue.getByRole('checkbox').check();
  await queue.getByRole('button', { name: 'Δημιουργία 2 αγώνων' }).click();
  await panel.getByRole('alert').filter({ hasText: 'Η σεζόν αγώνα δεν είναι πλέον διαθέσιμη' }).waitFor();
  // The alert survives the directory reload, but the queue is hidden until
  // the refreshed directory confirms both the save and current write access.
  await panel.getByTestId('admin-group-private-drafts').getByText('2026-10-15', { exact: false }).waitFor();
  assert.equal(requests.length, 5);
  assert.equal(requests[4].match_date, '2026-10-15');
  assert.equal(await queue.locator('li').count(), 1);
  assert.match(await queue.locator('li').innerText(), /2026-10-16/);
  assert.match(await queue.locator('li').innerText(), /Μη διαθέσιμη σεζόν/);

  // Old servers return no season directory. The legacy draft form must still submit.
  seasons = undefined;
  await visit(groupPath);
  await openGroupForm();
  await fillGroupDraft(form, '2026-10-14');
  await form.getByRole('button', { name: 'Αποθήκευση ιδιωτικού προχείρου' }).click();
  await panel.getByTestId('admin-group-private-drafts').getByText('2026-10-14', { exact: false }).waitFor();
  assert.equal(requests.length, 6);
  assert.equal(Object.hasOwn(requests[5], 'season_id'), false);
  assert.deepEqual(errors, []);
}
