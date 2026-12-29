import test from 'node:test';
import assert from 'node:assert/strict';
import {
  MOBILE_ROLE_DEFINITIONS, ROLE_NAMES, TAB_NAMES, allowedTabs, bottomTabFor,
  canComposePost, clubPrimaryTabs, clubTab, contextualBottomTabFor, isMobileRole, normalizeTab, primaryTabs,
  tabFromLocation, fanPublicDestination, calendarDeepLinkFromLocation, tabNameFor
} from '../src/lib/mobile/navigation.ts';

const roles = ['fan', 'player', 'parent', 'coach', 'management'];

test('only the five source mobile identities are accepted as roles', () => {
  for (const role of roles) assert.equal(isMobileRole(role), true);
  for (const value of ['admin', 'super_admin', 'toString', '__proto__', '', null, undefined, 1]) {
    assert.equal(isMobileRole(value), false);
  }
});

test('role and tab labels retain the Greek source navigation contract', () => {
  assert.equal(ROLE_NAMES.parent, 'Γονέας');
  assert.equal(ROLE_NAMES.coach, 'Προπονητής');
  assert.equal(ROLE_NAMES.management, 'Διοίκηση');
  assert.equal(TAB_NAMES.calendar, 'Πρόγραμμα');
  assert.equal(TAB_NAMES.team, 'Ομάδα & Ακαδημία');
  assert.equal(TAB_NAMES.social, 'Lefteria');
  assert.equal(tabNameFor('squad', 'coach'), 'Καθοδήγηση');
  assert.equal(tabNameFor('squad', 'management'), 'Ρόστερ');
  assert.equal(tabNameFor('squad'), 'Ρόστερ');
  assert.equal(tabNameFor('traininghub', 'player'), 'Training Hub');
  assert.equal(tabNameFor('financials', 'parent'), 'Οικονομικά');
  assert.equal(tabNameFor('financials', 'management'), 'Οικονομικά');
  assert.equal(tabNameFor('hub', 'player'), 'Εκπαίδευση παίκτη');
  assert.equal(tabNameFor('hub', 'fan'), 'Εκπαίδευση & συνδρομές');
  assert.equal(tabNameFor('team', 'player'), 'Ομάδα');
  assert.equal(tabNameFor('team', 'fan'), 'Ομάδα & Ακαδημία');
  assert.equal(tabNameFor('traininghub', 'fan'), 'Training Hub');
});

test('player primary tabs follow Home Schedule Hub Team Profile while other roles retain their order', () => {
  assert.deepEqual(primaryTabs('fan'), ['home', 'matches', 'gamehub', 'shop']);
  assert.deepEqual(primaryTabs('player'), ['home', 'calendar', 'traininghub', 'team', 'profile']);
  assert.deepEqual(primaryTabs('player').map(tab => tabNameFor(tab, 'player')), ['Αρχική', 'Πρόγραμμα', 'Training Hub', 'Ομάδα', 'Προφίλ']);
  assert.deepEqual(primaryTabs('parent'), ['home', 'calendar', 'announcements', 'chat', 'financials']);
  assert.deepEqual(primaryTabs('coach'), ['home', 'calendar', 'squad', 'chat', 'matches']);
  assert.deepEqual(primaryTabs('management'), ['home', 'calendar', 'teams', 'financials', 'chat']);
  for (const role of roles) assert.equal(primaryTabs(role).length + Number(role === 'fan' && canComposePost(role)), 5);
  for (const tab of ['matches', 'shop', 'more', 'chat', 'announcements']) {
    assert.ok(allowedTabs('player').includes(tab), `Player secondary destination ${tab} remains accessible`);
    assert.ok(!primaryTabs('player').includes(tab));
  }
});

test('every role starts at home and each primary destination is allowed', () => {
  for (const role of roles) {
    assert.equal(MOBILE_ROLE_DEFINITIONS[role].defaultTab, 'home');
    assert.equal(new Set(allowedTabs(role)).size, allowedTabs(role).length);
    for (const tab of primaryTabs(role)) assert.ok(allowedTabs(role).includes(tab), `${role}: ${tab}`);
    for (const tab of ['home', 'profile', 'notifications', 'more']) assert.equal(normalizeTab(tab, role), tab);
  }
});

