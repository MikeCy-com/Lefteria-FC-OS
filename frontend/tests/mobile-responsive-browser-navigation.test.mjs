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
 assert.equal((shell.match(/<nav /g)||[]).length,1);
 assert.match(shell,/desktopSecondaryTabs\(role\)/);
 assert.match(shell,/\.desktop-extra-nav[^\n]*\{\s*display:none/);
 assert.match(shell,/\.bottom-nav\s*\{[^}]*position:fixed/);
 assert.match(shell,/@media\(min-width:1024px\)[\s\S]*?\.bottom-nav\s*\{[^}]*position:sticky/);
 assert.match(shell,/grid-template-columns:220px minmax\(0,1fr\)/);
 assert.match(shell,/\.mobile-content\s*\{[^}]*width:100%;[^}]*min-width:0/);
 for(const role of ['fan','player','parent'])assert.ok(desktopSecondaryTabs(role).includes('more'));
});

test('compact app drawer and desktop rail share the same role-scoped destinations and brand',()=>{
 const shell=readFileSync(new URL('../src/lib/mobile/components/MobileShell.svelte',import.meta.url),'utf8');
 const drawer=shell.match(/<dialog class="app-drawer"[\s\S]*?<\/dialog>/)?.[0];
 const rail=shell.match(/<nav class="bottom-nav"[\s\S]*?<\/nav>/)?.[0];
 assert.ok(drawer && rail);
 assert.match(shell,/aria-haspopup="dialog" aria-expanded=\{menuOpen\}/);
 assert.match(shell,/menuDialog\?\.showModal\(\)/);
 assert.match(drawer,/event\.key === 'Escape'.*closeMenu\(\)/);
 for(const [surface,compact] of [[drawer,true],[rail,false]]){
  assert.ok(surface.includes('{@render railBrand()}'));
  assert.ok(surface.indexOf('{@render railBrand()}') < surface.indexOf('{#each tabs as tab'));
  assert.ok(surface.includes(`{@render primaryItem(tab, ${compact})}`));
  assert.ok(surface.includes(`{@render sections(${compact})}`));
 }
 assert.match(shell,/\{#snippet sections\(compact: boolean\)\}[\s\S]+?\{#each desktopTabs as tab/);
 assert.match(shell,/\.bottom-nav \{ position:sticky;[^}]*height:100dvh;[^}]*overflow:auto;/);
});

test('menu search uses visible role labels, clears on Escape, and never opens an ambiguous destination',()=>{
 const shell=readFileSync(new URL('../src/lib/mobile/components/MobileShell.svelte',import.meta.url),'utf8');
 assert.match(shell,/\[\.\.\.tabs, \.\.\.desktopTabs\]\.filter\(tab => normalizedLabel\(menuLabel\(tab\)\)/);
 assert.match(shell,/\{@render filterMenu\(true\)\}/);
 assert.match(shell,/\{@render filterMenu\(false\)\}/);
 assert.match(shell,/event\.key === 'Escape' && menuQuery[\s\S]*?event\.stopPropagation\(\);\s*menuQuery = ''/);
 assert.match(shell,/event\.key === 'Enter' && menuFilter && matches\.length === 1 && !busy/);
 assert.doesNotMatch(shell,/\b(?:fetch|localStorage|sessionStorage)\b/);
});
