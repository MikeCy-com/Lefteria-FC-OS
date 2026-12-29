import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');

test('Original club-site source font stack is self-hosted and scoped to public pages only',()=>{
  const css=read('frontend/src/lib/public/public.css');
  const fonts=read('frontend/src/lib/public/fonts.ts');
  const admin=read('frontend/src/lib/admin/admin.css');
  const direction=read('docs/implementation/editorial-ui-direction.md');
  assert.match(fonts,/@fontsource\/manrope\/400\.css/);
  assert.match(fonts,/@fontsource\/manrope\/700\.css/);
  assert.match(css,/\.public-site, \.public-dialog \{[^\n]*font-family:var\(--club-font-body\)/);
  assert.match(css,/\.public-site input:not\(\[type="checkbox"\]\)/);
  assert.match(css,/\.public-site \.catalog-heading h1,/);
  assert.match(css,/\[data-testid="academy-groups-hero"\] h1/);
  assert.match(css,/--public-title-size: var\(--club-title-size\)/);
  assert.match(css,/@media\(max-width:650px\)/);
  assert.match(css,/--public-section-title-size: var\(--club-section-size\)/);
  assert.match(admin,/\.admin-app/);
  assert.doesNotMatch(css,/^body\s*\{[^}]*font-family:Manrope/m);
  assert.match(direction,/Current visual authority: the live Lefteria FC website/);
  assert.match(direction,/black, gold and white/);
  assert.match(direction,/Juventus is inspiration for refinement and motion only/);
});

test('Chromium captures include Academy group view and check true computed typography',()=>{
  const script=read('frontend/scripts/ui-visual-audit.mjs');
  const groups=read('frontend/src/routes/academy/groups/+page.svelte');
  assert.match(groups,/data-testid="academy-groups-hero"/);
  assert.match(script,/name:'academy-groups-unavailable', path:'\/academy\/groups', expectedStatus:503/);
  assert.match(script,/getComputedStyle\(root\)\.fontFamily/);
  assert.match(script,/publicFont\.family\.replace\(/);
  assert.ok(script.includes('nativeTitleSize(route.name,viewport.width)'));
  assert.ok(script.includes('width <= 767 ? Math.min(64, Math.max(32, .1025 * width))'));
  assert.ok(script.includes('Math.min(92, Math.max(46, .05 * width))'));
  assert.ok(script.includes('Math.min(72, Math.max(36, 24 + .028 * width))'));
  assert.ok(script.includes('Math.min(56, Math.max(32, 24 + .019 * width))'));
  assert.match(script,/Math\.abs\(publicFont\.headlineSize - expected\) > \.1/);
  assert.match(script,/results\.push\([^\n]*publicFont/);
  assert.doesNotMatch(script,/https:\/\/lefteriafc\.cy.*page\.goto/);
});
