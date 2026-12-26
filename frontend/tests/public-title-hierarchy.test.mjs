import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = path => readFileSync(new URL('../src/' + path, import.meta.url), 'utf8');
const css = read('lib/public/public-section-type.css');
const shell = read('lib/public/PublicShell.svelte');

test('public heading defaults stay inside the public content and respect published type controls', () => {
  const scale = shell.indexOf("import './public-section-type.css'");
  for (const sheet of ['global-design', 'club-site', 'public-desktop-frame']) {
    assert.ok(scale > shell.indexOf("import './" + sheet + ".css'"));
  }
  assert.doesNotMatch(css, /\.public-footer|\.public-header|\.admin-app|\.lf-mobile-theme/);
  const scope = '.public-site[data-experience="club"]:not([data-global-design="true"]) .public-main ';
  for (const [level, token] of [
    ['h1', '--public-title-size'],
    ['h2', '--public-section-title-size'],
    ['h3:not([data-section-title])', '--club-section-size'],
    ['h4:not([data-section-title])', '--club-subheading-size']
  ]) {
    const rule = css.split(scope + level + ' {')[1]?.split('}')[0];
    assert.ok(rule?.includes('font-size: var(' + token + ')'), level);
    assert.ok(rule.includes('line-height: var(--club-heading-line)'), level);
  }
  const published = read('lib/public/global-design.css');
  for (const level of ['h1', 'h2', 'h3', 'h4']) {
    assert.ok(published.includes('var(--lf-' + level + '-desktop)'));
    assert.ok(published.includes('var(--lf-' + level + '-mobile)'));
  }
});

test('native pages and editorial headings keep one responsive hierarchy with scalable Greek text', () => {
  assert.match(css, /--public-title-size: clamp\(1\.75rem, 1\.25rem \+ 1\.5vw, 2\.5rem\)/);
  assert.match(css, /--public-section-title-size: clamp\(1\.375rem, 2\.4vw, 2rem\)/);
  assert.match(css, /\[data-section-title\] \{[^}]*font: 700 var\(--public-section-title-size\)\/var\(--club-heading-line\)/);
  assert.match(css, /:is\(h1, h2, h3, h4\) \{[^}]*overflow-wrap: anywhere/);
  assert.doesNotMatch(css, /white-space:\s*nowrap|line-clamp|overflow:\s*hidden/);
  const tokens = read('routes/app.css');
  for (const token of ['--club-section-size', '--club-subheading-size', '--club-heading-line']) {
    assert.ok(tokens.includes(token + ':'));
  }
});
