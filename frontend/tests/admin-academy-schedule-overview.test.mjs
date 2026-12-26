import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {academyMonthWindow,isAcademyScheduleGroupList,isAcademyTrainingList,upcomingAcademySessions}
  from '../src/lib/admin/academy-schedule.ts';

const component=readFileSync(new URL('../src/routes/admin/schedule/+page.svelte',import.meta.url),'utf8');
const catalog=readFileSync(new URL('../src/lib/admin/module-catalog.ts',import.meta.url),'utf8');
const scope='lefteria_fc_academy';
const good={organization_id:scope,group_id:'u12',from:'2026-11-01',to:'2026-11-30',total:3,
  sessions:[{id:'t1',day:'2026-11-19',title:'Training 1',is_cancelled:false,is_archived:false},
    {id:'t2',day:'2026-11-20',title:'Training 2',is_cancelled:true,is_archived:false},
    {id:'t3',day:'2026-11-03',title:'Training 3',is_cancelled:false,is_archived:false}]};
test('Academy schedule validates organization, group, date and session identifiers',()=>{
  assert.deepEqual(academyMonthWindow('2026-02'),{start:'2026-02-01',end:'2026-02-28'});
  assert.deepEqual(academyMonthWindow('2028-02'),{start:'2028-02-01',end:'2028-02-29'});
  assert.equal(academyMonthWindow('2026-13'),null);
  assert.equal(isAcademyTrainingList(good,'u12','2026-11-01','2026-11-30'),true);
  assert.equal(isAcademyTrainingList({...good,organization_id:'lefteria_fc'},'u12',good.from,good.to),false);
  assert.equal(isAcademyTrainingList({...good,group_id:'u10'},'u12',good.from,good.to),false);
  assert.equal(isAcademyTrainingList({...good,sessions:[{...good.sessions[0],day:'2026-12-20'}]},'u12',good.from,good.to),false);
  assert.equal(isAcademyTrainingList({...good,sessions:[good.sessions[0],good.sessions[0]]},'u12',good.from,good.to),false);
  assert.equal(isAcademyTrainingList({...good,total:0},'u12',good.from,good.to),false);
  assert.deepEqual(upcomingAcademySessions(good,'2026-11-13').map(x=>x.id),['t1']);
});
test('Academy schedule rejects foreign, duplicate or invalid groups',()=>{
  const dir={organization_id:scope,ready:true,groups:[{id:'u12',name:'U12',kind:'academy_group',active_players:11}]};
  assert.equal(isAcademyScheduleGroupList(dir),true);
  assert.equal(isAcademyScheduleGroupList({...dir,organization_id:'lefteria_fc'}),false);
  assert.equal(isAcademyScheduleGroupList({...dir,groups:[dir.groups[0],dir.groups[0]]}),false);
});
test('only an omitted group defaults to the first authorized group',()=>{
  assert.match(component,/page\.url\.searchParams\.getAll\('group_id'\)\.length>1/);
  assert.match(component,/requestedGroup===null\?\(data\.groups\[0\]\?\.id\?\?''\)/);
  assert.match(component,/duplicateGroup\?'':\(data\.groups\.find\(g=>g\.id===requestedGroup\)\?\.id\?\?''\)/);
  assert.match(component,/!group\|\|!groups\.some\(g=>g\.id===group\)/);
  assert.match(component,/Το τμήμα του συνδέσμου δεν είναι διαθέσιμο/);
});
test('schedule separates calendar and plan loading and keeps pending tasks in scope',()=>{
  assert.match(component,/task===null&&sessions\?\.sessions\.length===0/);
  assert.match(component,/showingPlans && window && groupId && groups\.some/);
  assert.match(component,/disabled=\{loadingGroups\|\|loadingSessions\|\|planBusy\}/);
  assert.match(component,/groupError\|\|error/);
  assert.match(component,/Δοκιμή ξανά/);
});
test('explicit plan requests skip the calendar but require a verified group and current access',()=>{
  assert.match(component,/!dates\|\|task==='plans'\)return;[\s\S]*?fetch\('\/api\/admin\/academy\/training\?'/);
  assert.doesNotMatch(component,/\/api\/admin\/academy\/training\/\?/);
  assert.match(component,/\{\/if\}\s*\{\/if\}\s*\{#if permitted && !loadingGroups && !groupError && showingPlans && window && groupId && groups\.some\(g=>g\.id===groupId\)\}/);
  assert.match(component,/res\.status===401\|\|res\.status===403\)\{\s*groups=\[\];groupId='';groupError=/);
  assert.doesNotMatch(component,/aria-pressed=\{showingPlans\} disabled=\{!!error\}/);
});
test('admin schedule uses real cookie-scoped APIs and assigned-coach or management grants',()=>{
  assert.match(component,/\['manager','super_admin'\]/);
  assert.match(component,/coachMode\?'training:read_assigned':'training:read'/);
  assert.match(component,/coachMode\?'training:write_assigned':'training:write'/);
  assert.match(component,/const coachMode=\$derived\(\$auth\.session\?\.user\.role==='coach'\)/);
  assert.match(component,/\/api\/admin\/academy\/training\/plans\/assigned-groups/);
  assert.match(component,/\/api\/admin\/football\/audiences/);
  assert.match(component,/organizations\.some\(org=>org\.id==='lefteria_fc_academy'\)/);
  assert.match(component,/\/api\/admin\/academy\/training\?/);
  assert.match(component,/credentials:'same-origin',cache:'no-store'/);
  assert.match(component,/onExpired|auth\.bootstrap\(\)/);
  assert.doesNotMatch(catalog,/id: 'academy_schedule'/);
  const workspace=readFileSync(new URL('../src/lib/admin/AdminGroupWorkspace.svelte',import.meta.url),'utf8');
  assert.match(workspace,/AdminAcademyTrainingPlans/);
  assert.match(workspace,/AdminGroupAttendancePanel/);
  assert.doesNotMatch(component,/method:'POST'|method:'DELETE'|sampleTraining|demoTraining|localStorage|playerPhone/);
  assert.ok(compile(component,{filename:'AdminAcademySchedule.svelte',generate:'server'}).js.code.length>0);
});
