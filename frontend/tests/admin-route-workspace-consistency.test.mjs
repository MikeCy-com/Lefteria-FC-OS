import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
test('users, staff, drills and territories share the same content boundary and page header',()=>{
 for(const route of ['users','staff','drills','territories']){
   const source=read('src/routes/admin/'+route+'/+page.svelte');
   assert.doesNotThrow(()=>compile(source,{filename:route+'.svelte',generate:'server'}));
   assert.match(source,/admin-route-workspace/);
   assert.match(source,/<header class="(?:[^"]*\s)?admin-workspace-intro(?:\s[^"]*)?">/);
   assert.match(source,/admin-page-help/);
 }
 const css=read('src/lib/admin/admin-workspaces.css');
 assert.match(css,/#admin-main > \.admin-route-workspace/);
 assert.match(css,/max-width:none/);
 assert.match(read('scripts/ui-visual-audit.mjs'),/mismatched inner workspace gutters/);
 assert.doesNotMatch(read('src/routes/admin/territories/+page.svelte'),/#bd9763|#8c806b|letter-spacing:-\.045em/);
});
