import test from 'node:test';
import assert from 'node:assert/strict';
import { catalogIndex } from '../src/lib/public/catalog-filter.ts';
import { eventCalendar } from '../src/lib/public/event-calendar.ts';

const organization_id = 'lefteria_fc';
const site = { organization_id, generated_at: '2026-12-13T10:00:00Z', time_zone: 'Asia/Nicosia' };
const event = {
  organization_id, id: 'hidden-record', public_slug: 'winter-cup', title: 'Χειμερινό τουρνουά',
  location: 'Κεντρικό Στάδιο', status: 'live', start_at: '2027-01-01T01:15:00+02:00',
  end_at: '2027-01-01T03:15:00+02:00', registration_url: 'https://example.test/registration'
};

test('month options and text search use Cyprus dates and only the published list', () => {
  const first = { title: event.title, label: 'tournament', meta: '2026-12-31T23:15:00Z',
    href: '/events/winter-cup?scope=academy&list_scope=all', organization: 'lefteria_fc_academy',
    event: { location: event.location } };
  const last = { ...first, title: 'Ανοιχτή προπόνηση', meta: '2026-12-31T20:00:00Z', organization: organization_id };
  const unknown = { ...last, meta: 'invalid' };
  const index = catalogIndex('events', [first, last, unknown]);
  assert.deepEqual(index.options.map(([key]) => key), ['2027-01', '2026-12']);
  assert.deepEqual(index.filter(' Σταδιο   ακαδημια ', '2027-01'), [first]);
  assert.deepEqual(index.filter('ΣΤΑΔΙΟ', '2026-12'), [last]);
  assert.deepEqual(index.filter('χειμερινο', '2026-12'), []);
  assert.deepEqual(index.filter('winter-cup', ''), []);
  assert.deepEqual(index.filter('', ''), [first, last, unknown]);
});

test('partners, sponsor levels and archives keep scope, member names, custom values and order', () => {
  const medical = { label: 'medical', title: 'Δίκτυο Υγείας', executiveName: 'Δημήτρης Νικολάου' };
  const technical = { label: 'technical', title: 'Κέντρο Έρευνας' };
  const partners = catalogIndex('partners', [technical, medical]);
  assert.deepEqual(partners.filter('νικολαου ΔΗΜΗΤΡΗΣ', 'medical'), [medical]);
  assert.deepEqual(partners.filter('ιατρικος', 'technical'), []);
  assert.deepEqual(partners.filter('ΕΡΕΥΝΑΣ', ''), [technical]);
  const sponsors = catalogIndex('sponsors', [{ title: 'Κύμα', label: 'Gold' }, { title: 'Κύμα', label: 'local' }]);
  assert.deepEqual(sponsors.options, [['gold', 'Gold Sponsor'], ['local', 'local']]);
  assert.equal(sponsors.filter('κυμα', 'local').length, 1);
  const archives = catalogIndex('seasons', [{ title: '2025/26', label: 'K17', organization: 'lefteria_fc_academy' }]);
  assert.equal(archives.filter('2025 ακαδημια', '').length, 1);
  assert.equal(archives.filter('K17', '').length, 1);
  assert.equal(archives.filter('2025 πρωτη', '').length, 0);
});

test('event downloads have public scoped identities, verified UTC times, safe folded Greek and optional end', () => {
  const file = eventCalendar({ ...event, location: 'Στάδιο, 1;2\r\nATTENDEE:ignored', title: 'Ομάδα '.repeat(24) }, site);
  assert.match(file, /UID:event-club-winter-cup@lefteriafc.cy\r\n/);
  assert.match(file, /DTSTART:20261231T231500Z\r\nDTEND:20270101T011500Z/);
  assert.ok(file.includes('LOCATION:Στάδιο\\, 1\\;2\\nATTENDEE:ignored'));
  assert.doesNotMatch(file, /hidden-record|registration|\r\nATTENDEE:/);
  for (const line of file.split('\r\n')) assert.ok(Buffer.byteLength(line) <= 75);
  const academy = 'lefteria_fc_academy';
  const open = eventCalendar({ ...event, organization_id: academy, end_at: null }, { ...site, organization_id: academy });
  assert.match(open, /UID:event-academy-winter-cup/);
  assert.doesNotMatch(open, /DTEND|DURATION/);
});

test('no calendar action for cancelled, past, uncertain, legacy or mismatched events', () => {
  for (const changes of [{ status: 'completed' }, { status: 'cancelled' }, { status: 'draft' },
    { start_at: site.generated_at }, { start_at: '2026-12-13T09:00:00Z' }, { start_at: '2026-12-24T10:00:00' },
    { end_at: 'unknown' }, { end_at: event.start_at }, { public_slug: null }, { public_slug: 'abc\r\nUID:x' },
    { organization_id: 'lefteria_fc_academy' }]) {
    assert.equal(eventCalendar({ ...event, ...changes }, site), null);
  }
  for (const snapshot of [null, { ...site, time_zone: 'UTC' }, { ...site, generated_at: 'invalid' }])
    assert.equal(eventCalendar(event, snapshot), null);
});
