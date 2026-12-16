import test from 'node:test';
import assert from 'node:assert/strict';
import {validAppAnnouncement,validAppAnnouncementPage,validAnnouncementArchive,
  validAnnouncementAudience,announcementAudienceAllows} from '../src/lib/mobile/app-announcements.ts';
import {validAppNotificationInbox} from '../src/lib/mobile/notification-inbox.ts';
import {canUsePlayersChannel,validGroupChatChannel,validPage} from '../src/lib/mobile/group-chat.ts';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';

const room={organization_id:'lefteria_fc_academy',group_id:'u12',kind:'academy_group',name:'U12'};
const notice={id:'ann_'+'a'.repeat(32),organization_id:room.organization_id,group_id:room.group_id,
  title:'Προπόνηση ομάδας',body:'Ραντεβού στο γήπεδο.',published_at:'2026-12-16T08:30:00Z',status:'published',
  audience:'players',reactions:[],media:[]};
const archive={id:notice.id,organization_id:room.organization_id,group_id:room.group_id,group_name:room.name,
  title:notice.title,body:notice.body,published_at:notice.published_at,audience:'players'};
const notification={announcement_id:notice.id,organization_id:room.organization_id,group_id:room.group_id,
  group_name:room.name,title:notice.title,published_at:notice.published_at,seen:false,audience:'players'};

test('announcement audience travels through full feed, archive and notification inbox',()=>{
  for(const audience of ['players','parents','both']){
    assert.ok(validAnnouncementAudience(audience));
    assert.ok(validAppAnnouncement({...notice,audience},room));
    assert.ok(validAppAnnouncementPage({announcements:[{...notice,audience}],next_offset:null},room));
    assert.ok(validAnnouncementArchive({announcements:[{...archive,audience}],next_offset:null},0));
    assert.ok(validAppNotificationInbox({notifications:[{...notification,audience}],unread_count:1,next_offset:null,enabled:true}));
  }
  for(const audience of [undefined,null,'all','staff','',[],true]){
    assert.equal(validAnnouncementAudience(audience),false);
    assert.equal(validAppAnnouncement({...notice,audience},room),false);
    assert.equal(validAnnouncementArchive({announcements:[{...archive,audience}],next_offset:null},0),false);
    assert.equal(validAppNotificationInbox({notifications:[{...notification,audience}],unread_count:1,next_offset:null,enabled:true}),false);
  }
  assert.equal(validAppAnnouncement(notice,{...room,group_id:'another-team'}),false);
});

test('audience role matrix keeps player and guardian recipients distinct while staff retain visibility',()=>{
  for(const role of ['player','parent','coach','management','fan',null]){
    for(const audience of ['players','parents','both']){
      const expected=role==='coach'||role==='management'||role==='player'&&audience!=='parents'||role==='parent'&&audience!=='players';
      assert.equal(announcementAudienceAllows(audience,role),expected,role+'/'+audience);
    }
  }
});

test('players channel is a distinct valid context for players and scoped staff',()=>{
  for(const channel of ['shared','players'])assert.ok(validGroupChatChannel(channel));
  for(const channel of [null,undefined,'parents','player','team',''])assert.equal(validGroupChatChannel(channel),false);
  for(const role of ['player','coach','management'])assert.ok(canUsePlayersChannel(role));
  for(const role of ['parent','fan',null,'admin'])assert.equal(canUsePlayersChannel(role),false);
});

test('empty group pages prove their channel and reject legacy or mismatched envelopes',()=>{
  for(const channel of ['shared','players']){
    const target={...room,channel};
    assert.ok(validPage({channel,messages:[],next_offset:null},target));
    for(const envelope of [
      {messages:[],next_offset:null},
      {channel:null,messages:[],next_offset:null},
      {channel:'unknown',messages:[],next_offset:null},
      {channel:channel==='players'?'shared':'players',messages:[],next_offset:null}
    ])assert.equal(validPage(envelope,target),false);
  }
  assert.ok(validPage({channel:'shared',messages:[],next_offset:null},room),
    'Historical rooms without an explicit channel still mean shared');
  assert.equal(validPage({channel:'players',messages:[],next_offset:null},room),false);
});

