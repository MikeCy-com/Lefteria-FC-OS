import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync,existsSync} from 'node:fs';
import {compile,parse} from 'svelte/compiler';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
const user=(role,permissions,ids=['lefteria_fc_academy'])=>({id:'ci',username:'ci',name:'CI',role,permissions,organizations:ids.map(id=>({id,name:id}))});
const links=u=>workspaceDirectoryFor(u).flatMap(a=>a.links);
/** Inspect native Svelte markup, excluding comments, scripts, text and component props.
 * Static template presence does not replace checking an actual rendered deep link.
 */
const literalHtmlIds=source=>{
  const ids=[];
  const visit=node=>{
    if(!node||typeof node!=='object')return;
    if(node.type==='RegularElement'){
      for(const attr of node.attributes??[]){
        if(attr.type==='Attribute'&&attr.name==='id'&&Array.isArray(attr.value)&&
           attr.value.length===1&&attr.value[0].type==='Text')
          ids.push(attr.value[0].data);
      }
    }
    if(node.type==='Fragment')for(const child of node.nodes)visit(child);
    for(const slot of ['fragment','body','consequent','alternate','pending','then','catch','fallback'])
      if(node[slot])visit(node[slot]);
  };
  visit(parse(source,{modern:true}).fragment);
  return ids;
};
test('Marketing, School and App have separate authorized destinations with no duplicates',()=>{
 const areas=workspaceDirectoryFor(user('super_admin',['*:*'],['lefteria_fc','lefteria_fc_academy']));
 const ids=area=>areas.find(a=>a.id===area)?.links.map(l=>l.id)??[];
 assert.deepEqual(ids('marketing'),['pages','news','fan-reels','media','sponsors','campaigns','leads','referrals','website_contact']);
 assert.deepEqual(ids('education'),['hub_editorial','school-settings','hub-quizzes','hub_subscriptions']);
 assert.deepEqual(ids('app'),['communications','announcements','polls']);
 assert.ok(ids('finance').includes('footvers'));
 assert.deepEqual(ids('footvers'),[]);
 assert.equal(areas.find(a=>a.id==='education')?.name,'Σχολή Ποδοσφαίρου');
 assert.equal(areas.find(a=>a.id==='app')?.name,'Εφαρμογή & Επικοινωνία');
 const destinations=areas.flatMap(a=>a.links.map(l=>l.href));
 assert.equal(new Set(destinations).size,destinations.length);
 for(const id of ['leads','referrals','campaigns'])assert.ok(!ids('crm').includes(id));
});

