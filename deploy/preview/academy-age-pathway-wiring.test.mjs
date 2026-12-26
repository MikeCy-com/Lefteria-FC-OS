import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { generateEdge } from './generate-edge.mjs';
import { inspectPreviewWiring } from './check-academy-age-pathway.mjs';

const contractPath = fileURLToPath(new URL('../../contracts/openapi.json', import.meta.url));
const contract = await readFile(contractPath);
const base = await readFile(new URL('./compose.yaml', import.meta.url), 'utf8');
const override = await readFile(new URL('./compose.academy-age-pathway.yaml', import.meta.url), 'utf8');
const host = 'srv1649602.hstgr.cloud';
const edge = (mobile = false, admin = false, operators = {}) => generateEdge(JSON.parse(contract), host,
  createHash('sha256').update(contract).digest('hex'), { academyAgePathwayMobile: mobile, adultEditorial: admin, ...operators });
const check = (config, routes) => inspectPreviewWiring(config, contract, routes, host);
const webKey = 'ACADEMY_MOBILE_AGE_PATHWAY_ENABLED';
const operatorUiKey = 'ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED';
const apiKeys = [
  'AcademyAgePathwayEnabled', 'AcademyAdultPathwayReadEnabled', 'AcademyLessonStartEnabled', 'AcademyLessonStateEnabled',
  'AcademyLessonContinuationReadEnabled', 'AcademyLessonContinuationFinishEnabled', 'AcademyLessonContinuationStateEnabled',
  'AdultEditorialAdminEnabled', 'AdultEditorialPublishEnabled'
].map((key, index) => 'TrainingHub__' + (index < 7 ? key : 'Academy' + key));
apiKeys.push('TrainingHub__AcademyLessonRemindersExactEnabled');
const learnerReleaseKeys = [
  'TrainingHub__AcademyAdultLearnerReleaseAdminEnabled', 'TrainingHub__AcademyAdultLearnerReleaseEnableEnabled'
];
const pairedCutoffKeys = [
  'TrainingHub__AcademyPairedCutoffAdminEnabled', 'TrainingHub__AcademyContinuationPrepareEnabled',
  'TrainingHub__AcademyPairedCutoffEnableEnabled'
];
apiKeys.push(...learnerReleaseKeys, ...pairedCutoffKeys);
const editorKeys = apiKeys.slice(7, 9);
const mobileKeys = apiKeys.slice(0, 7);
const deliveryKey = 'TrainingHub__DeliveryEnabled';

