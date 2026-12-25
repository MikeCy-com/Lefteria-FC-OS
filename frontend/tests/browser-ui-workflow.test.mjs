import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';

const workflow = readFileSync(new URL('../../.github/workflows/browser-ui-visual-audit.yml', import.meta.url), 'utf8');
const lines = workflow.split('\n');
const requiredName = 'Browser screenshots and viewport overflow';

function job(id) {
  const starts = lines.flatMap((line, index) => line === `  ${id}:` ? [index] : []);
  assert.equal(starts.length, 1, `exactly one ${id} job must exist`);
  let end = starts[0] + 1;
  while (end < lines.length && !/^  [a-zA-Z0-9_-]+:$/.test(lines[end])) end++;
  return lines.slice(starts[0], end).join('\n');
}

const routes = job('visual-audit');
const drills = job('drill-graphics');
const navigation = job('experience-navigation');
const community = job('fan-community');
const school3d = job('player-school-3d');
const aggregate = job('browser-acceptance');

function aggregateScript() {
  const body = aggregate.split('\n');
  const start = body.findIndex(line => line === '        run: |');
  assert.notEqual(start, -1, 'the aggregate must execute its result check');
  const script = [];
  for (const line of body.slice(start + 1)) {
    if (line.trim() && !line.startsWith('          ')) break;
    script.push(line.slice(10));
  }
  assert.ok(script.join('\n').trim(), 'the aggregate check cannot be empty');
  return script.join('\n');
}

const script = aggregateScript();
const resultKeys = ['ROUTES_RESULT', 'DRILLS_RESULT', 'NAVIGATION_RESULT', 'FAN_COMMUNITY_RESULT', 'SCHOOL_3D_RESULT'];
const success = Object.fromEntries(resultKeys.map(key => [key, 'success']));

function executeGate(results) {
  const env = { ...process.env };
  for (const key of resultKeys) delete env[key];
  Object.assign(env, results);
  const result = spawnSync('bash', ['--noprofile', '--norc', '-e', '-o', 'pipefail', '-c', script], {
    env, encoding: 'utf8', timeout: 5000
  });
  assert.equal(result.error, undefined, result.error?.message);
  assert.equal(result.signal, null, 'the gate must terminate normally');
  return result;
}

test('the existing required context uniquely aggregates all five parallel workers', () => {
  assert.equal(lines.filter(line => line.trim() === `name: ${requiredName}`).length, 1);
  assert.ok(aggregate.includes(`    name: ${requiredName}`));
  const needs = aggregate.match(/^    needs: \[([^\]]+)\]$/m)?.[1].split(',').map(value => value.trim()).sort();
  assert.deepEqual(needs, ['drill-graphics', 'experience-navigation', 'fan-community', 'player-school-3d', 'visual-audit']);
  assert.ok(aggregate.includes('    if: ${{ always() }}'));
  for (const [key, id] of [['ROUTES_RESULT', 'visual-audit'], ['DRILLS_RESULT', 'drill-graphics'], ['NAVIGATION_RESULT', 'experience-navigation'], ['FAN_COMMUNITY_RESULT', 'fan-community'], ['SCHOOL_3D_RESULT', 'player-school-3d']]) {
    assert.ok(aggregate.includes(`          ${key}: \${{ needs.${id}.result }}`), `${id} must feed the actual gate`);
  }
  for (const worker of [routes, drills, navigation, community, school3d]) assert.doesNotMatch(worker, /^    needs:/m);
  assert.match(routes, /^    timeout-minutes: 50$/m);
  assert.match(drills, /^    timeout-minutes: 15$/m);
  assert.match(navigation, /^    timeout-minutes: 15$/m);
  assert.match(community, /^    timeout-minutes: 12$/m);
  assert.match(school3d, /^    timeout-minutes: 45$/m);
  assert.match(aggregate, /^    timeout-minutes: 2$/m);
  assert.doesNotMatch(workflow, /continue-on-error:/);
});

test('routes and graphics use explicit unfiltered scopes and retain separate evidence', () => {
  assert.ok(routes.includes('run: node scripts/ui-visual-audit.mjs --scope=routes'));
  assert.ok(drills.includes('run: node scripts/ui-visual-audit.mjs --scope=drill-graphics'));
  assert.doesNotMatch(workflow, /LEFTERIA_UI_(?:ROUTE_FILTER|VIEWPORT_FILTER|SKIP_SCREENSHOTS)/);
  assert.ok(routes.includes('name: browser-ui-${{ github.run_id }}-${{ github.run_attempt }}'));
  assert.ok(routes.includes('path: ${{ runner.temp }}/lefteria-ui-screenshots/'));
  assert.ok(drills.includes('name: drill-graphics-${{ github.run_id }}-${{ github.run_attempt }}'));
  assert.ok(drills.includes('path: ${{ runner.temp }}/lefteria-drill-graphics/'));
  for (const worker of [routes, drills, navigation, community, school3d]) {
    assert.ok(worker.includes('        if: always()'), 'worker evidence must upload after a failure');
    assert.ok(worker.includes('npm ci --no-audit --no-fund'));
    assert.ok(worker.includes('playwright@1.56.1'));
    assert.ok(worker.includes('persist-credentials: false'));
  }
});

