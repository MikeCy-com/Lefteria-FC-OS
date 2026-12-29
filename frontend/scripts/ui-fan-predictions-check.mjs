import { useFanComponentFixture, fanMix, emptySocialRead } from './ui-fan-component-fixture.mjs';
import assert from 'node:assert/strict';
import path from 'node:path';

const fan={id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',role:'fan',name:'Φίλαθλος',
  platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-01-01T00:00:00Z',
  available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,linked_player_ids:[],academy_group_ids:[]};

export async function verifyFanPredictions(browser,origin,viewports,results,failures){
  for(const viewport of [...viewports,{name:'compact',width:320,height:740}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR'});
    const game={fixture_id:'test-fixture',organization_id:'lefteria_fc',home_team:'Λευτεριά',away_team:'Αετός',
      match_date:'2027-01-10',match_time:'15:00',competition:'Πρωτάθλημα',venue:null,locked:false,my_prediction:null};
    const writes=[];
    const poll={id:'12345678-aaaa-4aaa-baaa-123456789abc',organization_id:'lefteria_fc',question:'Ποια εμφάνιση προτιμάς;',
      description:null,image_url:null,audience:'all',allowed_roles:['fan'],expires_at:null,is_active:true,multi_choice:false,
      created_at:'2026-12-01',total_votes:0,user_vote:null,options:[
        {id:'22222222-aaaa-4aaa-baaa-123456789abc',label:'Εντός έδρας',image_url:null,votes:0,percent:0},
        {id:'33333333-aaaa-4aaa-baaa-123456789abc',label:'Εκτός έδρας',image_url:null,votes:0,percent:0}]};
    try {
      await context.addInitScript(()=>localStorage.setItem('mobile_token','synthetic-predictions-fan'));
      await context.route('**/api/mobile/**',async route=>{
        const request=route.request(),url=new URL(request.url());
        if(request.headers().authorization!=='Bearer synthetic-predictions-fan')return route.fulfill({status:401,json:{}});
        if(url.pathname==='/api/mobile/auth/me') return route.fulfill({json:fan});
        if(url.pathname==='/api/mobile/fan-community/profile')return route.fulfill({json:{
          handle:'dokimi',display_name:'Φίλαθλος',bio:'Στην κερκίδα',city:'Λεμεσός',revision:1,has_cover:false,can_use_cover:false}});
        if(url.pathname==='/api/mobile/polls')return route.fulfill({json:url.searchParams.get('organization_id')==='lefteria_fc'?[poll]:[]});
        if(url.pathname==='/api/mobile/polls/'+poll.id+'/vote' && request.method()==='POST'){
          assert.equal(url.searchParams.get('organization_id'),'lefteria_fc');
          poll.user_vote=request.postDataJSON().option_ids;poll.total_votes=1;poll.options[0].votes=1;poll.options[0].percent=100;
          return route.fulfill({json:poll});
        }
        if(url.pathname==='/api/mobile/predictions/upcoming' && request.method()==='GET')return route.fulfill({json:[game]});
        if(url.pathname==='/api/mobile/predictions' && request.method()==='POST'){
          if(game.locked)return route.fulfill({status:409,json:{code:'locked'}});
          const body=request.postDataJSON();writes.push(body);
          game.my_prediction={home_score:body.home_score,away_score:body.away_score};
          return route.fulfill({json:{ok:true}});
        }
        if(url.pathname==='/api/mobile/predictions/leaderboard')return route.fulfill({json:{
          leaderboard:[{rank:1,name:'Κερκίδα',points:5,predictions:1,exacts:1}],my_rank:1}});
        const extra=request.method()==='GET'&&emptySocialRead(url.pathname);
        if(extra)return route.fulfill({json:extra});
        return route.fulfill({status:503,json:{code:'isolated_unavailable'}});
      });
      await context.route('**/app/fan-feed.json',route=>route.fulfill({json:{partial:false,mix:fanMix,items:[1,2].map(i=>({
        kind:'photo',owner:'lefteria_fc',id:'photo-'+i,title:'Από το γήπεδο '+i,summary:null,image:'/club/logo512.png',
        date:'2026-12-01',website:null}))}}));
      const page=await context.newPage();
      await useFanComponentFixture(page,origin);
      await page.goto(origin+'/app?tab=home');
      const posts=page.getByTestId('fan-publication-link');
      await posts.first().waitFor();
      if(viewport.width===390){
        const height=await page.locator('.feed-viewport').evaluate(el=>el.clientHeight);
        const first=await posts.first().boundingBox();
        assert.ok(first && first.height >= height-2,'One publication must fill the phone feed');
        await posts.nth(1).focus();
        assert.ok(await page.locator('.feed-viewport').evaluate(el=>el.scrollTop>0));
      }
      const pollCard=page.getByTestId('mobile-poll');
      await pollCard.getByRole('button',{name:/Εντός έδρας/}).click();
      await page.getByText('Η ψήφος καταχωρίστηκε.',{exact:true}).waitFor();
      assert.equal(await pollCard.getByRole('button',{name:/Εντός έδρας/}).getAttribute('aria-pressed'),'true');
      // Feed ranking changes between visits. Follow the exact selected publication.
      await page.locator('[data-publication-key="photo:lefteria_fc:photo-2"]').getByTestId('fan-publication-link').click();
      await page.getByTestId('fan-publication-detail').getByRole('heading',{name:'Από το γήπεδο 2'}).waitFor();
      await page.getByTestId('mobile-profile').click();
      const profile=page.getByTestId('fan-community-owner');
      await profile.getByRole('heading',{name:'@dokimi'}).waitFor();
      assert.equal(await profile.getByRole('link',{name:'Με ακολουθούν'}).getAttribute('href'),'/app?tab=home&channel=members&view=followers');
      await profile.getByRole('link',{name:'Οι προβλέψεις μου'}).click();
      await page.getByTestId('fan-score-guess').waitFor();
      await page.goto(origin+'/app?tab=gamehub');
      const games=page.getByTestId('mobile-gamehub');
      await games.getByRole('button',{name:'Αγώνες και προβλέψεις'}).waitFor();
      assert.equal(await games.getByRole('button',{name:'Συνδρομές και μαθήματα φιλάθλων'}).count(),0);
      await games.getByRole('button',{name:'Αγώνες και προβλέψεις'}).click();
      const guess=page.getByTestId('fan-score-guess');
      const home=guess.getByLabel('Γκολ · Λευτεριά',{exact:true});
      const away=guess.getByLabel('Γκολ · Αετός',{exact:true});
      const adjust=(direction,team)=>guess.getByRole('button',{name:direction+' γκολ · '+team,exact:true});
      for(const [team,field] of [['Λευτεριά',home],['Αετός',away]]){
        await field.fill('0');
        for (const direction of ['Μείωση','Αύξηση']) {
          const control=await adjust(direction,team).boundingBox();
          assert.ok(control && control.width>=44 && control.height>=44,'Score controls need a full touch target');
        }
        assert.equal(await adjust('Μείωση',team).isDisabled(),true);
        await field.fill('19');
        await adjust('Αύξηση',team).focus();
        await page.keyboard.press('Enter');
        assert.equal(await field.inputValue(),'20');
        assert.equal(await adjust('Αύξηση',team).isDisabled(),true);
        await adjust('Μείωση',team).click();
        assert.equal(await field.inputValue(),'19');
      }
      assert.equal(writes.length,0,'Adjusting a score must not submit it');
      await home.fill('2');
      await away.fill('1');
      await guess.getByRole('button',{name:'Υποβολή πρόβλεψης'}).click();
      await guess.getByText('Η πρόβλεψή σου αποθηκεύτηκε.',{exact:true}).waitFor();
      if (process.env.LEFTERIA_UI_ARTIFACTS) await page.screenshot({path:path.join(
        process.env.LEFTERIA_UI_ARTIFACTS,'fan-score-guess-'+viewport.name+'.png')});
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
      assert.deepEqual(writes,[{fixture_id:'test-fixture',home_score:2,away_score:1}]);
      await page.reload();
      await guess.getByRole('button',{name:'Ενημέρωση πρόβλεψης'}).waitFor();
      assert.equal(await home.inputValue(),'2');
      assert.match(await guess.getByTestId('fan-score-receipt').innerText(),/2\s*[–−-]\s*1/);
      game.locked=true;
      await home.fill('3');
      assert.match(await guess.getByTestId('fan-score-receipt').innerText(),/2\s*[–−-]\s*1/);
      await guess.getByRole('button',{name:'Ενημέρωση πρόβλεψης'}).click();
      await guess.getByRole('alert').waitFor();
      assert.equal(await home.isDisabled(),true);
      assert.equal(await adjust('Αύξηση','Αετός').isDisabled(),true);
      assert.equal(await home.inputValue(),'2');
      assert.equal(writes.length,1,'Kickoff must preserve the prior submission');
      await page.getByRole('button',{name:'Κατάταξη',exact:true}).click();
      await page.getByRole('cell',{name:'Κερκίδα'}).waitFor();
      assert.equal(await page.getByText('Η θέση σου · #1').count(),1);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
      results.push({kind:'fan-match-predictions',surface:'retained-fan-components',viewport:viewport.name,submissions:writes.length});
    } catch(error) {failures.push('Fan predictions '+viewport.name+': '+error.message);}
    finally {await context.close();}
  }
}
