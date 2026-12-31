import assert from 'node:assert/strict';
import path from 'node:path';
import {readFile} from 'node:fs/promises';
import {snapshotDrill} from '../src/lib/admin/academy-training-drills.ts';
import {revealRecordAction} from './record-actions-browser-helpers.mjs';

// Used by the existing isolated UI audit. Fixtures never reach a real API.
export async function verifyAdminCoachingOrganization(browser,base,artifacts) {
  const organization='lefteria_fc_academy';
  const group='11111111-1111-4111-8111-111111111119';
  const planId='11111111-1111-4111-8111-111111111120';
  const makeAnimation=x=>({version:1,objects:['player','player','player','opponent','ball','cone','cone'],frames:[
    {seconds:3,positions:[{x,y:50},{x:50,y:25},{x:75,y:70},{x:48,y:52},{x:x+4,y:50},{x:30,y:20},{x:70,y:80}]},
    {seconds:3,positions:[{x:45,y:35},{x:70,y:40},{x:55,y:75},{x:60,y:50},{x:68,y:40},{x:30,y:20},{x:70,y:80}]}
  ]});
  const titles=['Πάσα και κίνηση σε τρίγωνο','Παιχνίδι κατοχής 4 εναντίον 4','Προθέρμανση με την μπάλα','Τελείωμα μετά από πάσα'];
  const results=[];
  const videoBytes=await readFile(new URL('./fixtures/synthetic-reel-playback.webm',import.meta.url));
  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}]) {
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce'});
    let releaseRead;
    try {
      await context.addInitScript(()=>{
        const revoke=URL.revokeObjectURL.bind(URL);
        window.analysisRevokedUrls=[];
        URL.revokeObjectURL=url=>{window.analysisRevokedUrls.push(url);revoke(url);};
      });
      const page=await context.newPage();page.setDefaultTimeout(15000);
      const errors=[],unexpected=[],writes=[],reads=[];
      let role='super_admin',catalogueState='ok',approved=false,conflict=false,analysisFixture=false;
      const catalogue=titles.map((title,index)=>({id:`11111111-1111-4111-8111-11111111113${index}`,
        organization_id:organization,title,category:['technical','game','warmup','technical'][index],age_band:'u9-u11',
        duration_minutes:index<2?20:10,objective:'Πρώτη επαφή, συνεργασία και κίνηση στον ελεύθερο χώρο.',
        instructions:'Οι παίκτες συνεργάζονται με πάσες και αλλάζουν θέση μετά την επαφή.',
        status:'approved',version:4,difficulty:'intermediate',coaching_content:{summary:index===0?'Συνδυασμοί με την μπάλα και σωστές αποφάσεις. '.repeat(9)+'Ολόκληρη η περιγραφή παραμένει διαθέσιμη.':'Συνδυασμοί με την μπάλα και σωστές αποφάσεις.',
          topic_tags:'Πάσα, Συνεργασία, Κίνηση',min_players:6,max_players:10,recommended_players:8,intensity:'medium',
          setup:'Οργανώστε δύο ομάδες στον διαθέσιμο χώρο.',equipment:'Μπάλες, κώνοι και διακριτικά.',
          ...(index===2?{}:{animation:makeAnimation(75-index*10)})}}));
      const frozen={...snapshotDrill(catalogue[0]),drill_version:2,animation:makeAnimation(20)};
      let sequence=[frozen,snapshotDrill(catalogue[1])],sequenceVersion=2;
      let selectedPlan,largeRoster=true;
      const extraGroups=Array.from({length:10},(_,i)=>({id:'11111111-1111-4111-8111-11111111114'+i,
        name:'Τμήμα '+i+' · Λεμεσός',kind:'academy_group',active_players:8}));
      const normalize=value=>value.normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR');
      page.on('pageerror',error=>errors.push(error.message));
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(),url=new URL(request.url()),pathname=url.pathname.replace(/\/$/,'');
        const send=(status,json)=>route.fulfill({status,json});
        if(request.method()==='GET')reads.push(pathname);
        else writes.push({path:pathname,method:request.method(),body:request.postDataJSON()});
        if(pathname==='/api/admin/auth/me')return send(200,{user:{id:group,username:'synthetic-coach',name:'Δοκιμαστικός Προπονητής',role,
          permissions:role==='super_admin'?['*:*']:role==='coach'?['academy:read','training:read_assigned','training:write_assigned']:['news:read'],
          organizations:[{id:organization,name:'Lefteria FC Academy'}]},expires_at:'2090-01-01T00:00:00Z'});
        if(pathname==='/api/admin/auth/profile/photo')return send(404,{code:'synthetic_no_profile_photo'});
        if(pathname==='/api/admin/academy/drills') {
          if(catalogueState==='hold')await new Promise(resolve=>{releaseRead=resolve;});
          if(catalogueState==='error')return send(503,{code:'synthetic_unavailable'});
          const search=normalize(url.searchParams.get('search')??''),category=url.searchParams.get('category'),age=url.searchParams.get('age');
          const rows=catalogue.filter(drill=>(!search||normalize(drill.title+' '+drill.objective).includes(search))&&
            (!category||category==='all'||category===drill.category)&&(!age||age==='any'||age===drill.age_band));
          return send(200,{organization_id:organization,drills:rows,next_offset:null});
        }
        const images=/^\/api\/admin\/academy\/drills\/([^/]+)\/versions\/(\d+)\/images$/.exec(pathname);
        if(images)return send(200,{drill_id:images[1],drill_version:Number(images[2]),images:[],next_offset:null});
        if(pathname==='/api/admin/football/audiences'||pathname==='/api/admin/academy/training/plans/assigned-groups')
          return send(200,{organization_id:organization,ready:true,unassigned_players:0,groups:[{id:group,name:'U10 · Δοκιμαστικό τμήμα',kind:'academy_group',active_players:8},...(largeRoster?extraGroups:[])]});
        if(pathname==='/api/admin/academy/training'){
          const day=url.searchParams.get('start');
          const sessions=analysisFixture?[
            {id:'analysis-training-1',day,title:'Συνθετική προπόνηση ανάλυσης',is_cancelled:false,is_archived:false},
            {id:'analysis-training-2',day,title:'Ακυρωμένη συνθετική προπόνηση',is_cancelled:true,is_archived:false},
            {id:'analysis-training-3',day,title:'Αρχειοθετημένη συνθετική προπόνηση',is_cancelled:false,is_archived:true}
          ]:[];
          return send(200,{organization_id:organization,group_id:group,from:day,to:url.searchParams.get('end'),total:sessions.length,sessions});
        }
        if(pathname==='/api/admin/academy/training/plans') {
          selectedPlan={id:planId,organization_id:organization,group_id:group,version:7,status:'draft',day:url.searchParams.get('end'),
            start_time:'18:20',duration_minutes:60,title:'Πάσα, κίνηση και συνεργασία',location:'Δοκιμαστικό γήπεδο',notes:'Ιδιωτική σημείωση προπονητή',
            themes:['Πάσα','Συνεργασία'],intensity:'medium',arrival_time:'18:05',drill_count:2,
            delivery_drill_count:sequence.length,delivery_game_minutes:sequence.filter(row=>row.category==='game').reduce((n,row)=>n+row.duration_minutes,0),
            delivery_complete:sequence.reduce((n,row)=>n+row.duration_minutes,0)===60};
          return send(200,{organization_id:organization,group_id:group,from:url.searchParams.get('start'),to:url.searchParams.get('end'),total:1,plans:[selectedPlan]});
        }
        if(pathname.endsWith('/plans/approvals'))return send(200,{organization_id:organization,group_id:group,from:url.searchParams.get('start'),to:url.searchParams.get('end'),published:false,
          approvals:approved?[{id:planId,approved_version:7}]:[]});
        if(pathname.endsWith('/plans/publications'))return send(200,{organization_id:organization,group_id:group,from:url.searchParams.get('start'),to:url.searchParams.get('end'),publications:[]});
        if(pathname===`/api/admin/academy/training/plans/${planId}/delivery`) {
          assert.equal(url.searchParams.get('organization_id'),organization);
          assert.equal(url.searchParams.get('group_id'),group);
          if(request.method()==='PUT') {
            const body=request.postDataJSON();
            assert.equal(body.schedule_version,7);assert.equal(body.expected_sequence_version,sequenceVersion);
            assert.equal(request.headers()['x-lefteria-admin'],'1');
            if(conflict)return send(409,{code:'synthetic_version_conflict'});
            sequence=body.drills.map(selection=>{
              const prior=sequence.find(row=>row.drill_id===selection.drill_id&&row.drill_version===selection.drill_version);
              const current=catalogue.find(row=>row.id===selection.drill_id&&row.version===selection.drill_version);
              assert.ok(prior||current,'selection must identify a known exact version');
              return {...(prior??snapshotDrill(current)),duration_minutes:selection.duration_minutes};
            });
            sequenceVersion++;
          }
          return send(200,{id:planId,organization_id:organization,group_id:group,version:7,status:'draft',duration_minutes:60,drills:sequence,sequence_version:sequenceVersion});
        }
        if(pathname===`/api/admin/academy/training/plans/${planId}/approve`) {
          assert.equal(request.method(),'POST');assert.deepEqual(request.postDataJSON(),{expected_version:7,confirm_human_review:true});approved=true;
          return send(200,{id:planId,organization_id:organization,approved_version:7,approval_status:'approved',published:false});
        }
        unexpected.push(request.method()+' '+pathname);return send(503,{code:'unexpected_fixture_request'});
      });
      const assertFit=async label=>assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),label+' overflows '+viewport.name);
      const capture=async name=>{if(artifacts){await page.evaluate(()=>window.scrollTo(0,0));await page.screenshot({path:path.join(artifacts,`coaching-${name}-${viewport.name}.png`),fullPage:true,animations:'disabled'});}};
      await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});
      const cards=page.getByTestId('drill-library-card');await cards.first().waitFor();
      assert.equal(await cards.count(),4);assert.equal(await page.locator('[data-has-diagram="true"]').count(),3);
      assert.equal(await page.locator('[data-has-diagram="false"]').count(),1);
      assert.equal(reads.filter(read=>read.endsWith('/images')).length,0,'thumbnail must not request private images');
      assert.equal(await page.getByTestId('private-drill-images').count(),0,'details should mount on demand');
      await assertFit('drill library');await capture('library');
      await cards.first().locator('summary').click();
      assert.equal(await cards.first().locator('.drill-detail-summary').innerText(),catalogue[0].coaching_content.summary);
      await cards.first().getByRole('button',{name:'Προβολή εικόνων',exact:true}).click();
      await cards.first().getByText('Δεν υπάρχουν εικόνες σε αυτή την έκδοση.').waitFor();
      assert.equal(reads.filter(read=>read.endsWith('/images')).length,1);
      await cards.first().locator('summary').click();
      await page.getByTestId('private-drill-images').waitFor({state:'detached'});
      assert.equal(await page.getByTestId('private-drill-images').count(),0);
      const search=page.getByLabel('Αναζήτηση',{exact:true});
      await search.fill('Τελείωμα');await page.getByRole('button',{name:'Αναζήτηση',exact:true}).click();
      await cards.filter({hasText:titles[3]}).waitFor();assert.equal(await cards.count(),1);
      await page.getByRole('button',{name:'Καθαρισμός φίλτρων',exact:true}).click();await cards.nth(3).waitFor();
      if(viewport.name==='phone')await page.getByRole('button',{name:/^Φίλτρα/}).click();
      await page.getByRole('combobox',{name:/Κατηγορία/}).selectOption('warmup');await cards.filter({hasText:titles[2]}).waitFor();assert.equal(await cards.count(),1);
      await page.getByRole('button',{name:'Καθαρισμός φίλτρων',exact:true}).click();await cards.nth(3).waitFor();
      await search.fill('δεν-υπάρχει');await page.getByRole('button',{name:'Αναζήτηση',exact:true}).click();
      await page.getByRole('heading',{name:'Δεν βρέθηκαν ασκήσεις.'}).waitFor();await assertFit('empty library');
      await page.getByRole('button',{name:'Προβολή όλων των εγκεκριμένων'}).click();await cards.nth(3).waitFor();
      catalogueState='error';await page.getByRole('button',{name:'Αναζήτηση',exact:true}).click();
      await page.getByRole('alert').filter({hasText:'Η βιβλιοθήκη δεν είναι διαθέσιμη.'}).waitFor();
      catalogueState='ok';await page.getByRole('button',{name:'Δοκιμή ξανά'}).click();await cards.nth(3).waitFor();
      catalogueState='hold';await page.getByRole('button',{name:'Αναζήτηση',exact:true}).click();
      await page.getByText('Φόρτωση βιβλιοθήκης…',{exact:true}).waitFor();catalogueState='ok';releaseRead?.();releaseRead=null;await cards.nth(3).waitFor();

      await page.goto(base+'/admin/schedule?group_id=unavailable',{waitUntil:'domcontentloaded'});
      const groupField=page.getByRole('combobox',{name:'Τμήμα',exact:true});
      const findGroup=page.getByRole('button',{name:'Αναζήτηση · Τμήμα',exact:true});
      await findGroup.waitFor();
      const namedField=page.getByLabel('Τμήμα',{exact:true});
      assert.equal(await namedField.count(),1,'Closed search must leave a unique field label');
      await findGroup.click();
      const picker=page.getByRole('dialog',{name:'Επιλογή · Τμήμα',exact:true});
      const query=picker.getByRole('searchbox',{name:'Αναζήτηση στη λίστα'});
      await query.fill('ΛΕΜΕΣΟΣ 8');
      assert.equal(await namedField.count(),1,'The dialog must have its own accessible name');
      await query.press('Enter');
      await picker.getByRole('button',{name:'Τμήμα 8 · Λεμεσός'}).waitFor();
      assert.equal(await groupField.inputValue(),'','Typing in the filter must never commit a choice');
      await query.fill('Ανύπαρκτο');
      await picker.getByRole('button',{name:'Καθαρισμός αναζήτησης'}).click();
      assert.equal(await query.inputValue(),'');
      await query.fill('Λεμεσός');
      await query.press('Escape');
      await page.getByRole('dialog',{name:'Επιλογή · Τμήμα',includeHidden:true}).waitFor({state:'detached'});
      assert.ok(await findGroup.evaluate(el=>el===document.activeElement));
      assert.equal(new URL(page.url()).searchParams.get('group_id'),'unavailable');
      // Keep the real wrapper mounted while its child control is replaced.
      // Restore the original Svelte-owned node before testing a real selection.
      await findGroup.click();
      await groupField.evaluate(select=>{
        const replacement=select.cloneNode(true);
        replacement.options[1].textContent='Συνθετικό νέο τμήμα';
        window.originalChoiceControl=select;
        select.replaceWith(replacement);
      });
      await page.getByRole('dialog',{name:'Επιλογή · Τμήμα',includeHidden:true}).waitFor({state:'detached'});
      await findGroup.click();
      await query.fill('συνθετικο νεο');
      await picker.getByRole('button',{name:'Συνθετικό νέο τμήμα',exact:true}).waitFor();
      await query.press('Escape');
      await page.getByRole('dialog',{name:'Επιλογή · Τμήμα',includeHidden:true}).waitFor({state:'detached'});
      await groupField.evaluate(replacement=>{
        replacement.replaceWith(window.originalChoiceControl);
        delete window.originalChoiceControl;
      });
      await findGroup.click();
      assert.equal(await query.inputValue(),'');
      await query.fill('ΔΟΚΙΜΑΣΤΙΚΟ U10');
      await query.press('ArrowDown');
      await page.keyboard.press('Enter');
      await page.waitForURL(url=>url.searchParams.get('group_id')===group);
      const plans=page.getByTestId('academy-private-training-plans');
      const designPlan=plans.getByRole('button',{name:'Σχεδιασμός ασκήσεων: Πάσα, κίνηση και συνεργασία',exact:true});
      await designPlan.waitFor();
      assert.equal(await groupField.inputValue(),group);
      await page.evaluate(()=>document.fonts.ready);
      assert.ok(await groupField.evaluate(select=>{
        const style=getComputedStyle(select),measure=document.createElement('canvas').getContext('2d');
        measure.font=style.font;
        const textWidth=measure.measureText(select.selectedOptions[0].label).width;
        return textWidth+parseFloat(style.paddingLeft)+parseFloat(style.paddingRight)+20<=select.clientWidth;
      }),'The selected training group must fit beside the search button and native arrow');
      largeRoster=false;
      assert.equal((await plans.locator('.plan-facts > div').filter({has:page.getByText('Ασκήσεις',{exact:true})}).locator('dd').textContent()).trim(),'2',
        'The plan must retain its visible frozen drill count');
      const dateLayout=await plans.locator('.plan-date strong').first().evaluate(element=>{
        const range=document.createRange();range.selectNodeContents(element);
        const rectangles=[...range.getClientRects()],container=element.parentElement.getBoundingClientRect();
        return {lines:rectangles.length,right:rectangles.at(-1)?.right,containerRight:container.right};
      });
      assert.equal(dateLayout.lines,1,'session day/month must remain on one line at '+viewport.name);
      assert.ok(dateLayout.right<=dateLayout.containerRight,'session date must fit its column at '+viewport.name);
      await assertFit('plan list');await capture('plans');
      await designPlan.click();
      const builder=page.getByTestId('academy-training-drill-builder'),flow=builder.locator('.sequence');
      await builder.locator('.catalogue>li').last().waitFor();
      assert.equal(await flow.locator('>li').count(),2);
      assert.equal(await flow.locator('[data-drill-object="player"]').first().getAttribute('transform'),'translate(120 200)','session must show frozen version');
      assert.equal(await builder.locator('.catalogue>li').first().locator('[data-drill-object="player"]').first().getAttribute('transform'),'translate(450 200)','catalogue must show current version');
      const save=builder.getByRole('button',{name:'Αποθήκευση πλήρους πλάνου',exact:true});
      assert.equal(await save.isDisabled(),true);
      for(const title of titles.slice(2))await builder.locator('.catalogue>li').filter({hasText:title}).getByRole('button',{name:'Προσθήκη',exact:true}).click();
      assert.equal(await flow.locator('>li').count(),4);assert.equal(await save.isEnabled(),true);
      assert.deepEqual(await builder.getByTestId('training-drill-minute-range').allTextContents(),['0–20′','20–40′','40–50′','50–60′']);
      await flow.locator('>li').nth(3).getByRole('button',{name:'Μετακίνηση πάνω: '+titles[3]}).click();
      assert.ok((await flow.locator('>li').nth(2).innerText()).includes(titles[3]));
      await flow.locator('>li').nth(3).getByLabel('Λεπτά',{exact:true}).fill('5');assert.equal(await save.isDisabled(),true);
      await flow.locator('>li').nth(3).getByLabel('Λεπτά',{exact:true}).fill('10');assert.equal(await save.isEnabled(),true);
      // The exact total alone cannot bypass the existing minimum game time.
      await flow.locator('>li').nth(1).getByLabel('Λεπτά',{exact:true}).fill('15');
      await flow.locator('>li').nth(3).getByLabel('Λεπτά',{exact:true}).fill('15');assert.equal(await save.isDisabled(),true);
      await flow.locator('>li').nth(1).getByLabel('Λεπτά',{exact:true}).fill('20');
      await flow.locator('>li').nth(3).getByLabel('Λεπτά',{exact:true}).fill('10');
      await assertFit('session composer');await capture('composer');
      await save.click();await builder.getByTestId('training-execution-timer').waitFor();
      assert.equal(writes.filter(write=>write.path.endsWith('/delivery')).length,1);
      assert.equal(sequence[0].drill_version,2);assert.equal(sequence[0].animation.frames[0].positions[0].x,20);
      const timer=builder.getByTestId('training-execution-timer');
      await timer.getByRole('button',{name:'Έναρξη / συνέχεια'}).click();assert.equal(await timer.getByRole('button',{name:'Παύση',exact:true}).isEnabled(),true);
      await timer.getByRole('button',{name:'Παύση',exact:true}).click();
      // Reordering preserves the budget; a stale sequence save still blocks.
      await flow.locator('>li').nth(3).getByRole('button',{name:'Μετακίνηση πάνω: '+titles[2]}).click();
      conflict=true;await save.click();await builder.getByRole('alert').filter({hasText:'Άλλαξε η προπόνηση'}).waitFor();
      assert.equal(await builder.locator('.sequence').count(),0);conflict=false;
      await builder.getByRole('button',{name:'Κλείσιμο & ανανέωση'}).click();
      const approve=plans.getByRole('button',{name:'Έγκριση προγράμματος 7',exact:true});
      await approve.waitFor();assert.equal(await approve.isDisabled(),true);
      await plans.getByRole('checkbox',{name:/Εξέτασα το επίσημο πρόγραμμα/}).check();
      await approve.click();await plans.getByRole('button',{name:'Προεπισκόπηση αποδεκτών'}).waitFor();
      assert.ok(writes.some(write=>write.path.endsWith('/approve')));
      assert.ok(!writes.some(write=>write.path.endsWith('/publish')),'approval must not publish');

      analysisFixture=true;
      await page.goto(base+'/admin/schedule',{waitUntil:'domcontentloaded'});
      const analysisOpen=page.getByTestId('admin-training-analysis-open');
      await analysisOpen.waitFor();
      assert.equal(await analysisOpen.count(),1,'cancelled and archived sessions have no video analysis');
      const writesBeforeAnalysis=writes.length;
      await analysisOpen.click();
      const studio=page.getByTestId('match-analysis-studio');
      await studio.waitFor();
      assert.equal(await studio.getAttribute('data-context-kind'),'training');
      assert.match(await studio.getByTestId('analysis-training-context').textContent(),/Συνθετική προπόνηση ανάλυσης/);
      await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).check();
      await studio.getByTestId('analysis-video-input').setInputFiles({name:'synthetic.webm',mimeType:'video/webm',buffer:videoBytes});
      await page.waitForFunction(()=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.readyState>=2&&Number.isFinite(v.duration)&&v.duration>0;});
      await studio.getByRole('button',{name:'3 Πάσα',exact:true}).click();
      assert.equal(await studio.getByTestId('analysis-event-list').getByRole('button').count(),1);
      await assertFit('training analysis');
      assert.equal(writes.length,writesBeforeAnalysis,'local analysis does not write training or media records');
      const refreshedUrl=await studio.getByTestId('analysis-video').evaluate(v=>v.currentSrc);
      assert.ok(refreshedUrl.startsWith('blob:'));
      await page.getByRole('button',{name:'Ανανέωση',exact:true}).first().click();
      await studio.waitFor({state:'detached'});
      await page.waitForFunction(url=>window.analysisRevokedUrls.includes(url),refreshedUrl);
      await analysisOpen.click();
      await studio.waitFor();assert.equal(await studio.getByTestId('analysis-video').count(),0);
      assert.equal(await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).isChecked(),false);
      await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).check();
      await studio.getByTestId('analysis-video-input').setInputFiles({name:'synthetic.webm',mimeType:'video/webm',buffer:videoBytes});
      await page.waitForFunction(()=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.readyState>=2&&Number.isFinite(v.duration)&&v.duration>0;});
      await studio.getByRole('button',{name:'3 Πάσα',exact:true}).click();
      const revokedRoleUrl=await studio.getByTestId('analysis-video').evaluate(v=>v.currentSrc);
      assert.ok(revokedRoleUrl.startsWith('blob:'));
      // Exercise the real admin layout's focus revalidation without a page reload.
      role='editor';await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
      await page.getByRole('alert').filter({hasText:'Η προβολή επιτρέπεται μόνο'}).waitFor();
      await studio.waitFor({state:'detached'});
      await page.waitForFunction(url=>window.analysisRevokedUrls.includes(url),revokedRoleUrl);
      assert.equal(await analysisOpen.count(),0);
      role='super_admin';await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
      await analysisOpen.waitFor();await analysisOpen.click();await studio.waitFor();
      assert.equal(await studio.getByTestId('analysis-video').count(),0);
      assert.equal(await studio.getByTestId('analysis-event-list').count(),0);
      assert.equal(await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).isChecked(),false);
      assert.equal(await studio.getByTestId('analysis-video-input').count(),0);
      await studio.getByRole('button',{name:'Κλείσιμο & εκκαθάριση',exact:true}).click();
      await studio.waitFor({state:'detached'});
      role='coach';await page.goto(base+'/admin/schedule',{waitUntil:'domcontentloaded'});
      await analysisOpen.waitFor();assert.equal(await analysisOpen.count(),1,'assigned coach sees the verified active session');
      assert.equal(await findGroup.count(),0,'Short lists should retain a single native control');
      await analysisOpen.click();await studio.waitFor();
      await studio.getByRole('button',{name:'Κλείσιμο & εκκαθάριση',exact:true}).click();
      await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});await cards.nth(3).waitFor();
      assert.equal(await page.locator('[data-row-action=edit]').count(),0);
      const proposals=page.getByRole('button',{name:'Πρόταση αλλαγής',exact:true,includeHidden:true});
      assert.equal(await proposals.count(),4);
      const writesBeforeProposals=writes.length;
      for(let index=0;index<4;index++){
        await revealRecordAction(proposals.nth(index));
        assert.equal(await proposals.nth(index).isVisible(),true);
      }
      assert.equal(writes.length,writesBeforeProposals,'Revealing coach proposal actions must not write');
      role='editor';const before=reads.filter(read=>read==='/api/admin/academy/drills').length;
      await page.reload({waitUntil:'domcontentloaded'});await page.getByRole('alert').filter({hasText:'Δεν έχετε δικαίωμα πρόσβασης'}).waitFor();
      assert.equal(await cards.count(),0);assert.equal(reads.filter(read=>read==='/api/admin/academy/drills').length,before);
      await page.goto(base+'/admin/schedule',{waitUntil:'domcontentloaded'});
      await page.getByRole('alert').filter({hasText:'Η προβολή επιτρέπεται μόνο'}).waitFor();
      assert.equal(await analysisOpen.count(),0);assert.equal(await studio.count(),0);
      assert.deepEqual(errors,[]);assert.deepEqual(unexpected,[]);
      results.push({viewport:viewport.name,status:'passed',route:'admin-coaching-organization',writes:writes.map(write=>({method:write.method,path:write.path})),
        frozenSnapshot:true,lazyMedia:true,searchAndStates:true,gameQuota:true,versionConflict:true,approvalDoesNotPublish:true,deniedRole:true,trainingVideoContext:true});
    } finally {releaseRead?.();await context.close();}
  }
  return results;
}
