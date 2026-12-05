import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = (path) => readFileSync(new URL('../src/lib/' + path, import.meta.url), 'utf8');

test('public navigation points to the shop and keeps the basket distinct', async () => {
  const navigation = read('public/PublicNavigation.svelte');
  const { publicNavigation } = await import('../src/lib/public/navigation.ts');
  const shop = publicNavigation.find(item => item.id === 'shop');
  assert.equal(shop?.path, '/shop');
  assert.match(navigation, /href="\/cart"[^\n]*data-testid="public-cart-link"/);
});

test('admin differentiates public website from authenticated member app', () => {
  const admin = read('admin/AdminFrame.svelte');
  assert.match(admin, /href="\/" aria-label="Δημόσια ιστοσελίδα"/);
  assert.match(admin, /href="\/app" aria-label="Εφαρμογή μελών"/);
  assert.match(admin, /adminSectionsFor\(user\)/);
  assert.doesNotMatch(admin, /data-testid="admin-header-organization"/);
  assert.match(admin, /data-testid="admin-logout"/);
});

test('mobile role menu can be dismissed by tapping outside without changing identity', () => {
  const shell = read('mobile/components/MobileShell.svelte');
  assert.match(shell, /<svelte:window onpointerdown=\{dismissRoles\}/);
  assert.match(shell, /roleMenu\?\.contains\(target\) \|\| roleTrigger\?\.contains\(target\)/);
  assert.match(shell, /roleMenuOpen = false;/);
  assert.match(shell, /onRoleChange\(option\)/);
});
