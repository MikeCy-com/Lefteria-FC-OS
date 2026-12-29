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
    const reads = [], writes = [], errors = [], paymentRequests = [], popups = [], departures = [];
    const hostedFixture = 'https://sandbox.payabl.com/synthetic-pending-checkout';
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
            expires_at: active ? after : null, checkout_url: scope === 'pending' ? hostedFixture : null});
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
      await context.route(/^https:\/\/(?:pay4\.)?sandbox\.payabl\.com(?:\/|$)/, route => {
        paymentRequests.push(route.request().url());
        return route.abort();
      });
      const page = await context.newPage();
      context.on('page', extra => popups.push(extra));
      page.on('framenavigated', frame => {
        if (frame === page.mainFrame()) {
          const url = new URL(frame.url());
          if (url.origin !== origin || url.pathname !== '/app') departures.push(frame.url());
        }
      });
      page.setDefaultTimeout(10000);
      page.on('pageerror', error => errors.push(error.message));
      await page.goto(origin + '/app?tab=gamehub');
      await page.getByRole('heading', {name: /^Καλώς ήρθες,/}).waitFor();
      assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-tab'), 'home');
      assert.equal(await page.getByTestId('mobile-gamehub').count(), 0, 'Games are unavailable inside the club app');
      assert.equal(await page.getByTestId('bottom-tab-gamehub').count(), 0);
      await page.getByTestId('mobile-profile').click();
      await page.waitForURL(url => url.searchParams.get('tab') === 'profile');
      await page.getByRole('main').getByRole('button', {name: 'Ενότητες συλλόγου', exact: true}).click();
      const school = page.getByTestId('mobile-more-workspace').locator('[data-directory-group="learning"]');
      await school.getByRole('heading', {name: 'Σχολή Ποδοσφαίρου', exact: true}).waitFor();
      await school.getByTestId('directory-tab-traininghub').click();
      await page.getByTestId('training-hub-workspace').waitFor();
      const subscriptions = page.getByTestId('school-view-hub');
      await subscriptions.click();
      await page.waitForURL(url => url.searchParams.get('tab') === 'hub');
      const hub = page.getByTestId('fan-payabl-verified-hub');
      const track = hub.getByRole('combobox');
      await track.waitFor();
      assert.deepEqual(await track.locator('option').evaluateAll(options => options.map(option => option.value)), ['player']);
      assert.equal(await hub.locator('input[type=date]').count(), 0);
      await hub.getByTestId('fan-in-app-checkout-unavailable').waitFor();
      assert.match(await hub.getByTestId('fan-exact-plan-price').innerText(), /12\.00/);
      const hubUrl = page.url();
      async function assertNoCheckout() {
        assert.equal(await hub.locator('a[href*="payabl"]').count(), 0);
        assert.equal(await hub.getByRole('button', {name: /Payabl|Συνέχεια στην ασφαλή/i}).count(), 0);
        assert.equal(await hub.locator('input[type=email]').count(), 0);
        assert.equal(await hub.getByRole('button', {name: 'Άνοιγμα προπόνησης και τάξης'}).count(), 0);
        assert.equal(page.url(), hubUrl);
        assert.equal(context.pages().length, 1);
        assert.deepEqual(paymentRequests, []);
        assert.deepEqual(popups, []);
        assert.deepEqual(departures, []);
        assert.deepEqual(reads, []);
        assert.deepEqual(writes, []);
      }
      await assertNoCheckout();
      scopes[academy] = 'pending';
      await hub.getByRole('button', {name: 'Ανανέωση κατάστασης', exact: true}).click();
      await hub.getByTestId('fan-in-app-payment-pending').waitFor();
      assert.match(await hub.getByTestId('fan-in-app-payment-pending').innerText(), /δεν είναι ακόμη διαθέσιμη/);
      assert.equal(await track.count(), 0, 'Pending payment cannot start another subscription');
      await assertNoCheckout();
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
      await subscriptions.click();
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
      assert.deepEqual(paymentRequests, []);
      assert.deepEqual(popups, []);
      assert.deepEqual(departures, []);
      results.push({kind: 'synthetic-fan-subscriptions', viewport: viewport.name,
        route: '/app?tab=hub', parentScheduleWrites: writes.length,
        paymentWrites: writes.filter(write => write.path === '/api/mobile/hub/fan-subscription/checkout').length,
        checks: ['no-checkout-for-new-subscription','pending-hosted-url-not-opened','verified-entitlements-preserved']});
    } catch (error) {
      failures.push('Fan subscriptions ' + viewport.name + ': ' + (error.stack || error.message));
    } finally { await context.close(); }
  }
}