test('fan destinations retain the public football, game and shop menu', () => {
  for (const tab of ['matches', 'gamehub', 'news', 'shop', 'team', 'fixtures', 'standings', 'predict', 'potm']) {
    assert.equal(normalizeTab(tab, 'fan'), tab);
  }
  for (const tab of ['calendar', 'chat', 'announcements', 'children', 'squad', 'teams', 'financials']) {
    assert.equal(normalizeTab(tab, 'fan'), 'home');
  }
});

test('club members retain calendar, matches, chat and announcements', () => {
  for (const role of ['player', 'parent', 'coach', 'management']) {
    for (const tab of ['calendar', 'matches', 'chat', 'announcements']) assert.equal(normalizeTab(tab, role), tab);
    for (const tab of ['gamehub', 'fixtures', 'standings', 'predict', 'potm']) assert.equal(normalizeTab(tab, role), 'home');
    assert.equal(normalizeTab('team', role), role === 'player' ? 'team' : 'home');
  }
});

test('role-specific destinations stay within the selected role', () => {
  assert.equal(normalizeTab('children', 'parent'), 'children');
  assert.equal(normalizeTab('financials', 'parent'), 'financials');
  assert.equal(normalizeTab('squad', 'coach'), 'squad');
  assert.equal(normalizeTab('reports', 'coach'), 'reports');
  for(const role of ['management','parent','player','fan']) assert.equal(normalizeTab('reports',role),'home');
  assert.equal(normalizeTab('teams', 'management'), 'teams');
  assert.equal(normalizeTab('financials', 'management'), 'financials');
  assert.equal(normalizeTab('shop', 'player'), 'shop');
  assert.equal(normalizeTab('shop', 'parent'), 'home');
  assert.equal(normalizeTab('children', 'coach'), 'home');
  assert.equal(normalizeTab('squad', 'management'), 'home');
  assert.equal(normalizeTab('financials', 'player'), 'home');
  assert.equal(normalizeTab('team', 'player'), 'team');
  assert.equal(normalizeTab('teams', 'player'), 'home');
});

test('schedule, training and event deep links resolve to the member calendar', () => {
  for (const alias of ['schedule', 'training', 'event']) {
    for (const role of ['player', 'parent', 'coach', 'management']) {
      assert.equal(normalizeTab(alias, role), 'calendar');
      assert.equal(tabFromLocation({ pathname: `/app/${alias}`, search: '' }, role), 'calendar');
    }
    assert.equal(normalizeTab(alias, 'fan'), 'home');
  }
});

test('calendar detail links preserve a safe event identity and ignore malformed paths', () => {
  assert.deepEqual(calendarDeepLinkFromLocation({pathname:'/app/match/fixture_123',search:''}),
    {kind:'match',id:'fixture_123'});
  assert.deepEqual(calendarDeepLinkFromLocation({pathname:'/app/training/42',search:''}),
    {kind:'training',id:'42'});
  assert.deepEqual(calendarDeepLinkFromLocation({pathname:'/app/event/a%2Db',search:''}),
    {kind:'event',id:'a-b'});
  for (const pathname of ['/app/event','/app/event/id/more','/app/unknown/id',
    '/app/event/%2Fprivate','/app/event/%00','/public/event/id']) {
    assert.equal(calendarDeepLinkFromLocation({pathname}),null,pathname);
  }
  assert.equal(calendarDeepLinkFromLocation({pathname:'/app/match/id',search:'?tab=chat'}),null);
});

test('legacy match and role aliases retain their source destinations', () => {
  for (const role of roles) {
    assert.equal(normalizeTab('match', role), 'matches');
    for (const alias of ['parent', 'player', 'coach', 'management']) assert.equal(normalizeTab(alias, role), 'home');
  }
});