function configFromStaticFixture(enabled = []) {
  assert.match(base, /TrainingHub__DeliveryEnabled: "\$\{PREVIEW_TRAINING_HUB_DELIVERY_ENABLED:-false\}"/);
  assert.match(base, /WebAdmin__Enabled: "\$\{PREVIEW_WEB_ADMIN_ENABLED:-false\}"/);
  const api = { environment: { [deliveryKey]: enabled.includes(deliveryKey) ? 'true' : 'false',
    WebAdmin__Enabled: enabled.includes('WebAdmin__Enabled') ? 'true' : 'false' } };
  const web = { environment: {} };
  let target;
  for (const line of override.split(/\r?\n/)) {
    if (line === '  web:') target = web;
    else if (line === '  api:') target = api;
    else if (/^\s*(#.*|services:|environment:)?$/.test(line)) continue;
    else {
      const match = /^      ([A-Za-z0-9_]+): "\$\{(PREVIEW_[A-Z0-9_]+):-false\}"$/.exec(line);
      assert.ok(match, 'Expected one bounded default-off string interpolation');
      assert.ok(target && !Object.hasOwn(target.environment, match[1]));
      const envStem = match[1].replace('TrainingHub__', 'TRAINING_HUB_').replace(/([a-z])([A-Z])/g, '$1_$2').toUpperCase();
      assert.equal(match[2], 'PREVIEW_' + envStem);
      target.environment[match[1]] = enabled.includes(match[1]) ? 'true' : 'false';
    }
  }
  assert.deepEqual(Object.keys(web.environment), [webKey, operatorUiKey]);
  assert.deepEqual(Object.keys(api.environment).slice(2), apiKeys);
  return { services: { api, web } };
}

test('unset is dark; edge-only and Web-only are independently rejected, not a launch', () => {
  const unset = configFromStaticFixture();
  const off = check(unset, edge());
  assert.equal(off.accepted, true);
  assert.equal(off.checks.mobileRequested, false);
  assert.equal(off.checks.mobileCoherent, false);
  assert.equal(check(unset, edge(true)).accepted, false);
  assert.equal(check(configFromStaticFixture([webKey]), edge()).accepted, false);
  assert.equal(check(configFromStaticFixture([apiKeys[0]]), edge()).accepted, false);
});

test('private operator panel is default dark and requires both separately authorized private edge lanes when shown', () => {
  const keys = [operatorUiKey, 'WebAdmin__Enabled', learnerReleaseKeys[0], pairedCutoffKeys[0]];
  const both = edge(false, false, { academyAdultLearnerRelease: true, academyPairedCutoff: true });
  assert.equal(check(configFromStaticFixture(), edge()).web[operatorUiKey].enabled, false);
  assert.equal(check(configFromStaticFixture([operatorUiKey]), edge()).accepted, false);
  assert.equal(check(configFromStaticFixture(keys), edge(false, false, { academyAdultLearnerRelease: true })).accepted, false);
  assert.equal(check(configFromStaticFixture(keys), both).accepted, true);
  assert.equal(check(configFromStaticFixture(keys), both).checks.operatorUiCoherent, true);
  const malformed = configFromStaticFixture(keys);
  malformed.services.web.environment[operatorUiKey] = 'TRUE';
  assert.equal(check(malformed, both).accepted, false);
});

test('intended synthetic joint wiring requires every exact API + Web flag and checked edge, not unrelated legacy switches', () => {
  const prerequisites = [webKey, ...mobileKeys, deliveryKey];
  const joint = check(configFromStaticFixture(prerequisites), edge(true));
  assert.equal(joint.accepted, true);
  assert.equal(joint.checks.mobileCoherent, true);
  assert.equal(joint.checks.databaseReleaseVerified, false);
  assert.equal(joint.checks.editorialApprovalVerified, false);
  assert.equal(joint.checks.activationVerified, false);
  assert.equal(check(configFromStaticFixture(prerequisites), edge()).accepted, false);
  for (const key of prerequisites) {
    assert.equal(check(configFromStaticFixture(prerequisites.filter(k => k !== key)), edge(true)).accepted, false, key);
  }
  const both = [...prerequisites, ...editorKeys, 'WebAdmin__Enabled'];
  assert.equal(check(configFromStaticFixture(both), edge(true, true)).accepted, true);
  assert.equal(check(configFromStaticFixture(both), edge(true, true).replace('method GET', 'method HEAD')).accepted, false);
});

test('editorial stays independent and retaining the authorized inspect/withdraw edge needs neither edit nor publish enabled', () => {
  assert.equal(check(configFromStaticFixture(), edge(false, true)).accepted, false);
  assert.equal(check(configFromStaticFixture(['WebAdmin__Enabled']), edge(false, true)).accepted, true);
  for (const key of editorKeys) {
    assert.equal(check(configFromStaticFixture(['WebAdmin__Enabled', key]), edge()).accepted, false);
    assert.equal(check(configFromStaticFixture(['WebAdmin__Enabled', key]), edge(false, true)).accepted, true);
  }
});

test('both private operator edges require their exact master and WebAdmin auth, even with writers off', () => {
  const cases = [
    { name: 'adultLearnerReleaseRoute', option: 'academyAdultLearnerRelease', keys: learnerReleaseKeys },
    { name: 'pairedCutoffRoute', option: 'academyPairedCutoff', keys: pairedCutoffKeys }
  ];
  for (const { name, option, keys: [master, ...writers] } of cases) {
    const operator = edge(false, false, { [option]: true });
    const checkFlags = (flags, routes = operator) => check(configFromStaticFixture(flags), routes);
    const auth = 'WebAdmin__Enabled';
    assert.equal(checkFlags([]).accepted, false);
    assert.equal(checkFlags([auth]).accepted, false);
    assert.equal(checkFlags([master]).accepted, false);
    assert.equal(checkFlags([auth, master], edge()).accepted, false);
    const maintenance = checkFlags([auth, master]);
    assert.equal(maintenance.accepted, true);
    assert.equal(maintenance.edge[name], true);
    assert.equal(maintenance.edge.adminRoutes, false, 'not the editorial edge');
    assert.equal(maintenance.edge.mobileRoutes, false, 'not the learner edge');
    assert.equal(maintenance.edge.exactReminderRoutes, false, 'not an exact reminder edge');
    assert.equal(maintenance.checks.activationVerified, false);
    for (const writer of writers) {
      assert.equal(checkFlags([auth, master, writer]).accepted, true, writer);
      assert.equal(checkFlags([auth, master, writer], edge()).accepted, false, writer);
      assert.equal(checkFlags([master, writer]).accepted, false, writer);
      assert.equal(checkFlags([auth, writer]).accepted, false, writer);
      for (const rejected of ['TRUE', true, null, '1']) {
        const config = configFromStaticFixture([auth, master]);
        config.services.api.environment[writer] = rejected;
        const result = check(config, operator);
        assert.equal(result.accepted, false);
        assert.equal(result.api[writer].literal, false);
      }
    }
  }
  const both = edge(false, false, { academyAdultLearnerRelease: true, academyPairedCutoff: true });
  const result = check(configFromStaticFixture(['WebAdmin__Enabled', learnerReleaseKeys[0], pairedCutoffKeys[0]]), both);
  assert.equal(result.accepted, true);
  assert.equal(result.edge.adultLearnerReleaseRoute, true);
  assert.equal(result.edge.pairedCutoffRoute, true);
  assert.equal(check(configFromStaticFixture(['WebAdmin__Enabled', learnerReleaseKeys[0]]), both).accepted, false);
  assert.equal(check(configFromStaticFixture(['WebAdmin__Enabled', ...learnerReleaseKeys, ...pairedCutoffKeys]),
    both.replace('^/api/admin/hub/training-academy-paired-cutoff$', '^/api/admin/hub/training-.*$')).accepted, false);
});

test('CLI never emits raw configured values, malformed input or filenames', async () => {
  const directory = await mkdtemp(join(tmpdir(), 'preview-wiring-fixture-'));
  try {
    const edgeFile = join(directory, 'Caddyfile');
    await writeFile(edgeFile, edge());
    const config = configFromStaticFixture();
    config.services.web.environment[webKey] = 'BadLiteralSensitive';
    config.services.api.environment.Database__Password = 'FixtureSecretNeverPrinted';
    config.services.api.environment[mobileKeys[0]] = true;
    const script = fileURLToPath(new URL('./check-academy-age-pathway.mjs', import.meta.url));
    const invoke = input => spawnSync(process.execPath, [script, contractPath, edgeFile, host], { input, encoding: 'utf8' });
    const output = invoke(JSON.stringify(config));
    assert.equal(output.status, 1);
    assert.equal(output.stderr, '');
    assert.doesNotMatch(output.stdout, /BadLiteralSensitive|FixtureSecretNeverPrinted|Database__Password/);
    const parsed = JSON.parse(output.stdout);
    assert.equal(parsed.checks.literalFlags, false);
    assert.deepEqual(parsed.api[mobileKeys[0]], { present: true, literal: false, enabled: false });
    const invalid = invoke('FixtureSecretNeverPrinted');
    assert.equal(invalid.status, 1);
    assert.equal(invalid.stdout, '');
    assert.equal(invalid.stderr, 'Preview wiring preflight refused.\n');
  } finally { await rm(directory, { recursive: true, force: true }); }
});
