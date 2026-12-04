import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validScopedTrainingProgress} from '../src/lib/admin/scoped-training-progress.ts';
const valid={organization_id:'lefteria_fc_academy',player_id:'p',group_id:'g',status:'available',scope:'group',released_units:4,completed_lessons:3,assessed_units:2,practice_units:1};
test('staff summary accepts only exact subject and scope and consistent bounded counts',()=>{
  assert.equal(validScopedTrainingProgress(valid,'p','g','group'),true);
  assert.equal(validScopedTrainingProgress({...valid,scope:'location'},'p','g','location'),true);
  for(const raw of [null,{...valid,player_id:'q'},{...valid,group_id:'h'},{...valid,scope:'location'},
    {...valid,organization_id:'lefteria_fc'},{...valid,score:100},{...valid,assessed_units:4},{...valid,practice_units:5},
    {...valid,completed_lessons:1.5},{...valid,released_units:521}])
    assert.equal(validScopedTrainingProgress(raw,'p','g','group'),false);
});
test('manager and coach entry points keep exact private scope and discard stale responses',()=>{
  const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
  const panel=read('lib/admin/AdminScopedTrainingProgress.svelte'),roster=read('lib/admin/AdminRosterPlayersPanel.svelte');
  const group=read('lib/admin/AdminGroupWorkspace.svelte'),attendance=read('routes/admin/attendance/+page.svelte');
  for(const [name,source] of [['panel',panel],['roster',roster],['group',group],['attendance',attendance]])
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  assert.ok(group.includes("allowScopedTrainingProgress={organization==='lefteria_fc_academy'&&user.role==='manager'&&access.training}"));
  assert.ok(roster.includes("allowScopedTrainingProgress&&owner==='lefteria_fc_academy'&&currentGroup&&currentGroups(player).includes(currentGroup)"));
  assert.ok(roster.includes('scope="location"'));
  assert.ok(attendance.includes("coachMode&&$auth.session&&hasAdminPermission($auth.session.user.permissions,'training:read_assigned')"));
  assert.ok(attendance.includes('scope="group"'));
  assert.ok(attendance.includes('register=null;progressPlayer=null'));
  assert.match(panel,/validScopedTrainingProgress\(raw,player,group,expectedScope\)/);
  assert.match(panel,/request\?\.abort\(\)/);
  assert.match(panel,/groupId===group&&actorId===actor&&scope===expectedScope/);
  assert.match(panel,/cache:'no-store'/);
});
