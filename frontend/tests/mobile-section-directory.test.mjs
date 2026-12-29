import test from 'node:test';
import assert from 'node:assert/strict';
import { allowedTabs, primaryTabs, desktopSecondaryTabs, tabNameFor } from '../src/lib/mobile/navigation.ts';
import { GUEST_PRIMARY_TABS, GUEST_PUBLIC_LINKS } from '../src/lib/mobile/guest-navigation.ts';
import { mobileSectionGroups, guestSectionGroups, filterSectionGroups, menuTaskMatches, sectionDestinationCount, sectionLabelFor } from '../src/lib/mobile/section-directory.ts';

const roles = ['fan', 'player', 'parent', 'coach', 'management'];
const tabsOf = groups => groups.flatMap(group => group.tabs);
const sorted = items => [...items].sort();
const expectedEntries = role => allowedTabs(role).filter(tab =>
  !(tab === 'hub' && (role === 'player' || role === 'fan')));

test('menu task matches are limited to both the active role and the visible shortcuts', () => {
  for (const [role, term, tab] of [
    ['parent', 'ΑΠΟΔΕΙΞΕΙΣ', 'financials'], ['player', 'κουιζ', 'traininghub'],
    ['management', 'τμήματα', 'teams'], ['coach', 'ανατροφοδοτηση', 'squad'],
    ['fan', 'Football IQ', 'traininghub']
  ]) {
    const visible = [...primaryTabs(role), ...desktopSecondaryTabs(role)];
    assert.deepEqual(menuTaskMatches(role, visible, term), [tab], role);
    assert.deepEqual(menuTaskMatches(role, visible.filter(item => item !== tab), term), []);
  }
  assert.deepEqual(menuTaskMatches('player', ['financials'], 'πληρωμές'), []);
  assert.deepEqual(menuTaskMatches('parent', ['matches', 'calendar'], 'αγώνες'), ['matches', 'calendar']);
});

test('complete finder covers each active-role destination once, including primary destinations', () => {
  for (const role of roles) {
    const groups = mobileSectionGroups(role);
    const tabs = tabsOf(groups);
    const expected = expectedEntries(role).filter(tab => !['home', 'profile', 'more'].includes(tab));
    assert.deepEqual(sorted(tabs), sorted(expected), role);
    assert.equal(new Set(tabs).size, tabs.length, role + ' duplicated a destination');
    assert.ok(groups.every(group => group.tabs.length || group.communityMessages));
    assert.equal(sectionDestinationCount(groups), expected.length + Number(role === 'fan'));
    for (const tab of primaryTabs(role).filter(tab => tab !== 'home' && tab !== 'profile'))
      assert.ok(tabs.includes(tab), role + ' cannot find primary destination ' + tab);
  }
});

test('desktop groups cover the permitted secondary set without duplicating primary/header controls', () => {
  for (const role of roles) {
    const tabs = tabsOf(mobileSectionGroups(role, 'desktop'));
    assert.deepEqual(sorted(tabs), sorted(desktopSecondaryTabs(role).filter(tab => tab !== 'more')));
    assert.equal(new Set(tabs).size, tabs.length);
    assert.ok(tabs.every(tab => !primaryTabs(role).includes(tab) && tab !== 'notifications'));
  }
});

test('coach reports can be discovered on phone; players keep distinct deep link names inside one School entry', () => {
  assert.ok(tabsOf(mobileSectionGroups('coach')).includes('reports'));
  const found = filterSectionGroups(mobileSectionGroups('coach'), 'αναφορες', 'coach');
  assert.deepEqual(tabsOf(found), ['reports']);
  assert.equal(tabNameFor('traininghub', 'player'), 'Training Hub');
  assert.equal(tabNameFor('hub', 'player'), 'Εκπαίδευση παίκτη');
  assert.notEqual(sectionLabelFor('hub', 'player'), sectionLabelFor('traininghub', 'player'));
});

test('Football School and application communication stay distinct for each authorized role', () => {
  for (const role of roles) {
    const groups = mobileSectionGroups(role);
    const school = groups.find(group => group.id === 'learning');
    const expectedSchool = ['traininghub', 'hub', 'education'].filter(tab => expectedEntries(role).includes(tab));
    assert.deepEqual(school?.tabs ?? [], expectedSchool, role);
    if (school) assert.equal(school.title, 'Σχολή Ποδοσφαίρου');
    const communication = groups.find(group => group.id === 'communication');
    assert.equal(communication?.title, 'Εφαρμογή & Επικοινωνία', role);
    assert.ok(communication.tabs.every(tab => !expectedSchool.includes(tab)), role);
    assert.ok(groups.every(group => !/marketing/i.test(group.title)), 'Member roles do not acquire admin controls');
    assert.deepEqual(tabsOf(filterSectionGroups(groups, 'σχολη ποδοσφαιρου', role)), expectedSchool, role);
  }
  assert.equal(mobileSectionGroups('player', 'desktop').some(group => group.id === 'learning'), false, 'School is already primary');
  for (const role of ['fan', 'parent']) {
    const school = mobileSectionGroups(role, 'desktop').find(group => group.id === 'learning');
    assert.equal(school?.title, 'Σχολή Ποδοσφαίρου', role);
    assert.ok(school.tabs.every(tab => !primaryTabs(role).includes(tab)), role);
  }
});

