import assert from 'node:assert/strict';
import path from 'node:path';

// Reused by the existing isolated UI audit. No request reaches a live API.
export async function verifyAdminFacilityDirectory(browser, base, artifacts) {
  const academy='lefteria_fc_academy',club='lefteria_fc';
  const id=n=>'30000000-0000-4000-8000-'+String(n).padStart(12,'0');
  const city=id(1),otherCity=id(2),location=id(3),sibling=id(4),otherLocation=id(5);
  const scope=id(6),otherScope=id(7),teamScope=id(8),otherTeamScope=id(9);
  const field=id(10),secondField=id(11),hiddenField=id(12),inactiveField=id(13);
  const trainingBase=id(20),unlinkedBase=id(21),unavailableBase=id(22),siblingBase=id(23);
  const clubField=id(30),clubOtherField=id(31),clubBase=id(32),otherTeamField=id(33);
  const results=[];
  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}]) {
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce'});
    let releaseRead;
    try {
      const page=await context.newPage();page.setDefaultTimeout(15000);
      const errors=[],unexpected=[],reads=[],writes=[];
      let role='super_admin',write=true,locationOnly=false,mode='hold',failCreate=false;
      const record=(n,name,extra={})=>({id:n,name,organization_id:academy,scope_id:scope,is_active:true,...extra});
      const fields=[
        record(field,'Δοκιμαστικό γήπεδο Λιμάνι',{address:'Οδός Παραλίας 12 · Λεμεσός',google_maps_url:'https://www.google.com/maps?q=Limassol'}),
        record(secondField,'Δοκιμαστικό γήπεδο Πολεμίδια',{address:'Λεωφόρος Αθλητισμού και Νεολαίας 24, Κάτω Πολεμίδια, Λεμεσός · είσοδος από τη δυτική πλευρά',google_maps_url:null}),
        record(hiddenField,'Γήπεδο άλλης πόλης',{scope_id:otherScope,address:'Πάφος'}),
        record(inactiveField,'Ανενεργό γήπεδο',{is_active:false})
      ];
      const bases=[
        record(trainingBase,'Βάση προπόνησης Λιμάνι',{academy_city_id:city,academy_location_id:location,playing_field_id:field,address:'Οδός Προπόνησης 8',google_maps_url:'https://www.google.com/maps?q=LimassolTraining'}),
        record(unlinkedBase,'Βάση χωρίς σύνδεση',{academy_city_id:city,academy_location_id:location,playing_field_id:null,address:null,google_maps_url:null}),
        record(unavailableBase,'Βάση με μη διαθέσιμη σύνδεση',{academy_city_id:city,academy_location_id:location,playing_field_id:hiddenField,address:'Δοκιμαστική διεύθυνση',google_maps_url:'javascript:alert(1)'}),
        record(siblingBase,'Βάση δεύτερης τοποθεσίας',{academy_city_id:city,academy_location_id:sibling,playing_field_id:secondField})
      ];
      const clubFields=[
        record(clubField,'Γήπεδο πρώτης ομάδας',{organization_id:club,scope_id:teamScope,address:'Δοκιμαστική οδός συλλόγου',google_maps_url:'https://www.google.com.cy/maps?q=fixture'}),
        record(clubOtherField,'Δεύτερο γήπεδο συλλόγου',{organization_id:club,scope_id:teamScope,address:null,google_maps_url:'https://google.com.evil.test/maps'}),
        record(otherTeamField,'Γήπεδο άλλης ομάδας',{organization_id:club,scope_id:otherTeamScope})
      ];
      const clubBases=[record(clubBase,'Βάση πρώτης ομάδας',{organization_id:club,scope_id:teamScope,playing_field_id:clubField,address:'Οδός συλλόγου 6'})];
      const directory=owner=>owner===academy?{
        organization_id:academy,
        cities:[{id:city,name:'Λεμεσός',slug:'lemesos',is_active:true},...(!locationOnly?[{id:otherCity,name:'Πάφος',slug:'pafos',is_active:true}]:[])],
        locations:[{id:location,name:'Δοκιμαστική τοποθεσία Α',slug:'site-a',city_id:city,is_active:true,can_manage:write},
          ...(!locationOnly?[{id:sibling,name:'Δοκιμαστική τοποθεσία Β',slug:'site-b',city_id:city,is_active:true,can_manage:write},
            {id:otherLocation,name:'Τοποθεσία Πάφου',slug:'pafos-site',city_id:otherCity,is_active:true,can_manage:write}]:[])],
        scopes:[{id:scope,organization_id:academy,academy_city_id:city,team_id:null,team_name:null,can_write_catalog:write&&!locationOnly},
          ...(!locationOnly?[{id:otherScope,organization_id:academy,academy_city_id:otherCity,team_id:null,team_name:null,can_write_catalog:write}]:[])],
        groups:[],unassigned_groups:[],unscoped_teams:[],opponents:[],match_drafts:[],
        playing_fields:fields.filter(row=>!locationOnly||row.scope_id===scope),
        training_bases:bases.filter(row=>!locationOnly||row.academy_location_id===location)
      }:{organization_id:club,cities:[],locations:[],groups:[],unassigned_groups:[],unscoped_teams:[],opponents:[],match_drafts:[],
        scopes:[{id:teamScope,organization_id:club,academy_city_id:null,team_id:id(40),team_name:'Πρώτη ομάδα',can_write_catalog:write},
          {id:otherTeamScope,organization_id:club,academy_city_id:null,team_id:id(41),team_name:'Άλλη ομάδα',can_write_catalog:write}],
        playing_fields:clubFields,training_bases:clubBases};
      page.on('pageerror',error=>errors.push(error.message));
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(),url=new URL(request.url()),pathname=url.pathname.replace(/\/$/,'');
        const send=(status,json)=>route.fulfill({status,json});
        if(pathname==='/api/admin/auth/me')return send(200,{user:{id:id(90),username:'synthetic-facility-admin',name:'Δοκιμαστική Διαχείριση',role,
          permissions:role==='super_admin'?['*:*']:role==='manager'?['academy:read','teams:read',...(write?['academy:write','teams:write']:[])]:['news:read'],
          organizations:[{id:academy,name:'Lefteria FC Academy'},{id:club,name:'Lefteria FC'}]},expires_at:'2090-01-01T00:00:00Z'});
        if(pathname==='/api/admin/auth/profile/photo')return send(404,{code:'synthetic_no_profile_photo'});
        if(pathname!=='/api/admin/football/territories'){unexpected.push(request.method()+' '+pathname);return send(503,{code:'unexpected_fixture_request'});}
        const owner=url.searchParams.get('organization_id');assert.ok([academy,club].includes(owner));
        if(request.method()==='GET') {
          reads.push(owner);
          if(mode==='hold')await new Promise(resolve=>{releaseRead=resolve;});
          if(mode==='error')return send(503,{code:'synthetic_unavailable'});
          if(mode==='denied')return send(403,{code:'synthetic_denied'});
          if(mode==='wrong')return send(200,directory(owner===academy?club:academy));
          const value=directory(owner);
          return send(200,mode==='empty'?{...value,playing_fields:[],training_bases:[]}:value);
        }
        assert.equal(request.method(),'POST');assert.equal(request.headers()['x-lefteria-admin'],'1');
        const body=request.postDataJSON();writes.push({owner,...body});
        assert.ok(write&&['super_admin','manager'].includes(role));
        assert.ok(['playing_field','training_base'].includes(body.kind));
        assert.equal(body.data.scope_id,owner===academy?scope:teamScope);
        if(body.kind==='playing_field')assert.equal(locationOnly,false,'A site grant cannot write the city field directory');
        if(body.kind==='training_base'&&owner===academy)assert.equal(body.data.location_id,location);
        if(owner===club)assert.equal(Object.hasOwn(body.data,'location_id'),false);
        if(failCreate)return send(409,{code:'synthetic_conflict'});
        const created=id(100+writes.length),row=record(created,body.data.name,{...body.data,organization_id:owner,
          ...(body.kind==='training_base'&&owner===academy?{academy_city_id:city,academy_location_id:location}:{})});
        (owner===academy?(body.kind==='playing_field'?fields:bases):(body.kind==='playing_field'?clubFields:clubBases)).push(row);
        return send(201,{kind:body.kind,organization_id:owner,id:created});
      });
      const directoryView=page.getByTestId('facility-directory');
      const detail=page.getByTestId('facility-detail');
      const select=n=>page.getByTestId('facility-select-'+n);
      const tab=name=>page.getByTestId('territory-context-tabs').getByRole('button',{name,exact:true}).click();
      const refresh=()=>page.getByRole('button',{name:'Ανανέωση καταλόγου',exact:true}).click();
      const visit=async suffix=>{await page.goto(base+'/admin/territories'+suffix,{waitUntil:'domcontentloaded',timeout:30000});};
      const assertFit=async label=>assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),label+' overflows '+viewport.name);
      const capture=async name=>{
        if(!artifacts)return;
        await page.getByRole('heading',{level:1,name:'Πόλεις, τοποθεσίες & γήπεδα',exact:true}).waitFor();
        // The authorized desktop breadcrumb can replace the visible page heading.
        await page.evaluate(async()=>{
          await document.fonts.ready;
          if(document.activeElement instanceof HTMLElement)document.activeElement.blur();
          window.scrollTo(0,0);
        });
        await page.screenshot({path:path.join(artifacts,`facilities-${name}-${viewport.name}.png`),fullPage:true,animations:'disabled'});
        await directoryView.evaluate(element=>window.scrollTo(0,element.getBoundingClientRect().top+window.scrollY-110));
        await page.screenshot({path:path.join(artifacts,`facilities-${name}-viewport-${viewport.name}.png`),animations:'disabled'});
      };

      await visit('?tab=fields');
      await page.getByText('Φόρτωση επαληθευμένου καταλόγου…',{exact:true}).waitFor();
      assert.equal(await detail.count(),0);mode='ok';releaseRead?.();releaseRead=null;
      await select(field).waitFor();assert.equal(await page.getByTestId('facility-list').locator('button').count(),2);
      assert.match(await detail.innerText(),/Δοκιμαστικό γήπεδο Λιμάνι/);
      assert.equal(await page.getByTestId('facility-map').getAttribute('href'),'https://www.google.com/maps?q=Limassol');
      assert.match(await page.getByTestId('facility-map').getAttribute('rel'),/noopener/);
      const readsBeforeBrowsing=reads.length;
      await page.getByTestId('facility-search').fill('πολεμιδια');await select(secondField).waitFor();
      assert.equal(await select(field).count(),0);assert.match(await detail.innerText(),/Λεωφόρος Αθλητισμού/);
      assert.equal(await page.getByTestId('facility-map-state').getAttribute('data-state'),'missing');
      await page.getByTestId('facility-search').fill('παραλιας');await select(field).waitFor();
      assert.equal(await select(secondField).count(),0);
      await page.getByTestId('facility-search').fill('δεν-υπάρχει');await page.getByTestId('facility-no-match').waitFor();
      assert.equal(await detail.count(),0);assert.equal(await page.getByTestId('facility-empty').count(),0);
      await page.getByTestId('facility-clear').click();await select(secondField).focus();await page.keyboard.press('Enter');
      assert.equal(await select(secondField).getAttribute('aria-pressed'),'true');
      assert.match(await detail.innerText(),/Κάτω Πολεμίδια/);assert.equal(reads.length,readsBeforeBrowsing);
      await assertFit('Academy fields');await capture('academy-fields');

      await page.getByRole('button',{name:'+ Νέο γήπεδο',exact:true}).click();
      const fieldForm=page.getByTestId('academy-add-city-field');
      await fieldForm.getByLabel('Όνομα γηπέδου').fill('Νέο δοκιμαστικό γήπεδο');
      await fieldForm.getByLabel('Διεύθυνση',{exact:true}).fill('Δοκιμαστική διεύθυνση 15');
      await fieldForm.getByLabel('Google Maps',{exact:true}).fill('https://www.google.com/maps?q=fixture');
      await select(field).click();await page.getByTestId('facility-search').fill('πολεμιδια');
      assert.equal(await fieldForm.getByLabel('Όνομα γηπέδου').inputValue(),'Νέο δοκιμαστικό γήπεδο');
      assert.equal(writes.length,0);failCreate=true;
      await fieldForm.getByRole('button',{name:'Προσθήκη γηπέδου',exact:true}).click();
      await page.getByRole('alert').filter({hasText:'Υπάρχει ήδη καταχώριση'}).waitFor();
      assert.equal(await fieldForm.getByLabel('Διεύθυνση',{exact:true}).inputValue(),'Δοκιμαστική διεύθυνση 15');
      failCreate=false;await fieldForm.getByRole('button',{name:'Προσθήκη γηπέδου',exact:true}).click();
      await select(id(102)).waitFor();assert.equal(await fieldForm.count(),0);
      assert.equal(writes[1].data.google_maps_url,'https://www.google.com/maps?q=fixture');

      await tab('Βάσεις προπονήσεων');await select(trainingBase).waitFor();
      assert.equal(await page.getByTestId('facility-list').locator('button').count(),3);
      assert.equal(await page.getByTestId('facility-linked-field').getAttribute('data-state'),'available');
      assert.match(await page.getByTestId('facility-linked-field').innerText(),/Δοκιμαστικό γήπεδο Λιμάνι/);
      await select(unlinkedBase).click();assert.equal(await page.getByTestId('facility-linked-field').getAttribute('data-state'),'none');
      await select(unavailableBase).click();assert.equal(await page.getByTestId('facility-linked-field').getAttribute('data-state'),'unavailable');
      assert.equal(await page.getByTestId('facility-map-state').getAttribute('data-state'),'unavailable');
      assert.equal(await page.getByTestId('facility-map').count(),0);
      assert.equal((await directoryView.innerText()).includes('Γήπεδο άλλης πόλης'),false);
      await select(trainingBase).click();await assertFit('Academy bases');await capture('academy-bases');
      const baseForm=page.getByRole('region',{name:/Βάσεις προπονήσεων της τοποθεσίας/}).locator('form');
      await baseForm.getByLabel('Όνομα',{exact:true}).fill('Νέα δοκιμαστική βάση');
      await baseForm.getByLabel('Συνδεδεμένο γήπεδο (προαιρετικό)').selectOption(field);
      await select(unlinkedBase).click();assert.equal(await baseForm.getByLabel('Όνομα',{exact:true}).inputValue(),'Νέα δοκιμαστική βάση');
      await baseForm.getByRole('button',{name:'Αποθήκευση βάσης',exact:true}).click();await select(id(103)).waitFor();
      await select(id(103)).click();assert.match(await page.getByTestId('facility-linked-field').innerText(),/Δοκιμαστικό γήπεδο Λιμάνι/);
      assert.equal(writes[2].data.playing_field_id,field);
      await page.getByTestId('facility-search').fill('Λιμάνι');
      await page.getByTestId('territory-location').selectOption(sibling);await select(siblingBase).waitFor();
      assert.equal(await page.getByTestId('facility-search').inputValue(),'');assert.equal(await select(trainingBase).count(),0);
      assert.match(await detail.innerText(),/Βάση δεύτερης τοποθεσίας/);
      await page.getByTestId('territory-city').selectOption(otherCity);await page.getByTestId('facility-empty').waitFor();
      assert.equal(await detail.count(),0);

      await page.getByTestId('territory-organization').selectOption(club);await select(clubField).waitFor();
      // The existing route reapplies its explicit tab=fields deep link when
      // the organization's available tabs change; navigate to bases normally.
      await tab('Βάσεις προπονήσεων');await select(clubBase).waitFor();
      assert.match(await page.getByTestId('facility-linked-field').innerText(),/Γήπεδο πρώτης ομάδας/);
      assert.equal((await directoryView.innerText()).includes('Λιμάνι'),false);
      const clubBaseForm=page.getByRole('region',{name:/Βάσεις προπονήσεων της ομάδας/}).locator('form');
      await clubBaseForm.getByLabel('Όνομα',{exact:true}).fill('Νέα βάση συλλόγου');
      await clubBaseForm.getByLabel('Συνδεδεμένο γήπεδο (προαιρετικό)').selectOption(clubField);
      await clubBaseForm.getByRole('button',{name:'Αποθήκευση βάσης',exact:true}).click();await select(id(104)).waitFor();
      await tab('Γήπεδα αγώνων');await select(clubField).waitFor();await select(clubOtherField).click();
      assert.equal(await page.getByTestId('facility-map-state').getAttribute('data-state'),'unavailable');
      assert.equal(await page.getByTestId('facility-map').count(),0);assert.equal(await select(otherTeamField).count(),0);
      await select(clubField).click();
      assert.equal(await page.getByTestId('facility-map').getAttribute('href'),'https://www.google.com.cy/maps?q=fixture');
      await assertFit('First-team fields');await capture('club-fields');
      const clubForm=page.getByTestId('first-team-catalog').locator('form');
      await clubForm.getByLabel('Όνομα',{exact:true}).fill('Νέο γήπεδο συλλόγου');
      await clubForm.getByLabel('Διεύθυνση',{exact:true}).fill('Δοκιμαστική οδός 2');
      await clubForm.getByRole('button',{name:'Αποθήκευση',exact:true}).click();await select(id(105)).waitFor();
      await page.getByTestId('facility-search').fill('συλλόγου');
      await page.getByTestId('territory-team').selectOption(otherTeamScope);await select(otherTeamField).waitFor();
      assert.equal(await page.getByTestId('facility-search').inputValue(),'');assert.equal(await select(clubField).count(),0);

      role='manager';write=false;locationOnly=true;
      await visit('?organization_id='+academy+'&tab=fields');await select(field).waitFor();
      assert.equal(await page.getByRole('button',{name:'+ Νέο γήπεδο',exact:true}).count(),0);
      await tab('Βάσεις προπονήσεων');await select(trainingBase).waitFor();
      assert.equal(await page.getByRole('button',{name:'Αποθήκευση βάσης',exact:true}).count(),0);
      write=true;await page.reload({waitUntil:'domcontentloaded'});await select(field).waitFor();
      assert.equal(await page.getByRole('button',{name:'+ Νέο γήπεδο',exact:true}).count(),0);
      await tab('Βάσεις προπονήσεων');await select(trainingBase).waitFor();
      assert.equal(await page.getByRole('button',{name:'Αποθήκευση βάσης',exact:true}).isEnabled(),true);
      assert.equal(await select(siblingBase).count(),0);

      mode='error';await refresh();await page.getByRole('alert').filter({hasText:'Ο κατάλογος δεν είναι διαθέσιμος.'}).waitFor();
      assert.equal(await directoryView.count(),0);mode='ok';await refresh();await select(trainingBase).waitFor();
      mode='wrong';await refresh();await page.getByRole('alert').filter({hasText:'Μη επαληθευμένη απάντηση καταλόγου.'}).waitFor();
      assert.equal(await detail.count(),0);mode='ok';await refresh();await select(trainingBase).waitFor();
      mode='empty';await refresh();await page.getByTestId('facility-empty').waitFor();assert.equal(await detail.count(),0);
      mode='ok';await refresh();await select(trainingBase).waitFor();
      role='editor';mode='denied';await refresh();
      await page.getByRole('alert').filter({hasText:'Δεν έχετε δικαίωμα πρόσβασης στον επιλεγμένο οργανισμό.'}).waitFor();
      assert.equal(await directoryView.count(),0);assert.equal(await detail.count(),0);
      mode='ok';const readsBeforeDeniedVisit=reads.length;
      await visit('?organization_id='+academy+'&tab=fields');
      await page.getByRole('alert').filter({hasText:'Δεν έχετε δικαίωμα πρόσβασης στον επιλεγμένο οργανισμό.'}).waitFor();
      assert.equal(reads.length,readsBeforeDeniedVisit,'Denied role must not request the directory');
      assert.deepEqual(errors,[]);assert.deepEqual(unexpected,[]);assert.equal(writes.length,5);
      results.push({viewport:viewport.name,route:'/admin/territories',status:'passed',reads:reads.length,writes:writes.length,
        checks:['scoped-fields-and-bases','search-selection-keyboard','missing-and-unavailable-links','safe-maps','draft-retention-and-retry','all-four-create-paths','scope-reset','read-only-and-location-manager','loading-error-empty-denial']});
    } finally {releaseRead?.();await context.close();}
  }
  return results;
}
