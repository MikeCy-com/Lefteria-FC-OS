import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read=p=>readFileSync(new URL('../../'+p,import.meta.url),'utf8');
const layout=read('frontend/src/routes/admin/+layout.svelte');
const css=read('frontend/src/lib/admin/admin.css');
const frame=read('frontend/src/lib/admin/AdminFrame.svelte');
const login=read('frontend/src/lib/admin/AdminSignIn.svelte');
const navigation=read('frontend/src/lib/admin/module-catalog.ts');

test('the admin design is scoped to the admin application and respects user preferences',()=>{
  assert.match(layout,/import '\.\.\/\.\.\/lib\/admin\/admin\.css';/);
  assert.match(layout,/import '\.\.\/\.\.\/lib\/admin\/admin-shell\.css';/);
  assert.match(layout,/import '\.\.\/\.\.\/lib\/admin\/admin-workspaces\.css';/);
  assert.match(layout,/class="admin-app"/);
  assert.match(css,/\.admin-app \{/);
  assert.match(css,/@media \(max-width: 760px\)/);
  assert.match(css,/@media \(prefers-reduced-motion: reduce\)/);
  assert.match(css,/@media \(prefers-contrast: more\)/);
  assert.doesNotMatch(css,/\.public-site\b|\.mobile-shell\b/);
});

test('admin role, session, menu, and photograph owners remain the original components',()=>{
  assert.match(layout,/createAdminAuthController/);
  assert.match(layout,/controller\.bootstrap\(\)/);
  assert.match(frame,/adminSectionsFor\(user\)/);
  assert.match(frame,/data-testid="admin-logout"/);
  assert.match(frame,/data-testid="admin-profile-menu"/);
  assert.match(frame,/href="\/admin\/settings"/);
  assert.match(frame,/src="\/mobile\/club-logo.png"/);
  assert.match(login,/src="\/club\/sideline-background\.webp"/);
  assert.match(login,/data-testid="admin-login-username"/);
  assert.match(login,/data-testid="admin-login-password"/);
  assert.match(login,/data-testid="admin-login-submit"/);
  assert.match(navigation,/hasAdminPermission\(user\.permissions/);
  assert.match(navigation,/status: 'live' \| 'planned'/);
});