const playersRoom={...room,channel:'players'};
const messagePath='/api/mobile/chat/groups/'+room.organization_id+'/'+room.group_id+'/messages';
function chatController(handler=()=>undefined){
  let role='player',storedToken='isolated-player-token',available=true;
  const requests=[];
  const user=()=>({id:'11111111-1111-4111-8111-111111111111',phone:'+35700000000',role,name:'Alex',
    platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-16T08:30:00Z',
    available_roles:['player','coach','parent'],current_role_available:available});
  const controller=createMobileAuthController({baseUrl:'https://isolated.example',
    storage:{readToken:()=>storedToken,write:value=>{storedToken=value;},clear:()=>{storedToken=null;}},
    fetch:async(input,init)=>{
      const request=input instanceof Request?input:new Request(input,init),url=new URL(request.url);
      const call={path:url.pathname,query:Object.fromEntries(url.searchParams),method:request.method,
        authorization:request.headers.get('authorization'),cache:request.cache,
        body:request.body?await request.json():undefined};
      requests.push(call);
      const response=await handler(call,requests);
      if(response!==undefined)return response;
      if(call.path==='/api/mobile/auth/me')return Response.json(user());
      if(call.path==='/api/mobile/auth/switch-role'){
        role=call.body.role;
        return Response.json({token:'isolated-'+role+'-token',role,user:user()});
      }
      if(call.path===messagePath&&call.method==='GET')
        return Response.json({channel:call.query.channel,messages:[],next_offset:null});
      if(call.path===messagePath&&call.method==='POST')return Response.json({
        id:'22222222-2222-4222-8222-222222222222',organization_id:room.organization_id,group_id:room.group_id,
        channel:call.query.channel,sender_id:user().id,sender_name:user().name,content:call.body.content,
        created_at:'2026-12-16T08:30:00Z',edited_at:null,is_deleted:false,version:1,reactions:[]});
      throw new Error('Unexpected isolated request '+call.method+' '+call.path);
    }});
  return {controller,requests,replaceToken:()=>{storedToken='isolated-replacement-token';},
    revoke:()=>{available=false;},writes:()=>requests.filter(call=>call.path===messagePath&&call.method==='POST')};
}

test('players send requires a verified page for that exact room, including an empty page',async()=>{
  let page;
  const h=chatController(call=>call.path===messagePath&&call.method==='GET'&&page!==undefined?Response.json(page):undefined);
  await h.controller.bootstrap();
  await assert.rejects(h.controller.sendChatMessage(playersRoom,'Έτοιμος'),/verified players channel/);
  await h.controller.getChatMessages(room);
  await assert.rejects(h.controller.sendChatMessage(playersRoom,'Έτοιμος'),/verified players channel/);
  for(const unverified of [{messages:[],next_offset:null},{channel:'shared',messages:[],next_offset:null}]){
    page=unverified;
    await assert.rejects(h.controller.getChatMessages(playersRoom),/Invalid chat messages response/);
    await assert.rejects(h.controller.sendChatMessage(playersRoom,'Έτοιμος'),/verified players channel/);
  }
  assert.equal(h.writes().length,0,'No POST may escape after an unverified empty page');
  page={channel:'players',messages:[],next_offset:null};
  await h.controller.getChatMessages(playersRoom);
  const sent=await h.controller.sendChatMessage(playersRoom,'Έτοιμος');
  assert.equal(sent.channel,'players');
  assert.deepEqual(h.writes().map(({query,body,authorization,cache})=>({query,body,authorization,cache})),[
    {query:{channel:'players'},body:{content:'Έτοιμος'},authorization:'Bearer isolated-player-token',cache:'no-store'}
  ]);
  for(const target of [{...playersRoom,group_id:'another-team'},
    {...playersRoom,organization_id:'lefteria_fc',kind:'team'}]){
    await assert.rejects(h.controller.sendChatMessage(target,'Έτοιμος'),/verified players channel/);
  }
  assert.equal(h.writes().length,1,'A proof for one room cannot authorize another room');
});

