import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
test('main sidebar stays separate from contextual workspace navigation',()=>{
 const frame=read('lib/admin/AdminFrame.svelte');
 assert.doesNotThrow(()=>compile(frame,{filename:'AdminFrame.svelte',generate:'server'}));
 assert.match(frame,/workspaceDirectoryFor\(user\)/);
 assert.match(frame,/class="admin-sidebar"/);
 assert.doesNotMatch(frame,/admin-top-workspace|admin-top-nav/);
 assert.doesNotMatch(read('lib/admin/AdminWorkspace.svelte'),/<AdminWorkspaceDirectory/);
 for(const p of ['lib/admin/AdminRosterPlayersPanel.svelte','lib/admin/AdminGroupWorkspace.svelte','lib/admin/AdminCrmWorkspaceNav.svelte','routes/admin/finance/+page.svelte','routes/admin/pos/+page.svelte']) {
   assert.match(read(p),/admin-workspace-tabs/,p);
 }
 const css=read('lib/admin/admin-workspaces.css');
 assert.match(css,/\.admin-workspace-tabs/);
});
test('authenticated documents, evaluations and receipts use the frame landmark and the signed-out state stays separate',()=>{
 for(const path of ['documents','evaluations','pos/receipts/[receiptId]']){
   const page=read(`routes/admin/${path}/+page.svelte`);
   assert.doesNotThrow(()=>compile(page,{filename:`${path}/+page.svelte`,generate:'server'}));
   const workspace=page.match(/<AdminFrame[\s\S]*?<\/AdminFrame>/)?.[0];
   assert.ok(workspace,path);
   assert.doesNotMatch(workspace,/<main\b|<AdminSessionStatus\b/,path);
   assert.match(page,/<\/AdminFrame>\s*\{:else\}\s*<AdminSessionStatus\b/,path);
 }
});
test('Player 360 switches to scoped guardian, registration and finance panels for the same identity',()=>{
 const roster=read('lib/admin/AdminRosterPlayersPanel.svelte'),profile=read('lib/admin/AdminPlayerPrivateProfilePanel.svelte');
 for(const [name,source] of [['roster',roster],['profile',profile]])assert.doesNotThrow(()=>compile(source,{filename:name+'.svelte',generate:'server'}));
 assert.match(roster,/selectedPlayer360!==player\.id/);
 assert.ok(roster.includes("if((tab==='guardians'||tab==='registration')&&!(allowPrivate&&owner==='lefteria_fc_academy'))return;"));
 assert.ok(roster.includes("if(tab==='finance'&&!(allowFinance && owner === 'lefteria_fc_academy'))return;"));
 assert.match(roster,/<AdminPlayerFinanceWorkspace playerId=\{player.id\} \{actorId\} canWrite=\{allowFinanceWrite\}/);
 assert.ok(profile.includes("section==='all'||section==='guardians'"));
 assert.ok(profile.includes("section==='all'||section==='registration'"));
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
 const hint=read('lib/ui/ContextHint.svelte'),polls=read('routes/admin/polls/+page.svelte');
 for(const [name,source] of [['hint',hint],['polls',polls]])assert.doesNotThrow(()=>compile(source,{filename:name+'.svelte',generate:'server'}));
 for(const marker of ['aria-describedby','aria-expanded','onpointerenter','onfocus','onclick','Escape'])assert.ok(hint.includes(marker),marker);
 assert.match(polls,/for="poll-question"/);
 assert.match(polls,/<ContextHint\b/);
 assert.match(polls,/id="poll-question"/);
 assert.match(polls,/onsubmit=\{createPoll\}/);
 assert.match(polls,/Η αλλαγή επιλογών διαγράφει τις ψήφους/);
});
