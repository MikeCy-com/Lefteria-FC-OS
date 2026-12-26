import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
test('team directory and focused team do not render duplicate overview controls',()=>{
 const groups=read('routes/admin/groups/+page.svelte'),workspace=read('lib/admin/AdminGroupWorkspace.svelte');
 for(const [name,source] of [['groups',groups],['workspace',workspace]])assert.doesNotThrow(()=>compile(source,{filename:name+'.svelte',generate:'server'}));
 assert.doesNotMatch(groups,/Ζωντανή εικόνα των ομάδων|ΔΗΜΙΟΥΡΓΙΑ · ΕΛΕΓΧΟΣ ΔΙΚΑΙΩΜΑΤΩΝ/);
 assert.match(groups,/canCreate && showCreate && !focusedGroup/);
 assert.match(groups,/!focusedGroup&&directoryView==='groups'/);
 assert.match(groups,/group_id:group.id/);
 assert.match(workspace,/Ρόστερ \(\{group.active_players\}\)/);
 assert.match(workspace,/groupName=\{group.name\}/);
});
test('training and matches expose explicit creation controls and preserve real forms',()=>{
 const training=read('lib/admin/AdminAcademyTrainingPlans.svelte'),matches=read('lib/admin/AdminGroupMatchDraftPanel.svelte');
 for(const [name,source] of [['training',training],['matches',matches]])assert.doesNotThrow(()=>compile(source,{filename:name+'.svelte',generate:'server'}));
 assert.match(training,/canManage && allowed && seriesOpen/);
 assert.match(training,/canWrite && editorOpen/);
 assert.match(training,/const taskOpen=\$derived\(editorOpen\|\|seriesOpen\|\|!!drillTarget\|\|!!preview\|\|!!cancellationTarget\)/);
 assert.match(training,/\{#if !taskOpen&&!loadFailed\}\s*<div class="plan-toolbar">/);
 assert.match(training,/onClose=\{\(\)=>seriesOpen=false\}/);
 assert.match(training,/onclick=\{\(\)=>edit\(plan\)\}/);
 assert.match(matches,/groupName\} readonly/);
 assert.match(matches,/void submitDraft\(\)/);
});
