import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';

const page = name => readFileSync(new URL('../src/routes/admin/' + name + '/+page.svelte', import.meta.url), 'utf8');

test('fixture counters and cards share the same verified group and year scope', () => {
  const source = page('matches');
  assert.ok(source.includes("organization==='lefteria_fc_academy'?'ΑΚΑΔΗΜΙΑ':'ΛΕΥΤΕΡΙΑ FC'"));
  assert.match(source, /scoped = \$derived\(fixtures\.filter/);
  assert.match(source, /filtered = \$derived\(scoped\.filter/);
  for (const predicate of ['upcoming','completed','cup']) assert.ok(source.includes('scoped.filter('+predicate+').length'));
  assert.match(source, /all:scoped\.length/);
  assert.match(source, /teamSelect\?\.focus\(\)/);
  assert.match(source, /encodeURIComponent\(team\)\}&organization_id=\$\{organization\}/);
});

test('schedule views retain the verified training plan and gate attendance by read permission', () => {
  const source = page('schedule');
  assert.match(source, /upcomingAcademySessions\(sessions,/);
  assert.match(source, /rows:upcoming/);
  assert.match(source, /rows:allSessions\.filter\(s=>s\.is_cancelled\|\|s\.is_archived\)/);
  assert.match(source, /const listed=\$derived\(orderRecords\(sessionViews\[view\]\.rows,sessionOrders\[sessionOrder\],sessionQuery,/);
  assert.match(source, /\{#each listed as session \(session\.id\)\}/);
  assert.match(source, /disabled=\{!!analysisSessionId\} filtered=\{view!==0\}/);
  assert.match(source, /aria-pressed=\{i===view\}/);
  assert.match(source, /coachMode\?'attendance:read_assigned':'attendance:read'[\s\S]*?\/admin\/attendance\?group_id=/);
  assert.match(source, /\{#key [^}]*groupId[^}]*window\.end\}\s*<AdminAcademyTrainingPlans/);
});

test('roster filters use actual attendance and leave RSVP totals and write authorization intact', () => {
  const source = page('attendance');
  assert.match(source, /summarizeAcademyAttendance\(register\.players\)/);
  assert.match(source, /normalize\(player\.name\)\.includes\(needle\)/);
  assert.match(source, /\(player\.attendance\?\?'pending'\)===actual/);
  assert.match(source, /visiblePlayers as player \(player\.player_id\)/);
  assert.match(source, /aria-pressed=\{selected===session\.id\}/);
  assert.match(source, /\{#if canWrite&&register\.writable\}[\s\S]*?aria-pressed=\{player\.attendance==='present'\}/);
  assert.match(source, /athleteInput\?\.focus\(\)/);
});

test('the review timeline hides earlier data while player ID is being changed', () => {
  const source = page('evaluations');
  assert.match(source, /validTimeline\(result,player,owner\)/);
  assert.match(source, /timeline&&timeline\.player_id!==playerId[\s\S]*?playerId=selected[\s\S]*?\{:else if timeline\}/);
  assert.match(source, /filter\(row=>!notesOnly\|\|row\.notes\?\.trim\(\)\)/);
  assert.match(source, /timeZone:'Asia\/Nicosia'/);
  assert.match(source, /rows as evaluation \(evaluation\.id\)/);
  assert.match(source, /<PlayerEvaluationReadout \{evaluation\}/);
  assert.doesNotMatch(source, /\bmethod:\s*'(POST|PUT|DELETE)'/);
});
