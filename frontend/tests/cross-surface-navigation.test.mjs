import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = (path) => readFileSync(new URL('../src/lib/' + path, import.meta.url), 'utf8');

test('public navigation distinguishes the ticket and merchandise catalogs', async () => {
  const navigation = read('public/PublicNavigation.svelte');
  const { publicNavigation } = await import('../src/lib/public/navigation.ts');
  const shop = publicNavigation.find(item => item.id === 'shop');
  assert.equal(shop?.path, '/shop');
  assert.match(navigation, /href="\/shop\?tab=merchandise"[^\n]*aria-label="Ρουχισμός και προϊόντα"[^\n]*data-testid="public-cart-link"/);
  assert.match(navigation, /href="\/shop\?tab=merchandise"[^\n]*data-testid="public-menu-cart">Ρουχισμός και προϊόντα/);
  assert.match(navigation, /href="\/shop"[^\n]*data-testid="stadium-ticket-shortcut">Εισιτήρια/);
});

test('admin header reserves space for staff alerts and system health', () => {
  const admin = read('admin/AdminFrame.svelte');
  const header = admin.match(/<header class="admin-header">[\s\S]*?<\/header>/)?.[0];
  assert.ok(header);
  assert.doesNotMatch(header, /href="\/(?:app)?"/);
  assert.match(header, /<AdminInboxBell/);
  assert.match(header, /<AdminHealthCenter/);
  assert.match(admin, /adminSectionsFor\(user\)/);
  assert.doesNotMatch(admin, /data-testid="admin-header-organization"/);
  assert.match(admin, /data-testid="admin-logout"/);
});

test('the club drawer closes on an outside tap without exposing an identity switch', () => {
  const shell = read('mobile/components/MobileShell.svelte');
  assert.match(shell, /menuDialog\.showModal\(\)/);
  assert.match(shell, /if \(event\.target === menuDialog\) closeMenu\(\)/);
  assert.match(shell, /onclose=\{\(\) => \{ menuOpen = false; menuQuery = '';/);
  assert.doesNotMatch(shell, /onRoleChange|role-switcher|switch-role-/);
});
