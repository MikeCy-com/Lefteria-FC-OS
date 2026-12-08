import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
const read = path => readFileSync(new URL('../src/' + path, import.meta.url), 'utf8');

test('public and mobile accessibility rules load from shared app shell', () => {
  const layout = read('routes/+layout.svelte');
  const css = read('lib/accessibility.css');
  assert.match(layout, /import '\.\.\/lib\/accessibility\.css'/);
  assert.match(css, /prefers-reduced-motion: reduce/);
  assert.match(css, /prefers-contrast: more/);
  assert.match(css, /forced-colors: active/);
  assert.match(css, /focus-visible/);
  assert.match(css, /overflow-x: auto/);
  assert.match(css, /scroll-margin-top/);
  assert.match(css, /\.public-site/);
  assert.match(css, /\.lf-mobile-theme/);
  assert.doesNotMatch(css, /(?:^|\n)\s*(?:body|html|button|a)\s*\{/m,
    'Accessibility rules should not globally redesign admin or unrelated routes');
});

test('public and member surfaces retain self-hosted fonts for Greek typography', () => {
  const mobile = read('lib/mobile/components/mobile-theme.css');
  const fonts = read('lib/public/fonts.ts');
  assert.match(mobile, /--lf-heading:\s*var\(--club-font-display\)/);
  assert.match(fonts, /@fontsource\/fira-sans\//);
  assert.match(fonts, /@fontsource\/fira-sans-extra-condensed\//);
  assert.doesNotMatch(fonts, /fonts\.googleapis/);
});

test('fixture details remain reachable when the mobile venue column is hidden', () => {
  const fixtures = read('lib/public/Fixtures.svelte');
  const publicCss = read('lib/public/public.css');
  assert.ok(publicCss.includes('.fixture-venue{display:none}'));
  assert.ok(fixtures.includes('fixture-mobile-detail-link'));
  assert.ok(read('lib/public/public.css').includes('@media(max-width:767px)'));
  assert.ok(fixtures.includes('fixturePublicLink(fixture)'));
  assert.ok(publicCss.includes('min-height:44px'));
});
