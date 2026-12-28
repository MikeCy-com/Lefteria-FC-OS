import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

const asset = name => readFileSync(new URL('../static/playerx/' + name, import.meta.url));
const originals = {
  'wordmark.webp': '066b6bf80716fe6cb2a259539f8e3ed1f316ebe43c6953bdc34837da93b770c6',
  'icon.webp': 'c5dd250eedb4ae2dc1183cd8e7a98bbc632f254e18969244e84bf3344bea08cb'
};
const icons = { 'favicon.png': 64, 'apple-touch-icon.png': 180 };

test('PlayerX keeps the approved artwork byte for byte and exports square browser icons', () => {
  for (const [name, digest] of Object.entries(originals)) {
    const bytes = asset(name);
    assert.equal(bytes.toString('ascii', 8, 12), 'WEBP');
    assert.equal(createHash('sha256').update(bytes).digest('hex'), digest, name);
  }
  for (const [name, size] of Object.entries(icons)) {
    const bytes = asset(name);
    assert.equal(bytes.toString('hex', 0, 8), '89504e470d0a1a0a');
    assert.deepEqual([bytes.readUInt32BE(16), bytes.readUInt32BE(20)], [size, size], name);
  }
});

test('the isolated school host exposes the individual artwork URLs and keeps the Academy credit', () => {
  const caddy = readFileSync(new URL('../../deploy/playerx/school.caddy', import.meta.url), 'utf8');
  const paths = caddy.match(/^\s*@school path (.+)$/m)[1].split(/\s+/);
  for (const name of Object.keys({ ...originals, ...icons })) {
    assert.ok(paths.includes('/playerx/' + name), name);
  }
  assert.ok(paths.includes('/mobile/club-logo.png'));
  assert.ok(!paths.includes('/playerx/*'));
});

test('school intro, sign-in, the club link and the restricted manager header render their own artwork', async () => {
  const hooks = registerHooks({
    resolve(specifier, context, next) {
      if (specifier === '$app/state') {
        const source = 'export const page = {url: new URL("https://club.example.invalid/admin/playerx")}';
        return { url: 'data:text/javascript,' + encodeURIComponent(source), shortCircuit: true };
      }
      return next(specifier, context);
    },
    load(url, context, next) {
      if (!url.endsWith('.svelte')) return next(url, context);
      const filename = fileURLToPath(url);
      const component = compile(readFileSync(filename, 'utf8'), { filename, generate: 'server' });
      return { format: 'module', source: component.js.code, shortCircuit: true };
    }
  });
  try {
    const { default: Intro } = await import('../src/lib/playerx/PlayerXIntro.svelte');
    const intro = render(Intro, { props: { onfinish() {} } }).body;
    assert.match(intro, /<video\b[^>]*playsinline/);
    assert.doesNotMatch(intro, /<video\b[^>]*\b(?:muted|controls)\b/);
    assert.equal(intro.match(/<button\b/g)?.length, 1);
    assert.match(intro, /<button\b[^>]*>\s*Παράλειψη/);
    const { default: SignIn } = await import('../src/lib/playerx/PlayerXSignIn.svelte');
    const { default: Entry } = await import('../src/lib/playerx/PlayerXEntry.svelte');
    const { default: Panel } = await import('../src/lib/admin/PlayerXPanel.svelte');
    const login = render(SignIn, { props: { club: 'https://club.example.invalid', onLogin() {} } }).body;
    assert.match(login, /src="\/playerx\/wordmark\.webp" alt="PlayerX"/);
    assert.match(login, /ΛΕΥΤΕΡΙΑ FC ACADEMY/);
    for (const role of ['player', 'fan']) {
      const entry = render(Entry, { props: { origin: 'https://school.example.invalid', role } }).body;
      assert.match(entry, /src="\/playerx\/icon\.webp" alt=""/);
      assert.match(entry, /href="https:\/\/school\.example\.invalid\/auth\/start"/);
      assert.doesNotMatch(entry, /playerx-surface/);
    }
    const user = { role: 'school_manager', permissions: ['playerx:read'], organizations: [{ id: 'lefteria_fc_academy' }] };
    const panel = render(Panel, { props: { user, busy: false, onLogout() {}, children() {} } }).body;
    assert.match(panel, /aria-label="PlayerX · Πίνακας σχολής"/);
    assert.match(panel, /src="\/playerx\/wordmark\.webp" alt=""/);
    assert.doesNotMatch(panel, /href="\/admin"/);
  } finally {
    hooks.deregister();
  }
});
