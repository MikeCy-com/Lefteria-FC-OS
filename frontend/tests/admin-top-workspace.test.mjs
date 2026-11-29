import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
test('top menu uses a single existing permission-filtered directory and native exclusive disclosures',()=>{
 const frame=read('lib/admin/AdminFrame.svelte');
 assert.doesNotThrow(()=>compile(frame,{filename:'AdminFrame.svelte',generate:'server'}));
 assert.match(frame,/workspaceDirectoryFor\(user\)/);
 assert.match(frame,/admin-top-workspace/);
 assert.equal((frame.match(/name="admin-work-area"/g)||[]).length,8);
 assert.match(frame,/use:closeOnNavigation/);
 assert.match(frame,/event.key==='Escape'/);
 assert.doesNotMatch(read('lib/admin/AdminWorkspace.svelte'),/<AdminWorkspaceDirectory/);
 const css=read('lib/admin/admin-ui-refresh.css');
 assert.match(css,/\.admin-top-workspace\s*\{\s*display:block/);
 assert.match(css,/\.admin-top-nav/);
});
test('all newly discoverable menu destinations use existing role and organization checks',()=>{
 const orgs=['lefteria_fc','lefteria_fc_academy'].map(id=>({id,name:id}));
 const user=(role,permissions,organizations=orgs)=>({id:'ci',username:'ci',name:'CI',role,permissions,organizations});
 const links=u=>workspaceDirectoryFor(u).flatMap(a=>a.links);
 const admin=links(user('super_admin',['*:*']));
 for(const id of ['archive','pos-install','pos-catalog','pos-sites','pos-shifts','pos-stock','academy-fees','supplier-bills','supplier-payments','vat','provider','providers','onboarding','hub-quizzes','polls'])assert.ok(admin.some(x=>x.id===id),id);
 assert.deepEqual(links(user('cashier',['shop:operate','shop:read'])).map(x=>x.id),['pos','pos-install']);
 assert.ok(!links(user('editor',['news:read'])).some(x=>['archive','provider','polls','pos-stock'].includes(x.id)));
 assert.ok(!links(user('super_admin',['*:*'],orgs.slice(0,1))).some(x=>['archive','academy-fees'].includes(x.id)));
});
test('poll field help remains accessible and preserves the actual form and safety warning',()=>{
 const hint=read('lib/admin/AdminFieldHint.svelte'),polls=read('routes/admin/polls/+page.svelte');
 for(const [name,source] of [['hint',hint],['polls',polls]])assert.doesNotThrow(()=>compile(source,{filename:name+'.svelte',generate:'server'}));
 for(const marker of ['aria-describedby','aria-expanded','onpointerenter','onfocus','onclick','Escape'])assert.ok(hint.includes(marker),marker);
 assert.match(polls,/for="poll-question"/);
 assert.match(polls,/id="poll-question"/);
 assert.match(polls,/onsubmit=\{createPoll\}/);
 assert.match(polls,/Η αλλαγή επιλογών διαγράφει τις ψήφους/);
});
