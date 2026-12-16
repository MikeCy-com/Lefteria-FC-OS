import assert from 'node:assert/strict';
import path from 'node:path';

const skills = {
  technical: ['passing','shooting','dribbling','first_touch','ball_control','receiving','one_v_one_att','one_v_one_def'],
  tactical: ['positioning','game_understanding','awareness','decision_making','communication','transition_play'],
  physical: ['speed','agility','balance','coordination','endurance'],
  character: ['respect','discipline','teamwork','confidence','responsibility','effort','coachability','leadership','resilience']
};
const narratives = ['strengths','areas_to_improve','current_focus','goal_3_month','goal_6_month','goal_12_month'];
const academy = 'lefteria_fc_academy';
const player = {id:'qa-evaluation',name:'Δοκιμαστικός αθλητής',team_id:null,academy_group_ids:['11111111-1111-4111-8111-111111111119']};
const groupId = player.academy_group_ids[0];
const entry = '/admin/groups?organization_id='+academy+'&view=players&player_id='+player.id+'&section=development';
const evaluationId = '11111111-1111-4111-8111-111111111120';
const historyIds={beforeMidnight:'11111111-1111-4111-8111-111111111121',
  afterMidnight:'11111111-1111-4111-8111-111111111122',
  latest:'11111111-1111-4111-8111-111111111123',
  unavailableDate:'11111111-1111-4111-8111-111111111124'};
const historyRows=()=>[
  {id:historyIds.beforeMidnight,revision:1,summary:'Πάσα και πρώτη επαφή',notes:'Πριν από τα μεσάνυχτα',
    created_at:'2026-12-15T21:30:00Z',edit_until:'2026-12-16T21:30:00Z',
    technical:{passing:0},tactical:{},physical:{},character:{},overall:{strengths:'Επιμονή στην προσπάθεια'}},
  {id:historyIds.unavailableDate,revision:1,summary:'Αξιολόγηση χωρίς έγκυρη ώρα',notes:null,
    created_at:'2026-12-15T18:00:00',edit_until:'2026-12-16T18:00:00Z',
    technical:{},tactical:{},physical:{},character:{},overall:{}},
  {id:historyIds.latest,revision:2,summary:'Αξιολόγηση συνεργασίας',notes:'Συνεργασία στη φάση',
    created_at:'2026-12-16T01:15:00Z',edit_until:'2026-12-17T01:15:00Z',
    technical:{unknown_skill:99},tactical:{},physical:{balance:0},character:{teamwork:82},
    overall:{current_focus:'Καλύτερη επικοινωνία',legacy_season:'Unapproved synthetic narrative'}},
  {id:historyIds.afterMidnight,revision:1,summary:'Μετάβαση στην επίθεση',notes:'Μετά τα μεσάνυχτα',
    created_at:'2026-12-15T22:30:00Z',edit_until:'2026-12-16T22:30:00Z',
    technical:{passing:42},tactical:{awareness:61},physical:{},character:{},overall:{}}
];

async function openFields(form, section) {
  const group = form.getByTestId('evaluation-fields-'+section);
  if (!await group.evaluate(element=>element.open)) await group.locator('summary').click();
  return group;
}

const documentTitle='Δοκιμαστικό έγγραφο διατήρησης';
const documentText='%PDF-1.4\nSynthetic tab-retention fixture\n%%EOF';
const documentFilename='synthetic-tab-retention.pdf';