test('domain grouping preserves exact role authority and separates School-only entry from editorial',()=>{
 const marketing=workspaceDirectoryFor(user('marketing',['news:*','marketing:*','gallery:*','sponsors:*']));
 assert.deepEqual(marketing.map(a=>a.id),['marketing']);
 assert.ok(!marketing.flatMap(a=>a.links).some(l=>['hub_editorial','hub-quizzes','school-settings','website_contact','leads','referrals'].includes(l.id)));
 const school=workspaceDirectoryFor(user('manager',['academy:read'])).find(a=>a.id==='education');
 assert.deepEqual(school?.links.map(l=>l.id),['hub_editorial','school-settings']);
 assert.equal(school?.links.find(l=>l.id==='school-settings')?.href,'/admin/hub?organization_id=lefteria_fc_academy#hub-settings');
 assert.ok(!links(user('manager',['academy:read'],['lefteria_fc'])).some(l=>l.id==='school-settings'));
 for(const role of ['manager','editor','marketing','coach','accountant','cashier','matchday_editor'])
   assert.ok(!links(user(role,['*:*'])).some(l=>l.id==='website_contact'),role);
 assert.ok(links(user('super_admin',[],['lefteria_fc'])).some(l=>l.id==='website_contact'));
 assert.ok(!links(user('super_admin',['*:*'],['unknown'])).some(l=>l.id==='website_contact'));
 const coach=workspaceDirectoryFor(user('coach',['messages:write_assigned']));
 assert.deepEqual(coach.map(a=>a.id),['app']);
 assert.deepEqual(coach[0].links.map(l=>l.id),['family-reports']);
});
test('workspace navigation exposes real existing workflows without escalating role or organization',()=>{
 const admin=links(user('super_admin',['*:*'],['lefteria_fc','lefteria_fc_academy']));
 for(const id of ['academy-players','archive','academy-fees','supplier-bills','supplier-payments','vat','pos-install','pos-stock','providers','staff'])assert.ok(admin.some(x=>x.id===id),id);
 const cashier=links(user('cashier',['shop:operate','shop:read']));
 assert.deepEqual(cashier.map(l=>l.id),['pos','pos-install']);
 const accountant=links(user('accountant',['finance:read']));
 assert.ok(accountant.some(x=>x.id==='supplier-bills'));assert.ok(!accountant.some(x=>['archive','academy-fees','provider','pos-install'].includes(x.id)));
 assert.ok(!links(user('manager',['academy:read','academy:write','finance:read'])).some(x=>['academy-fees','archive','finance-overview','provider'].includes(x.id)));
 assert.ok(!links(user('super_admin',['*:*'],['lefteria_fc'])).some(x=>x.id==='academy-fees'||x.id==='archive'));
 assert.equal(links(user('super_admin',['*:*'],[])).length,0);
});
test('core academy finance is independent of payment provider availability',()=>{
 const finance=read('src/routes/admin/finance/+page.svelte');
 assert.doesNotThrow(()=>compile(finance,{filename:'finance/+page.svelte',generate:'server'}));
 const core=finance.indexOf('data-testid="academy-core-finance"');
 const provider=finance.indexOf('id="finance-provider"');
 assert.ok(core>=0&&core<provider);
 assert.ok(finance.indexOf('<AdminTrainingFees')<provider);
 assert.ok(finance.indexOf('<AdminPlayerLifecyclePanel')<provider);
 assert.match(finance,/configured=\{status\?\.configured===true&&status\.payment_links===true\}/);
 assert.doesNotMatch(read('src/lib/admin/AdminTrainingFees.svelte'),/training-fees\/\?/);
 assert.doesNotThrow(()=>compile(read('src/lib/admin/AdminWorkspaceDirectory.svelte'),{filename:'AdminWorkspaceDirectory.svelte',generate:'server'}));
 assert.doesNotMatch(read('src/lib/admin/AdminWorkspace.svelte'),/<AdminWorkspaceDirectory/);
 assert.match(read('src/lib/admin/AdminFrame.svelte'),/workspaceDirectoryFor\(user\)/);
 assert.match(read('src/lib/admin/AdminFrame.svelte'),/class="admin-sidebar"/);
});

