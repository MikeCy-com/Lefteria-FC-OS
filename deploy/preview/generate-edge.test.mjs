import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import { bearerRouteGroups, entryRouteGroups, generateEdge, protectedOperations, publicWebExpression, publicApiExpression, publicMediaExpression, reviewedPublicMedia, reviewedPublicReads, registrationPostExpression, reviewedRegistrationIngress, websiteMediaExpression, reviewedWebsiteMedia } from './generate-edge.mjs';

const contract = JSON.parse(await readFile(new URL('../../contracts/openapi.json', import.meta.url), 'utf8'));
const hostname = 'srv1649602.hstgr.cloud';
const digest = 'a'.repeat(64);
const permits = (document, method, path) => bearerRouteGroups(document).some(group =>
  group.method === method && new RegExp(group.expression).test(path));

test('only the 224 explicitly reviewed Mobile operations receive Bearer routing', () => {
  const operations = protectedOperations(contract);
  assert.equal(operations.length, 224);
  assert.equal(permits(contract, 'DELETE', '/api/mobile/footvers/world/scans'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/footvers/world/scans/withdraw'), false);
  assert.equal(permits(contract,'POST','/api/mobile/auth/playerx/authorize'),true);
  assert.equal(permits(contract,'GET','/api/playerx/auth/me'),false);
  for (const [method, path] of [
    ['GET','/api/mobile/management/workspace'],
    ['POST','/api/mobile/footvers/authorize'],
    ['GET','/api/mobile/footvers/subscription-orders'],
    ['PUT','/api/mobile/footvers/subscription-orders'],
    ['GET','/api/mobile/footvers/subscription-plans'],
    ['PUT','/api/mobile/footvers/subscription-plans'],
    ['GET','/api/mobile/fan-community/social/activity'],
    ['POST','/api/mobile/footvers/world/presence/stop'],
    ['GET','/api/mobile/footvers/world/scans'],
    ['POST','/api/mobile/footvers/world/scans'],
    ['POST','/api/mobile/footvers/world/scans/withdraw'],
    ['GET','/api/mobile/app/announcements'],
    ['GET','/api/mobile/family/children/child-1/teams'],
    ['GET','/api/mobile/family/children/child-1/teams/academy_group/team-1'],
    ['GET','/api/mobile/family/children/child-1/teams/lefteria_fc_academy/team-1/players/player-1/parents'],
    ['POST','/api/mobile/family/children/child-1/teams/lefteria_fc_academy/team-1/players/player-1/parent-conversation'],
    ['GET','/api/mobile/family/children/player-1/training-progress'],
    ['GET','/api/mobile/family/children/player-1/athletic-goals'],
    ['GET','/api/mobile/player/athletic-goals'],
    ['POST','/api/mobile/coach/players/player-1/family-reports']
  ]) {
    assert.equal(permits(contract, method, path), true);
    assert.equal(permits(contract, method==='GET'?'POST':'GET', path), false);
  }
  assert.equal(permits(contract, 'GET', '/api/mobile/coach/attendance/stats'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/coach/attendance/stats'), false);
  for (const operation of operations) {
    const path = operation.path.replace(/\{(?:postId|memberId|invoiceId|reelId|commentId|videoId)\}/g,
      '11111111-2222-4333-8444-555555555555').replace(/\{slot\}/g,'1')
      .replace(/\{id\}/g, operation.path.startsWith('/api/mobile/fan-community/social/advertisements/')
        ? '11111111-2222-4333-8444-555555555555' : 'record')
      .replace(/\{kind\}/g, operation.path.includes('/targets/') ? 'fan' : 'content')
      .replace(/\{[^}]+\}/g, 'record');
    assert.ok(permits(contract, operation.method, path), `${operation.method} ${path}`);
    assert.equal(permits(contract, 'OPTIONS', path), false);
    assert.equal(permits(contract, operation.method, path + '/extra'), false);
  }
  const network='/api/mobile/fan-community/network';
  const member=network+'/members/11111111-2222-4333-8444-555555555555';
  for(const [path,allowed] of [[network+'/preferences',['GET','PUT']], [network+'/members',['GET']], [member+'/relationships',['POST']], [member+'/messages',['GET','POST']]])
    for(const method of ['GET','PUT','POST','DELETE','PATCH']) assert.equal(permits(contract,method,path),allowed.includes(method),method+' '+path);
  assert.equal(permits(contract,'POST',network+'/members/not-a-member/messages'),false);
  const posts='/api/mobile/fan-community/posts';
  const post=posts+'/11111111-2222-4333-8444-555555555555';
  for(const [path,allowed] of [[posts,['GET']], [post,['GET','PUT','DELETE']], [post+'/images/1',['GET','POST','DELETE']]]){
    for(const method of ['GET','PUT','POST','DELETE','PATCH','HEAD','OPTIONS']){
      assert.equal(permits(contract,method,path),allowed.includes(method),method+' '+path);
      assert.equal(permits(contract,method,path+'/extra'),false);
    }
  }
  for(const path of [posts+'/extra',post+'/images/0',post+'/images/5',post+'/images/extra'])
    for(const method of ['GET','PUT','POST','DELETE']) assert.equal(permits(contract,method,path),false,method+' '+path);
  const fanProfile='/api/mobile/fan-community/profile';
  for(const [path,allowed] of [[fanProfile,['GET','PUT']], [fanProfile+'/cover',['GET','POST','DELETE']]]) {
    for(const method of ['GET','PUT','POST','DELETE','PATCH','HEAD','OPTIONS']) {
      assert.equal(permits(contract,method,path),allowed.includes(method),method+' '+path);
      assert.equal(permits(contract,method,path+'/extra'),false);
    }
  }
  // Match workspaces allow only the reviewed authenticated GET and POST.
  const workspace='/api/mobile/calendar/match/fixture-1/workspace';
  for(const method of ['GET','POST']) {
    assert.equal(permits(contract,method,workspace),true);
    assert.equal(permits(contract,method,workspace+'/extra'),false);
    assert.equal(permits(contract,method,'/api/mobile/calendar/match//workspace'),false);
    assert.equal(permits(contract,method,'/api/mobile/calendar/training/fixture-1/workspace'),false);
  }
  for(const method of ['PUT','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permits(contract,method,workspace),false);
  // Matchday operations are explicitly reviewed. The historical trophy
  // reader is a private GET, not a public profile or mutable award route.
  const day='/api/mobile/calendar/match/fixture-1/matchday';
  for(const [method,path] of [['GET',day],['POST',day],['POST',day+'/open'],['GET',day+'/staff'],['POST',day+'/staff'],['GET','/api/mobile/profile/matchday-awards']]){
    assert.equal(permits(contract,method,path),true);
    assert.equal(permits(contract,method,path+'/extra'),false);
    assert.equal(permits(contract,'DELETE',path),false);
  }
  assert.equal(permits(contract,'POST','/api/mobile/profile/matchday-awards'),false);
  const ack='/api/mobile/profile/matchday-awards/acknowledge';
  assert.equal(permits(contract,'POST',ack),true);
  for(const method of ['GET','PUT','PATCH','DELETE','OPTIONS'])assert.equal(permits(contract,method,ack),false);
  assert.equal(permits(contract,'POST',ack+'/extra'),false);
  assert.equal(permits(contract,'GET',day+'/open'),false);
  // Ballot reads and writes require Mobile authorization and exact routes.
  const ballot='/api/mobile/potm/ballot';
  for(const method of ['GET','PUT']) {
    assert.equal(permits(contract,method,ballot),true);
    assert.equal(permits(contract,method,ballot+'/extra'),false);
  }
  for(const method of ['POST','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permits(contract,method,ballot),false);
  const fanMatches = [
    ['GET','/api/mobile/predictions/upcoming'], ['GET','/api/mobile/predictions/leaderboard'],
    ['POST','/api/mobile/predictions'], ['GET','/api/mobile/fixtures/fixture-one/mvp'],
    ['POST','/api/mobile/fixtures/fixture-one/mvp']
  ];
  for (const [method,path] of fanMatches) {
    assert.equal(permits(contract,method,path),true);
    assert.equal(permits(contract,method,path+'/extra'),false);
    assert.equal(permits(contract,'DELETE',path),false);
  }
  assert.equal(permits(contract,'GET','/api/mobile/predictions'),false);
  assert.equal(permits(contract,'POST','/api/mobile/predictions/upcoming'),false);
  assert.equal(permits(contract,'POST','/api/mobile/predictions/leaderboard'),false);
  // Newly reviewed communication routes: exact paths and methods only.
  for(const [method,path] of [
    ['GET','/api/mobile/app/notifications/activity'],
    ['GET','/api/mobile/app/notifications/unread-summary'],
    ['GET','/api/mobile/chat/unread-summary'],
    ['GET','/api/mobile/private/unread-summary'],
    ['POST','/api/mobile/private/conversations/11111111-2222-4333-8444-555555555555/messages/aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee/seen']
  ]) {
    assert.equal(permits(contract,method,path),true,method+' '+path);
    assert.equal(permits(contract,method==='GET'?'POST':'GET',path),false);
    assert.equal(permits(contract,method,path+'/extra'),false);
  }
  // This is a newly reviewed, read-only private coach player-goal route.
  // Authorization still belongs to the mobile API and PostgreSQL, not the edge.
  const coachGoals='/api/mobile/coach/players/academy_player_01/development-goals';
  assert.equal(permits(contract,'GET',coachGoals),true);
  for(const [method,path] of [
    ['POST',coachGoals],['PATCH',coachGoals],['DELETE',coachGoals],
    ['GET',coachGoals+'/extra'],['GET','/api/mobile/coach/players//development-goals']
  ]) assert.equal(permits(contract,method,path),false,method+' '+path);
  // Private PDF routes must stay read-only, exact and ID-constrained.
  const invoiceId='11111111-2222-4333-8444-555555555555';
  assert.equal(permits(contract,'GET','/api/mobile/finance/invoices/multi.pdf'),true);
  assert.equal(permits(contract,'POST','/api/mobile/finance/invoices/multi.pdf'),false);
  assert.equal(permits(contract,'GET','/api/mobile/finance/invoices/multi.pdf/extra'),false);
  assert.equal(permits(contract,'GET','/api/mobile/finance/invoices/'+invoiceId+'.pdf'),true);
  assert.equal(permits(contract,'POST','/api/mobile/finance/invoices/'+invoiceId+'.pdf'),false);
  assert.equal(permits(contract,'GET','/api/mobile/finance/invoices/'+invoiceId+'.pdf/extra'),false);
  assert.equal(permits(contract,'GET','/api/mobile/finance/invoices/not-a-uuid.pdf'),false);
  assert.equal(permits(contract,'GET','/api/mobile/finance/invoices/'+invoiceId+'.exe'),false);
  for (const path of [
    '/api/mobile/auth/request-otp', '/api/mobile/auth/verify-otp', '/api/mobile/auth/register',
    '/api/mobile/auth/exchange-legacy', '/api/health/live', '/api/uploads/avatars/photo.jpg',
    '/api/mobile/future-public-route', '/app', '/api/mobile/calendar/event/id/responses/extra',
    '/api/mobile/calendar/event/nested/id/responses', '/api/mobile/calendar//id/responses'
  ]) {
    for (const method of ['GET', 'POST', 'PUT']) assert.equal(permits(contract, method, path), false, `${method} ${path}`);
  }
  assert.equal(permits(contract, 'POST', '/api/mobile/family/children/player-id/invitations'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/invitations/00000000-0000-0000-0000-000000000001/accept'), true);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/invitations/00000000-0000-0000-0000-000000000001/accept'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/invitations/00000000-0000-0000-0000-000000000001/accept/extra'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/children/player-id/revoke'), true);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/children/player-id/revoke'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/children/player-id/revoke/extra'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/invitations/00000000-0000-4000-8000-000000000001/cancel'), true);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/invitations/00000000-0000-4000-8000-000000000001/cancel'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/children/player-id/invitations/extra'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/invitations/00000000-0000-4000-8000-000000000001/decline'), true);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/invitations/00000000-0000-4000-8000-000000000001/decline'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/invitations/00000000-0000-4000-8000-000000000001/decline/extra'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/active-children'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/active-children'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/active-children/extra'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/active-delegation'), true);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/calendar'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/availability'), true);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/availability'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/availability/another'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/calendar'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/calendar/private'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/active-delegation'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/active-delegation/extra'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/invitations'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/invitations'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/invitations/extra'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/outgoing-invitations'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/family/outgoing-invitations'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/outgoing-invitations/extra'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/family'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/family/unknown'), false);
  const guardianRoutes = [
    ['GET', '/api/mobile/family/guardian-permissions'],
    ['POST', '/api/mobile/family/children/player-id/guardian-permissions'],
    ['POST', '/api/mobile/family/guardian-permissions/bulk'],
    ['POST', '/api/mobile/family/guardian-permissions/00000000-0000-4000-8000-000000000001/revoke']
  ];
  for (const [method, path] of guardianRoutes) {
    assert.equal(permits(contract, method, path), true);
    assert.equal(permits(contract, method === 'GET' ? 'POST' : 'GET', path), false);
  }
  const coachTargets='/api/mobile/coach/feedback/targets';
  assert.equal(permits(contract,'GET',coachTargets),true);
  assert.equal(permits(contract,'GET',coachTargets+'/extra'),false);
  for(const method of ['POST','PUT','DELETE','PATCH','OPTIONS'])
    assert.equal(permits(contract,method,coachTargets),false);
  const coachSend='/api/mobile/coach/feedback/drafts/11111111-2222-4333-8444-555555555555/send';
  assert.equal(permits(contract,'POST',coachSend),true);
  for(const method of ['GET','PUT','DELETE','PATCH','OPTIONS'])
    assert.equal(permits(contract,method,coachSend),false);
  assert.equal(permits(contract,'POST',coachSend+'/extra'),false);
  assert.equal(permits(contract,'GET','/api/mobile/player/coach-feedback'),true);
  assert.equal(permits(contract,'GET','/api/mobile/player/coach-feedback/extra'),false);
  for(const method of ['POST','PUT','DELETE','PATCH','OPTIONS'])
    assert.equal(permits(contract,method,'/api/mobile/player/coach-feedback'),false);
  const coachApproval='/api/mobile/coach/feedback/drafts/11111111-2222-4333-8444-555555555555/approve';
  assert.equal(permits(contract,'POST',coachApproval),true);
  for(const method of ['GET','PUT','DELETE','PATCH','OPTIONS'])
    assert.equal(permits(contract,method,coachApproval),false);
  assert.equal(permits(contract,'POST',coachApproval+'/extra'),false);
  const coachDraft='/api/mobile/coach/feedback/drafts';
  assert.equal(permits(contract,'POST',coachDraft),true);
  for(const method of ['GET','PUT','DELETE','PATCH','OPTIONS'])
    assert.equal(permits(contract,method,coachDraft),false);
  assert.equal(permits(contract,'POST',coachDraft+'/extra'),false);
  assert.equal(permits(contract, 'GET', '/api/mobile/chat/groups'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/chat/groups'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/chat/groups/lefteria_fc/first_team/messages'), true);
  assert.equal(permits(contract, 'POST', '/api/mobile/chat/groups/lefteria_fc/first_team/messages'), true);
  const ownMessage='/api/mobile/chat/groups/lefteria_fc/first_team/messages/11111111-2222-4333-8444-555555555555';
  assert.equal(permits(contract,'PUT',ownMessage),true);
  assert.equal(permits(contract,'DELETE',ownMessage),true);
  assert.equal(permits(contract,'POST',ownMessage),false);
  assert.equal(permits(contract,'GET',ownMessage),false);
  assert.equal(permits(contract,'PATCH',ownMessage),false);
  assert.equal(permits(contract,'PUT',ownMessage+'/extra'),false);
  assert.equal(permits(contract,'DELETE',ownMessage+'/extra'),false);
  assert.equal(permits(contract,'POST',ownMessage+'/reactions'),true);
  assert.equal(permits(contract,'GET',ownMessage+'/reactions'),false);
  assert.equal(permits(contract,'PUT',ownMessage+'/reactions'),false);
  assert.equal(permits(contract,'DELETE',ownMessage+'/reactions'),false);
  assert.equal(permits(contract,'POST',ownMessage+'/reactions/extra'),false);
  assert.equal(permits(contract,'POST',ownMessage+'/seen'),true);
  assert.equal(permits(contract,'GET',ownMessage+'/readers'),true);
  assert.equal(permits(contract,'GET',ownMessage+'/seen'),false);
  assert.equal(permits(contract,'POST',ownMessage+'/readers'),false);
  assert.equal(permits(contract,'PATCH',ownMessage+'/seen'),false);
  assert.equal(permits(contract,'GET',ownMessage+'/readers/extra'),false);
  assert.equal(permits(contract,'POST','/api/mobile/chat/groups/lefteria_fc/first_team/messages/reactions'),false);
  const privateId='11111111-2222-4333-8444-555555555555';
  const privateMessage='aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';
  assert.equal(permits(contract,'GET','/api/mobile/private/contacts'),true);
  assert.equal(permits(contract,'GET','/api/mobile/private/conversations'),true);
  assert.equal(permits(contract,'POST','/api/mobile/private/invitations'),true);
  assert.equal(permits(contract,'POST','/api/mobile/private/conversations/'+privateId+'/respond'),true);
  assert.equal(permits(contract,'GET','/api/mobile/private/conversations/'+privateId+'/messages'),true);
  assert.equal(permits(contract,'POST','/api/mobile/private/conversations/'+privateId+'/messages'),true);
  assert.equal(permits(contract,'PUT','/api/mobile/private/conversations/'+privateId+'/messages/'+privateMessage),true);
  assert.equal(permits(contract,'DELETE','/api/mobile/private/conversations/'+privateId+'/messages/'+privateMessage),true);
  assert.equal(permits(contract,'DELETE','/api/mobile/private/conversations/'+privateId+'/for-me'),true);
  for(const [method,path] of [
    ['GET','/api/mobile/private/invitations'],
    ['POST','/api/mobile/private/contacts'],
    ['DELETE','/api/mobile/private/conversations'],
    ['GET','/api/mobile/private/conversations/'+privateId+'/respond'],
    ['GET','/api/mobile/private/conversations/'+privateId+'/for-me'],
    ['POST','/api/mobile/private/conversations/'+privateId+'/for-me'],
    ['GET','/api/mobile/private/conversations/'+privateId+'/messages/'+privateMessage],
    ['PATCH','/api/mobile/private/conversations/'+privateId+'/messages/'+privateMessage],
    ['DELETE','/api/mobile/private/conversations/'+privateId+'/messages/'+privateMessage+'/extra'],
    ['GET','/api/mobile/private/contact-phones']
  ])assert.equal(permits(contract,method,path),false,method+' '+path);
  // Publishing and removal remain web-admin-only, while mobile members can
  // set or remove an allowed reaction only on an exact scoped notice ID.
  const appReaction='/api/mobile/app/announcements/lefteria_fc_academy/u13/ann_'+
    'a'.repeat(32)+'/reactions';
  const appSeen='/api/mobile/app/announcements/lefteria_fc_academy/u13/ann_'+
    'a'.repeat(32)+'/seen';
  assert.equal(permits(contract,'POST',appSeen),true);
  for(const method of ['GET','PUT','DELETE','PATCH'])
    assert.equal(permits(contract,method,appSeen),false);
  assert.equal(permits(contract,'POST',appSeen+'/extra'),false);
  const mediaPath='/api/mobile/app/announcements/lefteria_fc_academy/u13/ann_'+
    'a'.repeat(32)+'/media/11111111-2222-4333-8444-555555555555';
  assert.equal(permits(contract,'GET',mediaPath),true);
  for(const method of ['POST','PUT','DELETE','PATCH'])
    assert.equal(permits(contract,method,mediaPath),false);
  assert.equal(permits(contract,'GET',mediaPath+'/extra'),false);
  assert.equal(permits(contract,'POST',appReaction),true);
  for(const method of ['GET','PUT','DELETE','PATCH'])
    assert.equal(permits(contract,method,appReaction),false);
  assert.equal(permits(contract,'POST',appReaction+'/extra'),false);
  assert.equal(permits(contract,'POST','/api/mobile/app/announcements/lefteria_fc_academy/u13'),false);
  // Announcements are app-only, GET and scoped to a canonical room.
  const pushConfig='/api/mobile/app/push';
  const pushSubscriptions='/api/mobile/app/push/subscriptions';
  assert.equal(permits(contract,'GET',pushConfig),true);
  assert.equal(permits(contract,'POST',pushConfig),false);
  assert.equal(permits(contract,'GET',pushSubscriptions),false);
  assert.equal(permits(contract,'POST',pushSubscriptions),true);
  assert.equal(permits(contract,'DELETE',pushSubscriptions),true);
  assert.equal(permits(contract,'PATCH',pushSubscriptions),false);
  assert.equal(permits(contract,'POST',pushSubscriptions+'/extra'),false);
  const notificationInbox='/api/mobile/app/notifications';
  assert.equal(permits(contract,'GET',notificationInbox),true);
  assert.equal(permits(contract,'GET',notificationInbox+'/unexpected'),false);
  assert.equal(permits(contract,'POST',notificationInbox),false);
  assert.equal(permits(contract,'DELETE',notificationInbox),false);
  const appNotice='/api/mobile/app/announcements/lefteria_fc_academy/u13';
  assert.equal(permits(contract,'GET',appNotice),true);
  for(const [method,path] of [
    ['POST',appNotice],['PUT',appNotice],['DELETE',appNotice],
    ['GET',appNotice+'/extra'],['DELETE','/api/mobile/app/announcements'],
    ['GET','/api/mobile/app/announcements/lefteria_fc_academy'],
    ['GET','/api/mobile/app/announcements/lefteria_fc_academy/u13/seen']
  ])assert.equal(permits(contract,method,path),false,method+' '+path);
  assert.equal(permits(contract, 'GET', '/api/mobile/chat/groups/lefteria_fc_academy/under_13/messages'), true);
  assert.equal(permits(contract, 'DELETE', '/api/mobile/chat/groups/lefteria_fc/first_team/messages'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/chat/groups/lefteria_fc/first_team/messages/extra'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/chat/groups/lefteria_fc/first_team/messages/extra'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/chat/groups/extra'), false);
  assert.equal(permits(contract, 'POST', '/api/mobile/calendar'), false);
  assert.equal(permits(contract, 'GET', '/api/mobile/profile'), false);
});

test('anonymous and newly declared non-Mobile operations do not enter the protected Mobile inventory', () => {
  const changed = structuredClone(contract);
  changed.paths['/api/mobile/anonymous'] = { get: { security: [] } };
  changed.paths['/api/mobile/unmarked'] = { post: {} };
  changed.paths['/api/mobile/auth/exchange-legacy'].post.security = [{ LegacyMobile: [] }];
  assert.equal(protectedOperations(changed).length, 224);
  assert.equal(permits(changed, 'GET', '/api/mobile/anonymous'), false);
  assert.equal(permits(changed, 'POST', '/api/mobile/unmarked'), false);
});

test('ambiguous security, global defaults and unsafe templates fail closed', () => {
  for (const security of [[{ Mobile: [] }, {}], [{ Mobile: [], Other: [] }], [{ Mobile: ['scope'] }]]) {
    const changed = structuredClone(contract);
    changed.paths['/api/mobile/calendar'].get.security = security;
    assert.throws(() => protectedOperations(changed), /Ambiguous/);
  }
  assert.throws(() => protectedOperations({ ...contract, security: [{ Mobile: [] }] }), /Explicit/);
  for (const path of ['/outside', '/api/mobile/a*', '/api/mobile/a.b', '/api/mobile/a//b', '/api/mobile/{unknown}', '/api/mobile/{part}suffix']) {
    const changed = structuredClone(contract);
    changed.paths[path] = { get: { security: [{ Mobile: [] }] } };
    assert.throws(() => protectedOperations(changed));
  }
});

test('generated edge removes the browser Basic gate and preserves application authentication', () => {
  const output = generateEdge(contract, hostname, digest);
  assert.match(output, /https:\/\/srv1649602\.hstgr\.cloud:8443/);
  assert.match(output, /auto_https off/);
  assert.match(output, /tls \/certificates\/current\/fullchain\.pem \/certificates\/current\/privkey\.pem/);
  assert.doesNotMatch(output, /basic_auth|PREVIEW_GATE_HASH|WWW-Authenticate|header_regexp bearer_/);
  assert.match(output, /request_header @cached_basic -Authorization/);
  assert.equal((output.match(/header_up -Authorization/g) ?? []).length, 6);
  assert.equal((output.match(/header_up -Cookie/g) ?? []).length, 4);
  assert.ok(output.indexOf('handle @private_') < output.indexOf('handle @api {'));
  assert.match(output, /handle @api \{[\s\S]*?respond "" 404/);
  assert.doesNotMatch(output, /listen (?:80|443)\b|:80\s*\{|:443\s*\{|tls internal|on_demand/);
  assert.match(output, /X-Robots-Tag "noindex, nofollow, noarchive"/);
  assert.match(output, /Cache-Control "no-store"/);
  assert.throws(() => generateEdge(contract, 'lefteriafc.cy', digest), /hostname/);
  assert.throws(() => generateEdge(contract, hostname, 'invalid'), /SHA-256/);
});

test('public reads remain credential-free and private restored media remains unavailable', () => {
  assert.equal(reviewedPublicReads(contract).length, 9);
  const web = new RegExp(publicWebExpression), api = new RegExp(publicApiExpression);
  for (const path of ['/', '/__data.json', '/team', '/team/standings', '/team/standings/__data.json', '/academy/__data.json', '/academy/philosophy', '/academy/philosophy/__data.json', '/academy/u12--id/training', '/academy/u12--id/statistics/__data.json', '/privacy', '/privacy/__data.json', '/terms', '/terms/__data.json', '/news', '/news/story--id', '/news/story--id/__data.json', '/_app/immutable/chunks/part.js', '/club/logo512.png', '/mobile/club-logo.png', '/favicon.ico']) assert.ok(web.test(path), path);
  for (const path of ['/admin', '/admin/login', '/admin/__data.json', '/app', '/app/login', '/api/admin/auth/me', '/_app/../admin', '/api/mobile/auth/me', '/news/id/extra', '/privacy/extra', '/terms/extra', '/academy/philosophy/extra', '/academy/u12--id/private', '/academy/u12--id/training/extra']) assert.equal(web.test(path), false, path);
  for (const path of ['/api/current-season', '/api/public/site', '/api/public/birthdays', '/api/public/news', '/api/public/news/id', '/api/public/sections', '/api/public/website/pages', '/api/public/polls', '/api/public/fan-feed-mix']) assert.ok(api.test(path), path);
  assert.ok(web.test('/polls') && web.test('/polls/__data.json'), 'public polls page');
  for (const path of ['/api/public/birthdays/extra', '/api/public/birthdays/', '/api/current-season/extra', '/api/current-season/', '/api/current-season-alt', '/api/public/current-season', '/api/public/new-route', '/api/public/news/id/extra', '/api/public/website/pages/extra', '/api/admin/auth/login', '/api/mobile/profile', '/api/health/ready']) assert.equal(api.test(path), false, path);
  for (const route of ['/api/public/site', '/api/public/birthdays', '/api/current-season', '/api/public/fan-feed-mix']) {
    const changed = structuredClone(contract);
    changed.paths[route].get.security = [{ WebAdmin: [] }];
    assert.throws(() => generateEdge(changed, hostname, digest), /anonymous/);
  }
  const currentSeason = contract.paths['/api/current-season'];
  assert.deepEqual(Object.keys(currentSeason), ['get']);
  assert.deepEqual(Object.keys(currentSeason.get.responses).sort(), ['200', '400', '503']);
  assert.equal(currentSeason.get.responses['200'].content['application/json'].schema.$ref,
    '#/components/schemas/PublicCurrentSeasonDocument');
  assert.deepEqual(contract.components.schemas.PublicCurrentSeasonDocument.required, ['name']);
  assert.deepEqual(contract.components.schemas.PublicCurrentSeasonDocument.properties, {name:{type:'string'}});
  const output = generateEdge(contract, hostname, digest);
  assert.ok(output.indexOf('handle @public_web') < output.indexOf('handle @api {'));
  assert.match(output, /@public_api \{\n    method GET\n/);
  assert.match(output, /handle @public_api \{\s*reverse_proxy api:8080 \{\s*header_up -Authorization\s*header_up -Cookie/);
  assert.ok(output.indexOf('handle @public_api') < output.indexOf('handle @api {'));
  assert.ok(output.includes('  @public_media {\n    method GET HEAD\n'));
  assert.ok(output.indexOf('handle @public_media') < output.indexOf('handle @legacy_upload'));
  assert.match(output, /@legacy_upload[\s\S]*handle @legacy_upload[\s\S]*respond "" 404/);
});

test('only reviewed login/session, club editor and sanitized-avatar operations reach their application policies', () => {
  const adminMedia='/api/admin/communications/announcement-drafts/ann_'+
    'a'.repeat(32)+'/media';
  const adminMediaDelete=adminMedia+'/11111111-2222-4333-8444-555555555555';
  assert.equal(entryRouteGroups(contract).some(group=>group.method==='POST'&&
    new RegExp(group.expression).test(adminMedia)),true);
  assert.equal(entryRouteGroups(contract).some(group=>group.method==='DELETE'&&
    new RegExp(group.expression).test(adminMediaDelete)),true);
  assert.equal(permits(contract,'POST',adminMedia),false);
  const adminReaders='/api/admin/communications/app-announcements/ann_'+
    'a'.repeat(32)+'/readers';
  assert.equal(entryRouteGroups(contract).some(group=>group.method==='GET'&&
    new RegExp(group.expression).test(adminReaders)),true);
  assert.equal(permits(contract,'GET',adminReaders),false);
  const groups = entryRouteGroups(contract);
  const entryPermits = (method,path) => groups.some(group => group.method === method && new RegExp(group.expression).test(path));
  for (const [method,path] of [['GET','/api/admin/auth/setup'],['POST','/api/admin/auth/setup'],['POST','/api/admin/auth/login'],['POST','/api/admin/auth/logout'],['GET','/api/admin/auth/me'],
    ['GET','/api/admin/club'],['PUT','/api/admin/club'],
    ['GET','/api/admin/communications/announcement-drafts'],
    ['POST','/api/admin/communications/announcement-drafts'],
    ['POST','/api/admin/communications/announcement-drafts/ann_12345678901234567890123456789012/publish'],
    ['GET','/api/admin/communications/app-announcements'],
    ['DELETE','/api/admin/communications/app-announcements/ann_12345678901234567890123456789012'],
    ['POST','/api/mobile/auth/request-otp'],['POST','/api/mobile/auth/verify-otp'],['POST','/api/mobile/auth/register-fan'],
    ['POST','/api/mobile/auth/exchange-legacy'],['GET','/api/uploads/avatars/opaque.jpg'],['HEAD','/api/uploads/avatars/opaque.jpg']]) {
    assert.equal(entryPermits(method,path),true,method+' '+path);
    assert.equal(entryPermits(method,path+'/extra'),false);
  }
  for (const path of ['/api/health/ready','/api/openapi/v1.json','/api/mobile/auth/future','/api/admin/future','/api/uploads/private.jpg','/api/uploads/avatars/'])
    assert.equal(entryPermits('GET',path),false,path);
  for (const method of ['POST','DELETE','PATCH','HEAD','OPTIONS']) assert.equal(entryPermits(method,'/api/admin/club'),false);
  const draft='/api/admin/communications/announcement-drafts';
  const published='/api/admin/communications/app-announcements';
  const noticeId='ann_12345678901234567890123456789012';
  for(const [method,path] of [
    ['DELETE',draft],['PUT',draft],['PATCH',draft],
    ['GET',draft+'/'+noticeId+'/publish'],
    ['DELETE',draft+'/'+noticeId+'/publish'],
    ['GET',published+'/'+noticeId],['POST',published],
    ['POST',published+'/'+noticeId],['PUT',published+'/'+noticeId],
    ['GET',draft+'/'+noticeId+'/publish/extra'],
    ['DELETE',published+'/'+noticeId+'/extra'],
    ['GET','/api/admin/communications/announcement-drafts/'+noticeId],
    ['GET','/api/admin/communications/user-directory']
  ])assert.equal(entryPermits(method,path),false,method+' '+path);
  for (const [path,method,security] of [['/api/admin/auth/me','get',[]],['/api/admin/auth/login','post',[{Mobile:[]}]],['/api/admin/club','get',[]],['/api/admin/club','put',[]],
    [draft,'get',[]],[draft,'post',[]],[draft+'/{id}/publish','post',[]],
    [published,'get',[]],[published+'/{id}','delete',[]]]) {
    const changed=structuredClone(contract); changed.paths[path][method].security=security;
    assert.throws(()=>generateEdge(changed,hostname,digest),/entry security|Unexpected Mobile operation path/);
  }
  const output=generateEdge(contract,hostname,digest);
  assert.ok(output.indexOf('handle @entry_get')<output.indexOf('handle @legacy_upload'));
});

test('error routes apply the same security headers without replacing status or authentication challenges', () => {
  const output = generateEdge(contract, hostname, digest);
  const errorRoute = output.split('  handle_errors {\n')[1]?.split('\n  }')[0];
  assert.ok(errorRoute, 'Authentication errors need their own header handler.');
  for (const line of [
    'X-Frame-Options DENY', 'X-Content-Type-Options nosniff', 'Referrer-Policy no-referrer',
    "+Content-Security-Policy \"frame-ancestors 'none'; base-uri 'self'\"",
    "+Content-Security-Policy-Report-Only \"default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https:; font-src 'self' data:; connect-src 'self' https: wss:; media-src 'self' blob: https:; frame-src 'self' https:; worker-src 'self' blob:; manifest-src 'self'; object-src 'none'; base-uri 'self'\"",
    'X-Robots-Tag "noindex, nofollow, noarchive"', 'Cache-Control "no-store"', '-Server'
  ]) {
    assert.ok(errorRoute.includes(line));
    assert.equal(output.split(line).length - 1, 2, 'Normal and error response headers must agree.');
  }
  assert.ok(errorRoute.includes('respond "" {err.status_code}'));
  assert.doesNotMatch(output, /Strict-Transport-Security|report-uri|report-to/);
  assert.doesNotMatch(errorRoute, /WWW-Authenticate|err\.(?:message|trace|id)|reverse_proxy|respond[^\n]*200/i);
});

test('public media preview allows reviewed image folders only and rejects contract drift', () => {
  const expression = reviewedPublicMedia(contract);
  assert.equal(expression, publicMediaExpression);
  const allowed = new RegExp(expression);
  for (const folder of ['players', 'staff', 'news', 'academy', 'events', 'reels', 'products'])
    assert.equal(allowed.test('/api/uploads/' + folder + '/photo.webp'), true, folder);
  for (const path of ['/uploads/players/photo.jpg', '/api/uploads/avatars/a.jpg',
    '/api/uploads/player_docs/a.jpg', '/api/uploads/expenses/a.jpg',
    '/api/uploads/players/a.jpg/extra', '/api/uploads/players/'])
    assert.equal(allowed.test(path), false, path);
  const output = generateEdge(contract, hostname, digest);
  assert.ok(output.includes('handle @public_media {\n      # Public image folder allowlist;'));
  assert.ok(output.includes('handle @legacy_upload {\n      # Private restored uploads'));
  for (const method of ['get', 'head']) {
    const changed = structuredClone(contract);
    changed.paths['/api/uploads/{folder}/{fileName}'][method].security = [{ Mobile: [] }];
    assert.throws(() => generateEdge(changed, hostname, digest), /public media.*anonymous|Unexpected Mobile operation path/);
  }
});

test('registration and exact private-document upload paths reach the API only via POST',()=>{
  const output=generateEdge(contract,hostname,digest);
  const route=new RegExp(registrationPostExpression);
  assert.equal(route.test('/api/public/academy/registration'),true);
  assert.equal(route.test('/api/public/academy/registration/'+'a'.repeat(32)+'/documents'),true);
  for(const path of ['/api/public/academy/registration/','/api/public/academy/registration/not-a-receipt/documents',
    '/api/public/academy/registration/'+'a'.repeat(32)+'/documents/extra','/api/public/academy/registration/records'])
    assert.equal(route.test(path),false);
  assert.match(output,/@registration_post \{\n    method POST\n/);
  assert.match(output,/handle @registration_post \{\s*#.*\n\s*reverse_proxy api:8080 \{\n\s*header_up -Authorization\n\s*header_up -Cookie/);
  const bad=structuredClone(contract);
  bad.paths['/api/public/academy/registration'].post.security=[{WebAdmin:[]}];
  assert.throws(()=>reviewedRegistrationIngress(bad),/explicit contract review/);
});

test('education celebrations, guardian sharing and guardian summaries use exact private Mobile routes',async()=>{
  const base='/api/mobile/hub/training-achievements';
  const reviewed=[
    ['GET',base],['POST',base+'/share'],
    ['POST',base+'/guardian/consent'],['POST',base+'/guardian/share'],
    ['POST',base+'/guardian/earned'],['GET',base+'/celebrations'],
    ['POST',base+'/celebrations/acknowledge'],
    ['POST','/api/mobile/hub/training-guardian-learning/summary']
  ];
  for(const [verb,path] of reviewed){
    for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
      assert.equal(permits(contract,method,path),method===verb,method+' '+path);
      assert.equal(permits(contract,method,path+'/extra'),false);
      assert.equal(permits(contract,method,path+'/'),false);
    }
    assert.equal(entryRouteGroups(contract).some(g=>new RegExp(g.expression).test(path)),false,
      'Private educational path leaked into anonymous entry routing');
  }
  for(const path of [base+'/guardian',base+'/guardian/unknown',base+'/publish',base+'/celebrations/unknown','/api/mobile/hub/training-guardian-learning','/api/mobile/hub/training-guardian-learning/unknown'])
    for(const method of ['GET','POST'])assert.equal(permits(contract,method,path),false);
  for(const file of ['MobileTrainingAchievementEndpoints.cs','MobileTrainingShareEndpoints.cs','MobileTrainingGuardianShareEndpoints.cs','MobileTrainingGuardianLearningSummaryEndpoints.cs','MobileTrainingCelebrationEndpoints.cs']){
    const source=await readFile(new URL('../../backend/src/LefteriaFc.Api/Hub/'+file,import.meta.url),'utf8');
    assert.match(source,/RequireAuthorization\(IdentityServices\.Policy\)/);
    assert.match(source,/ExcludeFromDescription\(\)/);
  }
});

test('clock commands, notification opt-in and watch acknowledgments use only the reviewed match routes', () => {
  for (const path of [
    '/api/mobile/calendar/match/game-1/rotation-clock',
    '/api/mobile/calendar/match/game-1/rotation-alerts',
    '/api/mobile/calendar/match/game-1/rotation-watch',
    '/api/watch/rotation-clock'
  ]) {
    assert.equal(permits(contract, 'POST', path), true);
    assert.equal(permits(contract, 'GET', path), false);
    assert.equal(permits(contract, 'POST', path + '/confirm'), false);
  }
});


test('official Reels keep exact Fan Bearer and Admin cookie routes',()=>{
  const id='a7fe796a-9861-40a4-a528-1af85f521aa1',comment='555a62b3-2a93-4d3d-9aea-d5b1512412bd';
  const mobile='/api/mobile/fan-reels',admin='/api/admin/fan-reels';
  const entry=(method,path)=>entryRouteGroups(contract).some(group=>group.method===method&&new RegExp(group.expression).test(path));
  for(const [method,path] of [['GET',mobile],['GET',mobile+'/'+id],['PUT',mobile+'/'+id+'/like'],['GET',mobile+'/'+id+'/comments'],
    ['PUT',mobile+'/'+id+'/comments/'+comment],['DELETE',mobile+'/'+id+'/comments/'+comment]]){
    assert.ok(permits(contract,method,path));assert.equal(permits(contract,method,path+'/extra'),false);assert.equal(entry(method,path),false);
  }
  for(const [method,path] of [['GET',admin],['PUT',admin+'/'+id],['POST',admin+'/'+id+'/publication'],
    ['GET',admin+'/'+id+'/comments'],['POST',admin+'/'+id+'/comments/'+comment]]){
    assert.ok(entry(method,path));assert.equal(entry(method,path+'/extra'),false);assert.equal(permits(contract,method,path),false);
  }
  assert.equal(permits(contract,'GET',mobile+'/bad'),false);
  for(const method of ['POST','PUT','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permits(contract,method,mobile+'/'+id),false);
  assert.equal(permits(contract,'PUT',mobile+'/bad/like'),false);assert.equal(entry('PUT',admin+'/bad'),false);
});

test('Academy coach portraits are private exact-ID routes with no public delivery alias',()=>{
  const routes=entryRouteGroups(contract);
  const permits=(method,path)=>routes.some(group=>group.method===method&&new RegExp(group.expression).test(path));
  const photo='/api/admin/football/coaches/coach_123/photo';
  for(const method of ['GET','POST','DELETE'])assert.equal(permits(method,photo),true);
  for(const method of ['PUT','PATCH','HEAD'])assert.equal(permits(method,photo),false);
  assert.equal(permits('GET','/api/admin/football/coaches/not/valid/photo'),false);
  assert.equal(permits('GET',photo+'/extra'),false);
});

test('managed website images use exact reviewed preview paths and cookie-only draft reads',()=>{
  const read=new RegExp(reviewedWebsiteMedia(contract));
  const id='12345678-1234-1234-1234-123456789abc';
  assert.equal(reviewedWebsiteMedia(contract),websiteMediaExpression);
  for(const variant of ['original','large','medium','small'])assert.ok(read.test('/api/media/'+id+'/'+variant));
  for(const path of ['/api/media/'+id+'/private','/api/media/'+id+'/large/extra',
    '/api/media/not-a-uuid/large','/api/media/'+id+'/large/','/api/admin/media/'+id+'/large'])
    assert.equal(read.test(path),false,path);
  const routes=entryRouteGroups(contract);
  const permits=(method,path)=>routes.some(group=>group.method===method&&new RegExp(group.expression).test(path));
  const upload='/api/admin/website/pages/club-history/media';
  assert.equal(permits('POST',upload),true);
  for(const method of ['GET','HEAD','PUT','DELETE','PATCH'])assert.equal(permits(method,upload),false);
  assert.equal(permits('POST',upload+'/extra'),false);
  assert.equal(permits('POST','/api/admin/website/pages/not_a_slug/media'),false);
  const output=generateEdge(contract,hostname,digest);
  const handle=output.split('handle @website_media {')[1]?.split('handle @legacy_upload')[0]??'';
  assert.match(output,/@website_media \{\n    method GET HEAD\n/);
  assert.ok(handle.includes('header_up -Authorization'));
  assert.ok(!handle.includes('header_up -Cookie'));
  assert.ok(output.indexOf('handle @website_media')<output.indexOf('handle @api {'));
  for(const method of ['get','head']){
    const bad=structuredClone(contract);
    bad.paths['/api/media/{assetId}/{variant}'][method].security=[{WebAdmin:[]}];
    assert.throws(()=>reviewedWebsiteMedia(bad),/contract changed/);
  }
  const bad=structuredClone(contract);
  bad.paths['/api/admin/website/pages/{slug}/media'].post.security=[];
  assert.throws(()=>entryRouteGroups(bad),/entry security/);
});

test('only approved learner operations may use the additional PlayerX scheme',()=>{
  const changed=structuredClone(contract);
  changed.paths['/api/mobile/management/workspace'].get.security.push({PlayerX:[]});
  assert.throws(()=>protectedOperations(changed),/Ambiguous Mobile/);
  const mismatch=structuredClone(contract);
  mismatch.paths['/api/mobile/hub/learning/complete'].post.security[1]={WebAdmin:[]};
  assert.throws(()=>protectedOperations(mismatch),/Ambiguous Mobile/);
});
