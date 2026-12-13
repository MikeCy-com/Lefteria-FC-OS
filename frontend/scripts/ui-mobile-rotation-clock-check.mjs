import assert from 'node:assert/strict';
import {planGrassrootsRotation} from '../src/lib/mobile/match-timing.ts';

export async function verifyRotationClock(browser, origin, viewports, results, failures) {
  for (const viewport of viewports) {
    const context = await browser.newContext({viewport: {width: viewport.width, height: viewport.height},
      locale: 'el-GR', timezoneId: 'Asia/Nicosia', reducedMotion: 'reduce'});
    const owner = 'lefteria_fc_academy', match = 'rotation-browser-test';
    const eventPath = '/api/mobile/calendar/match/' + match, draftPath = eventPath + '-draft';
    const token = 'synthetic-match-clock', identity = '11111111-1111-4111-8111-111111111111';
    const today = new Intl.DateTimeFormat('en-CA', {timeZone: 'Asia/Nicosia',
      year: 'numeric', month: '2-digit', day: '2-digit'}).format(new Date());
    const players = [...'ABCDEF'].map((id, index) => ({id, name: 'Δοκιμή ' + id, number: index + 1}));
    const ids = players.map(p => p.id);
    const workspace = {match_id: match, organization_id: owner, host_id: 'fixture-group', mode: 'grassroots',
      version: 2, state: 'selected', completed: false, roster_stale: false, review_reason: '', rotation_note: '',
      roster: players.map((p, i) => ({player_id: p.id, name: p.name, number: p.number, position: null,
        last_assignment: null, starts: 0, reserves: 0, rotation_rank: i + 1})),
      squad: ids.map((id, i) => ({player_id: id, assignment: i < 5 ? 'starter' : 'reserve', position: null})),
      statistics: [], timing: {frozen: true, settings_version: 1, duration_minutes: 1, players_on_field: 5, attendance_ids: ids}};
    const draft = {...workspace, match_id: match+'-draft', state: 'draft', version: 0, squad: [],
      timing:{...workspace.timing, frozen:false, attendance_ids:null},
      roster:workspace.roster.map((p,i)=>({...p,last_assignment:i===5?'reserve':'starter',
        starts:i===5?0:1,reserves:i===5?1:0,rotation_rank:[6,2,3,4,5,1][i]}))};
    const selectionWrites = [];
    const periods = planGrassrootsRotation(1, 5, ids).periods;
    const actions = [], watchActions = [], pageErrors = [], unexpectedWrites = [];
    const typingWatchCode = Promise.withResolvers();
    let paired = false;
    const finishing = Promise.withResolvers();
    let status = 'ready', version = 2, step = 0, elapsed = 0, runningSince = 0;
    const seconds = () => Math.min(60, elapsed + (status === 'running' ? Math.floor((Date.now() - runningSince) / 1000) : 0));
    try {
      await context.addInitScript(token => localStorage.setItem('mobile_token', token), token);
      await context.route('**/api/mobile/**', async route => {
        const request = route.request(), url = new URL(request.url());
        if (request.headers().authorization !== 'Bearer ' + token) return route.fulfill({status: 401, json: {}});
        const json = data => route.fulfill({json: data, headers: {'Cache-Control': 'no-store'}});
        if (url.pathname === '/api/mobile/auth/me') return json({id: identity, phone: '+35799123456', role: 'coach',
          name: 'Synthetic Rotation Coach', platform: 'Web/PWA', created_at: '2026-01-01T00:00:00Z',
          last_login: '2026-01-01T00:00:00Z', available_roles: ['coach'], current_role_available: true,
          avatar_url: null, team_id: null, academy_group_ids: ['fixture-group'], linked_player_ids: []});
        if ([eventPath,draftPath].includes(url.pathname) && request.method() === 'GET') return json({
          identity_id: identity, role: 'coach', time_zone: 'Asia/Nicosia', organization_id: owner, selected_player_id: null, players: [],
          item: {id: url.pathname===draftPath?draft.match_id:match, kind: 'match', event_type: 'match', title: 'Δοκιμή αγώνα', organization_id: owner,
            date: today, end_date: today, start_time: '14:00', status: 'scheduled', is_cancelled: false, responses: []}});
        if (url.pathname === draftPath + '/workspace') {
          if (request.method() === 'GET') return json(draft);
          const command = request.postDataJSON();
          selectionWrites.push(command);
          if (command.action !== 'select_squad' || command.expected_version !== 0)
            return route.fulfill({status:409,json:{}});
          draft.version = 1; draft.state = 'selected'; draft.squad = command.squad;
          return json(draft);
        }
        if (url.pathname === eventPath + '/workspace' && request.method() === 'GET') return json(workspace);
        if (url.pathname === eventPath + '/rotation-watch' && request.method() === 'POST') {
          const command = request.postDataJSON();
          watchActions.push(command);
          if (command.action === 'status') await typingWatchCode.promise;
          if (command.action === 'pair' && status === 'ready' && command.code === '1a2b3c4d5e6f708192a3b4c5') paired = true;
          else if (command.action !== 'status') return route.fulfill({status:409,json:{}});
          return json({paired, expires_at:paired?new Date(Date.now()+3_600_000).toISOString():null});
        }
        if (url.pathname === eventPath + '/rotation-clock' && request.method() === 'POST') {
          const command = request.postDataJSON();
          if (command.action !== 'read') {
            actions.push(command);
            if (command.version !== version) return route.fulfill({status: 409, json: {}});
            if (command.action === 'start' && status === 'ready') { status = 'running'; runningSince = Date.now(); }
            else if (command.action === 'pause' && status === 'running') { elapsed = seconds(); status = 'paused'; }
            else if (command.action === 'resume' && status === 'paused') {
              // Resume one second before the substitution for a deterministic short browser run.
              elapsed = periods[1].start_seconds - 1; status = 'running'; runningSince = Date.now();
            } else if (command.action === 'confirm' && status === 'running' && command.step === step + 1 &&
                       seconds() >= periods[step + 1].start_seconds) { step++; }
            else if (command.action === 'finish' && status !== 'ready' && status !== 'finished') {
              await finishing.promise;
              elapsed = seconds(); status = 'finished';
            }
            else return route.fulfill({status: 409, json: {}});
            version++;
          }
          return json({status, version, confirmed_step: step, elapsed_seconds: seconds(), duration_seconds: 60,
            server_time: new Date().toISOString(), periods, players});
        }
        if (request.method() !== 'GET' && !(url.pathname === eventPath + '/rotation-alerts' && request.postDataJSON()?.operation === 'read'))
          unexpectedWrites.push(url.pathname);
        return route.fulfill({status: 503, json: {}});
      });
      const page = await context.newPage();
      page.setDefaultTimeout(10000);
      page.on('pageerror', error => pageErrors.push(error.message));
      const openWorkspace = async () => page.getByRole('button', {name: /Αποστολή, εναλλαγές/}).click();
      await page.goto(origin + '/app/match/' + draft.match_id);
      await openWorkspace();
      const auto = page.getByRole('checkbox', {name:'Αυτόματη επιλογή αρχικής ομάδας'});
      await auto.waitFor();
      assert.equal(await auto.isChecked(), true);
      const search = page.getByLabel('Αναζήτηση παικτών');
      await search.fill('δοκιμη a');
      assert.equal(await page.getByRole('checkbox', {name:/Στην αποστολή · /}).count(),1);
      await search.fill('#2');
      await page.getByRole('checkbox', {name:/Στην αποστολή · Δοκιμή B/}).waitFor();
      await search.fill('xyz');
      await page.getByText('Δεν βρέθηκαν παίκτες.').waitFor();
      await page.getByRole('button',{name:'Καθαρισμός αναζήτησης',exact:true}).click();
      assert.equal(await search.evaluate(el=>document.activeElement===el),true);
      for (const p of players) {
        await page.getByRole('checkbox',{name:new RegExp('Στην αποστολή · '+p.name)}).check();
      }
      const onlySelected=page.getByRole('button',{name:/Μόνο αποστολή/});
      await onlySelected.click();
      const last=page.getByRole('checkbox',{name:/Στην αποστολή · Δοκιμή F/});
      // Removing a player immediately removes the checkbox from the filtered list.
      assert.equal(await last.isChecked(),true);
      await last.click();
      await last.waitFor({state:'detached'});
      assert.equal(await last.count(),0);
      await onlySelected.click();
      await last.check();
      const selected = page.getByRole('button',{name:'Επιβεβαίωση αποστολής',exact:true});
      await selected.click();
      await page.getByText('Η ενέργεια αποθηκεύτηκε και επιβεβαιώθηκε από τον διακομιστή.').waitFor();
      assert.equal(selectionWrites.length,1);
      const selection = selectionWrites[0].squad;
      assert.deepEqual(selection.filter(p=>p.assignment==='starter').map(p=>p.player_id),['B','C','D','E','F']);
      assert.deepEqual(selection.filter(p=>p.assignment==='reserve').map(p=>p.player_id),['A']);
      // A notification opens a fresh detail route. The workspace and the clock both load asynchronously.
      await page.goto(origin + '/app/match/' + match + '#rotation-clock-title');
      const clock = page.getByTestId('match-rotation-clock');
      const attendance = page.getByRole('button', {name: /Επιβεβαίωση παρουσιών/});
      await attendance.waitFor();
      assert.equal(await page.getByRole('button', {name:/Αποστολή, εναλλαγές/}).getAttribute('aria-expanded'), 'true');
      await page.waitForFunction(() => {
        const heading = document.getElementById('rotation-clock-title')?.getBoundingClientRect();
        return heading && heading.top >= 0 && heading.bottom <= window.innerHeight;
      });
      await clock.getByText(/Αρχική ομάδα: Δοκιμή A, Δοκιμή B, Δοκιμή C, Δοκιμή D, Δοκιμή E/).waitFor();
      const present=page.getByRole('region',{name:'Παρουσίες αγώνα'});
      await present.getByRole('checkbox').first().uncheck();
      assert.equal(await clock.getByRole('button',{name:'Έναρξη στη σέντρα'}).isDisabled(),true);
      await present.getByRole('button',{name:'Επαναφορά παρουσιών'}).click();
      await clock.getByRole('button',{name:'Ρολόι προπονητή'}).click();
      await clock.getByLabel('Κωδικός από το ρολόι').fill('1A2B 3C4D 5E6F 7081 92A3 B4C5');
      typingWatchCode.resolve();
      await clock.getByRole('button',{name:'Σύνδεση με τον αγώνα'}).click();
      await clock.getByText('Το ρολόι συνδέθηκε για αυτόν τον αγώνα.').waitFor();
      await clock.getByRole('button', {name: 'Έναρξη στη σέντρα'}).click();
      await clock.getByText('Επόμενη αλλαγή · 0:10').waitFor();
      assert.equal(await attendance.count(), 0, 'Confirmed attendance stayed editable after kickoff');
      await clock.getByRole('button', {name: 'Παύση χρονομέτρου'}).click();
      await clock.getByRole('button', {name: 'Συνέχεια χρονομέτρου'}).waitFor();
      assert.equal(await clock.getByRole('button', {name: 'Έγινε η αλλαγή'}).count(), 0);
      await page.reload();
      await clock.getByRole('button', {name: 'Συνέχεια χρονομέτρου'}).click();
      const due = clock.getByRole('status').filter({hasText: 'Ώρα για αλλαγή'});
      await due.waitFor();
      assert.match(await due.innerText(), /Μπαίνουν: Δοκιμή F/);
      assert.match(await due.innerText(), /Βγαίνουν: Δοκιμή E/);
      await clock.getByRole('button', {name: 'Έγινε η αλλαγή'}).click();
      await clock.getByText('Επόμενη αλλαγή · 0:20').waitFor();
      assert.equal(await clock.getByRole('button', {name: 'Έγινε η αλλαγή'}).count(), 0);
      await page.reload();
      await clock.getByText('Επόμενη αλλαγή · 0:20').waitFor();
      await clock.getByRole('button', {name: 'Λήξη αγώνα'}).click();
      const finish = clock.getByRole('button', {name:'Επιβεβαίωση λήξης'});
      const back = clock.getByRole('button', {name:'Επιστροφή',exact:true});
      await back.waitFor();
      assert.ok(await back.evaluate(el => document.activeElement===el));
      // A paired watch confirms a substitution while the coach is deciding.
      version++; step++; elapsed = periods[step].start_seconds; runningSince = Date.now();
      await page.evaluate(()=>window.dispatchEvent(new Event('online')));
      await clock.getByText('Επόμενη αλλαγή · 0:30').waitFor();
      assert.equal(await finish.count(),0,'A newer server version must dismiss the old confirmation');
      await clock.getByRole('button', {name: 'Λήξη αγώνα'}).click();
      await back.click();
      assert.equal(await finish.count(),0);
      await clock.getByRole('button', {name: 'Λήξη αγώνα'}).click();
      await finish.click();
      assert.ok(await back.isDisabled());
      assert.ok(await finish.isDisabled());
      finishing.resolve();
      await clock.getByText(/· Ολοκληρώθηκε/).waitFor();
      assert.equal(await clock.getByRole('button', {name: /σέντρα|Παύση χρονομέτρου|Έγινε η αλλαγή/}).count(), 0);
      assert.equal(await attendance.count(), 0);
      assert.deepEqual(actions, [{action:'start',version:2},{action:'pause',version:3},{action:'resume',version:4},
        {action:'confirm',version:5,step:1},{action:'finish',version:7}]);
      assert.deepEqual(watchActions,[{action:'status'},{action:'pair',code:'1a2b3c4d5e6f708192a3b4c5'}]);
      assert.deepEqual(unexpectedWrites, []);
      assert.deepEqual(pageErrors, []);
      results.push({kind:'synthetic-coach-rotation-clock',viewport:viewport.name,route:'/app/match/'+match,
        actions:actions.map(c=>c.action),notificationOpenedClock:true,autoSelectedStarters:selection.filter(p=>p.assignment==='starter').length,confirmedSubstitutions:step});
    } catch (error) { failures.push('Rotation clock '+viewport.name+': '+(error.stack || error.message)); }
    finally { finishing.resolve(); typingWatchCode.resolve(); await context.close(); }
  }
}
