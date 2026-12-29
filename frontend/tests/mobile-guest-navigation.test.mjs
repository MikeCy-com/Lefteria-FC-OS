import assert from 'node:assert/strict';
import test from 'node:test';
import { readFileSync } from 'node:fs';
import { GUEST_PUBLIC_LINKS, guestRequestedTab, guestPublicLink, guestLoginHref, guestMatchLoginHref, requestedMatchSlug, readFanMemberChannel, isGuestPublicTab, mobileAfterLogin, roleCanResumeTab } from '../src/lib/mobile/guest-navigation.ts';
import { isPublishedFirstTeam } from '../src/lib/public/team-scope.ts';
import { fanMatchEntryKind } from '../src/lib/public/fan-match-entry.ts';
import { allowedTabs, TAB_NAMES } from '../src/lib/mobile/navigation.ts';

test('guest starts in public fan home and can browse only allowlisted public destinations', () => {
  assert.equal(guestRequestedTab({ pathname: '/app', search: '' }), 'home');
  assert.equal(guestRequestedTab({ pathname: '/app/news', search: '' }), 'news');
  assert.equal(guestRequestedTab({ pathname: '/app', search: '?tab=fixtures' }), 'fixtures');
  const publicTabs = ['home', 'more', 'news', 'matches', 'fixtures', 'standings', 'team', 'shop', 'potm','academy','events','about','contact'];
  for (const tab of Object.keys(TAB_NAMES)) assert.equal(isGuestPublicTab(tab), publicTabs.includes(tab), tab);
  for (const link of GUEST_PUBLIC_LINKS) {
    assert.ok(link.href.startsWith('/app?tab=') && !link.href.startsWith('//'));
    assert.ok(!link.href.startsWith('/api/'));
    assert.equal(guestPublicLink(link.tab), link);
  }
  assert.equal(guestPublicLink('profile'), null);
  assert.equal(guestPublicLink('calendar'), null);
});

test('direct protected app destinations retain only the recognized tab', () => {
  for (const [path, search, expected] of [
    ['/app/calendar', '', 'calendar'],
    ['/app/family', '', 'children'],
    ['/app', '?tab=financials&player_id=private-id', 'financials'],
    ['/app', '?tab=education_hub', 'hub'],
    ['/app', '?tab=profile&role=management', 'profile'],
    ['/app', '?tab=__proto__', 'home'],
    ['/app', '?tab=constructor', 'home'],
    ['/app', '?tab=https%3A%2F%2Fexample.test', 'home']
  ]) {
    const tab = guestRequestedTab({pathname:path,search});
    assert.equal(tab, expected);
    assert.equal(guestLoginHref(tab), '/app/login?return_tab='+expected);
  }
});

test('post-login return respects selected current role, never cached or caller-supplied grants', () => {
  for (const role of ['fan', 'parent', 'player', 'coach', 'management']) {
    for (const tab of Object.keys(TAB_NAMES)) {
      const expected = tab !== 'home' && allowedTabs(role).includes(tab) ? '/app?tab='+tab : '/app';
      assert.equal(mobileAfterLogin(tab, role, true), expected, role+':'+tab);
      assert.equal(mobileAfterLogin(tab, role, false), '/app', role+':'+tab+' revoked');
    }
  }
  for (const value of [null, {}, '__proto__', 'constructor', '//evil.test', 'https://evil.test', '/admin', '/api/mobile/profile', 'profile&role=management', 'profile#x', 'profile%26role=management']) {
    assert.equal(mobileAfterLogin(value, 'fan', true), '/app');
  }
  assert.equal(mobileAfterLogin('financials', 'fan', true), '/app');
  assert.equal(mobileAfterLogin('financials', 'super_admin', true), '/app');
  assert.equal(mobileAfterLogin('profile', 'fan', true), '/app?tab=profile');
});

