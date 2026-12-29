import {useFanComponentFixture} from './ui-fan-component-fixture.mjs';
import assert from 'node:assert/strict';

async function useGuestOtp(page, role, beforeRoleChoice) {
  await page.getByTestId('phone-input').fill('99 123456');
  await page.getByTestId('request-otp-btn').click();
  await page.getByTestId('otp-input').fill('612349');
  await page.getByTestId('verify-otp-btn').click();
  const choice = page.getByTestId('role-intent-' + role);
  await choice.waitFor();
  assert.match(await choice.innerText(), role === 'fan' ? /Πρόσβαση/ : /αρχική/);
  beforeRoleChoice();
  await choice.click();
}

export async function verifyGuestMatchEngagement(browser, origin, width, { scheduled, completed, academy, setScheduledPublished, referencePath }) {
  const viewport = { width, height: width === 390 ? 844 : 900 };
  const cases = [
    { fixture: scheduled, role: 'fan' },
    { fixture: completed, role: 'fan' },
    { fixture: scheduled, role: 'parent' },
    { fixture: scheduled, role: 'fan', withdrawn: true }
  ];
  for (const { fixture, role, withdrawn } of cases) {
    const context = await browser.newContext({ viewport, locale: 'el-GR', serviceWorkers:'block' });
    const publicPath = '/app?tab=matches&match=' + fixture.public_slug;
    const loginPath = '/app/login?return_tab=matches&return_match=' + fixture.public_slug;
    const privateBeforeLogin = [], engagement = [], calendarReads = [], pageErrors = [];
    const token = 'synthetic-guest-to-match';
    let switches = 0;
    let signedIn = false;
    const identity = {
      id: '11111111-1111-4111-8111-111111111111', phone: '+35799123456', role, name: 'Fixture role',
      platform: 'Web/PWA', created_at: '2026-01-01T00:00:00Z', available_roles: ['parent', 'fan'],
      current_role_available: true, team_id: null, avatar_url: null, academy_group_ids: [], linked_player_ids: []
    };
    try {
      await context.route('**/*', route => new URL(route.request().url()).origin === origin ? route.continue() : route.abort());
      await context.route('**/api/mobile/**', route => {
        const request = route.request(), url = new URL(request.url());
        const reply = json => route.fulfill({ json });
        if (url.pathname === '/api/mobile/auth/request-otp')
          return reply({ phone: identity.phone, role_detected: null, expires_in: 300, message: 'fixture' });
        if (url.pathname === '/api/mobile/auth/verify-otp') {
          if (request.postDataJSON().role === role) {
            signedIn = true;
            return reply({ token, user: identity, role, available_roles: identity.available_roles });
          }
          return reply({ multi_role: true, phone: identity.phone, identities: [
            { role: 'parent', name: 'Fixture parent' }, { role: 'fan', name: 'Fixture fan' }
          ] });
        }
        if (!signedIn || request.headers().authorization !== 'Bearer ' + token) {
          privateBeforeLogin.push(url.pathname);
          return route.fulfill({ status: 401, json: { detail: 'No verified role' } });
        }
        if (url.pathname === '/api/mobile/auth/me') return reply(identity);
        if (url.pathname === '/api/mobile/auth/switch-role') {
          switches++;
          return route.fulfill({ status: 403, json: {} });
        }
        if (url.pathname.startsWith('/api/mobile/calendar')) {
          calendarReads.push(url.pathname);
          return route.fulfill({ status: 503, json: { detail: 'Isolated calendar unavailable' } });
        }
        if (url.pathname === '/api/mobile/predictions/upcoming') {
          engagement.push({ method: request.method(), id: url.searchParams.get('fixture_id'), kind: 'guess' });
          return reply([{ fixture_id: fixture.id, organization_id: fixture.organization_id, home_team: fixture.home_team,
            away_team: fixture.away_team, match_date: fixture.match_date, match_time: fixture.match_time,
            venue: fixture.venue, competition: fixture.competition, locked: fixture === completed, my_prediction: { home_score: 2, away_score: 1 }
          }]);
        }
        if (url.pathname === '/api/mobile/predictions') {
          engagement.push({ method: request.method(), body: request.postDataJSON() });
          return reply({ ok: true });
        }
        if (url.pathname.endsWith('/mvp')) {
          const candidate = 'test-player';
          engagement.push({ method: request.method(), id: url.pathname.split('/').at(-2),
            ...(request.method() === 'POST' ? { body: request.postDataJSON() } : {}) });
          return reply({ fixture_id: fixture.id, players: [{ id: candidate, name: 'Fixture candidate' }],
            voting_open: true, closes_at: '2095-10-14T12:00:00Z', my_vote_player_id: request.method() === 'POST' ? candidate : null,
            total_votes: request.method() === 'POST' ? 1 : 0, winner: null });
        }
        return reply({});
      });
      const page = await context.newPage();
      page.on('pageerror', error => pageErrors.push(error.message));
      await page.goto(origin + '/match/' + fixture.public_slug);
      const web = page.getByTestId('public-match-fan-entry');
      assert.equal(await web.getAttribute('href'), publicPath);
      await web.click();
      await page.waitForURL(origin+publicPath);
      await page.getByTestId('mobile-guest-app').waitFor();
      await page.getByTestId('public-match-detail').getByText(fixture.venue,{exact:false}).waitFor();
      assert.equal(await page.getByTestId('guest-match-sign-in').count(),0);
      assert.deepEqual(engagement,[]);
      // The public OS detail has no social actions. Exercise the reference CTA
      // separately and check that its link opens the real OS sign-in screen.
      await page.goto(origin+referencePath+'?tab=matches&match='+fixture.public_slug);
      const guest = page.getByTestId('guest-match-sign-in');
      assert.equal(await guest.getAttribute('href'), loginPath);
      await guest.click();
      const intent = page.getByTestId('login-intended-tab');
      await intent.getByText(fixture.home_team, { exact: false }).first().waitFor();
      assert.ok((await intent.innerText()).includes(fixture.away_team));
      if (role === 'parent') {
        assert.equal(await page.getByTestId('fan-register-link').count(),0);
        const back=page.getByTestId('continue-as-guest');
        assert.equal(await back.getAttribute('href'),publicPath);
        await back.click();
        await page.getByTestId('public-match-detail').waitFor();
        await page.goto(origin+loginPath);
        await intent.getByText(fixture.home_team,{exact:false}).first().waitFor();
      }
      await useGuestOtp(page, role, () => { if (withdrawn) setScheduledPublished(false); });
      await page.waitForURL(url => url.pathname + url.search === (role === 'fan' ? publicPath : '/app'));
      await page.locator('[data-mobile-role="' + role + '"]').waitFor();
      if (withdrawn) {
        await page.getByTestId('public-match-unavailable').waitFor();
        assert.deepEqual(engagement, []);
      } else if (role === 'fan') {
        await page.getByTestId('public-match-detail').waitFor();
        assert.equal(await page.getByTestId('fan-score-guess').count(),0);
        assert.equal(await page.getByTestId('fan-match-mvp').count(),0);
        assert.deepEqual(engagement,[]);
        await useFanComponentFixture(page,origin);
        await page.reload();
        const initialRead = [{ method: 'GET', id: fixture.id, kind: 'guess' }];
        if (fixture === completed) {
          const ballot = page.getByTestId('fan-match-mvp');
          const button = ballot.getByRole('button', { name: 'Fixture candidate' });
          await button.waitFor();
          const receipt = page.getByTestId('fan-match-saved-prediction');
          await receipt.waitFor();
          assert.match(await receipt.innerText(), /2\s*[–−-]\s*1/);
          assert.deepEqual(engagement.filter(row => row.kind === 'guess'), initialRead);
          assert.deepEqual(engagement.filter(row => !row.kind), [{ method: 'GET', id: fixture.id }]);
          await button.click();
          await ballot.getByRole('status').waitFor();
          assert.equal(await button.getAttribute('aria-pressed'), 'true');
          assert.deepEqual(engagement.filter(row=>row.method==='POST'), [{ method: 'POST', id: fixture.id, body: { player_id: 'test-player' } }]);
        } else {
          const guess = page.getByTestId('fan-score-guess');
          const home = guess.getByRole('spinbutton',{name:'Γκολ · '+fixture.home_team,exact:true});
          assert.equal(await home.inputValue(), '2');
          assert.deepEqual(engagement, initialRead);
          await home.fill('3');
          await guess.getByRole('button', { name: 'Ενημέρωση πρόβλεψης' }).click();
          await guess.getByRole('status').waitFor();
          assert.deepEqual(engagement, [...initialRead, { method: 'POST', body: { fixture_id: fixture.id, home_score: 3, away_score: 1 } }]);
        }
      } else {
        // On a later public website visit an existing member can still read the advertised fixture.
        await page.goto(origin + '/match/' + fixture.public_slug);
        const before = calendarReads.length;
        await page.getByTestId('public-match-fan-entry').click();
        await page.locator('[data-mobile-role="parent"]').waitFor();
        const detail = page.getByTestId('public-match-detail');
        await detail.getByText(fixture.venue, { exact: false }).waitFor();
        assert.equal(await page.getByTestId('mobile-calendar').count(), 0);
        assert.equal(calendarReads.length, before, 'Public links must not open the member calendar');
        assert.equal(await page.getByTestId('guest-match-sign-in').count(), 0);
        assert.equal(await page.getByTestId('fan-score-guess').count(), 0);
        assert.equal(await page.getByTestId('fan-match-mvp').count(), 0);
        assert.equal(await page.getByTestId('fan-match-saved-prediction').count(), 0);
        assert.deepEqual(engagement, []);
        await page.getByTestId('member-public-match-back').click();
        await page.waitForURL(url => url.pathname === '/app' && url.search === '?tab=matches');
        await page.getByTestId('mobile-calendar').waitFor();
        await page.goto(origin + '/app/match/' + fixture.id);
        await page.getByTestId('mobile-calendar').waitFor();
        assert.equal(await detail.count(), 0);
        await page.goto(origin + publicPath);
        await page.locator('[data-mobile-role="parent"]').waitFor();
        await detail.waitFor();
        assert.equal(switches, 0);
        assert.equal(await page.locator('[data-testid="role-switcher"],[data-testid^="switch-role-"]').count(),0);
        assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-role'),'parent');
        assert.equal(new URL(page.url()).pathname + new URL(page.url()).search, publicPath);
        assert.deepEqual(engagement, []);
      }
      assert.equal(switches,0);
      assert.deepEqual(privateBeforeLogin, []);
      assert.deepEqual(pageErrors, []);
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1));
    } finally {
      if (withdrawn) setScheduledPublished(true);
      await context.close();
    }
  }
  const page = await browser.newPage({ viewport, locale: 'el-GR' });
  try {
    await page.goto(origin + '/match/' + academy.public_slug);
    await page.getByTestId('public-match-detail').waitFor();
    assert.equal(await page.getByTestId('public-match-fan-entry').count(), 0);
    await page.getByTestId('public-match-app-entry').click();
    await page.waitForURL(url=>url.pathname==='/app' && url.searchParams.get('match')===academy.public_slug &&
      url.searchParams.get('organization_id')===academy.organization_id);
    await page.getByTestId('public-match-detail').waitFor();
    assert.equal(await page.getByTestId('guest-match-sign-in').count(), 0);
    await page.getByTestId('public-match-back').click();
    await page.waitForURL(url=>url.pathname==='/app' && url.searchParams.get('tab')==='matches' &&
      url.searchParams.get('organization_id')===academy.organization_id && !url.searchParams.has('match'));
    const owner=page.getByRole('navigation',{name:'Ποδόσφαιρο ανά τμήμα',exact:true});
    assert.equal(await owner.getByRole('link',{name:'Ακαδημία'}).getAttribute('aria-current'),'true');
    await owner.getByRole('link',{name:'ΛΕΥΤΕΡΙΑ FC'}).click();
    await page.waitForURL(url=>url.search==='?tab=matches');
    assert.equal(await owner.getByRole('link',{name:'ΛΕΥΤΕΡΙΑ FC'}).getAttribute('aria-current'),'true');
    await page.getByRole('navigation',{name:'Ποδόσφαιρο',exact:true}).getByText('Πρόγραμμα').click();
    await page.waitForURL(url=>url.search==='?tab=fixtures');
    await owner.getByRole('link',{name:'Ακαδημία'}).click();
    await page.waitForURL(url=>url.searchParams.get('tab')==='fixtures' && url.searchParams.get('organization_id')===academy.organization_id);
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
    for (const query of [
      'return_match=' + academy.public_slug, 'return_match=' + scheduled.id, 'return_match=historic-match-alias',
      'return_match=withdrawn-fixture', 'return_match=' + scheduled.public_slug + '&return_match=' + completed.public_slug
    ]) {
      await page.goto(origin + '/app/login?return_tab=matches&' + query);
      await page.getByTestId('phone-input').waitFor();
      assert.equal(await page.getByTestId('login-intended-tab').count(), 0, query);
    }
  } finally { await page.close(); }
}
