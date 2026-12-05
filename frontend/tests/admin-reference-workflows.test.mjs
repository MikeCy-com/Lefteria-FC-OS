import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=p=>readFileSync(new URL('../../'+p, import.meta.url),'utf8');
const groups=read('frontend/src/routes/admin/groups/+page.svelte');
const roster=read('frontend/src/lib/admin/AdminRosterPlayersPanel.svelte');
const workspace=read('frontend/src/lib/admin/AdminGroupWorkspace.svelte');
const shared=read('frontend/src/lib/admin/admin.css');
const shell=read('frontend/src/lib/admin/AdminFrame.svelte');

test('reference admin pages compile and preserve the real group and roster surfaces',()=>{
  for(const [name,source] of [['groups',groups],['roster',roster],['workspace',workspace]])
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  assert.match(groups,/data-testid="admin-audiences-groups"/);
  assert.match(groups,/data-testid="admin-group-search"/);
  assert.match(groups,/data-testid="admin-academy-card-profile"/);
  assert.match(groups,/academy-group-profiles\//);
  assert.match(groups,/profile\.group_id!==group\.id/);
  assert.match(groups,/data-testid="admin-directory-players"/);
  assert.match(groups,/AdminRosterPlayersPanel owner=\{directory\.organization_id\}/);
  assert.match(groups,/data-testid="admin-group-workspace"/);
  assert.match(roster,/data-testid="admin-player-search"/);
  assert.match(roster,/data-testid="admin-player-group-filter"/);
  assert.match(roster,/filterGroupId:filterGroup/);
  assert.match(roster,/data-testid="admin-player-individual-workspace"/);
  assert.match(roster,/group-players\?/);
});

test('search uses only authorization-filtered real data and does not pretend to search all pages',()=>{
  assert.match(groups,/directory\?\.groups/);
  assert.match(groups,/visibleGroups/);
  assert.match(roster,/\(page\?\.players\?\?\[\]\)/);
  assert.match(roster,/πριν από τη σελιδοποίηση/);
  assert.match(roster,/const source=group\?/);
  assert.doesNotMatch(roster,/localStorage|sessionStorage/);
});

test('team workspace embeds the original actions, including coaches, behind existing grants',()=>{
  for(const id of ['players','training','attendance','matches','coaches','settings'])
    assert.match(workspace,new RegExp("tab==='"+id+"'"));
  assert.match(workspace,/resolveWorkspaceSection\(page\.url\.searchParams\.get\('tab'\)\?\?'',visibleTabs,'players'\)/);
  assert.match(workspace,/if\(!visibleTabs\.includes\(next\)\|\|next===tab\)return;/);
  assert.match(workspace,/tab==='coaches' && access\.coaches/);
  assert.match(workspace,/AdminCoachDirectoryPanel/);
  assert.match(workspace,/AdminGroupAttendancePanel/);
  assert.match(workspace,/AdminGroupPublishedFixtures/);
  assert.match(workspace,/AdminAcademyGroupProfilePanel/);
  assert.match(workspace,/AdminRosterPlayersPanel/);
});

test('shared compact admin styles retain role-scoped nav without adding standalone player-data routes',()=>{
  // Preserve the already-verified shared typography and mobile nav sizes.
  assert.match(shared,/Source Lefteria FC admin: Manrope text/);
  assert.match(shared,/@media\(max-width:720px\)/);
  assert.match(shared,/\.admin-app \.admin-sidebar/);
  assert.match(shell,/adminSectionsFor\(user\)/);
  assert.match(shell,/liveIds/);
  assert.match(shell,/data-testid="admin-player-crm-link"/);
  assert.match(shell,/canManagePlayerCrm/);
  assert.doesNotMatch(groups,/Math\.random|localStorage/);
});