test('club tabs and old social links keep all roles in the club app', () => {
  for (const role of roles) {
    for (const tab of ['social', 'reels']) {
      assert.equal(clubTab(tab), false);
      assert.equal(allowedTabs(role).includes(tab), false);
      assert.equal(normalizeTab(tab, role), 'home');
      assert.equal(tabFromLocation({pathname: '/app/' + tab, search: ''}, role), 'home');
      assert.equal(tabFromLocation({pathname: '/app/matches', search: '?tab=' + tab}, role), 'home');
    }
    const primary = clubPrimaryTabs(role);
    assert.equal(primary.length, 5);
    assert.ok(primary.every(tab => clubTab(tab) && allowedTabs(role).includes(tab)));
    if (role !== 'fan') assert.deepEqual(primary, primaryTabs(role));
  }
  assert.deepEqual(clubPrimaryTabs('fan'), ['home', 'matches', 'traininghub', 'shop', 'profile']);
  assert.equal(clubTab('gamehub'), false);
  assert.equal(clubTab('predict'), false);
});

test('query takes precedence over path and decodes aliases', () => {
  assert.equal(tabFromLocation({ pathname: '/app/calendar', search: '?tab=chat' }, 'parent'), 'chat');
  assert.equal(tabFromLocation({ pathname: '/app/matches', search: '?tab=%73chedule' }, 'coach'), 'calendar');
  assert.equal(tabFromLocation({ pathname: '/app/matches', search: '?tab=&other=1' }, 'parent'), 'matches');
  assert.equal(tabFromLocation({ pathname: '/app/calendar', search: '?tab=missing' }, 'parent'), 'home');
  assert.equal(tabFromLocation({ pathname: '/app', search: '?tab=shop&tab=home' }, 'fan'), 'shop');
});

test('empty and unsupported inputs fall back without changing legacy URLs', () => {
  for (const role of roles) {
    for (const tab of [undefined, null, '', 'missing', 'HOME', ' home ', '<script>']) assert.equal(normalizeTab(tab, role), 'home');
    assert.equal(tabFromLocation({ pathname: '/app', search: '' }, role), 'home');
    assert.equal(tabFromLocation({ pathname: '/app/unknown', search: '' }, role), 'home');
  }
});

test('the legacy fan composer never grants posting to a club member role', () => {
  assert.equal(canComposePost('fan'), true);
  assert.equal(canComposePost('player'), false);
  assert.equal(canComposePost('parent'), false);
  assert.equal(canComposePost('coach'), false);
  assert.equal(canComposePost('management'), false);
});

test('direct destinations highlight their own primary tab and other header actions remain unselected', () => {
  assert.equal(bottomTabFor('calendar', 'parent'), 'calendar');
  assert.equal(contextualBottomTabFor('social', 'player'), null);
  assert.equal(contextualBottomTabFor('profile', 'player'), 'profile');
  assert.equal(contextualBottomTabFor('traininghub', 'player'), 'traininghub');
  assert.equal(contextualBottomTabFor('team', 'player'), 'team');
  assert.equal(contextualBottomTabFor('matches', 'player'), null);
  assert.equal(bottomTabFor('financials', 'management'), 'financials');
  assert.equal(contextualBottomTabFor('financials', 'management'), 'financials');
  assert.equal(bottomTabFor('financials', 'parent'), 'financials');
  for (const role of roles) {
    assert.equal(bottomTabFor('profile', role), role === 'player' ? 'profile' : null);
    assert.equal(bottomTabFor('notifications', role), null);
    assert.equal(bottomTabFor('schedule', role), null);
  }
});


