import { useFanComponentFixture, openFanComponentHome, fanMix, emptySocialRead } from './ui-fan-component-fixture.mjs';
/** Actual manager route and retained fan components with synthetic APIs on loopback. */
import assert from 'node:assert/strict';
import {execFileSync} from 'node:child_process';
import {readFile} from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
import {createHash} from 'node:crypto';

const base='/api/admin/marketing/fan-feed-placements',mobile='/api/mobile/fan-community/social',owner='lefteria_fc';
const time='2026-12-19T10:00:00Z',fanId='11111111-1111-4111-8111-111111111111';
const creative={source_kind:'sponsor',source_id:'approved-partner',organization_id:owner,title:'Δίπλα στη Λευτεριά',summary:'Η επίσημη συνεργασία μας στην κερκίδα.',image_url:'/club/logo512.png',website:'https://example.test/partner',price_eur:null,provider:null,media_url:null};
const product={...creative,source_kind:'product',source_id:'official-kit',title:'Η επίσημη εμφάνιση',price_eur:35,website:null};
const reel={...creative,source_kind:'reel',source_id:'55555555-5555-4555-8555-555555555555',title:'Μαζί στο γήπεδο',provider:'youtube',media_url:'https://www.youtube.com/watch?v=abcdefghijk',website:null};
const posts=Array.from({length:6},(_,index)=>({id:`66666666-6666-4666-8666-66666666666${index}`,body:'Μια στιγμή από την κερκίδα '+(index+1),tags:[],revision:1,created_at:time,changed_at:time,audience:'public',state:'published',published_at:time,own:false,author:{member_id:'22222222-2222-4222-8222-222222222222',handle:'maria_lfc',display_name:'Μαρία Κερκίδας',avatar_url:null},images:[],video:null,likes_count:0,comments_count:0,liked:false}));

