import { useFanComponentFixture, openFanComponentHome, fanMix, emptySocialRead } from './ui-fan-component-fixture.mjs';
import {clickRecordAction} from './record-actions-browser-helpers.mjs';
/** Retained Svelte fan components, real staff route and Chromium MediaRecorder with synthetic service data. */
import assert from 'node:assert/strict';
import {execFileSync} from 'node:child_process';
import {readFile,writeFile} from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
import {verifyFanAdvertising} from './ui-fan-advertising-check.mjs';

const first='11111111-1111-4111-8111-111111111111',friend='22222222-2222-4222-8222-222222222222',seed='44444444-4444-4444-8444-444444444444';
const base='/api/mobile/fan-community/social',time='2026-12-19T10:00:00Z';
const policyPath='/api/admin/footvers/moderation/policy';
const policyCategories=['sexual','sexual/minors','harassment','harassment/threatening','hate','hate/threatening','violence','violence/graphic','self-harm','self-harm/intent','self-harm/instructions','illicit','illicit/violent'];
const identity=id=>({id,phone:id===first?'+35799123456':'+35799123457',role:'fan',name:id===first?'Ανδρέας Λευτεριάς':'Μαρία Κερκίδας',platform:'Web/PWA',created_at:time,last_login:time,available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,linked_player_ids:[],academy_group_ids:[]});
const author=id=>({member_id:id,handle:id===first?'andreas_lfc':'maria_lfc',display_name:identity(id).name,avatar_url:null});
const blank=(id,owner)=>({id,body:'',tags:[],revision:1,created_at:time,changed_at:time,audience:'private',state:'draft',published_at:null,own:true,author:author(owner),images:[],video:null,likes_count:0,comments_count:0,liked:false});

