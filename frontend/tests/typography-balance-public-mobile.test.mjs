import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';

const file = path => readFileSync(new URL('../src/' + path, import.meta.url), 'utf8');

test('public and app templates retain their functional content under the new layout', () => {
  const academy = file('routes/academy/+page.svelte');
  const team = file('routes/team/+page.svelte');
  const published = file('routes/pages/[slug]/+page.svelte');
  const login = file('lib/mobile/components/MobileLogin.svelte');
  const shell = file('lib/mobile/components/MobileShell.svelte');
  for (const [filename, source] of [
    ['academy/+page.svelte', academy],
    ['team/+page.svelte', team],
    ['pages/[slug]/+page.svelte', published],
    ['MobileLogin.svelte', login],
    ['MobileShell.svelte', shell]
  ]) {
    assert.ok(compile(source, { filename, generate: 'server' }).js.code.length > 100, filename);
  }
  assert.match(academy, /buildAcademyTerritoryDirectory/);
  assert.match(team, /<PublicShell/);
  assert.match(published, /<WebsitePageBlocks/);
  assert.match(login, /onVerifyOtp/);
});

test('native pages retain published type controls and the PWA keeps a safe area', () => {
  const published = file('routes/pages/[slug]/+page.svelte');
  const mobile = file('lib/mobile/components/mobile-theme.css');
  const shell = file('lib/mobile/components/MobileShell.svelte');
  assert.match(published, /var\(--lf-h1-family/);
  assert.match(published, /var\(--lf-h1-desktop/);
  assert.match(published, /var\(--lf-h1-mobile/);
  assert.match(mobile, /--lf-body:\s*var\(--club-font-body\)/);
  assert.match(mobile, /--lf-heading:\s*var\(--club-font-display\)/);
  assert.match(shell, /safe-area-inset-bottom/);
  assert.match(shell, /selectedPrimaryTab === tab/);
});
