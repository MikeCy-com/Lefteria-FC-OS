import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { adminSectionsFor } from '../src/lib/admin/module-catalog.ts';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';

const read = relative => readFileSync(new URL('../src/' + relative, import.meta.url), 'utf8');
const page = read('routes/admin/news/+page.svelte');
const backend = readFileSync(new URL(
  '../../backend/src/LefteriaFc.Api/PublicContent/AdminNewsEndpoints.cs', import.meta.url), 'utf8');

test('news CMS retains protected, scoped, real published list with an owner-bound editor', () => {
  assert.ok(page.includes("$auth.status === 'authenticated' && $auth.session"));
  assert.ok(page.includes("hasAdminPermission($auth.session.user.permissions, 'news:read')"));
  assert.ok(page.includes("adminSectionsFor") === false);
  assert.ok(page.includes("credentials: 'same-origin'"));
  assert.ok(page.includes("cache: 'no-store'"));
  assert.ok(page.includes("controller.abort()"));
  assert.ok(page.includes("data-testid=\"admin-news-denied\""));
  assert.ok(page.includes("data-testid=\"admin-news-unavailable\""));
  assert.ok(page.includes("data-testid=\"admin-news-empty\""));
  assert.ok(page.includes("data-testid=\"admin-news-list\""));
  assert.ok(page.includes("verifiedResponse(raw, selected, requestedOffset)"));
  assert.match(page,/AdminNewsEditor/);
  assert.match(page,/hasAdminPermission\(\$auth.session.user.permissions, 'news:write'\)/);
  assert.doesNotMatch(page,/\binnerHTML\b|\{@html\}|method:\s*'POST'|\/api\/public\/news/);
  assert.ok(backend.includes('.RequireAuthorization(WebAdminServices.Policy)'));
  assert.ok(backend.includes('AdminPermissions.Has(session.User.Role, "news:read")'));
  assert.ok(backend.includes('session.User.Organizations.Any(org => org.Id == organization_id)'));
  assert.ok(backend.includes('content.GetNewsAsync(organization_id, token)'));
  assert.match(backend,/articles.MapPut\("", async/);
  assert.match(backend,/UpdateAdminWebsiteNewsArticle/);
  assert.match(backend,/AdminNewsUpdateCommand/);
  assert.match(backend,/RejectDuplicateKeys/);
  assert.doesNotMatch(backend,/\bMapPost\b|\bMapDelete\b/);
});

test('website news appears only for an assigned news reader in the admin menu', () => {
  const session = (permissions, organizations) => ({
    id:'fixture', username:'fixture', name:'Fixture', role:'editor', permissions,
    organizations:organizations.map(id => ({id,name:id}))
  });
  const get = user => adminSectionsFor(user).flatMap(group => group.modules);
  assert.equal(get(session(['news:*'], ['lefteria_fc'])).find(x=>x.id==='news')?.href, '/admin/news');
  assert.equal(get(session(['news:*'], ['lefteria_fc_academy'])).find(x=>x.id==='news')?.href, '/admin/news');
  assert.ok(!get(session(['news:*'], [])).length);
  assert.ok(!get(session(['gallery:*'], ['lefteria_fc'])).some(x=>x.id==='news'));
  assert.ok(!get(session(['settings:read'], ['lefteria_fc'])).some(x=>x.id==='news'));
  const destination=user=>workspaceDirectoryFor(user).flatMap(area=>area.links
    .filter(link=>link.id==='news').map(link=>({area:area.id,href:link.href})));
  for(const owner of ['lefteria_fc','lefteria_fc_academy'])
    assert.deepEqual(destination(session(['news:read'],[owner])),[{area:'marketing',href:'/admin/news'}]);
  for(const user of [session(['news:*'],[]),session(['gallery:*'],['lefteria_fc']),
    session(['settings:read'],['lefteria_fc']),session(['news:write'],['lefteria_fc'])])
    assert.deepEqual(destination(user),[],'The rendered directory still requires the news read grant');
  const frame=read('lib/admin/AdminFrame.svelte');
  assert.match(frame,/workspaceDirectoryFor\(user\)/);
  assert.match(frame,/workspaceAreas\.filter\(item=>\[[^\]]*'marketing'[^\]]*\]\.includes\(item\.id\)\)/);
  assert.match(frame,/data-workspace-domain=\{domain\.id\}/);
  assert.match(frame,/\{#each domain\.links as link,index \(link\.id\)\}/);
  assert.match(frame,/href=\{link\.href\}/);
  assert.ok(!read('lib/admin/AdminWorkspace.svelte').includes("href:'/admin/news'"));
});
