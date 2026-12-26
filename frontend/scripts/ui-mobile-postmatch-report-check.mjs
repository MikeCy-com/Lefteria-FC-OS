import assert from 'node:assert/strict';

// Independent sessions share a synthetic matchday response, as the API would after review.
export async function verifyPostmatchReport(browser, origin, viewports, results, failures) {
  for (const viewport of viewports) {
    for (const memberRole of ['parent', 'player']) {
      const contexts = [], writes = [], errors = [], unexpectedWrites = [];
      const match = 'postmatch-draw', owner = 'lefteria_fc_academy', host = 'group-fixture';
      const url = '/api/mobile/calendar/match/' + match;
      const player = {id:'linked-player', name:'Δοκιμαστικός Παίκτης', number:7};
      // Name and status are separate elements in the same report. Scope every
      // assertion and the coach action to that player, including after refresh.
      const reportForPlayer = section => section.locator('.report').filter({
        has: section.page().getByText(player.name, {exact:true})
      });
      const finalScore = section => section.locator('p').filter({
        has: section.page().getByText('Εγκεκριμένο τελικό σκορ', {exact:true})
      });
      async function verifyApproved(section) {
        const row = reportForPlayer(section);
        await row.getByText('Εγκρίθηκε', {exact:true}).waitFor();
        assert.equal(await row.getByRole('button', {name:'Έγκριση',exact:true}).count(), 0);
        const score = finalScore(section);
        await score.waitFor();
        assert.equal((await score.innerText()).replace(/\s+/g,' ').trim(),
          'Εγκεκριμένο τελικό σκορ 0 – 0 Γηπεδούχος – Φιλοξενούμενος');
      }
      const finished = new Date(Date.now() - 1800_000), closes = new Date(finished.getTime() + 48 * 3600_000);
      const day = new Intl.DateTimeFormat('en-CA', {timeZone:'Asia/Nicosia', year:'numeric',month:'2-digit',day:'2-digit'}).format(finished);
      let report, approvedScore = null;
      const memberView = () => ({match_id:match,organization_id:owner,closes_at:closes.toISOString(),open:true,duration_minutes:50,
        own_player_ids:[player.id],candidates:[player],reports:report?[report]:[],approved_score:approvedScore,my_vote_player_id:null,winners:[]});
      const staffView = () => ({
        match_id:match,organization_id:owner,host_id:host,finished_at:finished.toISOString(),closes_at:closes.toISOString(),
        reports:report?[{...report,name:player.name,review_reason:''}]:[],approved_score:approvedScore
      });
      async function open(role) {
        const staff = role === 'coach';
        const identity = staff?'21111111-1111-4111-8111-111111111111':'11111111-1111-4111-8111-111111111111';
        const token = 'synthetic-report-' + role;
        const context = await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',timezoneId:'Asia/Nicosia'});
        contexts.push(context);
        await context.addInitScript(token => localStorage.setItem('mobile_token',token),token);
        await context.route('**/api/mobile/**', async route => {
          const request = route.request(), path = new URL(request.url()).pathname;
          const json = data => route.fulfill({json:data,headers:{'Cache-Control':'no-store'}});
          if(request.headers().authorization !== 'Bearer ' + token) return route.fulfill({status:401,json:{}});
          if(path === '/api/mobile/auth/me') return json({id:identity,phone:staff?'+35799000002':'+35799000001',role,
            name:'Synthetic '+role,platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-01-01T00:00:00Z',
            available_roles:[role],current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:staff?[host]:[],linked_player_ids:staff?[]:[player.id]});
          if(path === url && request.method() === 'GET') return json({identity_id:identity,role,time_zone:'Asia/Nicosia',organization_id:owner,
            selected_player_id:staff?null:player.id,players:staff?[]:[{id:player.id,name:player.name,organization_id:owner}],
            item:{id:match,kind:'match',event_type:'match',title:'Δοκιμή τελικού σκορ',organization_id:owner,date:day,end_date:day,
              status:'completed',is_cancelled:false,responses:[]}});
          if(!staff && path === url + '/matchday') {
            if(request.method() === 'GET') return json(memberView());
            const command = request.postDataJSON();
            if(request.method() === 'POST' && command.action === 'submit' && !report) {
              writes.push({role,command});
              const {action, ...values} = command;
              report = {...values,id:'21111111-2222-4111-8111-111111111111',status:'pending'};
              return json(memberView());
            }
          }
          if(staff && path === url + '/matchday/staff') {
            if(request.method() === 'GET') return json(staffView());
            const command = request.postDataJSON();
            if(request.method() === 'POST' && command.action === 'approve' && report?.id === command.report_id && report.status === 'pending') {
              writes.push({role,command}); report.status='approved';
              approvedScore={home_score:report.home_score,away_score:report.away_score};
              return json(staffView());
            }
          }
          if(request.method() !== 'GET') unexpectedWrites.push(role+' '+request.method()+' '+path);
          return route.fulfill({status:503,json:{}});
        });
        const page = await context.newPage();
        page.setDefaultTimeout(10000);
        page.on('pageerror',error=>errors.push(error.message));
        await page.goto(origin+'/app/match/'+match);
        const section=page.getByTestId('mobile-matchday');
        await section.getByRole('button',{name:/Μετά τον αγώνα/}).click();
        return section;
      }
      try {
        const member=await open(memberRole);
        assert.equal(await member.getByRole('combobox').inputValue(),player.id);
        await member.getByLabel('Λεπτά',{exact:true}).fill('25');
        await member.getByLabel('Γκολ',{exact:true}).fill('0');
        await member.getByLabel('Ασίστ',{exact:true}).fill('0');
        await member.getByLabel('Γηπεδούχος',{exact:true}).fill('0');
        const submit=member.getByRole('button',{name:'Υποβολή για έγκριση'});
        assert.ok(await submit.isDisabled(),'Incomplete score should keep submission disabled');
        await member.getByLabel('Φιλοξενούμενος',{exact:true}).fill('0');
        await submit.click();
        await member.getByText('Η αναφορά υποβλήθηκε προς έγκριση.').waitFor();
        await reportForPlayer(member).getByText('Προς έγκριση',{exact:true}).waitFor();
        await reportForPlayer(member).getByText('Προτεινόμενο σκορ · 0 – 0',{exact:true}).waitFor();
        assert.equal(await finalScore(member).count(),0);
        assert.equal(await member.getByRole('button',{name:'Έγκριση',exact:true}).count(),0);
        assert.equal(writes.length,1);
        assert.match(writes[0].command.request_id,/^[0-9a-f-]{36}$/i);
        assert.deepEqual(writes[0],{role:memberRole,command:{action:'submit',player_id:player.id,request_id:writes[0].command.request_id,
          minutes_played:25,goals:0,assists:0,home_score:0,away_score:0}});

        const staff=await open('coach');
        const pending = reportForPlayer(staff);
        await pending.getByText('Προς έγκριση',{exact:true}).waitFor();
        await pending.getByText('25′ · 0 γκολ · 0 ασίστ',{exact:true}).waitFor();
        await pending.getByText('Πρόταση · 0 – 0 (γηπεδούχος – φιλοξενούμενος)',{exact:true}).waitFor();
        assert.equal(await finalScore(staff).count(),0);
        await pending.getByRole('button',{name:'Έγκριση',exact:true}).click();
        await staff.getByText('Η αναφορά εγκρίθηκε.').waitFor();
        await verifyApproved(staff);
        await member.getByRole('button',{name:'Ανανέωση',exact:true}).click();
        await verifyApproved(member);
        assert.deepEqual(writes.slice(1),[{role:'coach',command:{report_id:report.id,action:'approve',reason:''}}]);
        assert.deepEqual(unexpectedWrites,[]);assert.deepEqual(errors,[]);
        results.push({kind:'synthetic-postmatch-score-review',role:memberRole,viewport:viewport.name,score:[0,0],reviewer:'coach',approvedVisibleToMember:true});
      } catch(error) { failures.push('Post-match report '+memberRole+' '+viewport.name+': '+(error.stack||error.message)); }
      finally { await Promise.all(contexts.map(context=>context.close())); }
    }
  }
}