test('existing weekly quiz workspace is discoverable only with its current role and read grant',()=>{
  const quiz=u=>links(u).some(l=>l.id==='hub-quizzes'&&l.href==='/admin/hub/player-quizzes');
  assert.equal(quiz(user('super_admin',['*:*'])),true);
  assert.equal(quiz(user('editor',['news:read'])),true);
  assert.equal(quiz(user('manager',['academy:read'])),false);
  assert.equal(quiz(user('marketing',['news:read'])),false);
  assert.equal(quiz(user('editor',['news:read'],[])),false);
});
test('development goals frontend uses canonical reviewed routes for exact child and goal',()=>{
  const source=read('src/lib/admin/AdminPlayerDevelopmentGoals.svelte');
  assert.match(source,/\/development-goals';/);
  assert.ok(source.includes("fetch(path()+'/'+encodeURIComponent(goal.id)+'?'+scope()"));
  assert.doesNotMatch(source,/\/development-goals\/'/);
  assert.doesNotThrow(()=>compile(source,{filename:'AdminPlayerDevelopmentGoals.svelte',generate:'server'}));
});

test('discovery includes existing referrals, campaigns, reels and assigned family reports under their original grants',()=>{
  const all=links(user('super_admin',['*:*'],['lefteria_fc','lefteria_fc_academy']));
  assert.ok(all.some(link=>link.id==='referrals'&&link.href==='/admin/referrals'));
  assert.ok(all.some(link=>link.id==='campaigns'&&link.href==='/admin/campaigns'));
  assert.ok(all.some(link=>link.id==='fan-reels'&&link.href==='/admin/fan-reels'));
  const coach=links(user('coach',['messages:write_assigned']));
  assert.ok(coach.some(link=>link.id==='family-reports'&&link.href==='/admin/family-reports'));
  assert.ok(!links(user('coach',[])).some(link=>link.id==='family-reports'));
  assert.ok(!links(user('manager',['messages:write_assigned'])).some(link=>link.id==='family-reports'));
  assert.ok(!links(user('coach',['messages:write_assigned'],[])).some(link=>link.id==='family-reports'));
  assert.ok(!links(user('cashier',['shop:operate','shop:read'])).some(link=>['referrals','campaigns','fan-reels','family-reports'].includes(link.id)));
});

test('all authorized admin workspace links resolve to an existing SvelteKit page',()=>{
  const roles=[
    user('super_admin',['*:*'],['lefteria_fc','lefteria_fc_academy']),
    user('manager',['academy:*','finance:read','messages:write_assigned']),
    user('coach',['training:read_assigned','messages:write_assigned']),
    user('editor',['news:read']),
    user('marketing',['marketing:*','news:read']),
    user('accountant',['finance:read']),
    user('cashier',['shop:operate','shop:read']),
    user('matchday_editor',['fixtures:read'])
  ];
  const checked=new Set();
  for(const actor of roles)for(const link of links(actor)){
    assert.ok(link.href.startsWith('/admin/')&&!link.href.startsWith('//'),
      link.id+' must use an internal absolute admin URL');
    const target=new URL(link.href,'https://example.test');
    const {pathname,searchParams,hash}=target;
    assert.equal(target.origin,'https://example.test',link.id+' points outside the current origin');
    assert.match(pathname,/^\/admin(?:\/|$)/,link.id+' must remain an internal admin destination');
    const allowedOrganizations=['lefteria_fc','lefteria_fc_academy'];
    const scopes=searchParams.getAll('organization_id');
    assert.ok(scopes.length<=1,link.id+' contains duplicate organization scopes');
    if(scopes.length===1){
      assert.ok(allowedOrganizations.includes(scopes[0]),
        link.id+' contains an unknown organization scope');
      assert.ok(actor.organizations.some(owner=>owner.id===scopes[0]),
        link.id+' exposes an organization outside the active role grants');
    }
    const pageFile=new URL('../src/routes'+pathname+'/+page.svelte',import.meta.url);
    assert.ok(existsSync(pageFile),link.id+' points to an unregistered admin page: '+pathname);
    if(hash){
      const anchor=decodeURIComponent(hash.slice(1));
      assert.match(anchor,/^[a-z0-9][a-z0-9-]*$/i,link.id+' has an invalid fragment');
      const occurrences=literalHtmlIds(readFileSync(pageFile,'utf8'))
        .filter(id=>id===anchor).length;
      assert.equal(occurrences,1,
        link.id+' must target one native Svelte element with a literal id: '+hash);
    }
    checked.add(pathname);
  }
  assert.ok(checked.size>=20,'The route regression audit must cover the real admin directory');
});

test('fragment matching ignores lookalike attributes and requires a real unique literal id',()=>{
  assert.deepEqual(literalHtmlIds('<section data-qa-id="finance-provider" aria-labelledby="finance-provider"></section>'),[]);
  assert.deepEqual(literalHtmlIds('<section id="finance-provider"></section>'),['finance-provider']);
  assert.deepEqual(literalHtmlIds("<section id='finance-provider'></section>"),['finance-provider']);
  assert.deepEqual(literalHtmlIds('<section id="finance-provider"></section><div id="finance-provider"></div>'),['finance-provider','finance-provider']);
  assert.deepEqual(literalHtmlIds('<section custom-id="finance-provider" xid="finance-provider"></section>'),[]);
  for(const fixture of [
    '<!-- <section id="finance-provider"></section> -->',
    `<script>const sample = '<section id="finance-provider"></section>';</script>`,
    `<section title='id="finance-provider"'></section>`,
    '<p>id="finance-provider"</p>',
    '<SomeComponent id="finance-provider" />',
    `<p>{false ? 'id="finance-provider"' : ''}</p>`
  ])assert.deepEqual(literalHtmlIds(fixture),[],fixture);
  assert.deepEqual(literalHtmlIds('{#if show}<section id="finance-provider"></section>{/if}'),
    ['finance-provider'],'Static AST confirms markup presence, not runtime visibility');
});
