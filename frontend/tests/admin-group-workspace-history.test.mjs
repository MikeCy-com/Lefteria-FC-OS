import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {groupWorkspaceHref} from '../src/lib/admin/group-workspace-navigation.ts';
import {resolveWorkspaceSection} from '../src/lib/admin/workspace-sections.ts';
test('group deep links preserve exact organization/group and requested task',()=>{
 const url=new URL(groupWorkspaceHref('lefteria_fc_academy','group/one & two','training'),'https://preview.invalid');
 assert.equal(url.pathname,'/admin/groups');
 assert.deepEqual(Object.fromEntries(url.searchParams),{organization_id:'lefteria_fc_academy',group_id:'group/one & two',tab:'training'});
 assert.equal(resolveWorkspaceSection(url.searchParams.get('tab'),['players','training'],'players'),'training');
 assert.equal(resolveWorkspaceSection('training',['players','matches'],'players'),'players');
 assert.equal(resolveWorkspaceSection('players',['matches'],'players'),'matches');
});
test('all group tabs are links with current page state; calendar shortcuts use same guarded navigation',()=>{
 const page=readFileSync(new URL('../src/lib/admin/AdminGroupWorkspace.svelte',import.meta.url),'utf8');
 for(const tab of ['players','calendar','training','attendance','matches','coaches','insights','settings'])
  assert.ok(page.includes("href={tabHref('"+tab+"')} aria-current={tab==='"+tab+"'?'page':undefined}"),tab);
 assert.ok(page.includes("resolveWorkspaceSection(page.url.searchParams.get('tab')??'',visibleTabs,'players')"));
 assert.ok(page.includes('if(!visibleTabs.includes(next)||next===tab)return;'));
 assert.ok(page.includes('goto(tabHref(next),{keepFocus:true,noScroll:true})'));
});
