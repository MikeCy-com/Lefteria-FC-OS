import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';

const workflow = readFileSync(new URL('../../.github/workflows/container-security.yml', import.meta.url), 'utf8');
const probes = Array.from(workflow.replaceAll('\r\n', '\n').matchAll(/--entrypoint \/bin\/sh "\$target" -ec \\\n\s+'([^']+)'/g), match => match[1]);

// Execute the actual image checks against synthetic runtime commands and files.
// Hide host package managers and use the real grep against fixture metadata.
function check(marker, { tool, npmDirectory = false, module = 'v4', grepError = false } = {}) {
  const probe = probes.find(script => script.startsWith(marker));
  assert.ok(probe, `missing runtime check for ${marker}`);
  const fixture = `
    real_grep=$(command -v grep)
    PATH=/empty
    node() { :; }
    caddy() { :; }
    id() { echo 1000; }
    stat() { echo 1000; }
    test() {
      case "$*" in
        "! -e /usr/local/lib/node_modules/npm") return ${npmDirectory ? 1 : 0} ;;
        "-r "*|"-s "*) return 0 ;;
        *) builtin test "$@" ;;
      esac
    }
    grep() {
      ${grepError ? 'return 2' : ''}
      printf "dep\\tgithub.com/go-jose/go-jose/${module}\\tversion\\n" | "$real_grep" "$1" "$2"
    }
    ${tool ? `${tool}() { :; }` : ''}
  `;
  const result = spawnSync('bash', ['--noprofile', '--norc', '--posix', '-ec', fixture + probe], {
    encoding: 'utf8', timeout: 5000
  });
  assert.ifError(result.error);
  assert.equal(result.signal, null);
  return result.status;
}

test('clean web and proxy images pass the runtime checks', () => {
  assert.equal(check('node --version'), 0);
  assert.equal(check('caddy version'), 0);
});

for (const tool of ['npm', 'npx', 'curl']) {
  test(`the runtime check fails when only ${tool} is present`, () => {
    assert.equal(check(tool === 'curl' ? 'caddy version' : 'node --version', { tool }), 1);
  });
}

test('the web check rejects a remaining npm directory without a command', () => {
  assert.equal(check('node --version', { npmDirectory: true }), 1);
});

test('the proxy check rejects go-jose/v3 and metadata scan errors', () => {
  assert.equal(check('caddy version', { module: 'v3' }), 1);
  assert.equal(check('caddy version', { grepError: true }), 1);
});