async function verifyDocumentRoundTrip(page, documents, development, uploads, releaseUpload) {
  const form=page.getByTestId('admin-document-quarantine-form');
  await documents.click();
  await page.getByRole('button',{name:'Μεταφόρτωση προστατευμένου εγγράφου'}).click();
  const type=form.getByRole('combobox');
  const title=form.getByLabel('Τίτλος',{exact:true});
  const issue=form.locator('input[type=date]').first(),expiry=form.locator('input[type=date]').last();
  const file=form.locator('input[type=file]');
  const submit=form.locator('button[type=submit]');
  await type.selectOption('insurance');await title.fill(documentTitle);
  await issue.fill('2026-11-01');await expiry.fill('2027-11-01');
  await file.setInputFiles({name:documentFilename,mimeType:'application/pdf',buffer:Buffer.from(documentText)});
  async function checkDraft(){
    assert.equal(await type.inputValue(),'insurance');assert.equal(await title.inputValue(),documentTitle);
    assert.equal(await issue.inputValue(),'2026-11-01');assert.equal(await expiry.inputValue(),'2027-11-01');
    assert.deepEqual(await file.evaluate(async input=>{
      const selected=input.files?.[0];
      return selected?{name:selected.name,type:selected.type,bytes:await selected.text()}:null;
    }),{name:documentFilename,type:'application/pdf',bytes:documentText},'Preserve the actual browser FileList');
  }
  // A simple tab round-trip keeps the native filename and all form fields.
  await development.click();await form.waitFor({state:'hidden'});await documents.click();
  await form.waitFor();await checkDraft();
  await submit.click();await form.getByRole('alert').waitFor();
  assert.equal(uploads.length,1);
  await development.click();await documents.click();await checkDraft();
  await form.getByRole('alert').waitFor();
  const started=page.waitForRequest(request=>request.method()==='POST'&&new URL(request.url()).pathname.endsWith('/documents'));
  await submit.click();await started;
  await development.click();await form.waitFor({state:'hidden'});await documents.click();await form.waitFor();
  assert.equal(await submit.isDisabled(),true,'A pending file upload must keep its original request active');
  await checkDraft();
  await form.evaluate(element=>element.requestSubmit());
  await development.click();releaseUpload.resolve();await documents.click();
  await page.getByText(/Το κρυπτογραφημένο αρχείο μπήκε σε καραντίνα/).waitFor();
  await page.getByText(documentTitle,{exact:true}).waitFor();
  assert.equal(uploads.length,2,'One failed upload and one retry, without a duplicate POST');
  assert.match(uploads[0].request_id,/^[0-9a-f-]{36}$/i);
  assert.deepEqual(uploads[1],uploads[0],'Retry preserves the request ID, file bytes and metadata');
  assert.deepEqual(uploads[1],{request_id:uploads[0].request_id,document_type:'insurance',title:documentTitle,
    issue_date:'2026-11-01',expiry_date:'2027-11-01',name:documentFilename,type:'application/pdf',bytes:documentText});
  await development.click();
}

