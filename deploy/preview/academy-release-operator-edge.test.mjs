import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { generateEdge, entryRouteGroups, bearerRouteGroups } from './generate-edge.mjs';

const contractFile = new URL('../../contracts/openapi.json', import.meta.url);
const contract = JSON.parse(await readFile(contractFile, 'utf8'));
const host = 'srv1649602.hstgr.cloud';
const digest = 'a'.repeat(64);
const operators = [
  {
    key: 'academy_adult_learner_release_post',
    option: 'academyAdultLearnerRelease',
    cli: '--allow-academy-adult-learner-release',
    source: 'AdminTrainingAdultLearnerReleaseEndpoints',
    path: '/api/admin/hub/training-adult-learner-release'
  },
  {
    key: 'academy_paired_cutoff_post',
    option: 'academyPairedCutoff',
    cli: '--allow-academy-paired-cutoff',
    source: 'AdminTrainingAcademyPairedCutoffEndpoints',
    path: '/api/admin/hub/training-academy-paired-cutoff'
  }
];

test('operator paths are default dark and excluded from normal preview inventory and public contract', () => {
  const normal = generateEdge(contract, host, digest);
  for (const { key, option, path } of operators) {
    assert.equal(normal.includes(key), false);
    assert.equal(normal.includes(path), false);
    assert.equal(Object.hasOwn(contract.paths, path), false);
    for (const groups of [entryRouteGroups(contract), bearerRouteGroups(contract)]) {
      assert.equal(groups.some(group => new RegExp(group.expression, 'i').test(path)), false);
    }
    const changed = structuredClone(contract);
    changed.paths[path] = { get: { security: [] } };
    assert.throws(() => generateEdge(changed, host, digest), /Unreviewed admin API|overlap requires new route review/);
    assert.throws(() => generateEdge(changed, host, digest, { [option]: true }), /Unreviewed admin API|overlap requires new route review/);
    assert.throws(() => generateEdge(contract, host, digest, { [option]: 'true' }), /must be explicit/);
  }
  assert.match(normal, /handle @api \{[\s\S]*?respond "" 404/u);
});

test('each independent opt-in adds one original-URI cookie-only POST, preserving all other rules', () => {
  const base = generateEdge(contract, host, digest);
  for (const current of operators) {
    const { key, option, path } = current;
    const other = operators.find(operator => operator !== current);
    const edge = generateEdge(contract, host, digest, { [option]: true });
    assert.equal(edge.includes(other.key), false);
    assert.equal(edge.includes(other.path), false);
    const lines = edge.split('\n');
    const start = lines.indexOf('  @' + key + ' {');
    assert.ok(start >= 0);
    const [identifier, verb, normalized, comment, original, end] = lines.slice(start, start + 6);
    assert.deepEqual([identifier, verb, normalized, original, end], [
      '  @' + key + ' {', '    method POST', '    path_regexp ' + key + ' ^' + path + '$',
      '    vars {http.request.orig_uri} ' + path, '  }'
    ]);
    assert.match(comment, /original path/u);
    const pattern = new RegExp(normalized.replace('    path_regexp ' + key + ' ', ''));
    assert.equal(pattern.test(path), true);
    for (const bypass of [other.path, path + '/', path + '?', path + '?x=1', path + '/child',
      path.replace('/hub/', '//hub/'), path.replace('/hub/', '/HUB/'), path.replace('/hub/', '/h%75b/'),
      path.replace('/hub/', '/hub%2f'), path.replace('/hub/', '/x/../hub/'), path.replace('/hub/', '/%252e/hub/'),
      path.replace('/admin/', '/mobile/')]) {
      assert.equal(pattern.test(bypass), false, bypass);
    }
    const routeStart = lines.indexOf('    handle @' + key + ' {');
    assert.ok(routeStart > 0 && routeStart < lines.indexOf('    handle @api {'));
    const handler = lines.slice(routeStart, lines.indexOf('    }', routeStart) + 1).join('\n') + '\n';
    assert.match(handler, /reverse_proxy api:8080 \{\n        header_up -Authorization/u);
    assert.doesNotMatch(handler, /header_up .*Cookie|Access-Control|Cache-Control.*max-age/u);
    assert.match(edge, /Cache-Control "no-store"/u);
    assert.equal(edge.replace(lines.slice(start, start + 6).join('\n') + '\n', '').replace(handler, ''), base);
  }
  const all = generateEdge(contract, host, digest, Object.fromEntries(operators.map(({ option }) => [option, true])));
  for (const { key } of operators) assert.equal(all.split('handle @' + key + ' {').length, 2);
});

test('opt-ins are pinned to existing hidden authenticated exact application methods', async () => {
  for (const { source, path } of operators) {
    const contents = await readFile(new URL(`../../backend/src/LefteriaFc.Api/Hub/${source}.cs`, import.meta.url), 'utf8');
    assert.ok(contents.includes(`Route = "${path}"`));
    assert.match(contents, /MapPost\(Route, Execute\)/u);
    assert.match(contents, /RequireAuthorization\(WebAdminServices\.Policy\)/u);
    assert.match(contents, /Cookies\[WebAdminServices\.CookieName\]/u);
    assert.match(contents, /request\.QueryString\.HasValue/u);
    assert.match(contents, /"lefteria_fc_academy"/u);
    assert.match(contents, /ExcludeFromDescription\(\)/u);
  }
});

test('operator CLI opts in explicitly, refuses duplicates and stale verification', async () => {
  const directory = await mkdtemp(join(tmpdir(), 'academy-operator-edge-'));
  try {
    const output = join(directory, 'Caddyfile');
    const flags = operators.map(({ cli }) => cli);
    const run = (...options) => spawnSync(process.execPath, [fileURLToPath(new URL('./generate-edge.mjs', import.meta.url)),
      '--contract', fileURLToPath(contractFile), '--host', host, '--output', output, ...options], { encoding: 'utf8' }).status;
    for (const flag of flags) {
      assert.equal(run(flag, flag), 1);
      assert.equal(run(flag, 'true'), 1);
    }
    assert.equal(run(...flags), 0);
    for (const flag of flags) assert.equal(run('--check', flag), 1);
    assert.equal(run('--check', ...flags), 0);
  } finally { await rm(directory, { force: true, recursive: true }); }
});
