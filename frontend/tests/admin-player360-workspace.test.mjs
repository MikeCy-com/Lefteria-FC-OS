import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
const roster=read('AdminRosterPlayersPanel.svelte');
const records=read('AdminPlayerPrivateRecordsPanel.svelte');
test('Player 360 preserves one selected identity and the existing protected workflows',()=>{
  for(const [name,source] of [['roster',roster],['records',records]])
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  assert.match(roster,/data-testid="admin-open-player-360"/);
  assert.match(roster,/data-testid="admin-player-360-workspace"/);
  assert.match(roster,/selectedPlayer360===player\.id/);
  assert.ok(roster.includes("{#key owner+':'+actorId+':'+player.id}"));
});
test('Player 360 section gates preserve owner, exact group and finance permissions',()=>{
  assert.ok(roster.includes("if(tab==='profile'&&!(allowPrivate&&owner==='lefteria_fc_academy'))return;"));
  assert.ok(roster.includes("allowPrivate&&owner==='lefteria_fc_academy'"));
  assert.ok(roster.includes("currentGroups(player).includes(currentGroup)"));
  assert.ok(roster.includes("allowFinance && owner === 'lefteria_fc_academy'"));
  assert.ok(roster.includes("section={player360Tab==='documents'?'documents':'development'}"));
  assert.match(records,/section!=='documents'/);
  assert.match(records,/section!=='development'/);
  assert.match(records,/admin-document-quarantine-form/);
  assert.match(records,/AdminPlayerDevelopmentGoals/);
});

test('direct Player 360 attendance only resolves verified player and visible group intersection',async()=>{
 const {player360GroupChoices,player360ActiveGroup}=await import('../src/lib/admin/player360-group-context.ts');
 assert.deepEqual(player360GroupChoices(['a','b','b','outside'],['a','b','c'],null),['a','b']);
 assert.deepEqual(player360GroupChoices(['a','b'],['a','b'],'a'),['a']);
 assert.deepEqual(player360GroupChoices(['a'],['b'],null),[]);
 assert.deepEqual(player360GroupChoices(['a'],['a','b'],'b'),[]);
 assert.equal(player360ActiveGroup(['a'],null),'a');
 assert.equal(player360ActiveGroup(['a','b'],null),null);
 assert.equal(player360ActiveGroup(['a','b'],'b'),'b');
 assert.equal(player360ActiveGroup(['a','b'],'revoked'),null);
 assert.equal(player360ActiveGroup([],'a'),null);
 assert.ok(roster.includes('attendanceGroupSelection=null'));
 assert.ok(roster.includes('groupId={attendanceGroup}'));
 assert.ok(roster.includes("owner+':'+actorId+':'+player.id+':'+attendanceGroup"));
 const directory=readFileSync(new URL('../src/routes/admin/groups/+page.svelte',import.meta.url),'utf8');
 assert.ok(directory.includes('canReadAttendance={canSeeAcademyAttendance}'));
 assert.ok(directory.includes("canWriteAttendance={canSeeAcademyAttendance&&hasAdminPermission($auth.session.user.permissions,'attendance:write')}"));
 assert.ok(directory.includes("allowGoalManagement={organization==='lefteria_fc_academy'&&$auth.session.user.role==='super_admin'}"));
});
