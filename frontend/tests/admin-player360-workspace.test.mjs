import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
const roster=read('AdminRosterPlayersPanel.svelte');
const records=read('AdminPlayerPrivateRecordsPanel.svelte');
test('Player 360 and assignment edit share the compact staff controls without reducing touch targets',()=>{
  const strip=roster.match(/<RecordActions label=\{'Ενέργειες αθλητή:[\s\S]*?<\/RecordActions>/)?.[0];
  assert.ok(strip);
  assert.match(strip,/<IconAction action="view"[\s\S]*?data-testid="admin-open-player-360"/);
  assert.match(strip,/<IconAction action="edit" label="Αλλαγή ανάθεσης"/);
  assert.match(roster,/\{@const canEditAssignment=editing===null && !currentGroup && allowAssignments\}/);
  assert.match(roster,/function startEditing\(player:Player\)[\s\S]*?if \(editing!==null \|\| requestedPlayerId!==null/);
  assert.match(strip,/\{#if canEditAssignment && !canOpenProfile\}\s*<IconAction action="edit"/);
  assert.match(strip,/\{#snippet more\(\)\}\s*\{#if canEditAssignment && canOpenProfile\}\s*<button[^\n]*startEditing\(player\)\}>Αλλαγή ανάθεσης<\/button>/);
  const css=name=>compile(read('../public/'+name+'.svelte'),{filename:name+'.svelte',generate:'client'}).css.code;
  const icon=css('IconAction');
  assert.match(icon,/\.lf-icon-action[^{]*\{[^}]*width:44px;min-width:44px;min-height:44px;height:44px/);
  assert.match(icon,/\.admin-app \.lf-icon-action[^{]*::before\{[^}]*width:32px;height:32px/);
  assert.match(css('RecordActions'),/\.admin-app \.lf-record-actions[^{]*\{gap:0\}/);
});
test('private portrait upload stays primary and removal requires a confirmed existing portrait',()=>{
  const profile=read('AdminPlayerPrivateProfilePanel.svelte');
  const actions=profile.match(/<RecordActions label=\{'Ενέργειες φωτογραφίας:[\s\S]*?<\/RecordActions>/)?.[0];
  assert.ok(actions);
  assert.match(profile,/<ImageFilePicker kind="portrait"/);
  assert.match(profile,/onConfirm=\{choosePortrait\}/);
  assert.match(profile,/function choosePortrait\(file:File\)\{\s*if\(!allowWrite\|\|photoBusy\|\|selectedFile\|\|!profile\)return;\s*selectedFile=file;\s*void changePortrait\(\);/);
  assert.match(profile,/disabled=\{photoBusy\|\|!!selectedFile\}/);
  assert.match(actions,/selectedFile=null;error='';\}\}>Ακύρωση επιλογής/);
  assert.match(profile,/maxBytes=\{5\*1024\*1024\}/);
  assert.match(profile,/800 × 1000 px/);
  assert.match(actions,/\{#snippet primary\(\)\}[\s\S]*?admin-player-upload-private-photo[\s\S]*?\{\/snippet\}/);
  assert.match(actions,/\{#snippet more\(\)\}\s*\{#if profile\?\.has_portrait&&allowWrite\}\s*<button type="button" data-danger [^\n]*changePortrait\(true\)/);
  assert.match(profile,/if\(remove&&!window\.confirm\([^\n]*\)\)return/);
  assert.match(profile,/if\(remove\)options=\{method:'DELETE',headers:\{'X-Lefteria-Admin':'1','Content-Type':'application\/json'\},body:JSON\.stringify\(\{\}\)\}/);
});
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
 assert.ok(directory.includes("canWriteAttendance={canSeeAcademyAttendance&&hasAdminPermission(signedInUser.permissions,'attendance:write')}"));
 assert.ok(directory.includes("allowGoalManagement={organization==='lefteria_fc_academy'&&signedInUser.role==='super_admin'}"));
});

test('direct Player 360 return uses its verified roster and cannot bypass unsaved changes',async()=>{
 const {player360ReturnHref,verifiedPlayer360ReturnGroup,mayLeaveProfile}=await import('../src/lib/admin/player360-edit-guard.ts');
 assert.equal(player360ReturnHref('lefteria_fc_academy',null),'/admin/groups?organization_id=lefteria_fc_academy&view=players');
 assert.equal(player360ReturnHref('lefteria_fc','group & 1'),'/admin/groups?organization_id=lefteria_fc&group_id=group+%26+1&tab=players');
 assert.equal(verifiedPlayer360ReturnGroup('lefteria_fc_academy','group',['group'],['group']),'group');
 assert.equal(verifiedPlayer360ReturnGroup('lefteria_fc_academy','group',['other'],['group']),null);
 assert.equal(verifiedPlayer360ReturnGroup('lefteria_fc_academy','group',['group'],['other']),null);
 assert.equal(verifiedPlayer360ReturnGroup('lefteria_fc','group',['group'],['group']),null);
 assert.equal(mayLeaveProfile('saving',()=>true),false);
 assert.equal(mayLeaveProfile('dirty',()=>false),false);
 assert.match(roster,/href=\{returnHref\} onclick=\{returnToDirectory\}/);
 assert.match(roster,/if\(!leaveProfileInPlace\(\)\)event\.preventDefault\(\)/);
 assert.match(roster,/onbeforeunload=\{protectPageExit\}/);
 assert.match(roster,/manageNavigationGuard=\{false\}/);
 assert.match(roster,/beforeNavigate\(navigation=>/);
 const profile=read('AdminPlayerPrivateProfilePanel.svelte');
 assert.match(profile,/manageNavigationGuard=true/);
 assert.match(profile,/if\(!manageNavigationGuard\|\|!browser/);
 assert.match(profile,/if\(manageNavigationGuard&&editState!=='clean'\)/);
});
