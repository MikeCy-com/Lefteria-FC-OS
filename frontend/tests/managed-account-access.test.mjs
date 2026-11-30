import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {managedAccountAccessLinks,scopedAccessAccounts,scopedAccessGrants} from '../src/lib/admin/managed-account-access.ts';

const id='11111111-2222-4333-8444-555555555555';
const actor='22222222-2222-4333-8444-555555555555';
const fc='lefteria_fc',academy='lefteria_fc_academy';
const account={id,role:'coach',active:true,invitation_pending:false,organizations:[fc,academy]};
test('account shortcut requires all target owners and delegated active role',()=>{
 const links=managedAccountAccessLinks(account,actor,'super_admin',[fc,academy]);
 assert.equal(links.length,2);
 assert.equal(links[1].href,'/admin/territories?organization_id=lefteria_fc_academy&account_id='+id+'#delegated-access');
 for(const subject of [{...account,active:false},{...account,invitation_pending:true},{...account,role:'super_admin'},{...account,id:actor},{...account,id:'malformed'},{...account,organizations:[]}])
  assert.deepEqual(managedAccountAccessLinks(subject,actor,'super_admin',[fc,academy]),[]);
 assert.deepEqual(managedAccountAccessLinks(account,actor,'manager',[fc,academy]),[]);
 assert.deepEqual(managedAccountAccessLinks(account,actor,'super_admin',[fc]),[]);
});
test('unavailable focused account never falls back to another verified account or grant',()=>{
 const accounts=[{id:'one'},{id:'two'}],grants=[{admin_account_id:'one',scope:'city'},{admin_account_id:'two',scope:'team'}];
 assert.deepEqual(scopedAccessAccounts(accounts,'missing'),[]);
 assert.deepEqual(scopedAccessAccounts(accounts,'two'),[accounts[1]]);
 assert.deepEqual(scopedAccessAccounts(accounts,''),accounts);
 assert.deepEqual(scopedAccessGrants(grants,'one'),[grants[0]]);
 assert.deepEqual(scopedAccessGrants(grants,'missing'),[]);
});
test('scope selection and mutation are bound to verified deep-linked account',()=>{
 const users=readFileSync(new URL('../src/routes/admin/users/+page.svelte',import.meta.url),'utf8');
 const panel=readFileSync(new URL('../src/lib/admin/FootballTerritoryAccessPanel.svelte',import.meta.url),'utf8');
 assert.ok(compile(users,{filename:'users.svelte',generate:'server'}).js.code.length>100);
 assert.ok(compile(panel,{filename:'panel.svelte',generate:'server'}).js.code.length>100);
 assert.match(users,/managedAccountAccessLinks\(account,\$auth\.session\.user\.id/);
 assert.match(panel,/scopedAccessAccounts\(access\?\.accounts\?\?\[\],focusAccountId\)/);
 assert.match(panel,/focusAccountId&&input\.admin_account_id!==focusAccountId/);
 assert.match(panel,/!enabled&&!visibleGrants\.some/);
 assert.match(panel,/admin_account_id:input\.admin_account_id/);
 assert.doesNotMatch(panel,/selectedAccount=access\?\.accounts\[0\]/);
});
