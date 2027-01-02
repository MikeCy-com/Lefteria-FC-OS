import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';

const read = path=>readFileSync(new URL('../src/lib/admin/'+path,import.meta.url),'utf8');
const css=read('admin-shell.css');
const frame=read('AdminFrame.svelte');
test('admin navigation distinguishes work areas and tools and permits multiline labels',()=>{
  assert.match(css,/\.admin-sidebar :is\(\.admin-nav-category, \.admin-nav-home, \.admin-nav-settings-home\)[\s\S]*?min-height: 44px[\s\S]*?font: 550 \.9375rem\/1\.35 var\(--admin-display\)/);
  assert.match(css,/\.admin-nav-links a \{[\s\S]*?min-height: 44px[\s\S]*?font: 450 \.875rem\/1\.4 var\(--admin-display\)/);
  assert.match(css,/overflow-wrap:\s*anywhere/);
});

test('native one-level category disclosures expose keyboard focus and selected-page contrast',()=>{
  assert.ok(compile(frame,{filename:'AdminFrame.svelte',generate:'server'}).js.code.length>100);
  assert.match(frame,/\{#each domains as domain \(domain.id\)\}\s*<details class="admin-nav-disclosure"/);
  assert.match(frame,/data-workspace-domain=\{domain.id\}/);
  assert.match(frame,/<details class="admin-nav-disclosure"/);
  assert.match(frame,/<summary class="admin-nav-category"/);
  assert.match(css,/\.admin-nav-disclosure:not\(\[open\]\) > \.admin-nav-links/);
  assert.match(css,/\.admin-sidebar :is\(\.admin-nav-category, a\):focus-visible/);
  assert.match(css,/outline:\s*2px solid var\(--admin-accent\)/);
  assert.match(css,/\.admin-sidebar a\[aria-current='page'\][^{]*\{[^}]*box-shadow:\s*inset 3px 0 var\(--admin-gold\);[^}]*color:\s*var\(--admin-gold\)/);
  assert.match(read('admin.css'),/@media \(prefers-contrast: more\)/);
  assert.match(frame,/aria-label="Διαχείριση συλλόγου"/);
  assert.match(frame,/class="admin-skip" href=\{zevAllowed&&active==='account'\?overviewHref\+'#admin-main':'#admin-main'\}/);
  assert.match(frame,/<main [^>]*id="admin-main" tabindex="-1"/);
  assert.match(frame,/aria-current=\{active==='account'/);
});

test('narrow admin navigation uses a labelled modal drawer and the shared role-scoped menu',()=>{
  assert.match(frame,/aria-haspopup="dialog" aria-controls="admin-navigation" aria-expanded=\{navigationOpen\}/);
  assert.match(frame,/<dialog id="admin-navigation"[^>]*aria-labelledby="admin-drawer-title"/);
  assert.match(frame,/drawer\.showModal\(\)/);
  assert.match(frame,/lockPageScroll\(document\)/);
  // The drawer and the two mutually exclusive desktop role branches use the
  // same menu. Only authorized desktop users receive the Catreen dock rail.
  assert.equal((frame.match(/\{@render workspaceNavigation\(\)\}/g)||[]).length,3);
  assert.match(frame,/\{#if zevAllowed\}\s*<div class="admin-navigation-rail">\{@render workspaceNavigation\(\)\}<ZevMini\/><\/div>\s*\{:else\}\{@render workspaceNavigation\(\)\}\{\/if\}/);
  assert.match(css,/@media \(max-width: 1023px\)/);
  assert.match(css,/\.admin-drawer::backdrop/);
  assert.match(css,/width:\s*min\(18rem, 85vw\)/);
  assert.match(css,/prefers-reduced-motion: no-preference/);
  assert.match(css,/scrollbar-width:\s*thin/);
});

test('visibility remains driven only by live modules, verified roles and organizations',()=>{
  for(const check of [
    'adminSectionsFor(user)',"module.status==='live'","liveIds.has('groups')",
    'workspaceDirectoryFor(user)',"liveIds.has('products')",'canViewFirstTeamTrials(user)'
  ]) assert.ok(frame.includes(check),check);
  const account={id:'fixture',username:'fixture',name:'Fixture',role:'super_admin',permissions:['*:*'],organizations:[{id:'lefteria_fc',name:'Club'},{id:'lefteria_fc_academy',name:'Academy'}]};
  const directory=workspaceDirectoryFor(account);
  for(const id of ['pages','news','announcements','sponsors','hub_subscriptions'])
    assert.ok(directory.flatMap(area=>area.links).some(link=>link.id===id),id);
  assert.deepEqual(workspaceDirectoryFor({...account,organizations:[]}),[]);
  assert.match(read('workspace-directory.ts'),/m.status==='live'&&m.href/);
  for(const id of ['admin-news-link','admin-announcements-link','admin-payabl-link',
    'admin-groups-link','admin-territories-link','admin-hub-subscriptions-link',
    'admin-settings-link'])assert.ok(frame.includes(id),id);
  assert.doesNotMatch(frame,/href="\/admin\/(?:evaluations|documents|matches)"/);
  const assigned=frame.match(/\{#if academyCoachTools\}([\s\S]*?)\{\/if\}/)?.[1]??'';
  assert.match(assigned,/href="\/admin\/schedule"/);
  assert.match(assigned,/href="\/admin\/attendance"/);
});