export async function verifyFanSocial(browser,origin,viewports,results,failures,artifacts){
  const source=fileURLToPath(new URL('./fixtures/synthetic-reel-playback.webm',import.meta.url));
  const mp4=path.join(artifacts,'synthetic-fan-playback.mp4'),jpg=path.join(artifacts,'synthetic-fan-photo.jpg');
  execFileSync('ffmpeg',['-hide_banner','-loglevel','error','-y','-i',source,'-an','-c:v','libx264','-pix_fmt','yuv420p','-movflags','+faststart',mp4]);
  execFileSync('ffmpeg',['-hide_banner','-loglevel','error','-y','-i',source,'-frames:v','1',jpg]);
  const clip=await readFile(mp4),photo=await readFile(jpg);
  for(const viewport of [...viewports,{name:'compact',width:320,height:740}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block',permissions:['camera','microphone']});
    context.setDefaultTimeout(15000);context.setDefaultNavigationTimeout(30000);
    const pages=[],captures=[],requests=[],errors=[];let secondContext,mediaInput=null;
    const state={videoEnabled:true,posts:new Map([[seed,{...blank(seed,friend),body:'Μαζί σε κάθε αγώνα. Πάμε Λευτεριά!',audience:'public',state:'published',published_at:time,images:[1]}]]),comments:[],official:false,friendFollow:true,messages:[],profile:{handle:'andreas_lfc',display_name:'Ανδρέας Λευτεριάς',bio:'Η ομάδα μας. Η ιστορία μας.',city:'Λεμεσός',revision:1,has_cover:false,can_use_cover:false},
      nextAssessment:'queued',publications:[],adminFirstTeam:true,policyWrites:[],policy:{version:1,blocked_terms:['δοκιμαστικός κανόνας'],review_categories:[...policyCategories],updated_at:time,worker_last_seen_at:time,queued_count:0,unavailable_count:0}};
    const finishAssessment=(post,status,reasons=[])=>{post.moderation={status,reason_codes:reasons,checked_at:time};post.state=status==='clean'?'published':status==='flagged'?'pending':'checking';post.published_at=status==='clean'?time:null;};
    const membership=()=>({member_id:friend,handle:'maria_lfc',display_name:'Μαρία Κερκίδας',bio:'Στηρίζουμε την ομάδα μας',relationship:state.friendFollow?'active':'none',inbound:'active',allows_follows:true,can_message:state.friendFollow});
    async function setup(target,token){
      await target.addInitScript(value=>{
        if(location.protocol==='about:')return;
        localStorage.setItem('mobile_token',value);window.__fanTracks=[];window.__fanRevoked=[];
        const get=navigator.mediaDevices?.getUserMedia.bind(navigator.mediaDevices);
        if(get)navigator.mediaDevices.getUserMedia=async constraints=>{const stream=await get(constraints);window.__fanTracks.push(...stream.getTracks());return stream;};
        const revoke=URL.revokeObjectURL.bind(URL);URL.revokeObjectURL=url=>{window.__fanRevoked.push(url);revoke(url);};
      },token);
      await target.route('**/app/fan-feed.json',route=>route.fulfill({json:{partial:false,mix:fanMix,items:[
        {owner:'lefteria_fc',kind:'announcement',id:'notice',articleSlug:'matchday',title:'Η Κυριακή ανήκει στη Λευτεριά',summary:'Ελάτε στο γήπεδο για τον επόμενο αγώνα μας.',image:'/club/logo512.png',date:time,website:null},
        {owner:'lefteria_fc',kind:'product',id:'official-kit',title:'Η επίσημη εμφάνιση της Λευτεριάς',summary:'Φόρεσε τα χρώματα της ομάδας σου.',image:'/club/logo512.png',date:null,website:null,priceEur:35,inStock:true,sizes:['S','M','L']},
        {owner:'lefteria_fc',kind:'sponsor',id:'partner',title:'Δίπλα στην ομάδα',summary:'Επίσημος χορηγός του συλλόγου',image:'/club/logo512.png',date:null,website:'https://example.test/partner'},
        {owner:'lefteria_fc_academy',kind:'event',id:'celebration',title:'Η γιορτή της Ακαδημίας',summary:'Η οικογένεια της Λευτεριάς μαζί.',image:null,date:time,website:null,location:'Γήπεδο Λευτεριάς'}
      ]}}));
      await target.route('**/api/mobile/**',async route=>{
        const req=route.request(),url=new URL(req.url()),p=url.pathname,m=req.method(),owner=req.headers().authorization==='Bearer social-b'?friend:first;
        requests.push({path:p,method:m});
        if(!['Bearer social-a','Bearer social-b'].includes(req.headers().authorization))return route.fulfill({status:401,json:{}});
        if(p.endsWith('/auth/me'))return route.fulfill({json:identity(owner)});
        if(p==='/api/mobile/fan-community/profile'){
          if(m==='PUT'){state.profile={...state.profile,...req.postDataJSON(),revision:state.profile.revision+1};}
          return route.fulfill({json:state.profile});
        }
        if(p==='/api/mobile/polls')return route.fulfill({json:[]});
        if(p==='/api/mobile/fan-reels')return route.fulfill({json:{items:[],next_offset:null}});
        if(p==='/api/mobile/fan-community/network/preferences')return route.fulfill({json:{state:'listed',revision:1,has_profile:true,can_request:true,listed:true,discoverable:true,allow_follows:true,allow_messages:true,reference:first}});
        if(p==='/api/mobile/fan-community/network/members')return route.fulfill({json:{items:[membership()],next_offset:null}});
        if(p==='/api/mobile/fan-community/network/members/'+friend+'/messages'){
          if(m==='POST'){state.messages.push({number:state.messages.length+1,body:req.postDataJSON().body,outgoing:true,created_at:time});}
          return route.fulfill({json:{items:state.messages,next_before:null}});
        }
        if(p===base+'/capabilities')return route.fulfill({json:{video_upload_enabled:state.videoEnabled,max_video_bytes:52428800,max_video_seconds:60}});
        if(p===base+'/advertisements')return route.fulfill({json:{items:[],server_time:time,refresh_after_seconds:30}});
        if(p===base+'/player-links')return route.fulfill({json:{items:[]}});
        if(p===base+'/targets'){
          const targets=[{kind:'fan',id:friend,handle:'maria_lfc',display_name:'Μαρία Κερκίδας',bio:'Στην κερκίδα',avatar_url:null,organization_id:null,member_id:friend,relationship:state.friendFollow?'active':'none',can_follow:true,can_message:state.friendFollow},
            {kind:'official',id:'lefteria_fc',handle:null,display_name:'Λευτεριά FC',bio:'Η επίσημη σελίδα της πρώτης ομάδας',avatar_url:null,organization_id:'lefteria_fc',member_id:null,relationship:state.official?'active':'none',can_follow:true,can_message:false},
            {kind:'player',id:'adult-public-player',handle:null,display_name:'Παίκτης πρώτης ομάδας',bio:'Δημόσιο προφίλ',avatar_url:null,organization_id:'lefteria_fc',member_id:null,relationship:'none',can_follow:true,can_message:false}];
          return route.fulfill({json:{items:targets.filter(row=>(url.searchParams.get('kind')==='all'||url.searchParams.get('kind')===row.kind)&&(url.searchParams.get('view')!=='following'||row.relationship==='active')),next_offset:null}});
        }
        if(p===base+'/targets/official/lefteria_fc/relationships'){state.official=req.postDataJSON().action==='follow';return route.fulfill({json:{updated:true}});}
        if(p===base+'/targets/fan/'+friend+'/relationships'){state.friendFollow=req.postDataJSON().action==='follow';return route.fulfill({json:{updated:true}});}
        const project=post=>({...post,own:post.author.member_id===owner,moderation:post.author.member_id===owner?post.moderation??null:null});
        if(p===base+'/feed')return route.fulfill({json:{items:[...state.posts.values()].filter(post=>url.searchParams.get('view')==='mine'?post.author.member_id===owner:post.state==='published').map(project),next_offset:null}});
        const match=p.match(/\/social\/posts\/([\da-f-]+)(.*)$/i);
        if(match){const [,id,suffix]=match;let post=state.posts.get(id);
          if(!suffix&&m==='PUT'){const body=req.postDataJSON();if(body.expected_version!==(post?.revision??0))return route.fulfill({status:409,json:{}});post={...(post??blank(id,owner)),body:body.body,revision:(post?.revision??0)+1,state:'draft',moderation:null,published_at:null};state.posts.set(id,post);return route.fulfill({json:project(post)});}
          if(!post||post.author.member_id!==owner&&post.state!=='published')return route.fulfill({status:404,json:{}});
          if(!suffix&&m==='GET')return route.fulfill({json:project(post)});
          if(!suffix&&m==='DELETE'){state.posts.delete(id);return route.fulfill({json:{deleted:true}});}
          if(suffix==='/publication'&&m==='POST'){
            const body=req.postDataJSON();assert.equal(body.expected_version,post.revision);state.publications.push({id,...body});
            post.audience=body.audience;post.state=body.audience==='private'?'draft':'checking';post.published_at=null;
            const held=!!post.video||post.images.length>0;
            post.moderation=body.audience==='private'?null:{status:held?'unavailable':state.nextAssessment,reason_codes:held?['analysis_unavailable']:state.nextAssessment==='unavailable'?['provider_unavailable']:[],checked_at:null};
            state.nextAssessment='queued';post.revision++;return route.fulfill({json:project(post)});
          }
          if(suffix==='/like'){post.liked=req.postDataJSON().liked;post.likes_count=Number(post.liked);return route.fulfill({json:{liked:post.liked,likes_count:post.likes_count}});}
          if(suffix==='/comments')return route.fulfill({json:{items:state.comments,next_offset:null}});
          if(suffix.startsWith('/comments/')){if(m==='PUT'){const row={id:suffix.split('/').at(-1),...req.postDataJSON(),author_name:identity(owner).name,own:true,state:'pending',created_at:time};state.comments.push(row);return route.fulfill({json:row});}state.comments=state.comments.filter(row=>row.id!==suffix.split('/').at(-1));return route.fulfill({status:204,body:''});}
          if(suffix.startsWith('/images/')){if(m==='GET')return route.fulfill({body:photo,contentType:'image/jpeg'});if(m==='POST')post.images=[Number(suffix.split('/').at(-1))];else post.images=[];post.revision++;return route.fulfill({json:project(post)});}
          if(suffix.startsWith('/video/')){
            if(m==='GET')return route.fulfill({body:suffix.endsWith('/thumbnail')?photo:clip,contentType:suffix.endsWith('/thumbnail')?'image/jpeg':'video/mp4'});
            if(m==='DELETE'){post.video=null;post.revision++;return route.fulfill({json:project(post)});}
            assert.equal(m,'PUT');assert.ok(state.videoEnabled);assert.ok(['video/mp4','video/webm','video/quicktime'].includes(req.headers()['content-type']));
            const data=req.postDataBuffer();assert.ok(data.length>100);const type=req.headers()['content-type'];
            assert.ok(['native-camera-mediarecorder','selected-deterministic-fixture'].includes(mediaInput),'Every video upload has explicit input provenance');
            const filename=(mediaInput==='native-camera-mediarecorder'?'fan-native-capture-':'fan-selected-file-')+viewport.name+(type==='video/webm'?'.webm':type==='video/quicktime'?'.mov':'.mp4');await writeFile(path.join(artifacts,filename),data);captures.push({file:filename,bytes:data.length,mime:type,source:mediaInput,...(mediaInput==='native-camera-mediarecorder'?{device:'chromium-synthetic-camera-and-microphone'}:{fixture:'synthetic-fan-playback.mp4'})});
            post.video={id:suffix.split('/')[2],state:'processing',mime_type:null,width:null,height:null,duration_ms:null,bytes:null};post.revision++;
            return route.fulfill({status:202,json:project(post)});
          }
        }
        const extra=m==='GET'&&emptySocialRead(p);
        if(extra)return route.fulfill({json:extra});
        return route.fulfill({status:503,json:{code:'isolated_unavailable'}});
      });
      await target.route('**/api/admin/**',async route=>{
        const req=route.request(),url=new URL(req.url()),p=url.pathname,m=req.method();requests.push({path:p,method:m});
        if(p==='/api/admin/auth/me')return route.fulfill({json:{user:{id:'qa-super-admin',username:'qa',name:'Έλεγχος κοινότητας',role:'super_admin',permissions:['*:*'],organizations:[{id:state.adminFirstTeam?'lefteria_fc':'lefteria_fc_academy',name:'Λευτεριά FC'}]},expires_at:'2099-01-01T00:00:00Z'}});
        if(p.startsWith('/api/admin/footvers/moderation/'))assert.deepEqual(url.searchParams.getAll('organization_id'),['lefteria_fc']);
        if(p===policyPath&&m==='GET')return route.fulfill({json:state.policy});
        if(p===policyPath&&m==='PUT'){
          assert.equal(req.headers()['x-lefteria-admin'],'1');const body=req.postDataJSON();state.policyWrites.push(body);
          assert.deepEqual(Object.keys(body).sort(),['blocked_terms','expected_version','review_categories']);
          if(body.expected_version!==state.policy.version)return route.fulfill({status:409,json:{}});
          assert.ok(body.review_categories.includes('sexual/minors'));assert.ok(body.blocked_terms.every(term=>typeof term==='string'&&/[\p{L}\p{Nd}]/u.test(term)));
          state.policy={...state.policy,...body,version:state.policy.version+1};delete state.policy.expected_version;return route.fulfill({json:state.policy});
        }
        if(p==='/api/admin/footvers/moderation/profiles')return route.fulfill({json:{items:[],next_offset:null}});
        if(p==='/api/admin/footvers/moderation/profiles/messaging')return route.fulfill({json:{messaging_enabled:true,version:1}});
        if(p==='/api/admin/footvers/moderation/posts')return route.fulfill({json:{items:[...state.posts.values()].filter(post=>post.state===url.searchParams.get('state')).map(post=>({...post,own:false})),next_offset:null}});
        if(p==='/api/admin/footvers/moderation/comments')return route.fulfill({json:{items:[],next_offset:null}});
        const review=p.match(/\/moderation\/posts\/([\da-f-]+)\/review$/);
        if(review){assert.equal(req.headers()['x-lefteria-admin'],'1');const post=state.posts.get(review[1]),body=req.postDataJSON();assert.equal(body.expected_version,post.revision);post.state=body.approve?'published':'rejected';post.published_at=body.approve?time:null;return route.fulfill({json:{...post,own:false}});}
        if(p.includes('/moderation/posts/')&&p.includes('/video/'))return route.fulfill({body:p.endsWith('/thumbnail')?photo:clip,contentType:p.endsWith('/thumbnail')?'image/jpeg':'video/mp4'});
        if(p.includes('/moderation/posts/')&&p.includes('/images/'))return route.fulfill({body:photo,contentType:'image/jpeg'});
        return route.fulfill({status:503,json:{}});
      });
    }
    try{
      await setup(context,'social-a');const page=await context.newPage();pages.push(page);page.on('pageerror',error=>errors.push(error.message));
      // Exercise the real OS entry before opening a separate component fixture.
      const club=await context.newPage();
      await club.goto(origin+'/app?tab=home&channel=community&view=mine&write=1');
      await club.getByRole('heading',{name:'Καλώς ήρθες, '+identity(first).name,exact:true}).waitFor();
      assert.equal(await club.locator('[data-testid^="fan-social-"],[data-testid="mobile-create-post"],[data-testid="role-switcher"]').count(),0);
      assert.ok(requests.some(row=>row.path==='/api/mobile/auth/me'));
      assert.equal(requests.some(row=>row.path.startsWith(base)||row.path==='/api/mobile/auth/switch-role'),false);
      await club.close();
      await openFanComponentHome(page,origin);
      await page.getByTestId('fan-social-post').scrollIntoViewIfNeeded();
      await page.getByTestId('fan-social-media').locator('img').waitFor();
      await page.screenshot({path:path.join(artifacts,'fan-community-'+viewport.name+'.png'),fullPage:false});
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),'Community fits this viewport');
      if(viewport.width<768)assert.ok(await page.evaluate(()=>document.querySelector('.feed-viewport').getBoundingClientRect().bottom<=document.querySelector('[data-testid=bottom-nav]').getBoundingClientRect().top),'Feed actions stay above fixed bottom navigation');
      const like=page.getByTestId('fan-social-post').getByRole('button',{name:'Μου αρέσει · 0',exact:true});await like.click();await page.getByRole('button',{name:'Μου αρέσει · 1',exact:true,pressed:true}).waitFor();
      await page.getByTestId('fan-social-post').getByRole('button',{name:'Σχόλια · 0',exact:true}).click();const comments=page.getByTestId('fan-social-comments');await comments.getByLabel('Το σχόλιό σου').fill('Μαζί για τη Λευτεριά!');await comments.getByRole('button',{name:'Στείλε σχόλιο'}).click();await comments.getByText('Σε έλεγχο · ορατό μόνο σε εσένα').waitFor();await comments.getByRole('button',{name:'Κλείσιμο σχολίων'}).click();
      const product=page.locator('[data-kind="product"]');await product.scrollIntoViewIfNeeded();assert.match(await product.innerText(),/35/);assert.match(await product.locator('a').getAttribute('href'),/tab=shop/);assert.equal(new URL(await product.locator('a').getAttribute('href'),origin).searchParams.get('catalog'),'merchandise');
      assert.equal(await page.locator('[data-kind="sponsor"]').count(),0,'Sponsors require explicit active advertising placements in the community feed');
      await page.goto(origin+'/app?tab=home&channel=community&view=discover');const connections=page.getByTestId('fan-social-connections');await connections.getByRole('button',{name:'Επίσημες σελίδες',exact:true}).click();await clickRecordAction(connections.locator('article').filter({has:page.getByRole('heading',{name:'Λευτεριά FC',exact:true})}).getByRole('button',{name:'Ακολούθησε',exact:true,includeHidden:true}));await connections.locator('article').filter({has:page.getByRole('heading',{name:'Λευτεριά FC',exact:true})}).getByRole('button',{name:'Ακολουθείς ✓',exact:true,includeHidden:true}).waitFor({state:'attached'});assert.equal(state.official,true);
      await page.goto(origin+'/app?tab=home&channel=community&view=following');await page.locator('[data-kind="product"]').waitFor();assert.equal(await page.locator('[data-kind="event"]').count(),0,'An unfollowed official page is absent');
      await page.goto(origin+'/app?tab=home&channel=community&view=friends');await page.evaluate(()=>{window.__recordActionNavigationMarker='same-document';});await clickRecordAction(page.getByRole('link',{name:'Στείλε μήνυμα',exact:true,includeHidden:true}));const thread=page.getByTestId('fan-network');await thread.getByLabel('Μήνυμα',{exact:true}).fill('Θα σε δω στον αγώνα!');assert.equal(await page.evaluate(()=>window.__recordActionNavigationMarker),'same-document','An overflow link preserves SvelteKit same-document navigation');await thread.getByRole('button',{name:'Αποστολή',exact:true}).click();await thread.getByText('Το μήνυμα στάλθηκε.',{exact:true}).waitFor();assert.equal(state.messages.length,1);
      await page.goto(origin+'/app?tab=profile');const profile=page.getByTestId('fan-community-owner');await profile.getByRole('button',{name:'Επεξεργασία προφίλ'}).click();await profile.getByLabel('Όνομα εμφάνισης').fill('Ανδρέας Κερκίδας');await profile.getByLabel('Όνομα χρήστη').fill('andreas_new');await profile.getByRole('button',{name:'Αποθήκευση',exact:true}).click();await profile.getByText('Οι αλλαγές αποθηκεύτηκαν.').waitFor();assert.equal(state.profile.handle,'andreas_new');
      state.videoEnabled=false;await page.goto(origin+'/app?tab=home&channel=community&view=mine&write=1');let composer=page.getByTestId('fan-social-composer');await composer.getByText(/Η εγγραφή και το ανέβασμα βίντεο δεν είναι διαθέσιμα/).waitFor();assert.equal(await composer.getByRole('button',{name:'Εγγραφή βίντεο',exact:true}).isDisabled(),true);assert.equal(await composer.getByRole('button',{name:'Κάμερα φωτογραφίας',exact:true}).isEnabled(),true);
      state.videoEnabled=true;await page.reload();composer=page.getByTestId('fan-social-composer');await composer.getByRole('button',{name:'Εγγραφή βίντεο',exact:true}).waitFor();
      if(viewport.name==='phone'){
        mediaInput='native-camera-mediarecorder';
        await composer.getByRole('button',{name:'Εγγραφή βίντεο',exact:true}).click();await composer.getByRole('button',{name:'Τέλος εγγραφής'}).waitFor();await page.waitForFunction(()=>window.__fanTracks.length>=2&&window.__fanTracks.every(track=>track.readyState==='live'));
        await page.waitForFunction(()=>document.querySelector('.record-controls strong')?.textContent?.startsWith('2 /'));
        await composer.getByRole('button',{name:'Τέλος εγγραφής'}).click();await composer.locator('video[aria-label="Προεπισκόπηση επιλεγμένου βίντεο"]').waitFor();
        assert.ok(await page.evaluate(()=>window.__fanTracks.every(track=>track.readyState==='ended')),'Native camera and microphone tracks stop after recording');
      }else {mediaInput='selected-deterministic-fixture';await composer.locator('input[type="file"][accept*="video/mp4"]').setInputFiles(mp4);}
      await composer.getByLabel('Η λεζάντα σου').fill('Η νέα μας στιγμή από το γήπεδο');await composer.getByRole('button',{name:'Αποθήκευση προχείρου',exact:true}).click();await composer.getByText('Βίντεο: σε επεξεργασία',{exact:true}).waitFor();
      const own=[...state.posts.values()].find(post=>post.author.member_id===first);assert.ok(own);assert.equal(own.state,'draft');assert.equal(own.audience,'private');assert.equal(state.posts.get(seed).state,'published');
      own.video={...own.video,state:'ready',mime_type:'video/mp4',width:32,height:32,duration_ms:1000,bytes:clip.length};await composer.getByRole('button',{name:'Έλεγχος βίντεο'}).click();await composer.getByText('Βίντεο: έτοιμο',{exact:true}).waitFor();await composer.getByLabel('Ποιος θα το βλέπει;').selectOption('public');
      await composer.getByTestId('fan-media-publication-unavailable').waitFor();
      await composer.getByRole('button',{name:'Δημοσίευση',exact:true}).click();
      await composer.getByText('Η δημοσίευση φωτογραφιών και βίντεο δεν είναι ακόμη διαθέσιμη. Η ανάρτηση παραμένει ιδιωτική.',{exact:true}).waitFor();
      assert.equal(own.state,'checking');assert.equal(own.moderation.status,'unavailable');
      assert.equal(await composer.getByRole('button',{name:'Επανάληψη αυτόματου ελέγχου',exact:true}).count(),0);
      await composer.getByRole('button',{name:'Κλείσιμο δημιουργίας'}).click();await composer.waitFor({state:'detached'});

      // Independent, already-published synthetic legacy clip: preserve actual
      // protected playback and moderator preview coverage, not new clearance.
      const historic={...own,id:'55555555-5555-4555-8555-555555555555',body:'Synthetic historical video',state:'published',audience:'public',published_at:time,moderation:null};
      state.posts.set(historic.id,historic);
      await page.goto(origin+'/app?tab=home&channel=community&view=mine&write=1');composer=page.getByTestId('fan-social-composer');
      await composer.getByLabel('Η λεζάντα σου').fill('Καθαρό συνθετικό κείμενο');await composer.getByLabel('Ποιος θα το βλέπει;').selectOption('public');await composer.getByRole('button',{name:'Δημοσίευση',exact:true}).click();
      await composer.getByText('Ελέγχουμε την ανάρτησή σου. Μέχρι να ολοκληρωθεί ο έλεγχος, είναι ορατή μόνο σε εσένα.',{exact:true}).waitFor();
      const clean=[...state.posts.values()].find(post=>post.body==='Καθαρό συνθετικό κείμενο');
      const cleanSubmissions=state.publications.length,cleanReads=requests.filter(row=>row.path===base+'/posts/'+clean.id&&row.method==='GET').length;
      finishAssessment(clean,'clean');await composer.getByText('Η ανάρτηση δημοσιεύτηκε.',{exact:true}).waitFor();
      assert.equal(state.publications.length,cleanSubmissions,'Automatic status polling never resubmits a publication');assert.ok(requests.filter(row=>row.path===base+'/posts/'+clean.id&&row.method==='GET').length>cleanReads);
      await composer.getByRole('button',{name:'Κλείσιμο δημιουργίας'}).click();await composer.waitFor({state:'detached'});

      // Analysis availability is separate from a real content flag. An explicit retry first reads the current audience/version.
      state.nextAssessment='unavailable';await page.goto(origin+'/app?tab=home&channel=community&view=mine&write=1');composer=page.getByTestId('fan-social-composer');
      await composer.getByLabel('Η λεζάντα σου').fill('Μια νέα στιγμή της κερκίδας');await composer.getByLabel('Ποιος θα το βλέπει;').selectOption('followers');await composer.getByRole('button',{name:'Δημοσίευση',exact:true}).click();
      await composer.getByText('Ο αυτόματος έλεγχος δεν ολοκληρώθηκε. Η ανάρτηση παραμένει ιδιωτική. Δοκίμασε ξανά σε λίγο.',{exact:true}).waitFor();
      let unavailable=[...state.posts.values()].find(post=>post.body==='Μια νέα στιγμή της κερκίδας');assert.equal(unavailable.state,'checking');assert.equal(await composer.getByText(/στάλθηκε για έλεγχο/).count(),0);assert.equal(await composer.getByText('provider_unavailable',{exact:false}).count(),0);
      const beforeAudienceDraft=state.publications.length;await composer.getByLabel('Ποιος θα το βλέπει;').selectOption('friends');assert.equal(await composer.getByRole('button',{name:'Επανάληψη αυτόματου ελέγχου',exact:true}).isDisabled(),true);
      await composer.getByRole('button',{name:'Αποθήκευση προχείρου',exact:true}).click();await composer.getByText('Το πρόχειρο αποθηκεύτηκε μόνο για εσένα.',{exact:true}).waitFor();assert.equal(state.posts.get(unavailable.id).state,'draft');assert.equal(state.publications.length,beforeAudienceDraft,'Saving an audience change to a draft does not publish it');
      state.nextAssessment='unavailable';await composer.getByRole('button',{name:'Δημοσίευση',exact:true}).click();await composer.getByText('Ο αυτόματος έλεγχος δεν ολοκληρώθηκε. Η ανάρτηση παραμένει ιδιωτική. Δοκίμασε ξανά σε λίγο.',{exact:true}).waitFor();unavailable=state.posts.get(unavailable.id);assert.equal(unavailable.audience,'friends');
      unavailable.revision++;unavailable.audience='followers';const retryVersion=unavailable.revision,retryStart=requests.length;
      await composer.getByRole('button',{name:'Επανάληψη αυτόματου ελέγχου',exact:true}).click();await composer.getByText('Ελέγχουμε την ανάρτησή σου. Μέχρι να ολοκληρωθεί ο έλεγχος, είναι ορατή μόνο σε εσένα.',{exact:true}).waitFor();
      assert.deepEqual(state.publications.at(-1),{id:unavailable.id,audience:'followers',expected_version:retryVersion});
      assert.deepEqual(requests.slice(retryStart).filter(row=>row.path.startsWith(base+'/posts/'+unavailable.id)).map(row=>[row.method,row.path]),[['GET',base+'/posts/'+unavailable.id],['POST',base+'/posts/'+unavailable.id+'/publication']]);
      assert.equal(await composer.getByLabel('Ποιος θα το βλέπει;').inputValue(),'followers');finishAssessment(unavailable,'clean');await composer.getByRole('button',{name:'Ανανέωση κατάστασης',exact:true}).click();await composer.getByText('Η ανάρτηση δημοσιεύτηκε.',{exact:true}).waitFor();
      assert.equal(state.publications.filter(row=>row.id===unavailable.id).length,3,'Only the initial submission, selected-audience submission and explicit retry publish');
      unavailable.revision++;await composer.getByLabel('Η λεζάντα σου').fill('Αλλαγή μετά τον αυτόματο έλεγχο');await composer.getByRole('button',{name:'Αποθήκευση προχείρου',exact:true}).click();await composer.getByRole('alert').getByText('Η ανάρτηση άλλαξε. Ανανέωσε πριν συνεχίσεις.',{exact:true}).waitFor();
      assert.equal(await composer.getByText('Η ανάρτηση δημοσιεύτηκε.',{exact:true}).count(),0,'A version conflict clears the old publication success');
      await composer.getByRole('button',{name:'Αποθήκευση προχείρου',exact:true}).click();await composer.getByText('Το πρόχειρο αποθηκεύτηκε μόνο για εσένα.',{exact:true}).waitFor();assert.equal(state.posts.get(unavailable.id).state,'draft');
      await composer.getByRole('button',{name:'Κλείσιμο δημιουργίας'}).click();await composer.waitFor({state:'detached'});

      await page.goto(origin+'/app?tab=home&channel=community&view=mine&write=1');composer=page.getByTestId('fan-social-composer');await composer.getByLabel('Η λεζάντα σου').fill('Ανάρτηση με δοκιμαστικό κανόνα περιεχομένου');await composer.getByLabel('Ποιος θα το βλέπει;').selectOption('public');await composer.getByRole('button',{name:'Δημοσίευση',exact:true}).click();await composer.getByText('Ελέγχουμε την ανάρτησή σου. Μέχρι να ολοκληρωθεί ο έλεγχος, είναι ορατή μόνο σε εσένα.',{exact:true}).waitFor();
      const flagged=[...state.posts.values()].find(post=>post.body==='Ανάρτηση με δοκιμαστικό κανόνα περιεχομένου');finishAssessment(flagged,'flagged',['word_filter','harassment']);await composer.getByRole('button',{name:'Ανανέωση κατάστασης',exact:true}).click();await composer.getByText('Η ανάρτηση επισημάνθηκε βάσει των κανόνων της κοινότητας και στάλθηκε για έλεγχο. Μέχρι τότε είναι ορατή μόνο σε εσένα.',{exact:true}).waitFor();assert.equal(flagged.state,'pending');
      await composer.getByRole('button',{name:'Κλείσιμο δημιουργίας'}).click();await composer.waitFor({state:'detached'});

      const admin=await context.newPage();pages.push(admin);admin.on('pageerror',error=>errors.push(error.message));await admin.goto(origin+'/footvers-admin?section=content');const moderation=admin.getByTestId('admin-fan-content'),policy=admin.getByTestId('admin-fan-moderation-policy');
      await moderation.getByText(flagged.body,{exact:true}).waitFor();assert.equal(await moderation.getByText(own.body,{exact:true}).count(),0,'Held visual media is absent from ordinary human review');assert.equal(await moderation.getByText(clean.body,{exact:true}).count(),0,'Clean text bypasses ordinary review');
      await moderation.getByTestId('fan-moderation-reasons').getByText('Λέξη ή φράση από τους κανόνες ελέγχου',{exact:false}).waitFor();await moderation.getByTestId('fan-moderation-reasons').getByText('harassment',{exact:true}).waitFor();
      await admin.getByRole('link',{name:'Κανόνες ελέγχου',exact:true}).click();
      const rules=policy.getByLabel('Λέξεις και φράσεις για έλεγχο — μία σε κάθε γραμμή');await rules.waitFor();assert.equal(await rules.inputValue(),'δοκιμαστικός κανόνας');
      const minors=policy.locator('input[value="sexual/minors"]');assert.equal(await minors.isChecked(),true);assert.equal(await minors.isDisabled(),true);
      await admin.screenshot({path:path.join(artifacts,'fan-moderation-policy-'+viewport.name+'.png'),fullPage:true});
      await rules.fill('😀');await policy.getByRole('button',{name:'Αποθήκευση κανόνων',exact:true}).click();await policy.getByRole('alert').waitFor();assert.equal(state.policyWrites.length,0,'Invalid literal rules never leave the form');
      await rules.fill('δοκιμαστικός κανόνας\nδεύτερη φράση');await policy.locator('input[value="harassment"]').uncheck();await policy.getByRole('button',{name:'Αποθήκευση κανόνων',exact:true}).click();await policy.getByText('Οι κανόνες ελέγχου αποθηκεύτηκαν.',{exact:true}).waitFor();assert.deepEqual(state.policy.blocked_terms,['δοκιμαστικός κανόνας','δεύτερη φράση']);assert.equal(state.policy.version,2);assert.equal(state.policy.review_categories.includes('harassment'),false);
      state.policy={...state.policy,version:3,blocked_terms:['Κανόνας άλλου διαχειριστή']};await rules.fill('Παλιό τοπικό περιεχόμενο');await policy.getByRole('button',{name:'Αποθήκευση κανόνων',exact:true}).click();await policy.getByRole('alert').getByText('Οι κανόνες άλλαξαν από άλλον διαχειριστή. Φορτώθηκε η τρέχουσα έκδοση. Έλεγξέ τη πριν αποθηκεύσεις ξανά.',{exact:true}).waitFor();
      assert.equal(await rules.inputValue(),'Κανόνας άλλου διαχειριστή');assert.equal(await policy.getByText('Οι κανόνες ελέγχου αποθηκεύτηκαν.',{exact:true}).count(),0);assert.equal(await policy.getByRole('button',{name:'Αποθήκευση κανόνων',exact:true}).isDisabled(),true);assert.equal(state.policyWrites.at(-1).expected_version,2);
      assert.ok(await admin.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),'Moderation rules fit this viewport');
      await admin.getByRole('link',{name:'Αναρτήσεις & σχόλια',exact:true}).click();
      await clickRecordAction(moderation.locator('article').filter({hasText:flagged.body}).getByRole('button',{name:'Έγκριση δημοσίευσης',includeHidden:true}));await moderation.getByText(/Η ανάρτηση εγκρίθηκε και εμφανίζεται/).waitFor();assert.equal(flagged.state,'published');
      await moderation.getByRole('button',{name:'Δημοσιευμένες',exact:true}).click();const reviewedVideo=moderation.locator('article').filter({has:admin.getByText(historic.body,{exact:true})});await reviewedVideo.getByRole('button',{name:'Προβολή ολόκληρου βίντεο',exact:true}).click();await reviewedVideo.getByLabel('Βίντεο προς έλεγχο').waitFor();
      secondContext=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block'});secondContext.setDefaultTimeout(15000);await setup(secondContext,'social-b');const second=await secondContext.newPage();await useFanComponentFixture(second,origin);second.on('pageerror',error=>errors.push(error.message));await second.goto(origin+'/app?tab=home&channel=community&post='+historic.id);const received=second.locator('[data-post-id="'+historic.id+'"]');await received.waitFor();await received.scrollIntoViewIfNeeded();const video=received.locator('video');await video.waitFor();
      const nativeH264=await second.evaluate(()=>!!document.createElement('video').canPlayType('video/mp4; codecs="avc1.42E01E"'));
      if(nativeH264){await second.waitForFunction(id=>{const node=document.querySelector('[data-post-id="'+id+'"] video');return node?.readyState>=1&&node.videoWidth===32;},historic.id);await video.evaluate(element=>element.play());await second.waitForFunction(id=>document.querySelector('[data-post-id="'+id+'"] video')?.currentTime>0.1,historic.id);}
      else{await received.getByTestId('fan-video-playback-error').waitFor();assert.match(await received.getByRole('link',{name:'Άνοιγμα στη συσκευή'}).getAttribute('href'),/^blob:/);assert.notEqual(process.env.LEFTERIA_UI_REQUIRE_H264,'1','This browser build cannot decode the production H264/AAC format');}

      assert.equal(await received.getByRole('button',{name:'Επεξεργασία ανάρτησης',exact:true,includeHidden:true}).count(),0,'Second identity cannot edit creator media');
      const oldUrl=await video.getAttribute('src');await second.getByTestId('mobile-profile').click();await received.waitFor({state:'detached'});assert.ok(await second.evaluate(url=>window.__fanRevoked.includes(url),oldUrl),'Leaving the feed revokes the downloaded clip');
      const deniedStart=requests.length;state.adminFirstTeam=false;await admin.reload();await admin.getByText('Δεν έχεις πρόσβαση στη διαχείριση του FootVers.',{exact:true}).waitFor();
      assert.equal(await admin.getByTestId('admin-fan-moderation-policy').count(),0);assert.equal(await admin.getByTestId('admin-fan-content').count(),0);assert.deepEqual(requests.slice(deniedStart).filter(row=>row.path.startsWith('/api/admin/social/')||row.path.startsWith('/api/admin/footvers/')),[],'An administrator outside the first team never reads the policy or withheld posts');state.adminFirstTeam=true;
      if(viewport.name==='phone'){
        await page.goto(origin+'/app?tab=home&channel=community&view=mine&write=1');const photoComposer=page.getByTestId('fan-social-composer');await photoComposer.getByRole('button',{name:'Κάμερα φωτογραφίας',exact:true}).click();await photoComposer.getByRole('button',{name:'Λήψη φωτογραφίας',exact:true}).waitFor();await page.waitForFunction(()=>document.querySelector('video.camera')?.videoWidth>0);await photoComposer.getByRole('button',{name:'Λήψη φωτογραφίας',exact:true}).click();await photoComposer.locator('.selected-media img').waitFor();assert.ok(await page.evaluate(()=>window.__fanTracks.every(track=>track.readyState==='ended')));await photoComposer.getByRole('button',{name:'Αποθήκευση προχείρου',exact:true}).click();await photoComposer.getByText('Το πρόχειρο αποθηκεύτηκε μόνο για εσένα.',{exact:true}).waitFor();
        await photoComposer.getByRole('button',{name:'Κλείσιμο δημιουργίας'}).click();await photoComposer.waitFor({state:'detached'});
        await page.goto(origin+'/app?tab=home&channel=community&view=mine&write=1');const cancelled=page.getByTestId('fan-social-composer');await cancelled.getByRole('button',{name:'Εγγραφή βίντεο',exact:true}).click();await cancelled.getByRole('button',{name:'Τέλος εγγραφής'}).waitFor();await cancelled.getByRole('button',{name:'Κλείσιμο δημιουργίας'}).click();await cancelled.getByRole('button',{name:'Κλείσιμο',exact:true}).click();await cancelled.waitFor({state:'detached'});assert.ok(await page.evaluate(()=>window.__fanTracks.every(track=>track.readyState==='ended')),'Cancelling the composer stops native capture');
      }

      // The retained component must ignore old pages and old edit bootstrap
      // responses when the network completes out of order.
      const raceId='66666666-6666-4666-8666-666666666666';
      const oldPageId='77777777-7777-4777-8777-777777777777';
      const freshId='88888888-8888-4888-8888-888888888888';
      const extraId='99999999-9999-4999-8999-999999999999';
      const draft=(id,body,revision=1)=>({...blank(id,first),body,revision});
      const feedPattern='**/fan-community/social/feed?*',editPattern='**/fan-community/social/posts/'+raceId;
      const pendingFeed=[],pendingEdit=[];
      const hold=(queue,route)=>new Promise(resolve=>queue.push({route,resolve}));
      const waitPending=async(queue,count)=>{for(let i=0;i<200&&queue.length<count;i++)await new Promise(resolve=>setTimeout(resolve,25));assert.ok(queue.length>=count,'Expected deferred response '+count);};
      const deliver=async(entry,json,status=200)=>{await entry.route.fulfill({status,json});entry.resolve();};
      const settled=()=>page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
      // Finish the previous document before installing the deferred feed handler.
      // A late composer refresh must never consume the next navigation's first response.
      await page.goto('about:blank');
      await page.route(feedPattern,route=>hold(pendingFeed,route));
      await page.goto(origin+'/app?tab=home&channel=community&view=mine');
      await waitPending(pendingFeed,1);
      await deliver(pendingFeed[0],{items:[draft(raceId,'Synthetic initial feed')],next_offset:1});
      await page.locator('[data-post-id="'+raceId+'"]').waitFor();
      const more=page.getByRole('button',{name:'Περισσότερες στιγμές',exact:true});
      const refresh=page.getByRole('button',{name:'Ανανέωση ροής',exact:true});
      await more.click();await waitPending(pendingFeed,2);
      await refresh.click();await waitPending(pendingFeed,3);
      assert.equal(await page.locator('.load-more').isDisabled(),true,'Refreshing cannot request the old cursor');
      await deliver(pendingFeed[2],{items:[draft(freshId,'Synthetic fresh feed')],next_offset:1});
      await page.locator('[data-post-id="'+freshId+'"]').waitFor();
      // Scrolling into view can trigger the near-end loader before Playwright
      // finishes a second click. Both paths must issue exactly one page request.
      await page.locator('.load-more').evaluate(button=>{if(!button.disabled)button.click();});
      await waitPending(pendingFeed,4);
      assert.equal(pendingFeed.length,4,'Refresh must have just one replacement request');
      for(const index of [1,3]){
        const request=pendingFeed[index].route.request();
        assert.equal(new URL(request.url()).searchParams.get('offset'),'1');
      }
      assert.equal(await page.locator('.load-more').isDisabled(),true);
      const oldResponse=page.waitForResponse(response=>new URL(response.url()).pathname===base+'/feed'&&new URL(response.url()).searchParams.get('offset')==='1');
      await deliver(pendingFeed[1],{items:[draft(oldPageId,'Synthetic stale page')],next_offset:null});
      await (await oldResponse).finished();await settled();
      assert.equal(await page.locator('[data-post-id="'+oldPageId+'"]').count(),0);
      assert.equal(await page.locator('.load-more').isDisabled(),true,'Old finally cannot unlock a replacement request');
      await deliver(pendingFeed[3],{items:[draft(extraId,'Synthetic valid next page')],next_offset:null});
      await page.locator('[data-post-id="'+extraId+'"]').waitFor();
      await page.unroute(feedPattern);

      await page.route(editPattern,route=>hold(pendingEdit,route));
      await page.goto(origin+'/app?tab=home&channel=community&view=mine&write=1&post='+raceId);
      await waitPending(pendingEdit,1);
      await refresh.click();await waitPending(pendingEdit,2);
      await deliver(pendingEdit[1],{},403);
      await page.getByText('Ολοκλήρωσε τον έλεγχο του προφίλ σου για συμμετοχή στην κοινότητα.',{exact:true}).waitFor();
      const lateEdit=page.waitForResponse(response=>new URL(response.url()).pathname===base+'/posts/'+raceId);
      await deliver(pendingEdit[0],draft(raceId,'Synthetic stale editor',1));
      await (await lateEdit).finished();await settled();
      assert.equal(await page.getByTestId('fan-social-composer').count(),0,'Current denial must win');
      await refresh.click();await waitPending(pendingEdit,3);
      await deliver(pendingEdit[2],draft(raceId,'Synthetic current editor',2));
      await page.getByTestId('fan-social-composer').getByLabel('Η λεζάντα σου').waitFor();
      assert.equal(await page.getByTestId('fan-social-composer').getByLabel('Η λεζάντα σου').inputValue(),'Synthetic current editor');
      await page.getByTestId('fan-social-composer').getByRole('button',{name:'Κλείσιμο δημιουργίας'}).click();
      await page.getByTestId('fan-social-composer').waitFor({state:'detached'});
      await page.unroute(editPattern);
      await page.goto(origin+'/app?tab=home');
      console.log('Fan feed delayed pagination and edit bootstrap passed: '+viewport.name);
      assert.equal(requests.some(row=>row.path==='/api/mobile/app/announcements'),false);assert.deepEqual(errors,[]);
      results.push({kind:'synthetic-fan-social-real-browser-not-real-backend',viewport:viewport.name,mediaInput,captures,nativeH264Playback:nativeH264?'passed':'unsupported-in-this-browser-build',expectedResponses:[{path:base+'/posts/'+unavailable.id,status:409},{path:policyPath,status:409}],surface:'retained-fan-components-and-staff-console',checks:['club-fan-social-isolation','stale-pagination-and-edit-bootstrap','mixed-published-feed','real-catalog-link','explicit-official-follow','mutual-friend-message','editable-profile','fail-closed-video-capability','draft-processing-submission','visual-media-private-hold','clean-automatic-text-publication','get-only-status-polling','unavailable-audience-edit-draft','unavailable-explicit-current-version-retry','post-conflict-clears-success','flagged-only-human-review','versioned-policy-save-and-conflict','mandatory-minors-category','invalid-literal-rule-local-rejection','admin-organization-denial','actual-admin-review-ui','admin-protected-video-preview','second-identity-protected-video-delivery','blob-revocation',...(viewport.name==='phone'?['native-getUserMedia-MediaRecorder','native-photo-capture','capture-track-cleanup']:[])]});
    }catch(error){console.error('Fan social '+viewport.name+': '+(error.stack||error.message));failures.push('Fan social '+viewport.name+': '+(error.stack||error.message));if(pages[0])await pages[0].screenshot({path:path.join(artifacts,'fan-community-failure-'+viewport.name+'.png')}).catch(()=>{});}
    finally{await secondContext?.close();await context.close();}
  }
  await verifyFanAdvertising(browser,origin,viewports,results,failures,artifacts);
}