test('a pending players page does not authorize sending until its validated response resolves',async()=>{
  const started=Promise.withResolvers(),page=Promise.withResolvers();
  const h=chatController(call=>{
    if(call.path===messagePath&&call.method==='GET'){started.resolve();return page.promise;}
  });
  await h.controller.bootstrap();
  const loading=h.controller.getChatMessages(playersRoom);
  await started.promise;
  await assert.rejects(h.controller.sendChatMessage(playersRoom,'Έτοιμος'),/verified players channel/);
  assert.equal(h.writes().length,0);
  page.resolve(Response.json({channel:'players',messages:[],next_offset:null}));
  await loading;
  await h.controller.sendChatMessage(playersRoom,'Έτοιμος');
  assert.equal(h.writes().length,1);
});

test('role changes invalidate a players page proof even when the new role can use that channel',async()=>{
  const h=chatController();
  await h.controller.bootstrap();
  await h.controller.getChatMessages(playersRoom);
  assert.equal(await h.controller.switchRole('coach'),true);
  await assert.rejects(h.controller.sendChatMessage(playersRoom,'Προπόνηση'),/verified players channel/);
  assert.equal(h.writes().length,0);
  await h.controller.getChatMessages(playersRoom);
  await h.controller.sendChatMessage(playersRoom,'Προπόνηση');
  assert.equal(h.writes()[0].authorization,'Bearer isolated-coach-token');
  assert.equal(await h.controller.switchRole('parent'),true);
  const before=h.requests.length;
  await assert.rejects(h.controller.getChatMessages(playersRoom),/Player channel scope required/);
  await assert.rejects(h.controller.sendChatMessage(playersRoom,'Προπόνηση'),/verified players channel/);
  assert.equal(h.requests.length,before,'Parent cannot issue a player-channel request');
  assert.equal(await h.controller.switchRole('player'),true);
  await assert.rejects(h.controller.sendChatMessage(playersRoom,'Έτοιμος'),/verified players channel/);
  assert.equal(h.writes().length,1,'Returning to a previous role does not restore its former page proof');
});

test('same-role bootstrap and revoked identities cannot reuse a former players page proof',async()=>{
  for(const transition of ['bootstrap','replace-token','revoke']){
    const h=chatController();
    await h.controller.bootstrap();
    await h.controller.getChatMessages(playersRoom);
    if(transition==='replace-token')h.replaceToken();
    if(transition==='revoke')h.revoke();
    await h.controller.bootstrap();
    await assert.rejects(h.controller.sendChatMessage(playersRoom,'Έτοιμος'),/verified players channel/);
    assert.equal(h.writes().length,0,transition);
  }
});

test('a late players page from the previous role cannot authorize the replacement actor',async()=>{
  const started=Promise.withResolvers(),page=Promise.withResolvers();
  const h=chatController(call=>{
    if(call.path===messagePath&&call.method==='GET'){started.resolve();return page.promise;}
  });
  await h.controller.bootstrap();
  const loading=h.controller.getChatMessages(playersRoom);
  const rejected=assert.rejects(loading,/Η συνεδρία άλλαξε/);
  await started.promise;
  assert.equal(await h.controller.switchRole('coach'),true);
  page.resolve(Response.json({channel:'players',messages:[],next_offset:null}));
  await rejected;
  await assert.rejects(h.controller.sendChatMessage(playersRoom,'Προπόνηση'),/verified players channel/);
  assert.equal(h.writes().length,0);
});
