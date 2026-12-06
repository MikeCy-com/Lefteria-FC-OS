import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const file = path => readFileSync(new URL('../src/' + path, import.meta.url), 'utf8');

test('public display typography responds to published settings and retains body scale', () => {
  const publicBase = file('lib/public/public.css');
  const clubSite = file('lib/public/club-site.css');
  const globalDesign = file('lib/public/global-design.css');
  assert.match(publicBase, /font-size:16px;line-height:1\.6/);
  assert.match(clubSite, /var\(--lf-h1-family/);
  assert.match(globalDesign, /var\(--lf-h1-desktop/);
  assert.match(globalDesign, /var\(--lf-h1-mobile/);
});

test('member app has readable touch targets and avoids zooming form inputs on touch devices', () => {
  const mobile = file('lib/mobile/components/mobile-theme.css');
  assert.match(mobile, /--lf-type-body:\s*(?:1[3-9]|2[0-4])px/);
  assert.match(mobile, /--lf-type-label:\s*(?:1[2-9]|2[0-4])px/);
  assert.match(mobile, /min-height:\s*44px/);
  assert.match(mobile, /\(pointer:\s*coarse\)/);
  assert.match(mobile, /font-size:\s*max\(16px,\s*1rem\)/);
});
