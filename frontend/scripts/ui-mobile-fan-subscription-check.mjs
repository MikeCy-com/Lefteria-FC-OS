import assert from 'node:assert/strict';

const academy = 'lefteria_fc_academy';
const club = 'lefteria_fc';
const id = '11111111-1111-4111-8111-111111111111';
const fan = {id, phone: '+35799123456', role: 'fan', name: 'Synthetic Hub Fan',
  platform: 'Web/PWA', created_at: '2026-01-01T00:00:00Z', last_login: '2026-01-01T00:00:00Z',
  available_roles: ['fan'], current_role_available: true, avatar_url: null,
  team_id: null, linked_player_ids: [], academy_group_ids: []};

export async function verifyFanSubscriptions(browser, origin, viewports, results, failures) {
  for (const viewport of viewports) {
    const context = await browser.newContext({viewport: {width: viewport.width, height: viewport.height},
      locale: 'el-GR', colorScheme: 'dark', reducedMotion: 'reduce'});
    const scopes = {[academy]: 'none', [club]: 'none'};
    const reads = [], writes = [], errors = [];
    const before = new Date(Date.now() - 86400000).toISOString();
    const after = new Date(Date.now() + 7 * 86400000).toISOString();
    try {
      await context.addInitScript(() => localStorage.setItem('mobile_token', 'synthetic-fan-hub'));
      await context.route('**/api/mobile/**', async route => {
        const request = route.request(), url = new URL(request.url());
        if (request.headers().authorization !== 'Bearer synthetic-fan-hub')
          return route.fulfill({status: 401, json: {}});
        const owner = url.searchParams.get('organization_id'), audience = url.searchParams.get('audience');
        const json = value => route.fulfill({json: value, headers: {'Cache-Control': 'no-store'}});
        if (request.method() === 'POST') writes.push({path: url.pathname, body: request.postDataJSON()});
        if (url.pathname === '/api/mobile/auth/me') return json(fan);
        if (url.pathname === '/api/mobile/hub/fan-subscription') {
          const scope = scopes[owner], active = scope === 'parent' || scope === 'player';
          return json({organization_id: owner, status: active ? 'active' : scope,
            audience_parent: scope === 'parent', audience_player: scope === 'player',
            expires_at: active ? after : null, checkout_url: null});
        }
        if (url.pathname === '/api/mobile/hub/fan-subscription/plans')
          return json({organization_id: owner, plans: owner === academy ? [
            {track: 'player', monthly_price_cents: 1200, currency: 'EUR', duration_days: 30}
          ] : []});
        if (url.pathname === '/api/mobile/hub/training-enrollment')
          return json({status: 'not_started', created: false});
        if (url.pathname === '/api/mobile/hub/fan-learning/next') {
          reads.push({owner, audience});
          return json({organization_id: owner, audience, next: {id,
            revision_id: '22222222-2222-4222-8222-222222222222', organization_id: owner, audience,
            title: 'Fixture ' + audience + ' lesson', body: 'Synthetic approved lesson.', published_at: before}});
        }
        if (url.pathname === '/api/mobile/hub/fan-learning/schedule') {
          const body = request.postDataJSON();
          return json({...body, started_at: before, next_due_at: after, cadence_days: 7});
        }
        if (url.pathname === '/api/mobile/hub/fan-learning/deliveries')
          return json({organization_id: owner, audience, items: []});
        return route.fulfill({status: 503, json: {}});
      });
      const page = await context.newPage();
      page.setDefaultTimeout(10000);
      page.on('pageerror', error => errors.push(error.message));
      await page.goto(origin + '/app?tab=gamehub');
      const games = page.getByTestId('mobile-gamehub');
      await games.waitFor();
      assert.equal(await games.getByRole('button', {name: 'Συνδρομές και μαθήματα φιλάθλων'}).count(), 0,
        'School must not remain duplicated inside Games');
      await page.getByTestId('mobile-profile').click();
      await page.waitForURL(url => url.searchParams.get('tab') === 'profile');
      await page.getByRole('main').getByRole('button', {name: 'Ενότητες συλλόγου', exact: true}).click();
      const school = page.getByTestId('mobile-more-workspace').locator('[data-directory-group="learning"]');
      await school.getByRole('heading', {name: 'Σχολή Ποδοσφαίρου', exact: true}).waitFor();
      await school.getByRole('button', {name: 'Εκπαίδευση & συνδρομές', exact: true}).click();
      await page.waitForURL(url => url.searchParams.get('tab') === 'hub');
      const hub = page.getByTestId('fan-payabl-verified-hub');
      const track = hub.getByRole('combobox');
      await track.waitFor();
      assert.deepEqual(await track.locator('option').evaluateAll(options => options.map(option => option.value)), ['player']);
      assert.equal(await hub.locator('input[type=date]').count(), 0);
      await hub.getByRole('button', {name: 'Lefteria FC', exact: true}).click();
      await hub.getByText('Για συνδρομή παίκτη', {exact: false}).waitFor();
      await hub.getByText('Δεν υπάρχει διαθέσιμο πρόγραμμα', {exact: false}).waitFor();
      assert.equal(await track.count(), 0);

      scopes[academy] = 'player';
      await hub.getByRole('button', {name: 'Ακαδημία', exact: true}).click();
      await hub.getByRole('button', {name: 'Άνοιγμα προπόνησης και τάξης'}).click();
      await page.getByTestId('training-hub-workspace').getByRole('button', {name: 'Έναρξη μάθησης'}).waitFor();
      assert.deepEqual(reads, []);
      assert.deepEqual(writes, [], 'A fresh Academy player must reach training without starting a legacy schedule');

      scopes[academy] = 'parent';
      await page.getByRole('button', {name: 'Προηγούμενο HUB'}).click();
      await hub.getByRole('heading', {name: 'Fixture parent lesson'}).waitFor();
      await hub.getByTestId('fan-personal-weekly-schedule').waitFor();
      assert.equal(await hub.getByRole('button', {name: 'Άνοιγμα προπόνησης και τάξης'}).count(), 0);
      assert.deepEqual(reads, [{owner: academy, audience: 'parent'}]);
      assert.deepEqual(writes, [{path: '/api/mobile/hub/fan-learning/schedule',
        body: {organization_id: academy, audience: 'parent'}}]);

      scopes[club] = 'age_review_required';
      await hub.getByRole('button', {name: 'Lefteria FC', exact: true}).click();
      await hub.getByText('Για πρόσβαση στη συνδρομή χρειάζεται επαλήθευση', {exact: false}).waitFor();
      assert.equal(await hub.getByRole('heading', {name: 'Fixture parent lesson'}).count(), 0);
      assert.equal(await hub.getByTestId('fan-personal-weekly-schedule').count(), 0);
      assert.equal(await hub.getByRole('link').count(), 0);
      assert.equal(await hub.getByRole('combobox').count(), 0);
      assert.equal(writes.length, 1);
      assert.deepEqual(errors, []);
      results.push({kind: 'synthetic-fan-subscriptions', viewport: viewport.name,
        route: '/app?tab=hub', parentScheduleWrites: writes.length, paymentWrites: 0});
    } catch (error) {
      failures.push('Fan subscriptions ' + viewport.name + ': ' + (error.stack || error.message));
    } finally { await context.close(); }
  }
}