export async function verifyFanAdvertising(browser,origin,viewports,results,failures,artifacts){
  const photoFile=path.join(artifacts,'synthetic-fan-advertisement.jpg');
  execFileSync('ffmpeg',['-hide_banner','-loglevel','error','-y','-i',fileURLToPath(new URL('./fixtures/synthetic-reel-playback.webm',import.meta.url)),'-frames:v','1',photoFile]);
  const photo=await readFile(photoFile);
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block'});
    context.setDefaultTimeout(15000);context.setDefaultNavigationTimeout(30000);
    const state={rows:new Map(),sourcesAvailable:true,now:time,blockReads:null,wrongReceipt:false,feedReads:0,feedReceipts:0,imageReads:0,uploads:0,mutations:[],leaseRemovalMs:null};
    const academy='lefteria_fc_academy';
    const productRow={owner,kind:'product',id:product.source_id,title:product.title,summary:'Τα χρώματα της ομάδας μας',image:'/club/logo512.png',date:null,website:null,priceEur:39,inStock:true,sizes:['S','M']};
    const academyProduct={...productRow,owner:academy,title:'Εμφάνιση Ακαδημίας',priceEur:45,inStock:false,sizes:['XL']};
    const publicationRows=[
      {owner,kind:'announcement',id:'notice',title:'Ραντεβού στο γήπεδο',summary:'Η Κυριακή είναι δική μας.',image:null,date:time,website:null},
      productRow,academyProduct,
      {owner,kind:'sponsor',id:creative.source_id,title:creative.title,summary:creative.summary,image:creative.image_url,date:null,website:creative.website}
    ];
    let currentPublications=publicationRows,publicationsPartial=false,publicationsUnavailable=false;
    const contexts=[context],pages=[],errors=[];
    const currentSource=draft=>[creative,product,reel].find(item=>item.source_kind===draft.source_kind&&item.source_id===draft.source_id)??null;
    const project=row=>({...row,draft_creative:state.sourcesAvailable?currentSource(row.draft):null,published_creative:row.published&&state.sourcesAvailable?currentSource(row.published):null});
    const active=()=>[...state.rows.values()].filter(row=>row.published&&state.sourcesAvailable&&Date.parse(row.published.starts_at)<=Date.parse(state.now)&&Date.parse(row.published.ends_at)>Date.parse(state.now)).map(row=>({id:row.id,organization_id:owner,revision:row.published_revision,starts_at:row.published.starts_at,ends_at:row.published.ends_at,every_n:row.published.every_n,priority:row.published.priority,creative:{...currentSource(row.published),image_url:row.published_has_image?mobile+'/advertisements/'+row.id+'/image?revision='+row.published_revision:currentSource(row.published).image_url}}));
    async function setup(target,role='manager'){
      await target.addInitScript(()=>{
        localStorage.setItem('mobile_token','ad-fan');window.__adRevoked=[];window.__adUploads=[];
        const revoke=URL.revokeObjectURL.bind(URL);URL.revokeObjectURL=url=>{window.__adRevoked.push(url);revoke(url);};
        // CDP may omit file bytes from multipart postData. Observe the actual native File handed to fetch, then send it unchanged.
        const send=window.fetch.bind(window);window.fetch=async(input,init)=>{
          if(String(input).includes('/marketing/fan-feed-placements/')&&init?.body instanceof FormData){
            const file=init.body.get('file'),bytes=await file.arrayBuffer(),digest=await crypto.subtle.digest('SHA-256',bytes);
            window.__adUploads.push({name:file.name,type:file.type,bytes:bytes.byteLength,fields:[...init.body.keys()],sha256:[...new Uint8Array(digest)].map(value=>value.toString(16).padStart(2,'0')).join('')});
          }
          return send(input,init);
        };
      });
      await target.route('**/app/fan-feed.json',route=>publicationsUnavailable
        ?route.fulfill({status:503,json:{}})
        :route.fulfill({json:{partial:publicationsPartial,mix:fanMix,items:currentPublications}}));
      await target.route('**/api/mobile/**',async route=>{
        const request=route.request(),url=new URL(request.url()),p=url.pathname;
        if(request.headers().authorization!=='Bearer ad-fan')return route.fulfill({status:401,json:{}});
        if(p.endsWith('/auth/me'))return route.fulfill({json:{id:fanId,phone:'+35799123456',role:'fan',name:'Φίλαθλος Λευτεριάς',platform:'Web/PWA',created_at:time,last_login:time,available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,linked_player_ids:[],academy_group_ids:[]}});
        if(p==='/api/mobile/polls')return route.fulfill({json:[]});
        if(p==='/api/mobile/fan-reels')return route.fulfill({json:{items:[],next_offset:null}});
        if(p===mobile+'/feed')return route.fulfill({json:{items:posts,next_offset:null}});
        if(p===mobile+'/advertisements'){
          state.feedReads++;if(state.blockReads){await state.blockReads.promise;return route.fulfill({status:503,json:{}}).catch(()=>{});}
          state.feedReceipts++;return route.fulfill({json:{items:active(),server_time:state.now,refresh_after_seconds:30}});
        }
        const image=p.match(/\/advertisements\/([\da-f-]+)\/image$/);
        if(image){const ad=active().find(item=>item.id===image[1]&&String(item.revision)===url.searchParams.get('revision'));if(!ad||!state.rows.get(ad.id).published_has_image)return route.fulfill({status:404,json:{}});state.imageReads++;return route.fulfill({body:photo,contentType:'image/jpeg'});}
        const post=p.match(/\/social\/posts\/([\da-f-]+)$/);if(post)return route.fulfill({json:posts.find(item=>item.id===post[1])});
        const extra=request.method()==='GET'&&emptySocialRead(p);
        if(extra)return route.fulfill({json:extra});
        return route.fulfill({status:503,json:{}});
      });
      await target.route('**/api/admin/**',async route=>{
        const request=route.request(),url=new URL(request.url()),p=url.pathname,method=request.method();
        if(p==='/api/admin/auth/me')return route.fulfill({json:{user:{id:'qa-'+role,username:'qa',name:'Έλεγχος διαφημίσεων',role,permissions:['sponsors:read','marketing:read',...(role==='editor'?[]:['marketing:write'])],organizations:[{id:owner,name:'Λευτεριά FC'}]},expires_at:'2099-01-01T00:00:00Z'}});
        if(p==='/api/admin/website/sponsorships')return route.fulfill({json:[]});
        if(!p.startsWith(base))return route.fulfill({status:503,json:{}});
        assert.equal(url.searchParams.get('organization_id'),owner,'Every placement request carries its explicit authorized organization');
        if(p===base)return route.fulfill({json:{items:[...state.rows.values()].map(project)}});
        if(p===base+'/mix'){
          assert.equal(method,'GET');
          return route.fulfill({json:{organization_id:owner,revision:0,defaults:fanMix.scopes[owner],
            draft:null,published:null,published_revision:null,published_at:null}});
        }
        if(p===base+'/sources')return route.fulfill({json:{items:state.sourcesAvailable?[creative,product,reel]:[]}});
        const match=p.slice(base.length).match(/^\/([\da-f-]+)(\/image|\/publication)?$/);assert.ok(match);
        const [,id,suffix='']=match;let row=state.rows.get(id);
        if(suffix==='/image'&&method==='GET'){
          if(!row?.draft_has_image||url.searchParams.get('version')!==String(row.revision))return route.fulfill({status:404,json:{}});
          return route.fulfill({body:photo,contentType:'image/jpeg'});
        }
        assert.equal(request.headers()['x-lefteria-admin'],'1');state.mutations.push({method,path:p});
        if(role==='editor'||suffix==='/publication'&&role!=='manager')return route.fulfill({status:403,json:{}});
        if(!suffix&&method==='PUT'){
          const change=request.postDataJSON();if(change.expected_revision!==(row?.revision??0))return route.fulfill({status:409,json:{}});
          assert.ok(currentSource(change.draft));assert.ok(Date.parse(change.draft.ends_at)>Date.parse(change.draft.starts_at));
          row=Object.assign(row??{id,organization_id:owner,published:null,published_revision:null,published_at:null,draft_has_image:false,published_has_image:false},{revision:(row?.revision??0)+1,draft:change.draft,updated_at:state.now});state.rows.set(id,row);return route.fulfill({json:project(row)});
        }
        if(!row)return route.fulfill({status:404,json:{}});
        if(suffix==='/image'){
          if(url.searchParams.get('version')!==String(row.revision))return route.fulfill({status:409,json:{}});
          if(method==='POST'){assert.match(request.headers()['content-type'],/^multipart\/form-data; boundary=/);state.uploads++;}
          row.draft_has_image=method==='POST';row.revision++;return route.fulfill({json:project(row)});
        }
        const change=request.postDataJSON();if(change.expected_revision!==row.revision)return route.fulfill({status:409,json:{}});
        row.revision++;row.published=change.publish?structuredClone(row.draft):null;row.published_revision=change.publish?row.revision:null;row.published_at=change.publish?state.now:null;row.published_has_image=change.publish&&row.draft_has_image;
        const receipt=project(row);if(state.wrongReceipt&&receipt.published){state.wrongReceipt=false;receipt.published={...receipt.published,every_n:receipt.published.every_n===7?8:7};}
        return route.fulfill({json:receipt});
      });
    }
    async function fresh(fan){
      const receipt=fan.waitForResponse(response=>new URL(response.url()).pathname===mobile+'/advertisements');
      await fan.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')));
      const response=await receipt;
      assert.equal(response.status(),200);
      await response.finished();
      await fan.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    }
    async function approve(panel){await panel.getByRole('button',{name:'Έγκριση διαφήμισης',exact:true}).click();await panel.getByRole('button',{name:'Επιβεβαίωση δημοσίευσης',exact:true}).click();}
    try{
      await setup(context);const admin=await context.newPage();pages.push(admin);admin.on('pageerror',error=>errors.push(error.message));
      let dismissImageRemoval=false;
      const imageConfirmations=[];
      admin.on('dialog',dialog=>{
        if(dialog.type()==='confirm'&&dialog.message()==='Να αφαιρεθεί η εικόνα από το ιδιωτικό πρόχειρο της διαφήμισης;'){
          imageConfirmations.push(!dismissImageRemoval);
          if(dismissImageRemoval)return dialog.dismiss();
        }
        return dialog.accept();
      });
      await admin.clock.setFixedTime(new Date(time));
      await admin.goto(origin+'/admin/sponsors');const panel=admin.getByTestId('admin-fan-advertisements');await panel.getByRole('button',{name:'＋ Νέα διαφήμιση',exact:true}).click();
      await panel.getByLabel('Εγκεκριμένο περιεχόμενο διαφήμισης').selectOption('sponsor:'+creative.source_id);await panel.getByLabel('Έναρξη διαφήμισης ώρα Κύπρου').fill('2026-12-19T13:00');await panel.getByLabel('Λήξη διαφήμισης ώρα Κύπρου').fill('2026-12-19T14:00');await panel.getByLabel('Συχνότητα διαφήμισης').fill('3');await panel.getByLabel('Προτεραιότητα διαφήμισης').fill('70');
      await panel.getByRole('button',{name:'Αποθήκευση προχείρου διαφήμισης',exact:true}).click();await panel.getByText('Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Χρειάζεται ξεχωριστή έγκριση για να εμφανιστεί στη ροή.',{exact:true}).waitFor();
      const saved=[...state.rows.values()][0];assert.ok(saved);assert.equal(saved.published,null);assert.equal(saved.draft.starts_at,'2026-12-19T11:00:00.000Z','Cyprus time is stored as the corresponding UTC instant');
      await panel.getByLabel('Εικόνα διαφήμισης',{exact:true}).setInputFiles(photoFile);await panel.getByRole('button',{name:'Μεταφόρτωση εικόνας',exact:true}).click();await panel.getByText('Η εικόνα ελέγχθηκε και αποθηκεύτηκε στο ιδιωτικό πρόχειρο. Δημοσίευσε για να εμφανιστεί στη ροή.',{exact:true}).waitFor();assert.equal(state.uploads,1);assert.equal(saved.published_has_image,false);
      assert.deepEqual(await admin.evaluate(()=>window.__adUploads.at(-1)),{name:path.basename(photoFile),type:'image/jpeg',bytes:photo.length,fields:['file'],sha256:createHash('sha256').update(photo).digest('hex')},'The exact selected native File is passed to the actual multipart fetch');
      const fan=await context.newPage();pages.push(fan);fan.on('pageerror',error=>errors.push(error.message));
      await openFanComponentHome(fan,origin);
      await fan.getByTestId('fan-social-post').first().waitFor();assert.equal(await fan.getByTestId('fan-advertisement').count(),0,'Private draft is absent from the fan route');
      await approve(panel);await panel.getByText('Η δημοσίευση επιβεβαιώθηκε. Θα εμφανίζεται μέσα στο επιλεγμένο χρονικό διάστημα.',{exact:true}).waitFor();await fresh(fan);assert.equal(await fan.getByTestId('fan-advertisement').count(),0,'Future published placement is not yet active');
      await panel.getByLabel('Έναρξη διαφήμισης ώρα Κύπρου').fill('2026-12-19T11:59');await panel.getByLabel('Λήξη διαφήμισης ώρα Κύπρου').fill('2026-12-19T12:05');await panel.getByRole('button',{name:'Αποθήκευση προχείρου διαφήμισης',exact:true}).click();await panel.getByText('Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Χρειάζεται ξεχωριστή έγκριση για να εμφανιστεί στη ροή.',{exact:true}).waitFor();assert.equal(saved.published.starts_at,'2026-12-19T11:00:00.000Z','Saving a draft preserves the previously approved publication');await fresh(fan);assert.equal(await fan.getByTestId('fan-advertisement').count(),0);
      await approve(panel);await panel.getByText('Η δημοσίευση επιβεβαιώθηκε. Θα εμφανίζεται μέσα στο επιλεγμένο χρονικό διάστημα.',{exact:true}).waitFor();await fresh(fan);
      const advertised=fan.getByTestId('fan-advertisement').first();await advertised.waitFor();await advertised.scrollIntoViewIfNeeded();await advertised.locator('img[src^="blob:"]').waitFor();assert.ok(state.imageReads>0);assert.match(await advertised.innerText(),/ΔΙΑΦΗΜΙΣΗ/);const sponsorHref=await advertised.getByRole('link',{name:'Περισσότερα',exact:true}).getAttribute('href');
      const sponsorDestination=new URL(sponsorHref,origin);
      const sponsorCta=advertised.getByRole('link',{name:'Περισσότερα',exact:true});
      assert.equal(sponsorDestination.origin,origin,'Sponsor CTAs must be same-origin');
      assert.equal(sponsorDestination.pathname,'/app','Sponsor CTAs must stay inside the app');
      assert.equal(await sponsorCta.getAttribute('target'),null,'Sponsor CTAs must not open another browsing context');
      assert.equal(sponsorDestination.searchParams.get('tab'),'home');
      assert.equal(sponsorDestination.searchParams.get('publication'),`sponsor:${creative.organization_id}:${creative.source_id}`);
      assert.equal(await fan.evaluate(()=>Array.from(document.querySelector('.feed-viewport').children).filter(node=>node.matches('[data-feed-item]')).findIndex(node=>node.dataset.testid==='fan-advertisement')),3,'Cadence follows the completed creator/official mix');
      assert.equal(await fan.locator('[data-kind="sponsor"]').count(),0);assert.ok(await fan.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
      if(viewport.width<768)assert.ok(await fan.evaluate(()=>document.querySelector('.feed-viewport').getBoundingClientRect().bottom<=document.querySelector('[data-testid=bottom-nav]').getBoundingClientRect().top));
      await fan.screenshot({path:path.join(artifacts,'fan-advertisement-'+viewport.name+'.png')});await panel.evaluate(element=>element.scrollIntoView({block:'start'}));await admin.screenshot({path:path.join(artifacts,'fan-advertisement-manager-'+viewport.name+'.png')});
      // Exercise the real CTA and Back without changing the existing publication/lease assertions.
      const initialFeedUrl=fan.url(),initialPages=context.pages().length;
      let sponsorPopups=0,sponsorExternalRequests=0;
      fan.on('popup',()=>sponsorPopups++);
      await context.route('https://example.test/**',route=>{sponsorExternalRequests++;return route.abort();});
      await sponsorCta.click();
      await fan.waitForURL(url=>url.origin===origin&&url.pathname==='/app'&&url.searchParams.get('tab')==='home'&&url.searchParams.get('publication')===`sponsor:${creative.organization_id}:${creative.source_id}`);
      const sponsorDetail=fan.getByTestId('fan-publication-detail');
      await sponsorDetail.getByRole('heading',{name:creative.title,exact:true}).waitFor();
      const sponsorInfo=sponsorDetail.getByTestId('fan-sponsor-website-in-app');
      await sponsorInfo.getByText('example.test',{exact:true}).waitFor();
      assert.equal(await sponsorInfo.locator('a').count(),0);
      assert.equal(context.pages().length,initialPages);
      assert.equal(sponsorPopups,0);assert.equal(sponsorExternalRequests,0);
      await fan.goBack();await fan.waitForURL(initialFeedUrl);
      await advertised.waitFor();await advertised.scrollIntoViewIfNeeded();await advertised.locator('img[src^="blob:"]').waitFor();
      assert.equal(context.pages().length,initialPages);
      assert.equal(sponsorPopups,0);assert.equal(sponsorExternalRequests,0);
      const oldImage=await advertised.locator('img').getAttribute('src');
      const more=panel.locator('[data-record-actions-trigger]');
      const removeImage=panel.getByRole('button',{name:'Αφαίρεση εικόνας προχείρου',exact:true});
      const beforeRemoval=state.mutations.length;
      dismissImageRemoval=true;
      await more.click();
      await removeImage.click();
      await removeImage.waitFor({state:'hidden'});
      assert.deepEqual(imageConfirmations,[false]);
      assert.equal(state.mutations.length,beforeRemoval,'A dismissed image removal cannot write');
      assert.equal(saved.draft_has_image,true);
      dismissImageRemoval=false;
      await more.click();
      await removeImage.click();
      await panel.getByText('Η εικόνα αφαιρέθηκε από το πρόχειρο. Δημοσίευσε για να αλλάξει και η ενεργή διαφήμιση.',{exact:true}).waitFor();
      assert.deepEqual(imageConfirmations,[false,true]);
      assert.equal(state.mutations.length,beforeRemoval+1);
      assert.equal(saved.published_has_image,true,'Private image edits do not mutate approved media');
      await panel.getByLabel('Συχνότητα διαφήμισης').fill('5');await panel.getByRole('button',{name:'Αποθήκευση προχείρου διαφήμισης',exact:true}).click();await panel.getByText('Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Χρειάζεται ξεχωριστή έγκριση για να εμφανιστεί στη ροή.',{exact:true}).waitFor();assert.equal(saved.published.every_n,3);
      state.wrongReceipt=true;await approve(panel);await panel.getByRole('alert').filter({hasText:'Η νέα έκδοση δεν επιβεβαιώθηκε.'}).waitFor();assert.equal(await panel.getByText('Η δημοσίευση επιβεβαιώθηκε. Θα εμφανίζεται μέσα στο επιλεγμένο χρονικό διάστημα.',{exact:true}).count(),0,'A mismatched publication receipt never claims success');
      await panel.getByRole('button',{name:'Ανανέωση διαφημίσεων',exact:true}).click();await panel.getByRole('button').filter({hasText:creative.title}).first().click();await fresh(fan);await advertised.waitFor();assert.equal(await fan.evaluate(()=>Array.from(document.querySelector('.feed-viewport').children).filter(node=>node.matches('[data-feed-item]')).findIndex(node=>node.dataset.testid==='fan-advertisement')),5);assert.ok(await fan.evaluate(url=>window.__adRevoked.includes(url),oldImage),'Previously loaded creative is revoked on new publication revision');
      state.rows.get(saved.id).revision++;await panel.getByLabel('Προτεραιότητα διαφήμισης').fill('71');await panel.getByRole('button',{name:'Αποθήκευση προχείρου διαφήμισης',exact:true}).click();await panel.getByRole('alert').filter({hasText:'Η διαφήμιση άλλαξε από άλλον διαχειριστή.'}).waitFor();await panel.getByRole('button',{name:'Ανανέωση διαφημίσεων',exact:true}).click();await panel.getByRole('button').filter({hasText:creative.title}).first().click();
      await more.click();
      await panel.getByRole('button',{name:'Απόσυρση διαφήμισης',exact:true}).click();await panel.getByRole('button',{name:'Επιβεβαίωση απόσυρσης',exact:true}).click();await panel.getByText('Η διαφήμιση αποσύρθηκε. Οι ανοιχτές ροές ενημερώνονται το αργότερο σε 30 δευτερόλεπτα.',{exact:true}).waitFor();await fresh(fan);await fan.getByTestId('fan-advertisement').waitFor({state:'detached'});assert.equal(await fan.locator('[data-kind="sponsor"]').count(),0,'Withdrawal cannot fall back to an automatic sponsor promotion');
      await approve(panel);await panel.getByText('Η δημοσίευση επιβεβαιώθηκε. Θα εμφανίζεται μέσα στο επιλεγμένο χρονικό διάστημα.',{exact:true}).waitFor();await fresh(fan);await advertised.waitFor();state.sourcesAvailable=false;await fresh(fan);await fan.getByTestId('fan-advertisement').waitFor({state:'detached'});state.sourcesAvailable=true;
      await panel.getByLabel('Λήξη διαφήμισης ώρα Κύπρου').fill('2026-12-19T12:01');await panel.getByRole('button',{name:'Αποθήκευση προχείρου διαφήμισης',exact:true}).click();await panel.getByText('Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Χρειάζεται ξεχωριστή έγκριση για να εμφανιστεί στη ροή.',{exact:true}).waitFor();await approve(panel);await panel.getByText('Η δημοσίευση επιβεβαιώθηκε. Θα εμφανίζεται μέσα στο επιλεγμένο χρονικό διάστημα.',{exact:true}).waitFor();state.now='2026-12-19T10:00:58Z';await fresh(fan);await advertised.waitFor();const beforeExpiry=state.feedReceipts;state.blockReads=Promise.withResolvers();await fan.getByTestId('fan-advertisement').waitFor({state:'detached',timeout:5000});assert.equal(state.feedReceipts,beforeExpiry,'Known end removes a placement without waiting for another successful response');state.blockReads.resolve();state.blockReads=null;
      if(viewport.name==='phone'){
        state.now=time;await fresh(fan);await advertised.waitFor();state.blockReads=Promise.withResolvers();const before=state.feedReads,started=performance.now();
        await fan.waitForFunction(()=>document.querySelectorAll('[data-testid="fan-advertisement"]').length===0,{},{timeout:35000});state.leaseRemovalMs=Math.round(performance.now()-started);assert.ok(state.leaseRemovalMs<=31000,'A stalled renewal cannot retain the previous ad beyond its30s lease');assert.ok(state.feedReads>before,'One background renewal was attempted before the hard lease expired');state.blockReads.resolve();state.blockReads=null;
        const marketing=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR'});contexts.push(marketing);await setup(marketing,'marketing');const staff=await marketing.newPage();await staff.goto(origin+'/admin/sponsors');const staffPanel=staff.getByTestId('admin-fan-advertisements');await staffPanel.getByRole('button').filter({hasText:creative.title}).first().click();assert.equal(await staffPanel.getByRole('button',{name:'Έγκριση διαφήμισης',exact:true}).count(),0);assert.equal(await staffPanel.getByRole('button',{name:'Απόσυρση διαφήμισης',exact:true,includeHidden:true}).count(),0);await staffPanel.getByText('Η δημοσίευση και η απόσυρση εγκρίνονται από Manager.',{exact:true}).waitFor();
      }
      // The exact promoted product, not the general shop or ad snapshot price,
      // is the destination. Retain all preceding campaign/lease assertions.
      state.now=time;
      await panel.getByLabel('Εγκεκριμένο περιεχόμενο διαφήμισης').selectOption('product:'+product.source_id);
      await panel.getByLabel('Συχνότητα διαφήμισης').fill('3');
      await panel.getByRole('button',{name:'Αποθήκευση προχείρου διαφήμισης',exact:true}).click();
      await panel.getByText('Το ιδιωτικό πρόχειρο αποθηκεύτηκε. Χρειάζεται ξεχωριστή έγκριση για να εμφανιστεί στη ροή.',{exact:true}).waitFor();
      await approve(panel);
      await panel.getByText('Η δημοσίευση επιβεβαιώθηκε. Θα εμφανίζεται μέσα στο επιλεγμένο χρονικό διάστημα.',{exact:true}).waitFor();
      await fan.goto(origin+'/app?tab=home');
      const productAd=fan.getByTestId('fan-advertisement').filter({hasText:product.title}).first();
      const cta=productAd.getByRole('link',{name:'Στο επίσημο κατάστημα',exact:true});
      await cta.waitFor();
      const returnUrl=fan.url(),pagesBefore=context.pages().length;
      const expectedProduct=new URL(await cta.getAttribute('href'),origin);
      assert.equal(expectedProduct.origin,origin);assert.equal(expectedProduct.pathname,'/app');
      assert.equal(expectedProduct.searchParams.get('publication'),'product:'+owner+':'+product.source_id);
      assert.equal(expectedProduct.searchParams.size,2);
      assert.equal(await cta.getAttribute('target'),null);
      await cta.click();await fan.waitForURL(expectedProduct.href);
      const detail=fan.getByTestId('fan-publication-detail');
      const formatEuro=value=>new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(value);
      await detail.getByRole('heading',{name:product.title,exact:true}).waitFor();
      assert.equal(await detail.getByTestId('fan-product-price').innerText(),formatEuro(39));
      assert.equal(await detail.getByTestId('fan-product-stock').innerText(),'Διαθέσιμο');
      assert.equal(await detail.getByTestId('fan-product-sizes').innerText(),'S · M');
      const shop=new URL(await detail.getByRole('link',{name:'Επίσημο κατάστημα'}).getAttribute('href'),origin);
      assert.equal(shop.pathname,'/app');assert.equal(shop.searchParams.get('organization_id'),owner);
      assert.equal(context.pages().length,pagesBefore);assert.equal(sponsorPopups,0);assert.equal(sponsorExternalRequests,0);
      await fan.screenshot({path:path.join(artifacts,'fan-exact-product-'+viewport.name+'.png')});
      currentPublications=publicationRows.map(row=>row===productRow?{...row,priceEur:41,inStock:false,sizes:['L']}:row);
      await detail.getByTestId('fan-product-refresh').click();
      await detail.getByTestId('fan-product-price').getByText(formatEuro(41),{exact:true}).waitFor();
      assert.equal(await detail.getByTestId('fan-product-stock').innerText(),'Εξαντλήθηκε');
      assert.equal(await detail.getByTestId('fan-product-sizes').innerText(),'L');
      // Failed refresh cannot retain the old catalog facts.
      publicationsUnavailable=true;
      await detail.getByTestId('fan-product-refresh').click();
      await fan.getByText('Η δημοσίευση δεν είναι διαθέσιμη αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(await detail.count(),0);
      publicationsUnavailable=false;
      await fan.getByRole('button',{name:'Δοκίμασε ξανά',exact:true}).click();
      await detail.getByTestId('fan-product-price').getByText(formatEuro(41),{exact:true}).waitFor();
      // Same logical product ID in the other organization is never used as
      // fallback. The other organization has its own price/stock/sizes.
      await fan.goBack();await fan.waitForURL(returnUrl);await productAd.waitFor();
      assert.equal(context.pages().length,pagesBefore);
      const academyUrl=new URL(expectedProduct.href);
      academyUrl.searchParams.set('publication','product:'+academy+':'+product.source_id);
      await fan.goto(academyUrl.href);
      await detail.getByRole('heading',{name:academyProduct.title,exact:true}).waitFor();
      assert.equal(await detail.getByTestId('fan-product-price').innerText(),formatEuro(45));
      assert.equal(await detail.getByTestId('fan-product-stock').innerText(),'Εξαντλήθηκε');
      currentPublications=publicationRows.filter(row=>row!==academyProduct);
      await detail.getByTestId('fan-product-refresh').click();
      await fan.getByText('Η δημοσίευση δεν βρέθηκε.',{exact:true}).waitFor();
      assert.equal(await detail.count(),0);
      publicationsPartial=true;await fan.reload();
      await fan.getByText('Η δημοσίευση δεν είναι διαθέσιμη αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(await detail.count(),0);
      assert.equal(context.pages().length,pagesBefore);
      assert.equal(sponsorPopups,0);assert.equal(sponsorExternalRequests,0);
      assert.deepEqual(errors,[]);results.push({kind:'synthetic-fan-advertising-real-browser-not-real-backend',viewport:viewport.name,surface:'retained-fan-components-and-manager',fixture:'synthetic-fan-advertisement.jpg',imageInput:'selected-deterministic-fixture',uploads:state.uploads,...(state.leaseRemovalMs===null?{}:{stalledRenewalRemovalMs:state.leaseRemovalMs}),checks:['manager-draft-save','explicit-cyprus-time-conversion','real-multipart-image-request-receipt','private-image-isolation','future-window-filter','explicit-publication','final-mix-cadence','safe-promoted-destination','same-shell-sponsor-detail-and-back','exact-product-cta','current-product-facts','failed-refresh-clears-product','same-id-organization-isolation','withdrawn-partial-product-recovery','draft-preserves-publication','mismatched-receipt-rejected','stale-revision-error-recovery','published-revision-blob-revocation','withdrawal-on-open-feed','source-revocation-no-sponsor-fallback','known-end-removal',...(viewport.name==='phone'?['stalled-renewal-maximum30s-removal','marketing-cannot-publish-or-withdraw']:[])]});
    }catch(error){console.error('Fan advertising '+viewport.name+': '+(error.stack||error.message));failures.push('Fan advertising '+viewport.name+': '+(error.stack||error.message));for(let index=0;index<pages.length;index++)await pages[index].screenshot({path:path.join(artifacts,'fan-advertisement-failure-'+viewport.name+'-'+index+'.png')}).catch(()=>{});}
    finally{state.blockReads?.resolve();await Promise.all(contexts.map(item=>item.close()));}
  }
  await verifySponsorResume(browser,origin,viewports,results,failures,artifacts);
  await verifyFilteredFeedReturn(browser,origin,viewports,results,failures,artifacts);
}

/** Retained components with synthetic public source withdrawal and page lifecycle events. */
export async function verifySponsorResume(browser,origin,viewports,results,failures,artifacts){
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname));
  const ownerB='lefteria_fc_academy';
  const a={owner,kind:'sponsor',id:creative.source_id,title:'Synthetic sponsor A',summary:'Original public description',image:null,date:null,website:'https://example.test/first'};
  const b={...a,owner:ownerB,title:'Synthetic sponsor B',website:'https://other.example.test/second'};
  const updated={...a,title:'Synthetic sponsor revised',website:'https://updated.example.test/new'};
  const href=row=>origin+'/app?'+new URLSearchParams({tab:'home',publication:[row.kind,row.owner,row.id].join(':')});
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',serviceWorkers:'block'});
    const reads=[],external=[],writes=[],errors=[];
    try{
      await context.addInitScript(()=>{
        localStorage.setItem('mobile_token','ad-fan');
        let visibility='visible',online=true;
        Object.defineProperty(document,'visibilityState',{configurable:true,get:()=>visibility});
        Object.defineProperty(navigator,'onLine',{configurable:true,get:()=>online});
        window.__sponsorLifecycle={
          visibility(value){visibility=value;document.dispatchEvent(new Event('visibilitychange'));},
          connection(value){online=value;window.dispatchEvent(new Event(value?'online':'offline'));},
          transition(name){window.dispatchEvent(new PageTransitionEvent(name,{persisted:true}));}
        };
      });
      await context.route('**/*',async route=>{
        const request=route.request(),url=new URL(request.url());
        if(url.origin!==origin){external.push(url.origin);return route.abort();}
        if(!['GET','HEAD','OPTIONS'].includes(request.method()))writes.push(request.method()+' '+url.pathname);
        if(url.pathname==='/app/fan-feed.json'){
          assert.equal(request.method(),'GET');assert.equal(request.headers().authorization,undefined);
          const reply=await new Promise(resolve=>reads.push({resolve}));
          return route.fulfill(reply).catch(()=>{});
        }
        if(url.pathname==='/api/mobile/auth/me')return route.fulfill({json:{id:fanId,phone:'+35700000000',role:'fan',name:'Synthetic fan',platform:'Web/PWA',created_at:time,last_login:time,available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]}});
        if(url.pathname==='/api/mobile/fan-reels')return route.fulfill({json:{items:[],next_offset:null}});
        if(url.pathname.startsWith('/api/'))return route.fulfill({status:503,json:{}});
        return route.continue();
      });
      const page=await context.newPage();page.on('pageerror',error=>errors.push(error.message));
      await useFanComponentFixture(page,origin);
      const detail=page.getByTestId('fan-publication-detail');
      const heading=title=>detail.getByRole('heading',{name:title,exact:true});
      const waitRead=async n=>{const end=Date.now()+15000;while(reads.length<n&&Date.now()<end)await new Promise(resolve=>setTimeout(resolve,30));assert.equal(reads.length,n,'exact public read count');};
      const reply=(n,items,partial=false,status=200)=>reads[n-1].resolve({status,json:{items,partial}});
      const refresh=()=>page.getByTestId('fan-sponsor-refresh').click();
      const navigate=async url=>{
        await page.evaluate(href=>{const link=document.createElement('a');link.href=href;document.body.append(link);link.click();link.remove();},url);
        await page.waitForURL(url);
      };
      await page.goto(href(a));await waitRead(1);reply(1,[a,b]);await heading(a.title).waitFor();
      await refresh();await waitRead(2);assert.equal(await detail.count(),0);reply(2,[updated,b]);await heading(updated.title).waitFor();
      await detail.getByTestId('fan-sponsor-website-in-app').getByText('updated.example.test',{exact:true}).waitFor();
      assert.equal(await detail.locator('a').count(),0);
      // A pending public read cannot repopulate the same key after a suspension.
      await refresh();await waitRead(3);
      await page.evaluate(()=>{window.__sponsorLifecycle.visibility('hidden');window.__sponsorLifecycle.transition('pagehide');});
      assert.equal(await detail.count(),0);
      await page.evaluate(()=>{window.__sponsorLifecycle.visibility('visible');window.__sponsorLifecycle.transition('pageshow');window.__sponsorLifecycle.connection(true);});
      await waitRead(4);reply(3,[a,b]);reply(4,[b]);
      await page.getByText('Η δημοσίευση δεν βρέθηκε.',{exact:true}).waitFor();
      assert.equal(await detail.count(),0);assert.equal(await page.getByText(b.title,{exact:true}).count(),0);
      await refresh();await waitRead(5);reply(5,[b],true);
      await page.getByText('Η δημοσίευση δεν είναι διαθέσιμη αυτή τη στιγμή.',{exact:true}).waitFor();
      await page.getByRole('button',{name:'Δοκίμασε ξανά',exact:true}).click();
      await waitRead(6);reply(6,[],false,503);await page.getByText('Η δημοσίευση δεν είναι διαθέσιμη αυτή τη στιγμή.',{exact:true}).waitFor();
      await page.getByRole('button',{name:'Δοκίμασε ξανά',exact:true}).click();
      await waitRead(7);reply(7,[updated,b]);await heading(updated.title).waitFor();
      // Same-document A→B→A: old A and B reads must not replace the new current A.
      await page.evaluate(()=>{window.__sponsorRaceDocument='same-document';});
      await refresh();await waitRead(8);
      await navigate(href(b));await waitRead(9);
      await navigate(href(a));await waitRead(10);
      assert.equal(await page.evaluate(()=>window.__sponsorRaceDocument),'same-document');
      reply(8,[a,b]);reply(9,[b]);reply(10,[updated,b]);await heading(updated.title).waitFor();
      assert.equal(await detail.getByText(b.title,{exact:true}).count(),0);
      await page.evaluate(()=>window.__sponsorLifecycle.connection(false));
      await page.getByText('Η δημοσίευση δεν είναι διαθέσιμη αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(await detail.count(),0);
      await page.evaluate(()=>window.__sponsorLifecycle.connection(true));await waitRead(11);reply(11,[updated,b]);await heading(updated.title).waitFor();
      assert.deepEqual(external,[]);assert.deepEqual(writes,[]);assert.deepEqual(errors,[]);
      await page.screenshot({path:path.join(artifacts,'fan-sponsor-resume-'+viewport.name+'.png')});
      results.push({kind:'synthetic-sponsor-publication-resume',viewport:viewport.name,readCount:reads.length,checks:['explicit refresh','public source withdrawal on resume','same-key suppressed stale read','partial and failed recovery','same-document owner ABA','offline recovery','no external reads or writes']});
    }catch(error){failures.push('Sponsor resume '+viewport.name+': '+(error.stack||error.message));}
    finally{for(const pending of reads)pending.resolve({status:503,json:{}});await context.close();}
  }
}



