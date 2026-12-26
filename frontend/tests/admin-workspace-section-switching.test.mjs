import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {resolveWorkspaceSection,workspaceLinkMatches} from '../src/lib/admin/workspace-sections.ts';
const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
test('deep links select only permitted local sections, with safe fallback',()=>{
 assert.equal(resolveWorkspaceSection('#academy-departure-review',['finance-overview','academy-fees'],'finance-overview',{'academy-departure-review':'academy-fees'}),'academy-fees');
 assert.equal(resolveWorkspaceSection('#finance-provider',['finance-overview'],'finance-overview'),'finance-overview');
 assert.equal(resolveWorkspaceSection('#pos-stock',['pos-basket'],'pos-basket'),'pos-basket');
 assert.equal(resolveWorkspaceSection('#unknown',['pos-basket','pos-sites'],'pos-basket'),'pos-basket');
 assert.equal(resolveWorkspaceSection('#__proto__',['pos-basket'],'pos-basket'),'pos-basket');
});
test('the sidebar distinguishes individual finance and POS fragments and respects organization scope',()=>{
 const finance=new URL('https://fixture.test/admin/finance?organization_id=lefteria_fc_academy#finance-supplier-bills');
 assert.equal(workspaceLinkMatches('/admin/finance#finance-supplier-bills',finance),true);
 assert.equal(workspaceLinkMatches('/admin/finance#finance-supplier-payments',finance),false);
 assert.equal(workspaceLinkMatches('/admin/finance?organization_id=lefteria_fc#academy-fees',finance,'#academy-fees'),false);
 assert.equal(workspaceLinkMatches('/admin/finance?organization_id=lefteria_fc_academy#academy-fees',finance,'#academy-fees'),true);
 const pos=new URL('https://fixture.test/admin/pos#pos-stock');
 assert.equal(workspaceLinkMatches('/admin/pos#pos-stock',pos),true);
 assert.equal(workspaceLinkMatches('/admin/pos#pos-sites',pos),false);
 assert.equal(workspaceLinkMatches('/admin/pos#pos-sites',pos,'#pos-sites'),true);
 assert.equal(workspaceLinkMatches('/admin/pos#pos-sites',finance,'#pos-sites'),false);
});
test('finance and POS select real existing panels without replacing their API or state',()=>{
 for(const route of ['finance','pos']){
   const source=read('routes/admin/'+route+'/+page.svelte');
   assert.doesNotThrow(()=>compile(source,{filename:route+'.svelte',generate:'server'}));
   assert.match(source,/resolveWorkspaceSection/);
   assert.match(source,/window.location.hash=section/);
   assert.match(source,/window.addEventListener\('hashchange',sync\)/);
   assert.match(source,/window.addEventListener\('popstate',sync\)/);
   assert.doesNotMatch(source,/noScroll:true/);
   assert.match(source,/data-workspace-panel hidden=\{activeSection!==/);
   assert.match(source,/aria-current=\{activeSection===/);
 }
 assert.match(read('lib/admin/admin-workspaces.css'),/\[data-workspace-panel\]\[hidden\]\s*\{display:none!important\}/);
});