test('fan community acceptance requires a codec-capable browser and real playback checks', () => {
  assert.ok(community.includes('npx playwright install --with-deps chrome'));
  assert.ok(community.includes('LEFTERIA_UI_BROWSER_EXECUTABLE: /usr/bin/google-chrome'));
  assert.ok(community.includes("LEFTERIA_UI_REQUIRE_H264: '1'"));
  assert.ok(community.includes('node scripts/ui-mobile-authenticated-audit.mjs --fan-social-only'));
  const helper = readFileSync(new URL('../scripts/ui-fan-social-check.mjs', import.meta.url), 'utf8');
  assert.ok(helper.includes('verifyFanAdvertising('), 'the strict fan scope must retain advertising acceptance');
});

test('the routes worker retains every later acceptance command and both Academy flag modes', () => {
  for (const command of [
    'ui-role-visual-audit.mjs', 'ui-mobile-auth-denial-audit.mjs', 'ui-mobile-authenticated-audit.mjs',
    'mobile-launch-browser-check.mjs', 'ui-news-permalinks-check.mjs', 'ui-match-permalinks-check.mjs',
    'public-registration-layout-browser-check.mjs', 'ui-mobile-training-journey-focus-check.mjs',
    'ui-mobile-training-journey-focus-check.mjs --lifecycle', 'adult-training-editorial-browser-check.mjs',
    'academy-adult-pathway-render-check.mjs', 'academy-youth-continuation-render-check.mjs',
    'academy-age-pathway-app-check.mjs', 'academy-youth-continuation-app-check.mjs',
    'academy-youth-lesson-start-app-check.mjs', 'academy-adult-reminder-app-check.mjs',
    'academy-paired-cutoff-operator-browser-check.mjs', 'public-academy-navigation-browser-check.mjs',
    'public-contact-layout-browser-check.mjs', 'ui-football-iq-keyboard-audit.mjs',
    'compare-reference-screenshots.mjs --self-test', 'compare-reference-screenshots.mjs'
  ]) assert.ok(routes.includes(`node scripts/${command}`), `missing route acceptance: ${command}`);
  for (const command of ['npm run build', 'run_age_pathway on 4175', 'run_age_pathway off 4176',
    'run_operator_panel on 4185', 'run_operator_panel off 4186', 'run_operator_panel malformed 4187']) {
    assert.ok(routes.includes(command), `missing Academy mode: ${command}`);
  }
  assert.match(routes, /^      - name: Record reference pixel comparison status$/m);
  assert.ok(routes.includes('run: node scripts/ui-mobile-authenticated-audit.mjs --skip-player-school-3d'));
  assert.ok(school3d.includes('run: node scripts/ui-mobile-authenticated-audit.mjs --player-school-3d-only'));
});

test('parallelization retains read-only permissions and pinned actions', () => {
  assert.equal(lines.filter(line => /^\s*permissions:/.test(line)).length, 1);
  assert.match(workflow, /^permissions:\n  contents: read\n\n/m);
  const allowed = new Set([
    'actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1',
    'actions/setup-node@949feb2413d6458794dcd2491c4babbbce0c15c1',
    'actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9'
  ]);
  for (const line of lines.filter(line => /\buses:/.test(line))) {
    assert.ok(allowed.has(line.match(/\buses: (\S+)/)?.[1]), `unexpected or unpinned action: ${line}`);
  }
});

test('the actual aggregate command accepts all-success results', () => {
  assert.equal(executeGate(success).status, 0);
});

for (const key of resultKeys) {
  for (const value of ['failure', 'cancelled', 'skipped', 'pending', '', 'success\n']) {
    test(`the actual aggregate rejects ${key}=${JSON.stringify(value)}`, () => {
      assert.equal(executeGate({ ...success, [key]: value }).status, 1);
    });
  }
  test(`the actual aggregate rejects missing ${key}`, () => {
    const results = { ...success };
    delete results[key];
    assert.equal(executeGate(results).status, 1);
  });
}

test('the actual aggregate rejects completely missing dependency results', () => {
  assert.equal(executeGate({}).status, 1);
});