test('guest shell is distinct from verified member UI and cannot request mobile APIs', () => {
  const read = path => readFileSync(new URL('../src/'+path, import.meta.url), 'utf8');
  const guest = read('lib/mobile/components/MobileGuestHome.svelte');
  const app = read('routes/app/[...path]/+page.svelte');
  const shell = read('lib/mobile/components/MobileShell.svelte');
  assert.doesNotMatch(guest, /\/api\/mobile\/|MobileAuthController|MobileProfile|identityId=|MobileParentHome/);
  assert.match(guest, /<MobileShell guest role="fan"/);
  assert.doesNotMatch(guest, /availableRoles=|onCreatePost=|onChooseRole=/);
  assert.match(shell, /guest \? GUEST_PRIMARY_TABS : clubPrimaryTabs\(role\)/);
  assert.match(shell, /data-mobile-role=\{guest \? undefined : role\}/);
  assert.ok(guest.includes('{@render footVersEntry()}'));
  assert.ok(app.includes('<FootVersLauncher href={data.footVersLaunch.open}'));
  assert.ok(read('routes/app/+layout.svelte').includes('setContext(FOOTVERS_CONTEXT, null)'));
  assert.ok(app.includes("$controller.status === 'authenticated' && user && role"));
  assert.ok(app.includes("$controller.status === 'anonymous' && isGuestPublicTab(guestTab)"));
  assert.ok(app.includes('guestLoginHref(guestTab, guestMemberChannel)'));
  const socialShell = read('lib/mobile/footvers/FootVersShell.svelte');
  assert.match(socialShell, /\{#if guest\}\s*<a class="compose" href="\/app\/login"[^]*?\{:else\}\s*<button[^>]*class="compose" disabled=\{busy\|\|!onCreatePost\}/);
  assert.ok(shell.includes('guest ? "mobile-guest-app" : "mobile-app"'));
});

test('role picker compatibility uses only valid requested tabs and existing mobile roles', () => {
  for (const role of ['fan','parent','player','coach','management']) {
    for (const tab of Object.keys(TAB_NAMES)) assert.equal(roleCanResumeTab(tab, role), allowedTabs(role).includes(tab));
  }
  assert.equal(roleCanResumeTab('financials','fan'), false);
  assert.equal(roleCanResumeTab('financials','parent'), true);
  assert.equal(roleCanResumeTab('squad','coach'), true);
  assert.equal(roleCanResumeTab('profile','super_admin'), false);
  assert.equal(roleCanResumeTab('https://evil.test','fan'), false);
  assert.equal(roleCanResumeTab(null,'fan'), false);
});

test('only a verified Fan can resume a member channel chosen on the public feed', () => {
  for (const channel of ['reels', 'members', 'mine']) {
    assert.equal(readFanMemberChannel(channel), channel);
    assert.equal(guestLoginHref('home', channel), '/app/login?return_tab=home&return_channel='+channel);
    assert.equal(mobileAfterLogin('home','fan',true,channel), '/app?tab=home&channel='+channel);
    assert.equal(mobileAfterLogin('home','fan',false,channel), '/app');
    assert.equal(mobileAfterLogin('home','parent',true,channel), '/app');
    assert.equal(mobileAfterLogin('profile','fan',true,channel), '/app?tab=profile');
  }
  for (const input of ['https://example.com', 'constructor', '__proto__', 'members&view=private', 'story', null]) {
    assert.equal(readFanMemberChannel(input), null);
    assert.equal(mobileAfterLogin('home','fan',true,input), '/app');
  }
});

test('login can resume one canonical public match for an active verified Fan', () => {
  const match = {slug:'lefteria-enosi', label:'Λευτεριά – Ένωση'};
  const href = new URL(guestMatchLoginHref(match.slug), 'https://example.test');
  assert.equal(href.pathname, '/app/login');
  assert.equal(requestedMatchSlug(href.searchParams), match.slug);
  for (const extra of ['&return_match=other', '&return_tab=profile', '&return_channel=reels',
    '&role=fan', '&action=vote', '&organization_id=lefteria_fc_academy'])
    assert.equal(requestedMatchSlug(new URLSearchParams(href.search + extra)), null);
  for (const value of ['//example.test', '../profile', '/api/mobile/fixtures', 'match-foo&tab=admin',
    '11111111-1111-4111-8111-111111111111', '0123456789abcdef12345678', 'UPPER', '', 'a'.repeat(81)]) {
    assert.equal(requestedMatchSlug(new URLSearchParams({return_tab:'matches',return_match:value})), null);
  }
  for (const role of ['coach','player','parent','management',null])
    assert.equal(mobileAfterLogin('matches',role,true,null,match), '/app');
  assert.equal(mobileAfterLogin('matches','fan',false,null,match), '/app');
  assert.equal(mobileAfterLogin('chat','fan',true,null,match), '/app');
  assert.equal(mobileAfterLogin('matches','fan',true,null,match), '/app?tab=matches&match=lefteria-enosi');
});

test('match invitations require a published First Team and a relevant fixture status', () => {
  const team = {id:'first', organization_id:'lefteria_fc', level:'First Team'};
  const reserves = {...team,id:'second',level:'Reserves'};
  const fixture = {organization_id:'lefteria_fc',team_id:team.id,academy_group_id:null,competition:'Κύπελλο',
    public_slug:'lefteria-enosi',status:'Scheduled'};
  for (const status of ['Scheduled','Live','Half Time','Completed']) {
    assert.equal(fanMatchEntryKind({...fixture,status},[team,reserves]),status==='Completed'?'mvp':'prediction');
  }
  for (const change of [{status:'Cancelled'},{status:'Postponed'},{organization_id:'lefteria_fc_academy'},
    {academy_group_id:'u15'},{competition:'Κύπελλο Ακαδημίας'},{competition:'Academy Cup'},
    {team_id:reserves.id},{team_id:'missing'},{team_id:null},{public_slug:null}])
    assert.equal(fanMatchEntryKind({...fixture,...change},[team,reserves]),null);
  assert.equal(fanMatchEntryKind({...fixture,team_id:null},[team]),'prediction');
  assert.equal(fanMatchEntryKind({...fixture,team_id:null},[]),null);
  assert.equal(fanMatchEntryKind(fixture,[team,team]),null);
  for (const level of ['A1 Team','A2 Team','A- Team','Α1 Ομάδα','Α- Ομάδα']) {
    const other = {...team,level};
    assert.equal(isPublishedFirstTeam(other),false,level);
    assert.equal(fanMatchEntryKind(fixture,[other]),null,level);
    assert.equal(fanMatchEntryKind(fixture,[other],true),null,level);
  }
  for (const level of ['First Team','first_team',' A Team ','A. Team','Α Ομάδα','Α. Ομάδα','Πρώτη Ομάδα']) {
    assert.equal(isPublishedFirstTeam({...team,level}),true,level);
    assert.equal(fanMatchEntryKind(fixture,[{...team,level}]),'prediction',level);
  }
  for (const unavailableTeamData of [[], [reserves], [{...team,level:null}]]) {
    assert.equal(fanMatchEntryKind(fixture,unavailableTeamData),null);
    assert.equal(fanMatchEntryKind(fixture,unavailableTeamData,true),'prediction');
  }
  assert.equal(fanMatchEntryKind({...fixture,team_id:null},[team,reserves],true),'prediction');
  assert.equal(fanMatchEntryKind({...fixture,team_id:reserves.id},[team,reserves],true),null);
  assert.equal(fanMatchEntryKind({...fixture,academy_group_id:'u15'},[],true),null);
  assert.equal(fanMatchEntryKind({...fixture,status:'Cancelled'},[],true),null);
});
