// Local, synthetic full SvelteKit app. Start the server with the real
// ACADEMY_MOBILE_AGE_PATHWAY_ENABLED private var on/off before running.
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {chromium} from 'playwright';

const url=new URL(process.env.LEFTERIA_ACADEMY_AGE_ROUTING_URL??'http://127.0.0.1:4173');
assert.equal(url.hostname,'127.0.0.1','Expected a disposable loopback frontend');
assert.equal(url.protocol,'http:');
const disabled=process.argv.includes('--off');
const age='/api/mobile/hub/training-delivery/age-pathway';
const adult='/api/mobile/hub/training-adult-pathway';
const isYouth=x=>/^\/api\/mobile\/hub\/(?:training-enrollment|training-delivery$|player-classrooms|player-quizzes|learning\/|football-iq\/)/u.test(x)&&x!==age;
const token='synthetic-academy-pathway-authorization';
const id='11111111-1111-4111-8111-111111111111';
const title='Συνθετικό μάθημα ενηλίκων';
const body='Δοκιμαστικό κείμενο χωρίς στοιχεία προσώπων.';
const accessible_text='Ισότιμη γραπτή περιγραφή για τη συνθετική δοκιμή.';
const sha=createHash('sha256').update('academy-adult-editorial:lefteria_fc_academy:el:v1');
for(const field of [title,body,accessible_text]){
  const bytes=Buffer.from(field),length=Buffer.alloc(4);
  length.writeUInt32BE(bytes.length);
  sha.update(length).update(bytes);
}
const lesson={locale:'el',revision:1,digest:sha.digest('hex'),title,body,accessible_text};
const club='lefteria_fc',academy='lefteria_fc_academy';
const feedback='/api/mobile/player/coach-feedback';
const clubFeedback='Συνθετικό προσωπικό μήνυμα από τον προπονητή της Πρώτης Ομάδας.';
const clubTitle='Συνθετικό μάθημα Πρώτης Ομάδας';
const clubLesson={id:'11111111-1111-4111-8111-111111111112',revision_id:'11111111-1111-4111-8111-111111111113',
  organization_id:club,audience:'player',title:clubTitle,body:'Ξεχωριστή συνθετική ύλη Πρώτης Ομάδας.',
  published_at:'2025-01-01T00:00:00Z',age_min:null,age_max:null};
const clubFields=['positioning','defending','attacking','transition','passing','movement',
  'teamwork','rules','decision_making','goalkeeping','general'];
const clubClassroom={organization_id:club,audience:'player',verified_position:'defender',
  lessons:{approved:1,completed:0,next_title:clubTitle,next_kind:'article'},
  quizzes:{started:false,completed_weeks:0,current_week:1,next_quiz_title:null,next_quiz_topic:null},
  subjects:clubFields.map(topic=>({topic,published_quizzes:0,completed_quizzes:0,correct_answers:0,total_answers:0,
    approved_lessons:0,completed_lessons:0}))};
