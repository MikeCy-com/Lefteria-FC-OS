import assert from 'node:assert/strict';

export async function verifyPlayer360Navigation(browser,base) {
  const owner='lefteria_fc_academy', club='lefteria_fc', id='qa-player';
  const group='11111111-1111-4111-8111-111111111119';
  const unrelated='11111111-1111-4111-8111-111111111129';
  const unlisted='11111111-1111-4111-8111-111111111139';
  const player={id,name:'Synthetic QA Player',team_id:null,academy_group_ids:[group,unlisted]};
  const directory='/admin/groups?organization_id='+owner+'&view=players';
  const direct='&player_id='+id;
  const results=[];
  for(const [width,height] of [[390,844],[1440,900]]) {
    const context=await browser.newContext({viewport:{width,height},reducedMotion:'reduce'});
    let finish;
    try {
      const page=await context.newPage();
      const session={user:{id:group,username:'qa',name:'Synthetic QA',role:'super_admin',permissions:['*:*'],
        organizations:[{id:owner,name:'Synthetic Academy'},{id:club,name:'Synthetic First Team'}]},expires_at:'2090-01-01T00:00:00Z'};
      const profile={organization_id:owner,player_id:id,official_name:player.name,academy_group_ids:player.academy_group_ids,
        official_number:12,official_position:'Forward',biography:'Fixture biography',preferred_position:'',
        preferred_number:null,has_portrait:false,revision:0,updated_at:null};
      const errors=[], prompts=[];
      let accept=false, started, status=200, privateReads=0;
      page.setDefaultTimeout(12000);
      page.on('pageerror',error=>errors.push(error.stack??error.message));
      page.on('dialog',dialog=>{
        prompts.push(dialog.type());
        return accept?dialog.accept():dialog.dismiss();
      });
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(), url=new URL(request.url());
        const scope=url.searchParams.get('organization_id');
        const send=(code,payload)=>route.fulfill({status:code,json:payload});
        switch(url.pathname) {
          case '/api/admin/auth/me':
            return status===401?send(401,{}):send(200,status===403?
              {...session,user:{...session.user,role:'editor',permissions:['news:read']}}:session);
          case '/api/admin/football/audiences':
            return send(200,{organization_id:scope,ready:true,unassigned_players:0,groups:scope===owner?[group,unrelated].map(
              (key,index)=>({id:key,name:'Synthetic Group '+index,kind:'academy_group',active_players:index?0:1})):[]});
          case '/api/admin/football/players':
          case '/api/admin/football/group-players':
            return send(200,{organization_id:scope,ready:true,offset:0,limit:20,total:scope===owner?1:0,players:scope===owner?[player]:[],
              ...(url.searchParams.has('group_id')?{group_id:url.searchParams.get('group_id')}: {})});
          case '/api/admin/football/players/'+id+'/private-profile':
            if(request.method()==='PUT'){
              const data=request.postDataJSON();
              await new Promise(resolve=>{finish=resolve;started();});
              if(status!==200)return send(status,{});
              profile.biography=data.biography;profile.revision++;
              return send(200,{organization_id:owner,player_id:id,revision:profile.revision,updated:true});
            }
            privateReads++;return send(200,profile);
          default:return send(503,{code:'isolated_backend_unavailable'});
        }
      });
      const back=page.getByTestId('admin-player360-return');
      const open=path=>page.goto(base+path,{waitUntil:'domcontentloaded'});
      const workspace=page.getByTestId('admin-player-360-workspace');
      for(const groupId of [group,unrelated,unlisted,'malformed+group']){
        await open(directory+direct+'&group_id='+encodeURIComponent(groupId));
        try { await back.waitFor({state:'visible'}); }
        catch(error) {
          throw new Error(`Player 360 direct route ${width}px, group ${groupId}: ${page.url()}; ${(await page.locator('body').innerText()).slice(0,1200)}; ${errors.join(' | ')}`,{cause:error});
        }
        const destination=new URL(await back.getAttribute('href'),base);
        assert.equal(destination.searchParams.get('organization_id'),owner);
        assert.equal(destination.searchParams.get('player_id'),null);
        assert.equal(destination.searchParams.get('group_id'),groupId===group?group:null);
        assert.equal(destination.searchParams.get(groupId===group?'tab':'view'),'players');
        await back.click();
        if(groupId===group) {
          await page.getByTestId('admin-group-players-link').waitFor({state:'visible'});
        } else {
          await page.getByTestId('admin-players-list').waitFor({state:'visible'});
        }
        await workspace.waitFor({state:'hidden'});
      }

      const priorPrivateReads=privateReads;
      await open('/admin/groups?organization_id='+club+'&view=players'+direct+'&group_id='+group);
      await page.getByTestId('admin-players-empty').waitFor({state:'visible'});
      assert.equal(privateReads,priorPrivateReads,'First Team direct route must not request the Academy private profile');
      assert.equal(await back.isVisible(),false);
      const teams=page.getByTestId('admin-directory-teams');
      const choosePlayer=async()=>{
        await page.getByTestId('admin-open-player-360').click();
        await page.getByTestId('admin-open-player-private-profile').click();
        await biography.waitFor({state:'visible'});
      };
      const biography=page.getByLabel('Αθλητικό βιογραφικό');
      const save=page.getByTestId('admin-player-save-private-profile');
      const editStatus=page.getByTestId('player360-unsaved-status');
      const beginSave=async()=>{
        const request=page.waitForRequest(req=>req.method()==='PUT'&&req.url().includes('/private-profile'));
        let timer;
        const pending=new Promise((resolve,reject)=>{
          started=resolve;
          timer=setTimeout(()=>reject(new Error('Synthetic private profile write did not reach the fixture')),10000);
        });
        try { await Promise.all([save.click(),request,pending]); }
        finally { clearTimeout(timer); }
        await page.getByText('Αποθήκευση σε εξέλιξη…',{exact:true}).waitFor();
      };
      await open('/admin/groups?view=players');
      const organization=page.getByTestId('admin-groups-organization');
      assert.equal(await organization.inputValue(),owner);
      await choosePlayer();
      await biography.fill('Unsaved QA biography');
      await editStatus.waitFor({state:'visible'});
      await organization.selectOption(club);
      assert.equal(await organization.inputValue(),owner,'Cancel restores the Academy organization');
      assert.deepEqual(prompts,['confirm']);
      await teams.click();
      assert.deepEqual(prompts,['confirm','confirm']);
      assert.equal(await biography.inputValue(),'Unsaved QA biography');
      accept=true;
      await teams.click();
      assert.deepEqual(prompts,['confirm','confirm','confirm']);
      await workspace.waitFor({state:'hidden'});
      assert.equal(await teams.getAttribute('aria-pressed'),'true');
      assert.equal(new URL(page.url()).searchParams.get('view'),'players','Expected a state-only transition');

      await page.getByTestId('admin-directory-players').click();
      await choosePlayer();
      assert.equal(await biography.inputValue(),'Fixture biography');
      await biography.fill('Saving QA biography');
      await beginSave();
      await teams.dispatchEvent('click');
      assert.equal(await workspace.isVisible(),true);
      assert.equal(await teams.getAttribute('aria-pressed'),'false');
      await organization.selectOption(club);
      assert.equal(await organization.inputValue(),owner,'Pending write holds the Academy organization');
      assert.equal(prompts.length,3);
      finish();
      await page.getByText('Το ιδιωτικό προφίλ αποθηκεύτηκε.',{exact:true}).waitFor();
      await editStatus.waitFor({state:'hidden'});

      status=width===390?401:403;
      await biography.fill('Unsaved private data');
      await beginSave();
      finish();
      await workspace.waitFor({state:'hidden'});
      if(status===401)await page.waitForURL(url=>url.pathname==='/admin/login');
      else await page.getByTestId('admin-audiences-denied').waitFor({state:'visible'});
      assert.equal(await biography.isVisible(),false);
      assert.equal(prompts.length,3,'Authorization loss must not prompt to keep private state');
      assert.deepEqual(errors,[]);
      results.push({viewport:width,route:'academy-player360-return-and-edit-guard',authorizationLoss:status,status:'passed'});
    } finally {finish?.();await context.close();}
  }
  return results;
}
