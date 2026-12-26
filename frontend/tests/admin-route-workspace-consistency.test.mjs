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
   assert.match(source,/<header class="(?:[^"]*\s)?admin-workspace-intro(?:\s[^"]*)?"(?: class:editing=\{editorOpen\})?>/);
   assert.match(source,/admin-page-help/);
 }
 const css=read('src/lib/admin/admin-workspaces.css');
 assert.match(css,/#admin-main > \.admin-route-workspace/);
 assert.match(css,/max-width:none/);
 assert.match(read('scripts/ui-visual-audit.mjs'),/mismatched inner workspace gutters/);
 assert.doesNotMatch(read('src/routes/admin/territories/+page.svelte'),/#bd9763|#8c806b|letter-spacing:-\.045em/);
});

test('standalone cashier terminal shares the admin workspace title scale',()=>{
 const css=read('src/lib/admin/admin-workspaces.css');
 assert.match(css,/\.admin-workspace \.admin-content h1,\s*\.admin-app \.terminal-header h1\s*\{[^}]*font-size:\s*var\(--admin-title-size\)/);
 const admin=read('src/lib/admin/admin.css');
 assert.match(admin,/--admin-title-size:\s*var\(--club-title-size\)/);
 const brand=read('src/routes/app.css');
 assert.match(brand,/--club-title-size: clamp\(1\.25rem,[^,]+, 1\.5rem\)/);
 assert.match(brand,/--club-section-size: clamp\(1\.0625rem,[^,]+, 1\.1875rem\)/);
 assert.match(admin,/border-inline-start:var\(--club-title-mark\) solid var\(--admin-gold\)/);
 assert.doesNotMatch(admin+read('src/lib/admin/admin-shell.css'),/--admin-stripes/);
 const terminal=read('src/routes/admin/pos/terminal/+page.svelte');
 assert.match(terminal,/<header class="terminal-header">/);
 assert.doesNotMatch(terminal,/\.terminal-header h1\s*\{[^}]*font-size/);
});
