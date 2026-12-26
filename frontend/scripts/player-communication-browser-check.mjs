/** Actual app/admin routes with isolated API fixtures; never contacts live recipients. */
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {mkdir,writeFile} from 'node:fs/promises';
import {createServer} from 'node:net';
import {setTimeout as delay} from 'node:timers/promises';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
import {chromium} from 'playwright';
import {achievementDefinitions} from '../src/lib/mobile/matchday.ts';
import {verifyChatHistory} from './ui-mobile-chat-history-check.mjs';
import {clickRecordAction,revealRecordAction} from './record-actions-browser-helpers.mjs';

const uuid=n=>'44444444-4444-4444-8444-'+String(n).padStart(12,'0');
const owner='lefteria_fc_academy',group='u12-test',now='2026-12-16T08:30:00Z';
const roleNames={player:'Alex',coach:'Προπονητής Νίκος',parent:'Γονέας Ελένη'};
const identities={player:uuid(1),coach:uuid(2),parent:uuid(3)};
const views=[{name:'phone',width:390,height:844},{name:'desktop',width:1440,height:1000}];

export async function verifyPlayerCommunication(browser,base,artifacts){
  const origin=new URL(base).origin;
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname),'Loopback fixture only');
  await mkdir(artifacts,{recursive:true});
  const report={kind:'actual-app-isolated-communications',checks:[],screenshots:[],errors:[],unhandled:[]};
  const fit=async(page,label)=>assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),label+' overflows');
  async function capture(page,name){
    const target=path.join(artifacts,name+'.png');
    await page.screenshot({path:target,fullPage:false,animations:'disabled'});
    report.screenshots.push(target);
  }
  async function mobile(view,role){
    const context=await browser.newContext({viewport:{width:view.width,height:view.height},isMobile:view.name==='phone',
      hasTouch:view.name==='phone',locale:'el-GR',timezoneId:'Asia/Nicosia',reducedMotion:'reduce'});
    const state={role,requests:[],writes:[],revoked:false,badInbox:false,badGroupPage:null,conversations:role==='player'?[{
      id:uuid(20),organization_id:owner,group_id:group,partner_id:identities.coach,partner_name:roleNames.coach,
      partner_role:'coach',status:'pending',is_initiator:false}]:[],privateMessages:[],messages:{shared:[],players:[]}};
    for(const channel of ['shared','players'])state.messages[channel]=[{id:uuid(channel==='shared'?10:11),organization_id:owner,group_id:group,channel,
      sender_id:identities.coach,sender_name:roleNames.coach,content:channel==='players'?'Παιδιά, ετοιμαζόμαστε για την προπόνηση.':'Κοινή ενημέρωση ομάδας και γονέων.',
      created_at:now,edited_at:null,is_deleted:false,version:1,reactions:[]}];
    await context.addInitScript(({role})=>{localStorage.setItem('mobile_token','isolated-communication-'+role);localStorage.setItem('mobile_available_roles',JSON.stringify([role]));},{role});
    await context.route('**/*',async route=>{
      const req=route.request(),url=new URL(req.url()),endpoint=url.pathname;
      if(url.origin!==origin)return route.abort();
      const send=(status,body)=>route.fulfill({status,contentType:'application/json',headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(body)});
      if(endpoint==='/api/public/site')return send(200,{organization_id:owner,club:{organization_id:owner,name:'ΛΕΥΤΕΡΙΑ FC ACADEMY',logo_url:'/mobile/club-logo.png'}});
      if(!endpoint.startsWith('/api/'))return route.continue();
      state.requests.push({method:req.method(),endpoint,channel:url.searchParams.get('channel')});
      if(!endpoint.startsWith('/api/mobile/')){report.unhandled.push(req.method()+' '+endpoint);return send(503,{code:'isolated_fixture_unavailable'});}
      assert.equal(req.headers().authorization,'Bearer isolated-communication-'+role);
      if(req.method()!=='GET')state.writes.push({endpoint,body:req.postDataJSON(),channel:url.searchParams.get('channel')});
      if(endpoint==='/api/mobile/auth/me')return send(200,{id:identities[role],phone:'+35700000000',role,name:roleNames[role],platform:'Web/PWA',created_at:now,last_login:now,
        available_roles:[role],current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]});
      if(endpoint==='/api/mobile/app/notifications/unread-summary')return send(200,{unread_count:0,announcements:{enabled:true,unread_count:0},group_messages:{enabled:true,unread_count:0},private_messages:{enabled:true,unread_count:0}});
      if(endpoint==='/api/mobile/profile/matchday-awards')return send(200,{offset:0,has_more:false,items:[],attendance_achievements:[],celebrations:[],
        collection:Object.entries(achievementDefinitions).map(([code,item])=>({organization_id:owner,player_id:identities.player,player_name:'Alex',
          code,target:item.target,progress:0,earned:false,match_evidence:null})),
        verified_statistics:[{organization_id:owner,player_id:identities.player,player_name:'Alex',statistics:{verified_matches:0,appearances:0,
          minutes_played:0,goals:0,assists:0,first_match_date:null,last_match_date:null}}]});
      if(endpoint==='/api/mobile/chat/groups')return send(200,{ready:true,groups:state.revoked?[]:[{id:group,name:'U12 · Η ομάδα μας',kind:'academy_group',organization_id:owner}]});
      if(endpoint==='/api/mobile/chat/unread-summary'||endpoint==='/api/mobile/private/unread-summary')return send(200,{enabled:true,unread_count:0});
      if(endpoint==='/api/mobile/private/conversations')return send(200,{conversations:state.badInbox?[{...state.conversations[0],partner_role:'player'}]:state.conversations});
      if(endpoint==='/api/mobile/private/contacts'){
        assert.notEqual(role,'player','Player must not request contact discovery');
        assert.equal(url.searchParams.get('organization'),owner);assert.equal(url.searchParams.get('group'),group);
        return send(200,{contacts:[{id:identities.player,name:'Alex',role:'player'},{id:identities.parent,name:roleNames.parent,role:'parent'}]});
      }
      if(endpoint==='/api/mobile/private/invitations'){
        assert.equal(role,'coach');
        assert.deepEqual(req.postDataJSON(),{organization_id:owner,group_id:group,recipient_id:identities.player});
        const conversation={id:uuid(20),organization_id:owner,group_id:group,partner_id:identities.player,partner_name:'Alex',partner_role:'player',status:'pending',is_initiator:true};
        state.conversations=[conversation];return send(200,conversation);
      }
      if(endpoint==='/api/mobile/private/conversations/'+uuid(20)+'/respond'){
        assert.equal(role,'player');assert.deepEqual(req.postDataJSON(),{accept:true});
        state.conversations[0]={...state.conversations[0],status:'accepted'};return send(200,state.conversations[0]);
      }
      if(endpoint==='/api/mobile/private/conversations/'+uuid(20)+'/messages'){
        assert.equal(state.conversations[0]?.status,'accepted');
        if(req.method()==='POST'){
          const {content}=req.postDataJSON();const message={id:uuid(30),conversation_id:uuid(20),sender_id:identities[role],sender_name:roleNames[role],
            content,created_at:now,edited_at:null,is_deleted:false,version:1};state.privateMessages=[message,...state.privateMessages];return send(200,message);
        }
        return send(200,{messages:state.privateMessages,next_offset:null});
      }
      const groupPath='/api/mobile/chat/groups/'+owner+'/'+group+'/messages';
      if(endpoint===groupPath||endpoint.startsWith(groupPath+'/')){
        const channel=url.searchParams.get('channel')??'shared';assert.ok(['shared','players'].includes(channel));
        if(channel==='players')assert.notEqual(role,'parent','Parent must not request players channel');
        if(state.revoked)return send(403,{code:'role_unavailable'});
        if(endpoint===groupPath){
          if(req.method()==='POST'){
            const {content}=req.postDataJSON();const message={id:uuid(channel==='players'?12:13),organization_id:owner,group_id:group,channel,
              sender_id:identities[role],sender_name:roleNames[role],content,created_at:now,edited_at:null,is_deleted:false,version:1,reactions:[]};
            state.messages[channel]=[message,...state.messages[channel]];return send(200,message);
          }
          if(state.badGroupPage==='legacy')return send(200,{messages:[],next_offset:null});
          if(state.badGroupPage==='wrong-channel')return send(200,{channel:channel==='players'?'shared':'players',messages:[],next_offset:null});
          return send(200,{channel,messages:state.messages[channel],next_offset:null});
        }
        const parts=endpoint.slice(groupPath.length+1).split('/'),messageId=parts[0];
        if(parts[1]==='seen')return send(200,{message_id:messageId,seen:true,version:req.postDataJSON().version});
      }
      if(endpoint==='/api/mobile/app/announcements/'+owner+'/'+group)return send(200,{announcements:[{id:'ann_'+'a'.repeat(32),organization_id:owner,group_id:group,
        title:'Το πρόγραμμά μας',body:'Συναντιόμαστε στο γήπεδο.',audience:role==='parent'?'parents':'players',published_at:now,status:'published',reactions:[],media:[]}],next_offset:null});
      if(endpoint.endsWith('/seen')&&endpoint.includes('/app/announcements/'))return send(200,{announcement_id:'ann_'+'a'.repeat(32),seen:true});
      report.unhandled.push(req.method()+' '+endpoint);return send(503,{code:'isolated_fixture_unavailable'});
    });
    const page=await context.newPage();page.setDefaultTimeout(15000);page.on('pageerror',error=>report.errors.push(error.message));
    return {context,page,state};
  }
  try{
    for(const view of views){
      const {context,page,state}=await mobile(view,'player');
      try{
        await page.goto(origin+'/app?tab=chat&chat_mode=groups&organization_id='+owner+'&group='+group+'&channel=players',{waitUntil:'domcontentloaded'});
        const chat=page.getByTestId('mobile-group-chat');
        await chat.getByText('Παιδιά, ετοιμαζόμαστε για την προπόνηση.',{exact:true}).waitFor();
        assert.equal(await chat.getByText('Κοινή ενημέρωση ομάδας και γονέων.',{exact:true}).count(),0);
        assert.equal(await chat.getByRole('button',{name:'Νέα ιδιωτική συνομιλία',exact:true}).count(),0);
        await fit(page,view.name+' players channel');await capture(page,'players-channel-'+view.name);
        await page.getByLabel('Νέο μήνυμα',{exact:true}).fill('Έτοιμος για προπόνηση!');
        await chat.getByRole('button',{name:'Αποστολή',exact:true}).click();
        await chat.getByText('Έτοιμος για προπόνηση!',{exact:true}).waitFor();
        assert.ok(state.writes.some(write=>write.channel==='players'&&write.body?.content==='Έτοιμος για προπόνηση!'));
        await page.getByLabel('Νέο μήνυμα',{exact:true}).fill('Μη σταλμένο πρόχειρο');
        await chat.getByRole('button',{name:'Κοινή συζήτηση',exact:true}).click();
        await page.waitForURL(url=>url.searchParams.get('channel')==='shared');
        await chat.getByText('Κοινή ενημέρωση ομάδας και γονέων.',{exact:true}).waitFor();
        assert.equal(await page.getByLabel('Νέο μήνυμα',{exact:true}).inputValue(),'');
        assert.equal(await chat.getByText('Έτοιμος για προπόνηση!',{exact:true}).count(),0);
        await chat.getByRole('button',{name:'Παίκτες',exact:true}).click();
        await chat.getByText('Έτοιμος για προπόνηση!',{exact:true}).waitFor();
        await page.reload();await chat.getByText('Έτοιμος για προπόνηση!',{exact:true}).waitFor();
        await page.getByTestId('mobile-header-back').click();
        await page.waitForURL(url=>!url.searchParams.has('group')&&url.searchParams.get('channel')==='players');
        await chat.getByRole('button',{name:/U12 · Η ομάδα μας/}).click();
        await chat.getByText('Έτοιμος για προπόνηση!',{exact:true}).waitFor();
        report.checks.push(view.name+': players/shared channel persistence, confirmed send, draft reset and back navigation');

        await page.goto(origin+'/app?tab=chat&chat_mode=private&compose=invite',{waitUntil:'domcontentloaded'});
        const privateChat=page.getByTestId('mobile-private-chat');
        const acceptInvitation=privateChat.getByRole('button',{name:'Αποδοχή',exact:true,includeHidden:true});
        const writesBeforeDisclosure=state.writes.length;
        await revealRecordAction(acceptInvitation);
        assert.equal(state.writes.length,writesBeforeDisclosure,'Opening invitation actions must not accept or write');
        assert.equal(await privateChat.getByRole('button',{name:'Νέα ιδιωτική συνομιλία',exact:true}).count(),0);
        assert.equal(await privateChat.getByLabel('Παραλήπτης',{exact:true}).count(),0);
        assert.equal(state.requests.filter(item=>item.endpoint==='/api/mobile/private/contacts').length,0);
        await capture(page,'player-staff-invitation-'+view.name);
        await clickRecordAction(acceptInvitation);
        await privateChat.getByRole('button',{name:new RegExp(roleNames.coach)}).first().click();
        await page.getByLabel('Νέο ιδιωτικό μήνυμα',{exact:true}).fill('Ευχαριστώ, κόουτς.');
        await privateChat.getByRole('button',{name:'Αποστολή',exact:true}).click();
        await privateChat.getByText('Ευχαριστώ, κόουτς.',{exact:true}).waitFor();
        await fit(page,view.name+' private player thread');await capture(page,'player-staff-thread-'+view.name);
        assert.equal(state.writes.filter(item=>item.endpoint==='/api/mobile/private/invitations').length,0);
        report.checks.push(view.name+': player accepts staff invitation and replies; compose URL cannot load contacts or invite');

        state.badInbox=true;
        await page.goto(origin+'/app?tab=chat&chat_mode=private',{waitUntil:'domcontentloaded'});
        await privateChat.getByRole('alert').waitFor();
        assert.equal(await privateChat.getByText(roleNames.coach,{exact:true}).count(),0);
        report.checks.push(view.name+': wrong-role private inbox rejected without rendering a peer');
      }finally{await context.close();}

      const emptyChannel=await mobile(view,'player');
      try{
        const {page,state}=emptyChannel,chat=page.getByTestId('mobile-group-chat');
        const url=origin+'/app?tab=chat&chat_mode=groups&organization_id='+owner+'&group='+group+'&channel=players';
        for(const invalid of ['legacy','wrong-channel']){
          state.badGroupPage=invalid;
          await page.goto(url,{waitUntil:'domcontentloaded'});
          await chat.getByRole('alert').waitFor();
          assert.equal(await chat.getByLabel('Νέο μήνυμα',{exact:true}).isDisabled(),true,invalid+' page enabled the composer');
          assert.equal(await chat.getByRole('button',{name:'Αποστολή',exact:true}).isDisabled(),true);
          assert.equal(state.writes.filter(write=>write.endpoint.endsWith('/messages')).length,0);
        }
        state.badGroupPage=null;state.messages.players=[];
        await page.reload();
        await chat.getByText('Δεν υπάρχουν ακόμη μηνύματα.',{exact:true}).waitFor();
        assert.equal(await chat.getByRole('alert').count(),0);
        await chat.getByLabel('Νέο μήνυμα',{exact:true}).fill('Πρώτο μήνυμα ομάδας.');
        await chat.getByRole('button',{name:'Αποστολή',exact:true}).click();
        await chat.getByText('Πρώτο μήνυμα ομάδας.',{exact:true}).waitFor();
        assert.equal(state.writes.filter(write=>write.endpoint.endsWith('/messages')&&write.channel==='players').length,1);
        report.checks.push(view.name+': legacy/wrong-channel empty pages disable send; verified empty players page enables the first message');
      }finally{await emptyChannel.context.close();}

      const staff=await mobile(view,'coach');
      try{
        await staff.page.goto(origin+'/app?tab=chat&chat_mode=private&compose=invite',{waitUntil:'domcontentloaded'});
        const panel=staff.page.getByTestId('mobile-private-chat');
        await panel.getByLabel('Παραλήπτης',{exact:true}).selectOption(identities.player);
        await fit(staff.page,view.name+' staff recipient picker');await capture(staff.page,'staff-player-recipient-'+view.name);
        await panel.getByRole('button',{name:'Αποστολή πρόσκλησης',exact:true}).click();
        await panel.getByText('Αναμονή αποδοχής',{exact:false}).waitFor();
        assert.equal(staff.state.writes.filter(item=>item.endpoint==='/api/mobile/private/invitations').length,1);
        report.checks.push(view.name+': coach resolves verified player contact and creates one pending invitation');
        if(view.name==='phone'){
          await verifyChatHistory(staff.page,origin,'Bearer isolated-communication-coach');
          report.checks.push('phone: existing shared/private directory, record, Back, Forward and cold-link history preserved');
        }
      }finally{await staff.context.close();}

      const parent=await mobile(view,'parent');
      try{
        await parent.page.goto(origin+'/app?tab=chat&chat_mode=groups&organization_id='+owner+'&group='+group,{waitUntil:'domcontentloaded'});
        const panel=parent.page.getByTestId('mobile-group-chat');
        await panel.getByText('Κοινή ενημέρωση ομάδας και γονέων.',{exact:true}).waitFor();
        assert.equal(await panel.getByTestId('mobile-group-channel-selector').count(),0);
        await parent.page.goto(origin+'/app?tab=chat&chat_mode=groups&organization_id='+owner+'&group='+group+'&channel=players',{waitUntil:'domcontentloaded'});
        await parent.page.getByRole('alert').waitFor();
        assert.equal(parent.state.requests.filter(item=>item.channel==='players').length,0);
        report.checks.push(view.name+': parent shared history retained; forged players-channel URL blocked');
      }finally{await parent.context.close();}

      const contextAdmin=await browser.newContext({viewport:{width:view.width,height:view.height},locale:'el-GR',reducedMotion:'reduce'});
      try{
        const page=await contextAdmin.newPage();page.setDefaultTimeout(15000);page.on('pageerror',error=>report.errors.push(error.message));
        let drafts=[],published=[],next=0;const writes=[],confirmations=[];
        page.on('dialog',async dialog=>{confirmations.push(dialog.message());await dialog.accept();});
        await contextAdmin.route('**/*',async route=>{
          const req=route.request(),url=new URL(req.url()),endpoint=url.pathname;
          if(url.origin!==origin)return route.abort();
          const send=(status,json)=>route.fulfill({status,json});
          if(!endpoint.startsWith('/api/'))return route.continue();
          if(endpoint==='/api/admin/auth/me')return send(200,{user:{id:uuid(90),username:'isolated-manager',name:'Υπεύθυνος ομάδας',role:'super_admin',permissions:['*:*'],organizations:[{id:owner,name:'Lefteria FC Academy'}]},expires_at:'2090-01-01T00:00:00Z'});
          if(endpoint==='/api/admin/auth/profile/photo')return send(404,{code:'isolated_no_photo'});
          if(endpoint==='/api/admin/football/audiences')return send(200,{organization_id:owner,ready:true,groups:[{id:group,name:'U12 · Η ομάδα μας',kind:'academy_group',active_players:18}]});
          if(endpoint==='/api/admin/communications/announcement-drafts'){
            if(req.method()==='POST'){
              assert.equal(req.headers()['x-lefteria-admin'],'1');const body=req.postDataJSON();writes.push(body);
              assert.deepEqual(Object.keys(body).sort(),['audience','body','group_id','title']);assert.equal(body.group_id,group);
              const draft={id:'ann_'+String(++next).padStart(32,'0'),organization_id:owner,...body,status:'draft',version:1,media:[]};drafts=[draft,...drafts];return send(200,draft);
            }
            return send(200,{organization_id:owner,drafts});
          }
          if(endpoint==='/api/admin/communications/app-announcements')return send(200,{organization_id:owner,announcements:published});
          if(endpoint.startsWith('/api/admin/communications/announcement-drafts/')&&endpoint.endsWith('/publish')){
            const id=endpoint.split('/').at(-2),draft=drafts.find(item=>item.id===id);assert.ok(draft);assert.deepEqual(req.postDataJSON(),{version:1});
            const item={...draft,status:'published',published_at:now};drafts=drafts.filter(item=>item.id!==id);published=[item,...published];return send(200,item);
          }
          report.unhandled.push(req.method()+' '+endpoint);return send(503,{code:'isolated_fixture_unavailable'});
        });
        await page.goto(origin+'/admin/announcements?organization_id='+owner+'&group_id='+group,{waitUntil:'domcontentloaded'});
        const form=page.getByTestId('announcement-draft-form'),tabs=page.getByTestId('announcement-tabs');
        await form.getByRole('radio',{name:'Παίκτες και γονείς',exact:true}).waitFor();
        assert.equal(await form.getByRole('radio',{name:'Παίκτες και γονείς',exact:true}).isChecked(),true);
        const title=form.getByRole('textbox',{name:/^Τίτλος \d+ \/ 140$/});
        const message=form.getByRole('textbox',{name:/^Κείμενο \d+ \/ 4\.000$/});
        assert.equal(await title.getAttribute('maxlength'),'140');
        assert.equal(await message.getAttribute('maxlength'),'4000');
        for(const [audience,label] of [['players','Παίκτες'],['parents','Γονείς'],['both','Παίκτες και γονείς']]){
          assert.equal(await form.getByRole('combobox',{name:'Ομάδα ή τμήμα',exact:true}).inputValue(),group);
          await form.getByRole('radio',{name:label,exact:true}).check();
          const headline='Ενημέρωση '+label,body='Μήνυμα για '+label+'.';
          await title.fill(headline);
          await message.fill(body);
          if(audience==='players'){
            await fit(page,view.name+' announcement audiences');
            await page.getByTestId('announcement-audience-choice').evaluate(element=>window.scrollTo({top:Math.max(0,element.getBoundingClientRect().top+scrollY-140),behavior:'instant'}));
            await capture(page,'announcement-audience-'+view.name);
          }
          await form.getByRole('button',{name:'Αποθήκευση ως πρόχειρο',exact:true}).click();
          await tabs.getByRole('button',{name:'Πρόχειρα · 1',exact:true}).click();
          const draft=page.getByTestId('announcement-draft-list').locator('li').filter({has:page.getByText(headline,{exact:true})});
          await draft.getByText(label,{exact:true}).waitFor();
          assert.deepEqual(writes.at(-1),{group_id:group,audience,title:headline,body});
          await clickRecordAction(draft.getByTestId('announcement-publish'));
          await tabs.getByRole('button',{name:'Δημοσιευμένες · '+writes.length,exact:true}).click();
          const live=page.getByTestId('app-announcement-published-list').locator('li').filter({has:page.getByText(headline,{exact:true})});
          await live.getByText(label,{exact:true}).waitFor();
          await live.getByText(body,{exact:true}).waitFor();
          assert.equal(confirmations.length,writes.length);
          assert.ok(confirmations.at(-1).includes(label));assert.ok(confirmations.at(-1).includes('U12 · Η ομάδα μας'));
          await tabs.getByRole('button',{name:'Σύνταξη',exact:true}).click();
        }
        assert.deepEqual(writes.map(item=>item.audience),['players','parents','both']);
        report.checks.push(view.name+': all three audiences persist through canonical-group draft, confirmation and published summary');
      }finally{await contextAdmin.close();}
    }
    assert.deepEqual(report.errors,[],'Browser page errors');
    assert.deepEqual(report.unhandled,[],'Unexpected fixture API request');
    return report;
  }finally{await writeFile(path.join(artifacts,'player-communication-report.json'),JSON.stringify(report,null,2)+'\n');}
}

