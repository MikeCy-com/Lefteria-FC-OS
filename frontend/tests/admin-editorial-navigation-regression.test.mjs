import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
test('editorial effects never track their own reset outputs',()=>{
 const drafts=read('src/lib/admin/AdminNewsDraftWorkspace.svelte');
 const hub=read('src/routes/admin/hub/+page.svelte');
 assert.match(drafts,/form = initial; baseline = JSON.stringify\(initial\)/);
 assert.match(hub,/untrack\(\(\)=>\{imageInputKey\+\+;\}\)/);
});
test('news and HUB use real history-aware local workspace tabs and preserve mounted editor state',()=>{
 for(const route of ['news','hub']){
  const page=read('src/routes/admin/'+route+'/+page.svelte');
  assert.match(page,/resolveWorkspaceSection\(sectionHash,sections/);
  assert.match(page,/window.addEventListener\('popstate',sync\)/);
  assert.match(page,/data-workspace-panel hidden=/);
  assert.match(page,/aria-current=/);
  assert.match(page,/event.preventDefault\(\)/);
 }
 const hub=read('src/routes/admin/hub/+page.svelte');
 assert.match(hub,/permitted.includes\(next\)/);
 assert.match(hub,/admin-hub-organization-select/);
});
