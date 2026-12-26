import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {currentWorkspaceDestination} from '../src/lib/admin/workspace-navigation.ts';

const page = name => readFileSync(new URL('../src/routes/admin/'+name+'/+page.svelte',import.meta.url),'utf8');
const directory = role => workspaceDirectoryFor({
  role,permissions:['*:*'],organizations:[{id:'lefteria_fc'},{id:'lefteria_fc_academy'}]
});

test('compact admin page titles agree with the authorized destination and preserve distinct editor titles',()=>{
  const areas=directory('super_admin');
  for(const name of ['news','media','sponsors','leads','referrals','marketing/contact-inbox','social','staff','users','settings/pos-vat']){
    const destination=currentWorkspaceDestination(areas,'/admin/'+name);
    assert.ok(destination,name);
    assert.ok(page(name).includes('<h1 class="admin-repeat-title">'+destination.link.name+'</h1>'),name);
  }
  assert.equal(currentWorkspaceDestination(directory('coach'),'/admin/marketing/contact-inbox'),null);
  assert.ok(page('drills').includes('class:admin-repeat-title={!editorOpen}'));
  assert.match(page('groups'),/<h1 id="admin-focused-group-heading">\{focusedGroup\.name\}/);
});

test('failed attendance reads and empty leads pages avoid contradictory status and ranges',()=>{
  assert.ok(page('attendance').includes('{:else if !loadingGroups&&!error}'));
  assert.match(page('leads'),/\{#if page\.leads\.length\}\{offset\+1\}–[^<]*\{:else\}0\{\/if\} \/ \{page\.total\}/);
});

test('Hub keeps one authorized creation control and member communications count verified results',()=>{
  const hub=page('hub');
  assert.match(hub,/canWrite\?\['hub-create'/);
  assert.match(hub,/href=\{'#'\+section\}[\s\S]*?selectSection\(event,section\)/);
  assert.doesNotMatch(hub,/href="#hub-create"/);
  assert.match(page('communications'),/\{:else if counts\}[\s\S]*?<AdminStatTile [^>]+value=\{counts\.drafts\}[\s\S]*?<AdminStatTile [^>]+value=\{counts\.published\}/);
});
