import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';

const read = path=>readFileSync(new URL('../src/lib/admin/'+path,import.meta.url),'utf8');
const css=read('admin-shell.css');
const frame=read('AdminFrame.svelte');
test('admin navigation distinguishes work areas and tools and permits multiline labels',()=>{
  assert.match(css,/\.admin-sidebar :is\(\.admin-nav-category, \.admin-nav-home, \.admin-nav-settings-home\)[\s\S]*?min-height: 44px[\s\S]*?font: 600 \.875rem\/1\.25 var\(--admin-type\)/);
  assert.match(css,/\.admin-nav-links a \{[\s\S]*?min-height: 44px[\s\S]*?font-size: \.8125rem/);
  assert.match(css,/overflow-wrap:\s*anywhere/);
});

test('native one-level category disclosures expose keyboard focus and selected-page contrast',()=>{
  assert.ok(compile(frame,{filename:'AdminFrame.svelte',generate:'server'}).js.code.length>100);
  assert.equal((frame.match(/class="admin-nav-disclosure"/g)||[]).length,8);
  assert.match(frame,/<details class="admin-nav-disclosure"/);
  assert.match(frame,/<summary class="admin-nav-category"/);
  assert.match(css,/\.admin-nav-disclosure:not\(\[open\]\) > \.admin-nav-links/);
  assert.match(css,/\.admin-sidebar :is\(\.admin-nav-category, a\):focus-visible/);
  assert.match(css,/outline:\s*2px solid var\(--admin-accent\)/);
  assert.match(css,/\.admin-sidebar a\[aria-current='page'\][^{]*\{[^}]*box-shadow:\s*inset 3px 0 var\(--admin-gold\);[^}]*color:\s*var\(--admin-gold\)/);
  assert.match(read('admin.css'),/@media \(prefers-contrast: more\)/);
  assert.match(frame,/aria-label="Διαχείριση συλλόγου"/);
  assert.match(frame,/href="#admin-main"/);
  assert.match(frame,/aria-current=\{active==='account'/);
});

test('phone admin navigation is a toggled bounded menu with a single column on narrow devices',()=>{
  assert.match(frame,/aria-controls="admin-navigation" aria-expanded=\{navigationOpen\}/);
  assert.match(frame,/id="admin-navigation" data-navigation-open=\{navigationOpen\}/);
  assert.match(css,/@media \(max-width: 760px\)/);
  assert.match(css,/max-height:\s*min\(72dvh, 550px\)/);
  assert.match(css,/\.admin-sidebar\[data-navigation-open='false'\] \{ display:\s*none/);
  assert.match(css,/grid-template-columns:\s*minmax\(0, 1fr\)/);
  assert.match(css,/scrollbar-width:\s*thin/);
});

test('visibility remains driven only by live modules, verified roles and organizations',()=>{
  for(const check of [
    'adminSectionsFor(user)',"module.status==='live'","liveIds.has('groups')",
    "liveIds.has('pages')","liveIds.has('news')","liveIds.has('announcements')",
    "liveIds.has('products')","liveIds.has('sponsors')",'canViewFirstTeamTrials(user)'
  ]) assert.ok(frame.includes(check),check);
  for(const id of ['admin-news-link','admin-announcements-link','admin-payabl-link',
    'admin-groups-link','admin-territories-link','admin-hub-subscriptions-link',
    'admin-settings-link'])assert.ok(frame.includes(id),id);
  assert.doesNotMatch(frame,/href="\/admin\/(?:evaluations|documents|matches)"/);
  const assigned=frame.match(/\{#if academyCoachTools\}([\s\S]*?)\{\/if\}/)?.[1]??'';
  assert.match(assigned,/href="\/admin\/schedule"/);
  assert.match(assigned,/href="\/admin\/attendance"/);
});
