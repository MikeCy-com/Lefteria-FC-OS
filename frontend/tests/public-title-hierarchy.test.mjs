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
  const h1 = css.split(scope + 'h1 {')[1]?.split('}')[0];
  assert.match(h1, /font-size: var\(--public-title-size\) !important;/);
  assert.match(h1, /line-height: 1\.06 !important;/);
  const section = css.split(scope + ':is(').find(rule => rule.includes(') h2 {'));
  assert.match(section, /\.news-feature-copy, \.academy-section-heading, \.public-section-heading, \.section-heading, \.store-section-heading\s*\) h2 \{\s*font-size: var\(--public-section-title-size\);\s*line-height: 1\.12;/);
  // Compact controls and cards keep local heading sizes unless their owner
  // has explicitly published a global scale.
  assert.doesNotMatch(css, /\.public-main h[234]\b/);
  const published = read('lib/public/global-design.css');
  for (const level of ['h1', 'h2', 'h3', 'h4']) {
    for (const viewport of ['desktop', 'mobile']) {
      const selector = '.public-site[data-global-design="true"] .public-main ' + level + '{';
      const sheet = viewport === 'mobile' ? published.split('@media(max-width:767px){')[1] : published;
      const rule = sheet.split(selector)[1]?.split('}')[0];
      if (viewport === 'desktop') assert.ok(rule.includes('line-height:var(--lf-' + level + '-line)!important'));
      assert.ok(rule.includes('font-size:var(--lf-' + level + '-' + viewport + ')!important'),
        'Use the published ' + level + ' size directly on ' + viewport);
    }
  }
});

test('native pages and editorial headings keep one responsive hierarchy with scalable Greek text', () => {
  const defaults = read('lib/public/public.css');
  assert.match(defaults, /--public-title-size: var\(--club-title-size\)/);
  assert.match(defaults, /--public-section-title-size: var\(--club-section-size\)/);
  for (const skin of ['club-polish', 'club-site', 'ui-refresh']) {
    assert.doesNotMatch(read('lib/public/' + skin + '.css'), /--public-(section-)?title-size\s*:/, skin);
  }
  assert.match(css, /--public-title-size: clamp\(2rem, 1\.5rem \+ 1\.9vw, 3\.5rem\)/);
  assert.match(css, /--public-section-title-size: clamp\(1\.5rem, 1\.2rem \+ 1\.1vw, 2\.5rem\)/);
  const heroes = /\.club-hero-copy, \.academy-intro, \.team-heading:not\(\.team-secondary-page\)\s*\) \{\s*--public-title-size: ([^;]+);/;
  const [desktop, mobile] = css.split('@media (max-width:767px)');
  assert.equal(desktop.match(heroes)?.[1], 'clamp(2.875rem, 5vw, 5.75rem)');
  assert.equal(mobile.match(heroes)?.[1], 'clamp(2rem, 10.25vw, 4rem)');
  assert.match(css, /\[data-section-title\] \{[^}]*font:\s*700 var\(--public-section-title-size\)\/1\.12 var\(--club-font-display\)/);
  assert.match(css, /:is\(h1,\s*h2,\s*h3,\s*h4\) \{[^}]*overflow-wrap: anywhere/);
  assert.doesNotMatch(css, /white-space:\s*nowrap|line-clamp|overflow:\s*hidden/);
  const tokens = read('routes/app.css');
  for (const token of ['--club-title-size', '--club-section-size', '--club-subheading-size', '--club-heading-line']) {
    assert.ok(tokens.includes(token + ':'));
  }
});
