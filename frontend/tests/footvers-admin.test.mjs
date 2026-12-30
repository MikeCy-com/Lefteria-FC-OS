import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { canOperateFootVers } from '../src/lib/admin/permissions.ts';
import { adminSectionsFor } from '../src/lib/admin/module-catalog.ts';
import { workspaceDirectoryFor } from '../src/lib/admin/workspace-directory.ts';
import { adminRoleActions } from '../src/lib/admin/admin-role-workflows.ts';
import { moderationRoute } from '../src/lib/admin/footvers-routes.ts';
import { isPrivateIndexPath } from '../src/lib/server/indexing-policy.ts';

const actor = (role,permissions,organization='lefteria_fc')=>({
  role,permissions,organizations:[{id:organization,name:organization}]
});
const source = path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

test('only the authorized founder super admin sees FootVers financial records inside the OS',()=>{
  const visible = actor('super_admin',['*:*']);
  const links = user=>workspaceDirectoryFor(user).flatMap(area=>area.links
    .filter(link=>link.href.includes('footvers') || link.href==='/admin/social')
    .map(link=>[area.id,link.href]));
  assert.deepEqual(links(visible),[['finance','/admin/footvers']]);
  assert.equal(canOperateFootVers(visible),true);
  for(const user of [
    actor('super_admin',['*:*'],'lefteria_fc_academy'),
    actor('super_admin',[]),
    actor('manager',['*:*']),
    actor('accountant',['finance:*']),
    actor('marketing',['footvers:*'])
  ]) {
    assert.equal(canOperateFootVers(user),false);
    assert.deepEqual(links(user),[]);
  }
});

test('FootVers-only staff land on a separate console with no OS actions',()=>{
  const dedicated=actor('footvers_manager',['footvers:*']);
  assert.equal(canOperateFootVers(dedicated),true);
  assert.deepEqual(adminSectionsFor(dedicated),[]);
  assert.deepEqual(workspaceDirectoryFor(dedicated),[]);
  assert.deepEqual(adminRoleActions(dedicated),[]);
  assert.equal(canOperateFootVers(actor('footvers_manager',['footvers:*'],'lefteria_fc_academy')),false);
  assert.equal(canOperateFootVers(actor('footvers_manager',[])),false);
  assert.equal(isPrivateIndexPath('/footvers-admin'),true);
  assert.equal(isPrivateIndexPath('/footvers-admin/__data.json'),true);
  const consolePage=source('routes/footvers-admin/+page.svelte');
  assert.match(consolePage,/canOperateFootVers\(user\)/);
  assert.match(consolePage,/createAdminAuthController\(/);
  assert.doesNotMatch(consolePage,/AdminFrame|FootVersFinance|localStorage|sessionStorage/);
  assert.match(source('routes/admin/+page.svelte'),/goto\('\/footvers-admin'/);
  assert.match(source('routes/admin/social/+page.svelte'),/\/footvers-admin\?section=members/);
});

test('OS and staff routes do not preload or mix social and financial requests',()=>{
  const summary=source('routes/admin/footvers/+page.svelte');
  assert.match(summary,/role === 'super_admin'/);
  assert.match(summary,/FootVersFinance/);
  assert.doesNotMatch(summary,/FootVersConsole|AdminFanNetworkReview/);
  const paths=component=>new Set([...source('lib/admin/'+component+'.svelte').matchAll(/api\.(?:PUT|GET|POST)\('([^']+)'/gu)].map(match=>match[1]));
  assert.deepEqual(paths('FootVersFinance'),new Set(['/api/admin/footvers/finance']));
  assert.deepEqual(paths('FootVersOfficialPages'),new Set(['/api/admin/footvers/pages']));
  assert.equal(paths('FootVersConsole').has('/api/admin/footvers/finance'),false);
  assert.equal(moderationRoute('/api/admin/social/fan-content/posts?state=pending',true),
    '/api/admin/footvers/moderation/posts?state=pending&organization_id=lefteria_fc');
  assert.throws(()=>moderationRoute('/api/admin/users',true));
});

test('staff with optional SMS verification can continue or return to password sign-in',()=>{
  const page = source('routes/footvers-admin/+page.svelte');
  assert.ok(page.includes("$auth.status === 'sms'"));
  assert.match(page, /onsubmit=\{confirmSms\}/);
  assert.match(page, /<VerificationCode id="fv-sms"[^>]+bind:value=\{smsCode\}/);
  assert.match(source('lib/ui/VerificationCode.svelte'), /autocomplete="one-time-code"/);
  assert.ok(page.includes("smsCode = '';\n    if (await auth.verifySms(code))"));
  assert.ok(page.includes("smsCode = ''; auth.cancelSms()"));
  assert.doesNotMatch(page, /challenge_token|localStorage|sessionStorage/);
});
