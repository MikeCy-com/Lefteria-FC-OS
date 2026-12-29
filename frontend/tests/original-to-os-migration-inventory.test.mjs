import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';

const original = JSON.parse(readFileSync(new URL('../../docs/parity/original-admin-functionality-map.json', import.meta.url),'utf8'));
const home = readFileSync(new URL('../src/lib/public/HomeHero.svelte',import.meta.url),'utf8');
const admin = readFileSync(new URL('../src/lib/admin/admin.css',import.meta.url),'utf8');
const adminShell = readFileSync(new URL('../src/lib/admin/admin-shell.css',import.meta.url),'utf8');
const mobile = readFileSync(new URL('../src/lib/mobile/components/MobileShell.svelte',import.meta.url),'utf8');

test('source admin action inventory accounts for all 58 nonheading original actions', () => {
  assert.equal(original.source_repository,'MikeCy-com/Lefteria-FC');
  assert.equal(original.features.length,58);
  assert.equal(new Set(original.features.map(x=>x.source_id)).size,58);
  assert.ok(original.features.every(x=>x.owner&&x.phase&&x.acceptance_gap&&x.status));
  assert.ok(original.features.filter(x=>x.phase==='mvp').length>=25);
  assert.ok(original.features.some(x=>x.source_id==='livescore'&&!x.href));
  assert.ok(original.features.some(x=>x.source_id==='polls'&&!x.href));
  assert.ok(original.features.some(x=>x.source_id==='drills'&&!x.href));
  assert.ok(original.features.some(x=>x.source_id==='settings_stripe'&&x.phase==='later'));
  const academy = original.features.find(x=>x.source_id==='academy_opponents');
  assert.equal(academy.owner,'academy');
  assert.match(academy.acceptance_gap,/city-level/);
  assert.ok(original.deployment_rule.includes('NEVER touch legacy production'));
});

test('homepage keeps a fixture slot alongside club information', () => {
  assert.match(home, /club-hero-copy/);
  assert.match(home, /[Ff]ixture/);
});

test('admin work areas use a keyboard focus treatment and compact navigation control', () => {
  assert.match(admin,/focus-visible/);
  assert.match(adminShell,/\.admin-navigation-toggle[^}]*display:\s*inline-flex/);
});

test('member app shell displays the active role and keeps role selection at sign-in', () => {
  assert.match(mobile,/ROLE_NAMES\[role\]/);
  assert.doesNotMatch(mobile,/role-switcher|onRoleChange/);
  assert.match(mobile,/data-testid="bottom-nav"/);
  assert.match(mobile,/aria-current=\{selectedPrimaryTab === tab/);
});