test('section search handles Greek case, accents, final sigma, multiple terms and reset', () => {
  const groups = mobileSectionGroups('player');
  assert.deepEqual(tabsOf(filterSectionGroups(groups, '  ΠΡΟΓΡΑΜΜΑ  ', 'player')),
    tabsOf(filterSectionGroups(groups, 'πρόγραμμα', 'player')));
  assert.deepEqual(tabsOf(filterSectionGroups(groups, 'ΑΝΑΚΟΙΝΩΣΕΙΣ', 'player')), ['announcements']);
  assert.deepEqual(tabsOf(filterSectionGroups(groups, 'εκπαιδευση παικτη', 'player')), ['traininghub']);
  assert.ok(tabsOf(filterSectionGroups(groups, 'πρόγραμμα', 'player')).includes('calendar'));
  assert.deepEqual(filterSectionGroups(groups, 'no-such-section', 'player'), []);
  assert.deepEqual(filterSectionGroups(groups, '  ', 'player'), groups);
});

test('search never adds another role capability or mutates the source catalogue', () => {
  for (const role of roles) {
    const groups = mobileSectionGroups(role);
    const before = structuredClone(groups);
    for (const query of ['ομαδα', 'γονεας', 'πληρωμες', 'αναφορες', '__proto__', '']) {
      const results = filterSectionGroups(groups, query, role);
      assert.ok(tabsOf(results).every(tab => allowedTabs(role).includes(tab)));
      assert.deepEqual(groups, before);
    }
  }
  assert.deepEqual(filterSectionGroups(mobileSectionGroups('parent'), 'αναφορες', 'parent'), []);
  assert.deepEqual(filterSectionGroups(mobileSectionGroups('player'), 'χρεωσεις', 'player'), []);
});

test('role-specific tasks can be found by the words used in their workspaces', () => {
  const search = (role, query) => tabsOf(filterSectionGroups(mobileSectionGroups(role), query, role));
  assert.deepEqual(search('coach', 'ΡΟΣΤΕΡ'), ['squad']);
  assert.deepEqual(search('coach', 'ανατροφοδοτηση'), ['squad']);
  assert.deepEqual(search('parent', 'Αποδείξεις'), ['financials']);
  assert.deepEqual(search('parent', 'τιμολόγια'), ['financials']);
  assert.deepEqual(search('parent', 'ρυθμίσεις παιδιών'), ['children']);
  assert.deepEqual(search('management', 'τμήματα'), ['teams']);
  assert.deepEqual(search('fan', 'Football IQ'), ['traininghub']);
  assert.deepEqual(search('player', 'κουίζ'), ['traininghub']);
  assert.deepEqual(search('fan', 'ενδιαφέρον συνδρομής'), ['traininghub']);
  for (const role of roles) {
    if (role !== 'parent') assert.deepEqual(search(role, 'αποδείξεις'), []);
    if (role !== 'coach') assert.deepEqual(search(role, 'ανατροφοδότηση'), []);
    if (!['fan','player'].includes(role)) assert.deepEqual(search(role, 'κουίζ'), []);
  }
});

test('family invitations and the existing community inbox remain fan-only directory actions', () => {
  const fan = mobileSectionGroups('fan');
  assert.deepEqual(fan.find(group => group.id === 'family')?.tabs, ['notifications']);
  assert.equal(sectionLabelFor('notifications', 'fan'), 'Προσκλήσεις οικογένειας');
  const messages = filterSectionGroups(fan, 'μηνυματα', 'fan');
  assert.equal(sectionDestinationCount(messages), 1);
  assert.equal(messages[0].communityMessages, true);
  for (const role of roles.filter(role => role !== 'fan'))
    assert.ok(mobileSectionGroups(role).every(group => !group.communityMessages));
});

test('guest secondary groups contain only published public destinations', () => {
  const tabs = tabsOf(guestSectionGroups());
  const expected = GUEST_PUBLIC_LINKS.map(link => link.tab).filter(tab => !GUEST_PRIMARY_TABS.includes(tab));
  assert.deepEqual(sorted(tabs), sorted(expected));
  assert.equal(new Set(tabs).size, tabs.length);
  for (const privateTab of ['children', 'reports', 'financials', 'chat', 'traininghub', 'hub'])
    assert.ok(!tabs.includes(privateTab));
});

test('School aliases find one destination only for the current member role', () => {
  for (const role of roles) {
    for (const query of ['Training Hub','Football School','σχολή ποδοσφαίρου']) {
      const expected = role === 'parent' ? ['hub'] : ['fan','player'].includes(role) ? ['traininghub'] : [];
      assert.deepEqual(tabsOf(filterSectionGroups(mobileSectionGroups(role), query, role)), expected, role + ' ' + query);
    }
    const results = tabsOf(filterSectionGroups(mobileSectionGroups(role), 'συνδρομές', role));
    assert.deepEqual(results, role === 'fan' ? ['traininghub'] : []);
  }
});
