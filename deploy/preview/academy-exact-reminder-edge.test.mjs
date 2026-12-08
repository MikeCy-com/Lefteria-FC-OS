import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import { generateEdge } from './generate-edge.mjs';
import { inspectPreviewWiring } from './check-academy-age-pathway.mjs';

const contract = await readFile(new URL('../../contracts/openapi.json', import.meta.url));
const sha = createHash('sha256').update(contract).digest('hex');
const host = 'srv1649602.hstgr.cloud';
const rendered = (options = {}) => generateEdge(JSON.parse(contract), host, sha, options);
const key = 'TrainingHub__AcademyLessonRemindersExactEnabled';
const root = '/api/mobile/hub/training-delivery/';
const reviewed = { GET: [root + 'reminder-preference'], POST: [root + 'lesson-reminders', root + 'reminder-preference/disable'] };

test('only independent opt-in has three exact raw URI and method matches, no cookies or CORS', () => {
  for (const adultEditorial of [false, true]) {
    for (const academyAgePathwayMobile of [false, true]) {
      const flags = { adultEditorial, academyAgePathwayMobile };
      assert.doesNotMatch(rendered(flags), /academy_exact_reminder_mobile_/u);
      const enabled = rendered({ ...flags, academyExactReminder: true });
      for (const [verb, paths] of Object.entries(reviewed)) {
        const name = 'academy_exact_reminder_mobile_' + verb.toLowerCase();
        assert.ok(enabled.includes(`@${name} {\n    method ${verb}\n    path_regexp ${name} ^(?:${paths.join('|')})$\n    vars {http.request.orig_uri} ${paths.join(' ')}\n  }`));
        assert.match(enabled, new RegExp(`handle @${name} \\{[^}]*vars preview_cache_control "private, no-store"[^}]*header_up -Cookie\\s+\\}`));
      }
      assert.equal(enabled.includes('academy_age_mobile_get'), academyAgePathwayMobile);
      assert.equal(enabled.includes('adult_editorial_post'), adultEditorial);
    }
  }
  for (const path of Object.values(reviewed).flat()) {
    const changed = JSON.parse(contract);
    changed.paths[path] = { patch: { security: [{ Mobile: [] }] } };
    assert.throws(() => generateEdge(changed, host, sha), /preview overlap/);
  }
  assert.throws(() => rendered({ academyExactReminder: 'true' }), /opt-in must be explicit/);
});

test('effective config must agree with exact independent edge; preference wiring needs no delivery flag', () => {
  const edge = rendered({ academyExactReminder: true });
  const config = (reminder, delivery = false) => ({ services: {
    web: { environment: {} }, api: { environment: {
      [key]: String(reminder), TrainingHub__DeliveryEnabled: String(delivery)
    } }
  } });
  const check = (desired, file, delivery = false) => inspectPreviewWiring(config(desired, delivery), contract, file, host);
  assert.equal(check(false, rendered()).accepted, true);
  assert.equal(check(false, edge).accepted, false);
  assert.equal(check(true, rendered()).accepted, false);
  const preference = check(true, edge);
  assert.equal(preference.accepted, true);
  assert.equal(preference.checks.reminderPreferenceWiring, true);
  assert.equal(preference.checks.reminderLessonWiring, false);
  assert.equal(preference.checks.databaseReleaseVerified, false);
  assert.equal(check(true, edge, true).checks.reminderLessonWiring, true);
});
