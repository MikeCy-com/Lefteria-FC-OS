import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const source=name=>readFileSync(new URL('../src/lib/admin/'+name,import.meta.url),'utf8');
test('compact workboard preserves permission-derived actions and real links',()=>{
 const s=source('AdminRoleWorkboard.svelte');
 assert.match(s,/adminRoleActions\(user\)/);
 assert.ok(s.includes('href={action.href}'));
 assert.ok(s.includes('admin-role-no-assigned-actions'));
 assert.ok(s.includes('title={action.description}'));
 assert.match(s,/let descriptions=\$state\(false\)/);
 assert.ok(s.includes('aria-pressed={descriptions}'));
 assert.match(s,/\{#if descriptions\}<span class="task-hint">\{action\.description\}<\/span>\{\/if\}/);
});
test('compact directory preserves permission-derived searchable destinations',()=>{
 const s=source('AdminWorkspaceDirectory.svelte');
 assert.match(s,/workspaceDirectoryFor\(user\)/);
 assert.ok(s.includes('bind:value={query}'));
 assert.ok(s.includes('href={link.href}'));
});

test('management sidebar destinations retain individual live module gates',()=>{
 const s=source('AdminFrame.svelte');
 for(const id of ['staff','users','club']) assert.ok(s.includes("{#if liveIds.has('"+id+"')}<a href=\"/admin/"+id+"\""));
});
