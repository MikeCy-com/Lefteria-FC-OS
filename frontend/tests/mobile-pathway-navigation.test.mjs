import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';
import { readAcademyPathwayStatus } from '../src/lib/mobile/academy-age-pathway.ts';
import { parseContinuationLesson } from '../src/lib/mobile/academy-youth-continuation.ts';
import { readAcademyReminderPreference } from '../src/lib/mobile/academy-reminder-preference.ts';

const read = name => readFileSync(new URL('../src/lib/mobile/components/MobileAcademy' + name + '.svelte', import.meta.url), 'utf8');
const gate = read('AgePathwayGate');
const adult = read('AdultPathway');
const continuation = read('YouthContinuation');
const reminder = read('ReminderOptOut');
const response = data => Response.json(data, { headers: { 'cache-control': 'private, no-store' } });
const signal = new AbortController().signal;

test('private Academy interfaces compile and navigation does not persist content or change routes', () => {
  for (const source of [gate, adult, continuation, reminder]) {
    assert.deepEqual(compile(source, { generate: 'client' }).warnings, []);
    assert.doesNotMatch(source, /fetch\(|localStorage|sessionStorage|location\.|{@html|href=/);
    assert.match(source, /:focus-visible/);
  }
});

test('only an active private server status exposes the adult shortcuts', async () => {
  for (const status of ['adult', 'youth']) {
    assert.equal(await readAcademyPathwayStatus(response({ status }), signal, () => true), status);
    assert.equal(await readAcademyPathwayStatus(response({ status }), signal, () => false), null);
  }
  assert.equal(await readAcademyPathwayStatus(response({ status: 'adult', age: 18 }), signal, () => true), null);
  assert.match(gate, /selected\?\.status==='adult'&&!compact[\s\S]*?class="shortcuts"/);
  assert.match(gate, /!scopeCurrent\(\)\|\|!bound\?\.isCurrent\(\)/);
  assert.match(gate, /checkOnMount=\{false\}/);
  assert.match(adult, /if\(current\(\)&&\(document\.activeElement===document\.body/);
});

test('continuation has an explicit completion step and keeps the original assignment for retry', () => {
  const pair = { assignment_id: '33333333-3333-4333-8333-333333333333', unit_version_id: '44444444-4444-4444-8444-444444444444' };
  const lesson = { title: 'Control', body: 'Check the space before receiving the ball.', locale: 'en', revision_id: '55555555-5555-4555-8555-555555555555' };
  assert.deepEqual(parseContinuationLesson({ ...pair, lesson }, pair), lesson);
  assert.equal(parseContinuationLesson({ ...pair, lesson }, { ...pair, assignment_id: lesson.revision_id }), null);
  assert.match(continuation, /result==='uncertain'\)\{retry=source;mode='retry'/);
  assert.match(continuation, /mode==='retry'\?retry:null/);
  assert.match(continuation, /if\(current\(\)&&document\.activeElement===document\.body\)/);
});

test('reminder inspection stays separate from a confirmed opt-out', async () => {
  assert.equal(await readAcademyReminderPreference(response({ enabled: true }), signal, () => true), true);
  assert.equal(await readAcademyReminderPreference(response({ enabled: false }), signal, () => true), false);
  assert.equal(await readAcademyReminderPreference(response({ enabled: true }), signal, () => false), null);
  assert.match(reminder, /request\|\|disable&&enabled!==true/);
  assert.match(reminder, /request===pending&&!pending\.signal\.aborted&&live\(\)&&access===exact/);
  assert.match(reminder, /checkOnMount\)void check\(\)/);
  assert.doesNotMatch(reminder, /enableReminder|set_reminders/);
});