test('fan public tabs use their existing API-backed club destinations', () => {
  const destinations = {
    matches:'/app?tab=matches',
    fixtures:'/app?tab=fixtures',
    standings:'/app?tab=standings',
    news:'/app?tab=news',
    team:'/app?tab=team',
    shop:'/app?tab=shop'
  };
  for (const [tab,href] of Object.entries(destinations)) {
    assert.equal(fanPublicDestination(tab,'fan'),href);
    for (const location of [
      {pathname:'/app',search:'?tab='+tab},
      {pathname:'/app/'+tab,search:''}
    ]) assert.equal(fanPublicDestination(tabFromLocation(location,'fan'),'fan'),href);
  }
  assert.equal(fanPublicDestination(tabFromLocation({pathname:'/app/match',search:''},'fan'),'fan'),destinations.matches);
});

test('fan shortcuts never substitute public data for private role or unfinished workflows', () => {
  for (const role of ['parent','player','coach','management',null]) {
    for (const tab of Object.keys(TAB_NAMES)) assert.equal(fanPublicDestination(tab,role),null);
  }
  for (const tab of ['children','calendar','chat','announcements','financials','hub','profile',
    'notifications','gamehub','predict','potm','missing','__proto__','toString',
    '/admin','https://example.invalid']) assert.equal(fanPublicDestination(tab,'fan'),null);
});

test('contextual destinations highlight only their own role-specific parent sections', () => {
  assert.equal(contextualBottomTabFor('financials', 'parent'), 'financials');
  for (const alias of ['hub','education','education_hub']) assert.equal(normalizeTab(alias,'parent'),'hub');
  assert.equal(contextualBottomTabFor('hub', 'parent'), 'home');
  assert.equal(contextualBottomTabFor('children', 'parent'), 'home');
  assert.equal(contextualBottomTabFor('announcements', 'parent'), 'announcements');
  assert.equal(contextualBottomTabFor('announcements', 'coach'), 'chat');
  assert.equal(contextualBottomTabFor('announcements', 'management'), 'chat');
  for (const role of roles) {
    for (const tab of primaryTabs(role)) assert.equal(contextualBottomTabFor(tab, role), tab);
    assert.equal(contextualBottomTabFor('profile', role), role === 'player' ? 'profile' : null);
    assert.equal(contextualBottomTabFor('notifications', role), null);
  }
  assert.equal(contextualBottomTabFor('financials', 'player'), null);
  assert.equal(contextualBottomTabFor('children', 'coach'), null);
  assert.equal(contextualBottomTabFor('announcements', 'fan'), null);
  assert.equal(contextualBottomTabFor('hub', 'fan'), null);
  assert.equal(contextualBottomTabFor('traininghub','fan'),null,'Football School is an education destination, not a game');
  assert.equal(contextualBottomTabFor('traininghub','player'),'traininghub');
  assert.equal(contextualBottomTabFor('hub','player'),'traininghub');
  assert.equal(contextualBottomTabFor('shop','player'),null);
});

test('cross-role deep links never select or highlight a destination outside the active role', () => {
  const privateDestinations = ['children', 'squad', 'teams', 'financials', 'education', 'reports'];
  for (const role of roles) {
    for (const tab of privateDestinations) {
      const expected = role === 'parent' && tab === 'education' ? 'hub' : allowedTabs(role).includes(tab) ? tab : 'home';
      for (const location of [
        { pathname: `/app/${tab}`, search: '' },
        { pathname: '/app/home', search: `?tab=${tab}` }
      ]) {
        const resolved = tabFromLocation(location, role);
        assert.equal(resolved, expected, `${role} must scope ${tab}`);
        const highlighted = contextualBottomTabFor(resolved, role);
        assert.ok(highlighted === null || primaryTabs(role).includes(highlighted),
          `${role} must not highlight a foreign tab for ${tab}`);
      }
    }
  }
});


test('non-app URLs cannot supply mobile navigation intent', () => {
  for (const role of roles) {
    for (const pathname of ['/admin/calendar', '/application/matches', '/news', '//app/matches']) {
      assert.equal(tabFromLocation({pathname, search: '?tab=matches'}, role), 'home');
      assert.equal(tabFromLocation({pathname, search: ''}, role), 'home');
    }
    assert.equal(tabFromLocation({pathname:'/app/matches',search:''},role),'matches');
  }
});