/** Filtered official publication list: actual same-document navigation under fresh synthetic reads. */
export async function verifyFilteredFeedReturn(browser,origin,viewports,results,failures,artifacts){
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname));
  const rows=Array.from({length:22},(_,index)=>({owner,kind:'product',id:'return-'+index,title:'Synthetic product '+index,summary:'Fixture product',image:null,date:null,website:null,priceEur:25,inStock:true,sizes:['M']}));
  const target=rows[11],key='product:'+owner+':'+target.id;
  const source=origin+'/app?tab=home&channel=product';
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block'});
    const errors=[],writes=[],external=[],reads=[];
    const page=await context.newPage();page.on('pageerror',error=>errors.push(error.message));
    try{
      await context.addInitScript(()=>{localStorage.setItem('mobile_token','ad-fan');window.__returnDocument=Math.random();});
      await context.route('**/*',async route=>{
        const request=route.request(),url=new URL(request.url());
        if(url.origin!==origin){external.push(url.origin);return route.abort();}
        if(!['GET','HEAD','OPTIONS'].includes(request.method()))writes.push(request.method()+' '+url.pathname);
        if(url.pathname==='/app/fan-feed.json'){
          assert.equal(request.method(),'GET');assert.equal(request.headers().authorization,undefined);
          const reply=await new Promise(resolve=>reads.push(resolve));
          return route.fulfill(reply).catch(()=>{});
        }
        if(url.pathname==='/api/mobile/auth/me')return route.fulfill({json:{id:fanId,phone:'+35700000000',role:'fan',name:'Synthetic fan',platform:'Web/PWA',created_at:time,last_login:time,available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]}});
        if(url.pathname==='/api/mobile/fan-reels')return route.fulfill({json:{items:[],next_offset:null}});
        if(url.pathname.startsWith('/api/'))return route.fulfill({status:503,json:{}});
        return route.continue();
      });
      const waitRead=async n=>{const end=Date.now()+15000;while(reads.length<n&&Date.now()<end)await new Promise(resolve=>setTimeout(resolve,30));assert.equal(reads.length,n,'exact public read count');};
      const respond=(n,items=rows,partial=false,status=200)=>reads[n-1]({status,json:{items,partial}});
      await useFanComponentFixture(page,origin);
      const links=page.getByTestId('fan-publication-link');
      const targetLink=page.locator('[data-publication-key="'+key+'"] a');
      const geometry=()=>page.evaluate(k=>{
        const card=document.querySelector('[data-publication-key="'+k+'"]');
        const view=document.querySelector('.feed-viewport');
        let host=view;
        while(host&&(!/^(auto|scroll)$/.test(getComputedStyle(host).overflowY)||host.clientHeight===0))host=host.parentElement;
        host??=document.scrollingElement;
        const top=host===document.scrollingElement?0:host.getBoundingClientRect().top+host.clientTop;
        return {offset:card?card.getBoundingClientRect().top-top:null,scroll:host.scrollTop,inner:host===view};
      },key);
      let n=0;
      for(const mode of ['inline-reordered','history-reordered','withdrawn-other-owner','partial','duplicate','503']){
        await page.goto(source);await waitRead(++n);respond(n);
        await links.first().waitFor();
        const doc=await page.evaluate(()=>window.__returnDocument);
        for(let attempt=0;attempt<5&&await targetLink.count()===0;attempt++){
          const more=page.getByRole('button',{name:'Εμφάνιση επόμενων δημοσιεύσεων',exact:true});
          if(viewport.width<840){
            const count=await links.count();
            await page.locator('.feed-viewport').evaluate(view=>{view.scrollTop=view.scrollHeight;});
            await page.waitForFunction(count=>document.querySelectorAll('[data-testid="fan-publication-link"]').length>count,count);
          }else if(await more.count())await more.click();
        }
        await targetLink.waitFor();await targetLink.scrollIntoViewIfNeeded();
        const before=await geometry();
        assert.ok(before.scroll>0,'Target is genuinely below first page');
        assert.equal(before.inner,viewport.width<840,'Phone uses real inner scroll, desktop uses outer host');
        await targetLink.click();
        await waitRead(++n);respond(n);await page.getByTestId('fan-publication-detail').getByRole('heading',{name:target.title,exact:true}).waitFor();
        if(mode==='history-reordered')await page.goBack();else await page.getByRole('link',{name:'Πίσω στη ροή'}).click();
        await page.waitForURL(source);await waitRead(++n);
        await page.getByText('Φόρτωση δημοσιεύσεων…',{exact:true}).waitFor();
        assert.equal(await links.count(),0,'No previous rows during fresh Back read');
        assert.equal(await page.evaluate(()=>window.__returnDocument),doc,'Actual same-document return');
        if(mode.endsWith('reordered')){
          const reordered=[...rows.filter(row=>row!==target)];reordered.splice(19,0,{...target,title:'Fresh revised target'});
          respond(n,reordered);
          await targetLink.getByRole('heading',{name:'Fresh revised target',exact:true}).waitFor();
          await page.waitForFunction(({key,offset})=>{
            const card=document.querySelector('[data-publication-key="'+key+'"]');
            let host=document.querySelector('.feed-viewport');
            while(host&&(!/^(auto|scroll)$/.test(getComputedStyle(host).overflowY)||!host.clientHeight))host=host.parentElement;
            host??=document.scrollingElement;
            const top=host===document.scrollingElement?0:host.getBoundingClientRect().top+host.clientTop;
            if(!card)return false;
            const targetScroll=Math.max(0,Math.min(host.scrollHeight-host.clientHeight,host.scrollTop+card.getBoundingClientRect().top-top-offset));
            return Math.abs(host.scrollTop-targetScroll)<=8;
          },{key,offset:before.offset});
          assert.ok(await links.count()>=20);
        }else{
          if(mode==='withdrawn-other-owner')respond(n,rows.map(row=>row===target?{...target,owner:'lefteria_fc_academy'}:row));
          else if(mode==='partial')respond(n,rows,true);
          else if(mode==='duplicate')respond(n,[...rows,target]);
          else respond(n,[],false,503);
          if(mode==='duplicate'||mode==='503')await page.getByText('Οι δημοσιεύσεις δεν είναι διαθέσιμες αυτή τη στιγμή.',{exact:true}).waitFor();
          else await links.first().waitFor();
          assert.equal(await targetLink.count(),0,'No target restoration on incomplete or wrong-owner return');
          assert.ok(await links.count()<=8,'Reset pagination');
          await page.waitForFunction(()=>{let host=document.querySelector('.feed-viewport');while(host&&(!/^(auto|scroll)$/.test(getComputedStyle(host).overflowY)||!host.clientHeight))host=host.parentElement;host??=document.scrollingElement;return host.scrollTop<=1;});
        }
      }
      assert.deepEqual(errors,[]);assert.deepEqual(writes,[]);assert.deepEqual(external,[]);
      results.push({kind:'synthetic-filtered-feed-return-real-browser-not-real-backend',viewport:viewport.name,checks:['inline-reordered','history-reordered','loading-hides-old-rows','same-document','exact-owner-withdrawal-resets','partial-resets','duplicate-resets','503-resets','no-writes-or-external']});
    }catch(error){failures.push('Filtered feed return '+viewport.name+': '+(error.stack||error.message));await page.screenshot({path:path.join(artifacts,'fan-filtered-return-failure-'+viewport.name+'.png')}).catch(()=>{});}
    finally{for(const pending of reads)pending({status:503,json:{}});await context.close();}
  }
}
