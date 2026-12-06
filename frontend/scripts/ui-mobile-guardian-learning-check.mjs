import assert from 'node:assert/strict';

export async function verifyGuardianLearningSummary(browser,origin,viewports,results,failures){
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},
      locale:'el-GR',reducedMotion:'reduce'});
    try {
      const identity={id:'21111111-1111-4111-8111-111111111111',phone:'+35799123456',role:'parent',name:'Synthetic Parent',
        platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-11-10T00:00:00Z',
        available_roles:['parent'],current_role_available:true,avatar_url:null,team_id:null,
        academy_group_ids:[],linked_player_ids:[]};
      const makeChild=(id,name,academy)=>({id,name,organization_id:academy?'lefteria_fc_academy':'lefteria_fc',
        team_type:academy?'Academy':'First Team',team_id:null,academy_group_ids:[]});
      const children=[makeChild('fixture-academy-one','Synthetic One',true),
        makeChild('fixture-academy-two','Synthetic Two',true),
        makeChild('fixture-first-team','Synthetic Club',false)];
      const token='iso-guardian-learning-parent';
      const reads=[];
      let mode='ready',holdNext=null;
      const isSummaryRequest=request=>new URL(request.url()).pathname==='/api/mobile/hub/training-guardian-learning/summary';
      await context.addInitScript(token=>localStorage.setItem('mobile_token',token),token);
      await context.route('**/api/mobile/**',async route=>{
        const request=route.request(), url=new URL(request.url());
        const send=(status,value)=>route.fulfill({status,contentType:'application/json',
          headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(value)});
        assert.equal(request.headers().authorization,'Bearer '+token);
        if(url.pathname==='/api/mobile/auth/me'&&request.method()==='GET')return send(200,identity);
        if(url.pathname==='/api/mobile/family'&&request.method()==='GET')return send(200,{children});
        if(isSummaryRequest(request)){
          assert.equal(request.method(),'POST');
          assert.equal(url.search,'');
          const body=request.postDataJSON();
          assert.deepEqual(Object.keys(body),['player_id']);
          assert.ok(children.slice(0,2).some(child=>child.id===body.player_id),'Requests must select a linked Academy child');
          reads.push(body.player_id);
          if(holdNext){
            const held=holdNext;holdNext=null;
            await held.promise;
            return send(200,{status:'available',unit_number:81,lesson_completed:true,assessment_completed:true});
          }
          if(mode==='denied')return send(403,{code:'role_unavailable'});
          if(mode==='disabled')return send(503,{code:'account_unavailable'});
          if(mode==='malformed')return send(200,{status:'available',unit_number:99,lesson_completed:true,assessment_completed:false,grade:9});
          if(mode==='held')return send(200,{status:'on_hold'});
          if(mode==='not_started')return send(200,{status:'not_started'});
          return send(200,{status:'available',unit_number:4,lesson_completed:true,assessment_completed:false});
        }
        return send(503,{code:'isolated_fixture_unavailable'});
      });
      const page=await context.newPage();
      await page.goto(origin+'/app?tab=home',{waitUntil:'domcontentloaded'});
      const panel=page.getByTestId('guardian-learning-summary');
      const action=panel.getByTestId('guardian-learning-summary-read');
      const result=panel.getByTestId('guardian-learning-summary-result');
      const unavailable=panel.getByTestId('guardian-learning-summary-unavailable');
      await panel.waitFor();
      assert.equal(reads.length,0,'Summary must not prefetch on mount');
      await action.click();
      await result.getByText('Ενότητα 4',{exact:true}).waitFor();
      assert.deepEqual(reads,[children[0].id]);
      assert.equal(await result.getByText('Ολοκληρώθηκε',{exact:true}).count(),1);
      assert.equal(await result.getByText('Δεν ολοκληρώθηκε',{exact:true}).count(),1);
      const old=Promise.withResolvers();holdNext=old;
      const started=page.waitForRequest(isSummaryRequest);
      await action.click();
      const stale=await started;
      const staleReply=page.waitForResponse(response=>response.request()===stale);
      try {
        await page.getByRole('button',{name:'Εμφάνιση προγράμματος για Synthetic Two'}).click();
        await panel.waitFor();
        assert.equal(await result.count(),0,'Sibling selection retained an old summary');
        assert.deepEqual(reads,[children[0].id,children[0].id],'Sibling summary was requested without action');
        mode='held';
        await action.click();
        await result.getByText('Η εκπαιδευτική διαδρομή είναι σε αναμονή.').waitFor();
      } finally {old.resolve();}
      await (await staleReply).finished();
      await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
      assert.equal(await result.getByText('Ενότητα 81',{exact:true}).count(),0);
      assert.equal(await result.getByText('Η εκπαιδευτική διαδρομή είναι σε αναμονή.').count(),1);
      for(const expectation of ['denied','disabled','malformed']){
        mode=expectation;
        const response=page.waitForResponse(r=>isSummaryRequest(r.request()));
        await action.click();
        await response;
        await unavailable.waitFor();
        assert.equal(await result.count(),0,'Failed or malformed projection left a summary visible');
      }
      mode='not_started';
      await action.click();
      await result.getByText('Δεν έχει ξεκινήσει η εκπαιδευτική διαδρομή.').waitFor();
      const checked=reads.length;
      await page.getByRole('button',{name:'Εμφάνιση προγράμματος για Synthetic Club'}).click();
      await panel.waitFor({state:'detached'});
      assert.equal(reads.length,checked);
      results.push({kind:'synthetic-guardian-learning-summary',viewport:viewport.name,route:'/app?tab=home'});
    }catch(error){failures.push('Guardian learning summary '+viewport.name+': '+(error.stack||error.message));}
    finally{await context.close();}
  }
}