const browser=await chromium.launch();
try{
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-CY',serviceWorkers:'block'});
    try{
      const page=await context.newPage();
      page.setDefaultTimeout(14_000);
      const failures=[], calls=[], legacyCalls=[];
      let role='player', pathway={status:'adult'}, code=200, hold=null, edition=lesson, clubAllowed=true, clubComplete=false;
      page.on('pageerror',error=>failures.push(String(error)));
      await page.addInitScript(value=>localStorage.setItem('mobile_token',value),token);
      await page.route('**/*',async route=>{
        const req=route.request(),target=new URL(req.url());
        if(target.origin!==url.origin)return route.abort();
        if(!target.pathname.startsWith('/api/'))return route.continue();
        const headers={'Cache-Control':'private, no-store','Content-Type':'application/json'};
        const send=(data,status=200)=>route.fulfill({status,headers,body:typeof data==='string'?data:JSON.stringify(data)}).catch(()=>{});
        const isAge=target.pathname===age,isAdult=target.pathname===adult;
        if(isAge||isAdult){
          assert.equal(req.method(),'GET');
          assert.equal(req.headers().authorization,'Bearer '+token);
          assert.equal(target.search,'');assert.equal(req.postData(),null);
        }
        calls.push(target.pathname);
        if(target.pathname==='/api/mobile/auth/me')return send({id,phone:'+35799990001',role,name:'Synthetic Academy Player',
          platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-01-01T00:00:00Z',
          current_role_available:true,available_roles:[role],linked_player_ids:[],academy_group_ids:[]});
        if(isAge){
          const snapshot=pathway,status=code;
          if(hold){const pending=hold;hold=null;await pending;}
          return send(snapshot,status);
        }
        if(isAdult)return send(edition,edition?200:403);
        if(target.pathname===feedback){
          assert.equal(req.method(),'GET');
          assert.equal(req.headers().authorization,'Bearer '+token);
          assert.equal(target.search,'?offset=0');
          if(role!=='player')return send({},403);
          return send({items:[{id:clubLesson.id,organization_id:club,coach_name:'Συνθετικός προπονητής',
            message:clubFeedback,sent_at:'2025-01-08T00:00:00Z'}]});
        }
        if(target.pathname==='/api/mobile/hub/training-enrollment')return send({status:'not_started',created:false});
        if(isYouth(target.pathname)&&target.searchParams.has('organization_id')){
          const owner=target.searchParams.get('organization_id');
          legacyCalls.push({path:target.pathname,owner});
          if(owner!==club||role!=='player'||!clubAllowed)return send({},403);
          switch(target.pathname){
            case '/api/mobile/hub/learning/next':
              return send({organization_id:club,audience:'player',next:clubComplete?null:clubLesson});
            case '/api/mobile/hub/learning/schedule':
              return send({organization_id:club,audience:'player',started_at:'2025-01-01T00:00:00Z',next_due_at:'2025-01-08T00:00:00Z',cadence_days:7});
            case '/api/mobile/hub/learning/deliveries':
              return send({organization_id:club,audience:'player',items:[]});
            case '/api/mobile/hub/learning/complete':
              assert.equal(req.method(),'POST');
              assert.deepEqual(req.postDataJSON(),{content_id:clubLesson.id,revision_id:clubLesson.revision_id});
              clubComplete=true;
              return send({organization_id:club,audience:'player',completed_id:clubLesson.id,completed_revision_id:clubLesson.revision_id});
            case '/api/mobile/hub/player-classrooms':
              return send(clubClassroom);
            case '/api/mobile/hub/player-quizzes/next':
              return send({organization_id:club,started:false,quiz:null});
          }
        }
        return send({},503);
      });
      const navigate=async(tab,query='')=>page.goto(url.origin+'/app?tab='+tab+query,{waitUntil:'domcontentloaded'});
      const neutral=page.getByTestId('academy-age-pathway');
      const adultPanel=page.getByTestId('academy-adult-pathway');
      const noYouth=()=>assert.equal(calls.filter(isYouth).length,0,'Youth data must not start before confirmed youth routing');
      if(disabled){
        await navigate('traininghub','&academyAgePathwayEnabled=true');
        await page.getByTestId('training-hub-workspace').getByRole('button',{name:'Έναρξη μάθησης'}).waitFor();
        assert.equal(calls.filter(k=>k===age||k===adult).length,0,'Dark default cannot initiate pathway API');
        assert.equal(calls.filter(isYouth).length,1);
        assert.equal(await neutral.count(),0);
        console.log(`PASS default-off Learning Hub retains previous behavior at ${width}px`);
        continue;
      }

      async function inspectBeforeLearning(tab){
        const gate=Promise.withResolvers();
        hold=gate.promise;
        const [,response]=await Promise.all([
          page.waitForRequest(req=>new URL(req.url()).pathname===age),
          navigate(tab)
        ]);
        await neutral.getByText('Επαλήθευση πρόσβασης στο Training Hub…',{exact:true}).waitFor();
        return {response,resume:gate.resolve};
      }
      const {response,resume}=await inspectBeforeLearning('traininghub');
      assert.match(response.headers()['cache-control']??'',/private.*no-store/u);
      noYouth();assert.equal(calls.filter(k=>k===adult).length,0);
      resume();
      await adultPanel.getByRole('heading',{name:'Εκπαίδευση ενηλίκων'}).waitFor();
      assert.equal(calls.filter(k=>k===adult).length,0,'Status check must not fetch the lesson');
      await adultPanel.getByRole('button',{name:'Άνοιγμα εγκεκριμένου μαθήματος'}).click();
      await adultPanel.getByRole('heading',{name:title,exact:true}).waitFor();
      noYouth();

      const privateCalls=()=>calls.filter(k=>k===age||k===adult||isYouth(k)).length;
      const beforeHidden=privateCalls();
      const concealed=await page.evaluate(()=>{
        Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
        document.dispatchEvent(new Event('visibilitychange'));
        return document.querySelector('[data-testid="academy-adult-pathway"] article')===null;
      });
      assert.equal(concealed,true);
      await page.evaluate(()=>{
        Reflect.deleteProperty(document,'visibilityState');document.dispatchEvent(new Event('visibilitychange'));
      });
      await neutral.getByText('Η πρόσβαση χρειάζεται νέο έλεγχο.',{exact:true}).waitFor();
      assert.equal(privateCalls(),beforeHidden);
      code=403;
      await neutral.getByRole('button',{name:'Έλεγχος πρόσβασης'}).click();
      await neutral.getByText('Δεν επιβεβαιώθηκε διαθέσιμη διαδρομή.',{exact:true}).waitFor();
      noYouth();

      code=200;
      await navigate('home');
      await neutral.getByRole('button',{name:'Άνοιγμα Training Hub'}).waitFor();
      assert.equal(await adultPanel.count(),0,'Compact home never fetches the adult lesson');
      noYouth();
      await navigate('hub','#hub-player-quiz');
      await adultPanel.getByRole('heading',{name:'Εκπαίδευση ενηλίκων'}).waitFor();
      assert.equal(await page.locator('#hub-player-quiz').count(),0);
      noYouth();

      // Dual-scope adult can deliberately open exact First Team legacy
      // material; it is not the Academy fallback or another Training Hub.
      const clubLink=page.getByRole('link',{name:'Εκπαίδευση Πρώτης Ομάδας',exact:true});
      const assertClubOnly=async(start,startScoped)=> {
        await page.getByRole('heading',{name:'Εκπαίδευση Πρώτης Ομάδας',exact:true}).waitFor();
        await page.getByTestId('hub-individual-learning').getByRole('heading',{name:clubTitle,exact:true}).waitFor();
        await page.getByTestId('hub-classroom-lesson-milestone').waitFor();
        await page.getByTestId('player-weekly-quiz').getByRole('button',{name:'Έναρξη Εβδομάδας 1',exact:true}).waitFor();
        await page.getByTestId('hub-personal-delivery-schedule').waitFor();
        const feedbackPanel=page.getByTestId('mobile-player-coach-feedback');
        await feedbackPanel.getByText(clubFeedback,{exact:true}).waitFor();
        assert.equal(await feedbackPanel.count(),1);
        assert.equal(await page.locator('section[aria-labelledby="member-hub-title"] [data-testid="mobile-player-coach-feedback"]').count(),0,
          'Recipient-only feedback must remain independent of exact Club curriculum');
        assert.equal(await adultPanel.count(),0);
        assert.equal(await page.getByTestId('training-hub-entry').count(),0);
        assert.equal(await neutral.count(),0);
        assert.equal(await page.getByRole('button',{name:'Ακαδημία',exact:true}).count(),0);
        assert.equal(calls.slice(start).some(k=>k===age||k===adult||k==='/api/mobile/hub/training-enrollment'),false);
        const exact=legacyCalls.slice(startScoped);
        assert.ok(exact.length>=5&&exact.every(item=>item.owner===club),'Club legacy must be Club from its first request');
      };
      let clubStart=calls.length, clubScoped=legacyCalls.length;
      await clubLink.click();
      await assertClubOnly(clubStart,clubScoped);

      // Academy 403 must not prevent a First Team-only player from
      // deliberately entering Club, and must not auto-load either legacy path.
      code=403;
      let deniedStart=calls.length;
      await navigate('hub');
      await neutral.getByText('Δεν επιβεβαιώθηκε διαθέσιμη διαδρομή.',{exact:true}).waitFor();
      assert.equal(calls.slice(deniedStart).some(isYouth),false);
      clubStart=calls.length;clubScoped=legacyCalls.length;
      await clubLink.click();
      await assertClubOnly(clubStart,clubScoped);
      await page.getByRole('button',{name:'Ολοκλήρωσα το μάθημα · Συνέχεια',exact:true}).click();
      await page.getByText(/Έχεις ολοκληρώσει όλα τα διαθέσιμα/).waitFor();
      assert.ok(legacyCalls.slice(clubScoped).some(item=>item.path==='/api/mobile/hub/learning/complete'&&item.owner===club));
      assert.ok(legacyCalls.slice(clubScoped).every(item=>item.owner===club));

      clubAllowed=false;clubStart=calls.length;clubScoped=legacyCalls.length;
      await navigate('hub','&organization_id=lefteria_fc');
      await page.getByText('Δεν ήταν δυνατή η ασφαλής φόρτωση του επόμενου μαθήματος.',{exact:true}).waitFor();
      assert.equal(await page.getByRole('heading',{name:clubTitle,exact:true}).count(),0);
      assert.equal(calls.slice(clubStart).some(k=>k===age||k===adult||k==='/api/mobile/hub/learning/schedule'),false);
      assert.ok(legacyCalls.slice(clubScoped).length&&legacyCalls.slice(clubScoped).every(item=>item.owner===club));
      pathway={status:'youth'};code=200;clubAllowed=true;
      for(const selector of ['&organization_id=lefteria_fc&organization_id=lefteria_fc',
        '&organization_id=lefteria_fc_academy&organization_id=lefteria_fc',
        '&organization_id=','&organization_id=other']){
        deniedStart=calls.length;
        await navigate('hub',selector);
        await page.getByText('Δεν επιβεβαιώθηκε ο επιλογέας εκπαιδευτικής ενότητας.',{exact:true}).waitFor();
        await page.getByTestId('mobile-player-coach-feedback').getByText(clubFeedback,{exact:true}).waitFor();
        assert.equal(await neutral.count(),0);
        assert.equal(await page.locator('section[aria-labelledby="member-hub-title"]').count(),0);
        assert.equal(calls.slice(deniedStart).some(k=>isYouth(k)||k===age||k===adult),false,
          'Invalid explicit selector must never authorize either curriculum, even if Academy classification would be youth');
      }
      deniedStart=calls.length;

      for(const [next,status] of [[{},404],[{},401],[{},403],[{},503],[{status:'adult',dob:'invalid'},200],
        ['{"status":"adult","status":"youth"}',200]]){
        pathway=next;code=status;
        await navigate('traininghub');
        await neutral.getByText('Δεν επιβεβαιώθηκε διαθέσιμη διαδρομή.',{exact:true}).waitFor();
        assert.equal(await adultPanel.count(),0);
        assert.equal(calls.slice(deniedStart).some(isYouth),false);
      }
      pathway={status:'adult'};code=200;edition=null;
      await navigate('traininghub');
      await adultPanel.getByRole('button',{name:'Άνοιγμα εγκεκριμένου μαθήματος'}).click();
      await adultPanel.getByText('Δεν επιβεβαιώθηκε διαθέσιμο μάθημα αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(calls.slice(deniedStart).some(isYouth),false);

      for(const tab of ['home','traininghub','hub']){
        pathway={status:'youth'};
        const before=calls.length,beforeScoped=legacyCalls.length;
        const check=await inspectBeforeLearning(tab);
        assert.equal(calls.slice(before).some(k=>isYouth(k)||k===adult),false,
          `${tab} must wait for the inspector's response at ${width}px`);
        // The classroom requests lessons, quizzes and rosters instead of enrollment.
        // Observe their responses so the route handler has recorded every request.
        const paths=tab==='hub'?['learning/next','player-quizzes/next','player-classrooms']:['training-enrollment'];
        const learning=paths.map(path=>page.waitForResponse(r=>new URL(r.url()).pathname==='/api/mobile/hub/'+path));
        check.resume();
        await Promise.all(learning);
        if(tab==='home')await page.getByTestId('training-hub-entry').waitFor();
        if(tab==='traininghub')await page.getByTestId('training-hub-workspace').waitFor();
        if(tab==='hub')await page.locator('#hub-player-quiz').waitFor({state:'attached'});
        const seen=calls.slice(before);
        assert.ok(seen.indexOf(age)>=0&&seen.indexOf(age)<seen.findIndex(isYouth),
          `Youth inspector must precede learning on ${tab} at ${width}px: ${seen.filter(k=>k===age||isYouth(k)).join(', ')}`);
        assert.equal(seen.includes(adult),false);
        assert.ok(legacyCalls.slice(beforeScoped).every(item=>item.owner===academy));
      }

      role='fan';
      const beforeFan=calls.length;
      await navigate('traininghub');
      await page.getByTestId('training-hub-workspace').getByRole('button',{name:'Έναρξη μάθησης'}).waitFor();
      assert.equal(calls.slice(beforeFan).some(k=>k===age||k===adult),false);
      role='parent';
      const beforeParent=calls.length;
      await navigate('education');
      await page.getByRole('heading',{name:'Εκπαίδευση γονέων',exact:true}).waitFor();
      assert.equal(calls.slice(beforeParent).some(k=>k===age||k===adult),false);
      assert.deepEqual(failures,[]);
      console.log(`PASS actual Player app age pathway before youth mounts, denied/restore and role isolation at ${width}px`);
    }finally{await context.close();}
  }
}finally{await browser.close();}
