import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {academyArchiveHref,academyArchiveRequested,canOpenAcademyArchive} from '../src/lib/admin/crm-archive-navigation.ts';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
const academy='lefteria_fc_academy';
const user=(role,permissions,ids=[academy])=>({id:'synthetic',username:'ci',name:'CI',role,permissions,organizations:ids.map(id=>({id,name:id}))});
test('archive navigation preserves exact academy owner and existing role and permission gates',()=>{
 const allowed=user('super_admin',['*:*']);
 assert.equal(canOpenAcademyArchive(allowed,academy),true);
 assert.equal(canOpenAcademyArchive(allowed,'lefteria_fc'),false);
 assert.equal(canOpenAcademyArchive(user('manager',['*:*']),academy),false);
 assert.equal(canOpenAcademyArchive(user('super_admin',['*:*'],['lefteria_fc']),academy),false);
 for(const permissions of [['academy:read','academy:write'],['academy:read','finance:read'],['academy:write','finance:read']])
   assert.equal(canOpenAcademyArchive(user('super_admin',permissions),academy),false);
 assert.equal(workspaceDirectoryFor(allowed).flatMap(a=>a.links).find(l=>l.id==='archive')?.href,academyArchiveHref);
 assert.equal(academyArchiveRequested('archive',''),true);
 assert.equal(academyArchiveRequested('players','#archived-players'),true);
 assert.equal(academyArchiveRequested('players',''),false);
 assert.equal(academyArchiveRequested('groups','#archived-players'),false);
});
test('archive route renders a separate authorized workspace, not active player roster',()=>{
 const groups=readFileSync(new URL('../src/routes/admin/groups/+page.svelte',import.meta.url),'utf8');
 const panel=readFileSync(new URL('../src/lib/admin/AdminArchivedPlayersPanel.svelte',import.meta.url),'utf8');
 const nav=readFileSync(new URL('../src/lib/admin/AdminCrmWorkspaceNav.svelte',import.meta.url),'utf8');
 for(const [name,source] of [['groups',groups],['archive',panel],['nav',nav]])assert.doesNotThrow(()=>compile(source,{filename:name+'.svelte',generate:'server'}));
 assert.ok(groups.includes('{#if archiveRequested}\n          {#if archiveAllowed'));
 assert.equal(groups.split('<AdminArchivedPlayersPanel').length,2);
 assert.ok(groups.indexOf('admin-archive-access-denied')<groups.indexOf('<AdminRosterPlayersPanel'));
 assert.ok(panel.includes('response.status===401'));
 assert.ok(panel.includes('response.status===403'));
 assert.doesNotMatch(panel,/open=\$state\(false\)/);
 assert.ok(nav.includes('href:academyArchiveHref'));
});

test('legacy fragment is client-only and the sidebar marks only the archive link active',()=>{
 const groups=readFileSync(new URL('../src/routes/admin/groups/+page.svelte',import.meta.url),'utf8');
 const frame=readFileSync(new URL('../src/lib/admin/AdminFrame.svelte',import.meta.url),'utf8');
 assert.ok(groups.includes("browser?page.url.hash:''"));
 assert.ok(groups.includes('archiveView={archiveRequested&&archiveAllowed}'));
 assert.ok(frame.includes("playerView&&!archiveView?'page'"));
 assert.ok(frame.includes("active==='groups'&&archiveView?'page'"));
 assert.doesNotThrow(()=>compile(frame,{filename:'AdminFrame.svelte',generate:'server'}));
});