if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url)){
  const frontend=fileURLToPath(new URL('../',import.meta.url));
  const artifacts=process.env.LEFTERIA_UI_ARTIFACTS;
  assert.ok(artifacts,'Set LEFTERIA_UI_ARTIFACTS to an isolated artifact directory');
  let server,browser,logs='';
  try{
    await mkdir(artifacts,{recursive:true});
    const probe=createServer();probe.listen(0,'127.0.0.1');await once(probe,'listening');const port=probe.address().port;
    await new Promise((resolve,reject)=>probe.close(error=>error?reject(error):resolve()));
    const base='http://127.0.0.1:'+port;
    server=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
      cwd:frontend,stdio:['ignore','pipe','pipe'],env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:1',HOST:'127.0.0.1'}});
    for(const stream of [server.stdout,server.stderr])stream.on('data',chunk=>{logs=(logs+chunk).slice(-18000);});
    let ready=false;
    for(let i=0;i<120;i++){
      assert.equal(server.exitCode,null,'Vite stopped: '+logs);
      try{const response=await fetch(base+'/admin/login',{signal:AbortSignal.timeout(30000)});if(response.ok){ready=true;break;}}catch{}
      await delay(250);
    }
    assert.ok(ready,'Vite did not become ready: '+logs);
    browser=await chromium.launch({headless:true,...(process.env.LEFTERIA_UI_BROWSER_EXECUTABLE?{executablePath:process.env.LEFTERIA_UI_BROWSER_EXECUTABLE}:{})});
    const report=await verifyPlayerCommunication(browser,base,artifacts);
    console.log('Player communications: '+report.checks.length+' actual-route cases passed at 390 and 1440px.');
  }catch(error){console.error(error.stack||error);process.exitCode=1;}
  finally{
    await writeFile(path.join(artifacts,'vite.log'),logs);
    await browser?.close();
    if(server?.exitCode===null){const exited=once(server,'exit');server.kill('SIGTERM');await Promise.race([exited,delay(3000).then(()=>server.kill('SIGKILL'))]);}
  }
}