export async function verifyPlayerEvaluationDraft(browser, base, screenshotPath, artifacts) {
  const results = [];
  for (const [width,height] of [[390,844],[1440,900]]) {
    const context = await browser.newContext({viewport:{width,height},reducedMotion:'reduce',
      timezoneId:width===390?'America/Los_Angeles':'UTC'});
    const page = await context.newPage();
    page.setDefaultTimeout(10000);
    const errors = [], dialogs = [], writes = [], rows = [];
    const pending = Promise.withResolvers(),releaseUpload=Promise.withResolvers();
    const uploads=[],documentRows=[];
    let discard = false, responseStatus = 503, delaySave = false, denyRead = false;
    let readState='valid';
    const evaluationReads=[];
    const allEvaluationPaths=[];
    page.on('pageerror',error=>errors.push(error.message));
    page.on('dialog',dialog=>{
      dialogs.push(dialog.type());
      return discard ? dialog.accept() : dialog.dismiss();
    });
    try {
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(),url=new URL(request.url());
        const send=(status,json)=>route.fulfill({status,json});
        if(request.method()==='GET'&&url.pathname.endsWith('/evaluations'))allEvaluationPaths.push(url.pathname);
        if(url.pathname==='/api/admin/auth/me') return send(200,{user:{id:groupId,username:'fixture',name:'Δοκιμή αξιολόγησης',
          role:denyRead?'editor':'super_admin',permissions:denyRead?['news:read']:['*:*'],organizations:[{id:academy,name:'Ακαδημία'}]},expires_at:'2090-01-01T00:00:00Z'});
        if(url.pathname==='/api/admin/football/audiences') return send(200,{organization_id:academy,ready:true,unassigned_players:0,
          groups:[{id:groupId,name:'Δοκιμαστικό τμήμα',kind:'academy_group',active_players:1}]});
        if(['/api/admin/football/players','/api/admin/football/group-players'].includes(url.pathname)) {
          return send(200,{organization_id:academy,ready:true,offset:0,limit:20,total:1,players:[player],
            ...(url.searchParams.has('group_id')?{group_id:url.searchParams.get('group_id')}:{})});
        }
        if(url.pathname==='/api/admin/football/players/'+player.id+'/private-profile') return send(200,{
          organization_id:academy,player_id:player.id,official_name:player.name,academy_group_ids:player.academy_group_ids,
          official_number:12,official_position:'Forward',biography:'',preferred_position:'',preferred_number:null,
          has_portrait:false,revision:0,updated_at:null
        });
        const privatePath='/api/admin/club/players/'+player.id+'/';
        if(url.pathname===privatePath+'evaluations') {
          assert.equal(url.searchParams.get('organization_id'),academy);
          const scope={organization_id:academy,player_id:player.id};
          if(request.method()==='GET') {
            evaluationReads.push(url.pathname);
            if(denyRead)return send(403,{});
            if(readState==='unavailable')return send(503,{});
            return send(200,{...scope,player_id:readState==='wrong-player'?'unrelated-player':player.id,
              total:rows.length,evaluations:rows});
          }
          assert.equal(request.method(),'POST');
          assert.equal(request.headers()['x-lefteria-admin'],'1');
          const input=request.postDataJSON();writes.push(input);
          if(delaySave)await pending.promise;
          if(responseStatus!==200)return send(responseStatus,{});
          rows.push({...input,id:evaluationId,revision:1,created_at:'2026-12-16T08:00:00Z',edit_until:'2026-12-17T08:00:00Z',
            technical:{...input.technical,unknown_skill:99},overall:{...input.overall,legacy_season:'Unapproved synthetic narrative'}});
          return send(200,{...scope,id:evaluationId,revision:1,replay:false});
        }
        if(url.pathname===privatePath+'development-goals'){
          assert.equal(request.method(),'GET');assert.equal(url.searchParams.get('organization_id'),academy);
          return send(200,{organization_id:academy,player_id:player.id,total:0,goals:[]});
        }
        if(url.pathname===privatePath+'documents'){
          assert.equal(url.searchParams.get('organization_id'),academy);
          const scope={organization_id:academy,player_id:player.id};
          if(request.method()==='GET')return send(200,{...scope,total:documentRows.length,documents:documentRows});
          assert.equal(request.method(),'POST');assert.equal(request.headers()['x-lefteria-admin'],'1');
          const data=await new Response(request.postDataBuffer(),{headers:{'content-type':request.headers()['content-type']}}).formData();
          const file=data.get('file');
          uploads.push({request_id:data.get('request_id'),document_type:data.get('document_type'),title:data.get('title'),
            issue_date:data.get('issue_date'),expiry_date:data.get('expiry_date'),name:file.name,type:file.type,bytes:await file.text()});
          if(uploads.length===1)return send(503,{});
          await releaseUpload.promise;
          const id='11111111-1111-4111-8111-111111111190';
          documentRows.push({id,title:documentTitle,document_type:'insurance',expiry_date:'2027-11-01',status:'valid'});
          return send(200,{...scope,id,scan_status:'quarantined'});
        }
        return send(503,{code:'isolated_backend_unavailable'});
      });
      await page.goto(base+entry,{waitUntil:'domcontentloaded',timeout:30000});
      const toggle=page.getByRole('button',{name:'Νέα αξιολόγηση'});
      const form=page.getByTestId('admin-evaluation-create');
      const save=form.getByRole('button',{name:'Αποθήκευση αξιολόγησης'});
      const documents=page.getByRole('button',{name:'Έγγραφα',exact:true});
      const development=page.getByRole('button',{name:'Ανάπτυξη & αξιολογήσεις',exact:true});
      const records=page.getByTestId('admin-player-private-records');
      const history=page.getByTestId('player-evaluation-history');
      const query=history.getByTestId('evaluation-history-search');
      const day=history.getByTestId('evaluation-history-date');
      const selected=history.getByTestId('evaluation-history-selected');
      const historyButton=id=>history.getByTestId('evaluation-history-select-'+id);
      const visibleHistoryIds=()=>history.locator('[data-testid^="evaluation-history-select-"]').evaluateAll(buttons=>
        buttons.map(button=>button.getAttribute('data-testid').replace('evaluation-history-select-','')));
      const expectSelected=async id=>{
        await history.locator('#academy-evaluation-'+id).waitFor();
        assert.equal(await selected.getAttribute('id'),'academy-evaluation-'+id);
        assert.equal(await historyButton(id).getAttribute('aria-pressed'),'true');
      };
      const refresh=()=>records.getByRole('button',{name:'Ανανέωση',exact:true}).click();
      await toggle.waitFor();
      await history.getByTestId('evaluation-history-empty').waitFor();
      await verifyDocumentRoundTrip(page,documents,development,uploads,releaseUpload);

      rows.push(...historyRows());await refresh();await expectSelected(historyIds.latest);
      assert.deepEqual(await visibleHistoryIds(),[historyIds.latest,historyIds.afterMidnight,
        historyIds.beforeMidnight,historyIds.unavailableDate],'History sorts authorized timestamps, not API order');
      const readsBeforeBrowsing=evaluationReads.length;
      await historyButton(historyIds.beforeMidnight).click();await expectSelected(historyIds.beforeMidnight);
      assert.match(await selected.getByTestId('evaluation-recorded-passing').innerText(),/0\/100/);
      await selected.getByTestId('evaluation-missing-shooting').getByText('Δεν καταχωρίστηκε',{exact:true}).waitFor();
      assert.doesNotMatch(await selected.innerText(),/unknown_skill|legacy_season|Unapproved synthetic/);
      await query.fill('συνεργασια στη φαση');await expectSelected(historyIds.latest);
      assert.deepEqual(await visibleHistoryIds(),[historyIds.latest],'Search uses the current player’s recorded notes');
      await day.fill('2026-12-15');await history.getByTestId('evaluation-history-no-match').waitFor();
      assert.equal(await selected.count(),0,'No matches must not leave the preceding assessment visible');
      await query.fill('');await expectSelected(historyIds.beforeMidnight);
      assert.deepEqual(await visibleHistoryIds(),[historyIds.beforeMidnight]);
      await day.fill('2026-12-16');await expectSelected(historyIds.latest);
      assert.deepEqual(await visibleHistoryIds(),[historyIds.latest,historyIds.afterMidnight],
        'Date filtering uses Cyprus midnight even when the browser is in another timezone');
      await history.getByTestId('evaluation-history-clear').click();
      await historyButton(historyIds.unavailableDate).click();await expectSelected(historyIds.unavailableDate);
      await selected.getByText('Μη διαθέσιμη ημερομηνία').waitFor();
      assert.doesNotMatch(await selected.innerText(),/Invalid Date|NaN/);
      await historyButton(historyIds.beforeMidnight).focus();await page.keyboard.press('Enter');
      await expectSelected(historyIds.beforeMidnight);
      assert.equal(evaluationReads.length,readsBeforeBrowsing,'Selection and filters must not fan out private reads');
      await page.evaluate(()=>document.fonts.ready);
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>document.documentElement.clientWidth+2),false,
        'Evaluation history fits the viewport');
      if(artifacts){
        await history.getByRole('heading',{name:'Ιστορικό αξιολογήσεων',exact:true}).click();
        await page.mouse.move(0,0);
        await page.evaluate(()=>window.scrollTo(0,0));
        await page.screenshot({path:path.join(artifacts,`player360-evaluation-history-${width}.png`),fullPage:true,animations:'disabled'});
        await history.evaluate(element=>window.scrollTo(0,window.scrollY+element.getBoundingClientRect().top-80));
        await page.screenshot({path:path.join(artifacts,`player360-evaluation-history-viewport-${width}.png`),animations:'disabled'});
      }

      readState='unavailable';await refresh();
      await records.getByText('Η προβολή ιδιωτικού φακέλου απέτυχε.',{exact:true}).waitFor();
      assert.equal(await selected.count(),0);assert.equal(await history.getByTestId('evaluation-history-empty').count(),0);
      readState='wrong-player';await refresh();
      await records.getByText('Η προβολή ιδιωτικού φακέλου απέτυχε.',{exact:true}).waitFor();
      assert.equal(await selected.count(),0,'A mismatched player response cannot restore history');
      readState='valid';rows.splice(0,rows.length);await refresh();
      await history.getByTestId('evaluation-history-empty').waitFor();
      await toggle.click();
      await form.getByLabel('Σύνοψη').fill('Δοκιμαστική αξιολόγηση');
      await documents.click();
      assert.deepEqual(dialogs,['confirm'],'Leaving a dirty evaluation asks before discarding');
      assert.equal(await form.getByLabel('Σύνοψη').inputValue(),'Δοκιμαστική αξιολόγηση');
      discard=true;await documents.click();await form.waitFor({state:'hidden'});discard=false;
      await development.click();await toggle.click();
      assert.equal(await form.getByLabel('Σύνοψη').inputValue(),'');
      const overall=await openFields(form,'overall');
      await overall.getByTestId('evaluation-overall-current_focus').fill('Δοκιμή αφήγησης');
      await page.getByRole('button',{name:'Κλείσιμο φόρμας'}).click();
      assert.equal(dialogs.length,3,'A narrative alone protects an explicitly closed editor');
      assert.equal(await overall.getByTestId('evaluation-overall-current_focus').inputValue(),'Δοκιμή αφήγησης');
      discard=true;await page.getByRole('button',{name:'Κλείσιμο φόρμας'}).click();discard=false;
      await toggle.click();
      const technical=await openFields(form,'technical');
      await technical.getByTestId('evaluation-score-passing').fill('0');
      await documents.click();
      assert.equal(dialogs.length,5,'A zero score alone is a draft');
      assert.equal(await technical.getByTestId('evaluation-score-passing').inputValue(),'0');
      await form.getByLabel('Σύνοψη').fill('Δοκιμαστική αξιολόγηση');
      await form.getByLabel('Σημειώσεις').fill('Συνθετικό παράδειγμα για έλεγχο');
      await save.click();await form.getByRole('alert').waitFor();
      assert.deepEqual(writes[0].technical,{passing:0},'Empty skill values must be omitted');
      for(const key of ['tactical','physical','character','overall'])assert.deepEqual(writes[0][key],{});
      await save.click();await form.getByRole('alert').waitFor();
      assert.equal(writes[1].request_id,writes[0].request_id,'Retry an unchanged draft idempotently');
      const values={};
      let nextScore=1;
      for(const [section,keys] of Object.entries(skills)){
        const group=await openFields(form,section);
        const inputs=group.getByRole('textbox',{name:/\p{Script=Greek}/u});
        assert.equal(await inputs.count(),keys.length,'Each score has a Greek accessible name in '+section);
        values[section]={};
        for(const key of keys){
          const field=group.getByTestId('evaluation-score-'+key);
          const score=key==='passing'?0:key==='resilience'?100:nextScore++;
          values[section][key]=score;
          await field.fill(String(score));
        }
      }
      const prose=await openFields(form,'overall');
      values.overall={};
      for(const [index,key] of narratives.entries()){
        const field=prose.getByTestId('evaluation-overall-'+key);
        const label=await field.evaluate(element=>Array.from(element.labels??[],label=>label.innerText).join(' '));
        assert.match(label,/\p{Script=Greek}/u,'Narrative must have a Greek label: '+key);
        values.overall[key]='Δοκιμαστική παρατήρηση '+(index+1);
        await field.fill(values.overall[key]);
      }
      responseStatus=422;await save.click();await form.getByRole('alert').waitFor();
      assert.notEqual(writes[2].request_id,writes[1].request_id,'An amended draft gets a new request id');
      for(const key of Object.keys(values))assert.deepEqual(writes[2][key],values[key]);
      if(width===1440&&screenshotPath){
        await technical.scrollIntoViewIfNeeded();await page.screenshot({path:screenshotPath});
      }
      responseStatus=200;delaySave=true;
      const started=page.waitForRequest(req=>req.method()==='POST'&&new URL(req.url()).pathname.endsWith('/evaluations'));
      await save.click();await started;
      assert.equal(await documents.isDisabled(),true,'Do not navigate while saving');
      pending.resolve();
      await form.waitFor({state:'hidden'});
      await expectSelected(evaluationId);
      async function verifyHistory(){
        const read=page.getByTestId('player-evaluation-readout');
        await read.waitFor();
        for(const map of Object.values(values))for(const [key,value] of Object.entries(map)){
          const item=read.getByTestId('evaluation-recorded-'+key);
          assert.match(await item.innerText(),/\p{Script=Greek}/u);
          assert.ok((await item.innerText()).includes(String(value)),'Missing stored value '+key);
        }
        assert.doesNotMatch(await read.innerText(),/unknown_skill|legacy_season|Unapproved synthetic/);
      }
      await verifyHistory();
      assert.equal(writes[3].request_id,writes[2].request_id);
      await page.goto(base+'/admin/evaluations');
      const lookup=page.locator('form').filter({has:page.getByRole('button',{name:'Προβολή',exact:true})});
      await lookup.getByRole('textbox').fill(player.id);await lookup.getByRole('button').click();
      await verifyHistory();

      rows.push(...historyRows());
      await page.goto(base+'/admin/groups?organization_id='+academy+'&group_id='+groupId+'&tab=players');
      await page.getByTestId('admin-players-list').getByTestId('admin-open-player-360').click();
      await development.click();await expectSelected(evaluationId);
      await toggle.click();await form.getByLabel('Σύνοψη').fill('Μη αποθηκευμένη αξιολόγηση χρονολογίου');
      const dirtyScores=await openFields(form,'technical');
      await dirtyScores.getByTestId('evaluation-score-passing').fill('0');
      await query.fill('συνεργασια');await day.fill('2026-12-16');await expectSelected(historyIds.latest);
      const timeline=page.getByTestId('admin-player-development-timeline');
      await timeline.locator('summary').click();
      const olderLink=timeline.getByRole('link',{name:'Πάσα και πρώτη επαφή',exact:true});
      assert.equal(await olderLink.getAttribute('href'),'#academy-evaluation-'+historyIds.beforeMidnight);
      const promptsBeforeTimeline=dialogs.length,readsBeforeTimeline=evaluationReads.length;
      await olderLink.click();await expectSelected(historyIds.beforeMidnight);
      assert.equal(await query.inputValue(),'');assert.equal(await day.inputValue(),'');
      assert.equal(await form.getByLabel('Σύνοψη').inputValue(),'Μη αποθηκευμένη αξιολόγηση χρονολογίου');
      assert.equal(await dirtyScores.getByTestId('evaluation-score-passing').inputValue(),'0');
      await page.getByTestId('player360-unsaved-status').waitFor();
      assert.equal(dialogs.length,promptsBeforeTimeline,'A history link does not discard or navigate away from a draft');
      assert.equal(evaluationReads.length,readsBeforeTimeline,'A timeline link reveals an already-authorized record');
      assert.equal(await selected.evaluate(element=>element===document.activeElement||element.contains(document.activeElement)),true,
        'The revealed record receives keyboard focus');
      discard=true;await page.getByRole('button',{name:'Κλείσιμο φόρμας',exact:true}).click();discard=false;
      await form.waitFor({state:'hidden'});

      await page.goto(base+entry+'#academy-evaluation-'+historyIds.beforeMidnight);
      await expectSelected(historyIds.beforeMidnight);
      assert.equal(await query.inputValue(),'');assert.equal(await day.inputValue(),'');
      await query.fill('συνεργασια');await expectSelected(historyIds.latest);
      await day.fill('2026-12-16');await expectSelected(historyIds.latest);
      assert.equal(await query.inputValue(),'συνεργασια');assert.equal(await day.inputValue(),'2026-12-16');
      await page.goto(base+'/admin/evaluations');
      const unknownId='11111111-1111-4111-8111-111111111199';
      await page.goto(base+entry+'#academy-evaluation-'+unknownId);
      await expectSelected(evaluationId);
      assert.equal(await historyButton(unknownId).count(),0);
      assert.deepEqual([...new Set(allEvaluationPaths)],['/api/admin/club/players/'+player.id+'/evaluations'],
        'Unknown fragments cannot initiate a private record lookup');

      const promptsBeforeAuthorization=dialogs.length;
      await page.goto(base+entry);await toggle.click();responseStatus=403;delaySave=false;denyRead=true;
      await form.getByLabel('Σύνοψη').fill('Προσωρινό ιδιωτικό κείμενο');
      await save.click();await form.waitFor({state:'hidden'});
      assert.equal(await page.getByText('Προσωρινό ιδιωτικό κείμενο',{exact:true}).count(),0);
      assert.equal(dialogs.length,promptsBeforeAuthorization,'Authorization loss clears private form without a discard prompt');
      assert.deepEqual(errors,[]);
      results.push({viewport:width,route:'academy-player360-evaluation-draft',scores:28,narratives:6,
        historySearch:true,cyprusDates:true,zeroAndMissing:true,filteredTimelineDraft:true,directFragments:true,status:'passed'});
    } finally { pending.resolve();releaseUpload.resolve();await context.close(); }
  }
  return results;
}
