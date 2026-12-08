import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const read=(relative)=>readFileSync(new URL('../src/lib/admin/'+relative,import.meta.url),'utf8');

test('admin uses the shared club palette and readable workspace typography',()=>{
  const css=read('admin.css');
  const club=readFileSync(new URL('../src/routes/app.css',import.meta.url),'utf8');
  assert.match(club,/--club-font-body: 'Fira Sans',/);
  assert.match(club,/--club-font-display: 'Fira Sans Extra Condensed',/);
  assert.match(css,/--admin-ink:\s*var\(--club-ink,#080808\)/);
  assert.match(css,/--admin-text:\s*var\(--club-paper,#ffffff\)/);
  assert.match(css,/--admin-gold:\s*var\(--club-accent,#f6bb38\)/);
  assert.match(css,/--admin-nav-width:\s*clamp\(/);
  assert.match(css,/prefers-reduced-motion/);
  assert.match(css,/prefers-contrast/);
});

test('admin visual refinements do not alter real role permissions or navigation',()=>{
  const frame=read('AdminFrame.svelte');
  assert.match(read('module-catalog.ts'),/canReadClub\(user\)/);
  assert.match(frame,/adminSectionsFor\(user\)/);
  assert.match(frame,/data-testid="admin-logout"/);
  assert.match(frame,/href="\/admin\/settings"/);
  const settings=readFileSync(new URL('../src/routes/admin/settings/+page.svelte',import.meta.url),'utf8');
  assert.match(settings,/id="website-settings"/);
  assert.match(settings,/href="\/admin\/club"/);
  assert.match(frame,/src="\/mobile\/club-logo.png"/);
  assert.match(frame,/id="admin-main"/);
});
