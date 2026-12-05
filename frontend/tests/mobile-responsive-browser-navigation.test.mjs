import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {MOBILE_ROLE_DEFINITIONS,allowedTabs,primaryTabs,desktopSecondaryTabs} from '../src/lib/mobile/navigation.ts';
test('desktop secondary navigation is exactly the active role allowlist minus primary and header actions',()=>{
 for(const role of Object.keys(MOBILE_ROLE_DEFINITIONS)){
  const extra=desktopSecondaryTabs(role);
  assert.deepEqual(extra,allowedTabs(role).filter(tab=>!primaryTabs(role).includes(tab)&&tab!=='profile'&&tab!=='notifications'));
  assert.equal(new Set(extra).size,extra.length);
 }
});
test('desktop browser uses a full-width grid with one navigation landmark and compact bottom bar',()=>{
 const shell=readFileSync(new URL('../src/lib/mobile/components/MobileShell.svelte',import.meta.url),'utf8');
 const css=readFileSync(new URL('../src/lib/mobile/components/mobile-theme.css',import.meta.url),'utf8');
 assert.equal((shell.match(/<nav /g)||[]).length,1);
 assert.match(shell,/desktopSecondaryTabs\(role\)/);
 assert.match(shell,/\.desktop-extra-nav \{ display:none; \}/);
 assert.match(css,/@media\(min-width:1024px\)/);
 assert.match(css,/grid-template-columns:var\(--lf-browser-nav-width\) minmax\(0,1fr\)/);
 assert.doesNotMatch(css,/max-width: 1280px/);
 for(const role of ['fan','player'])assert.ok(primaryTabs(role).includes('more'));
});
