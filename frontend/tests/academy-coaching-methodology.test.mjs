import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {methodologyAges,coachingMethods,coachingPrinciples,methodologySources,methodologyHref,
 canReadCoachingMethodology,groupMethodologyAge,methodTheme,selectedMethodology,applyMethodTheme,
 recommendedMinutes,inspectMethodologySequence} from '../src/lib/admin/coaching-methodology.ts';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
const user=(role,permissions,ids=['lefteria_fc_academy'])=>({id:'synthetic',username:'synthetic',name:'Synthetic',role,permissions,organizations:ids.map(id=>({id,name:id}))});
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');

test('seven Academy age methods retain user durations and distinct FIFA / Academy provenance',()=>{
 assert.deepEqual(coachingMethods.map(m=>m.age),[...methodologyAges]);
 assert.deepEqual(coachingMethods.slice(0,4).map(m=>m.duration),[[20,15,25],[15,20,25],[15,20,25],[15,30,25]]);
 assert.equal(recommendedMinutes('U8'),60);assert.equal(recommendedMinutes('U10'),60);assert.equal(recommendedMinutes('U12'),70);
 for(const age of ['U14','U16','U18'])assert.equal(recommendedMinutes(age),null);
 assert.ok(coachingMethods.slice(-2).every(m=>m.source.includes('Επέκταση ΛΕΥΤΕΡΙΑ')));
 assert.equal(coachingPrinciples.length,6);assert.equal(methodologySources.length,5);
 assert.ok(methodologySources.every(x=>x.href.startsWith('https://www.fifatrainingcentre.com/')));
});
test('Academy-only staff methodology never grants School or private drill authority',()=>{
 for(const actor of [user('super_admin',['*:*']),user('coach',['training:read_assigned']),user('manager',['academy:read']),user('manager',['training:read'])]){
  assert.equal(canReadCoachingMethodology(actor),true);
  const areas=workspaceDirectoryFor(actor);
  assert.ok(areas.find(a=>a.id==='football')?.links.some(x=>x.href===methodologyHref));
  assert.ok(!areas.find(a=>a.id==='education')?.links.some(x=>x.href===methodologyHref));
 }
 for(const actor of [null,user('coach',[]),user('coach',['training:read_assigned'],['lefteria_fc']),user('manager',['academy:read'],[]),user('manager',['academy:read'],['lefteria_fc']),user('editor',['*:*']),user('marketing',['*:*']),user('cashier',['*:*']),user('accountant',['*:*'])]){
  assert.equal(canReadCoachingMethodology(actor),false);
  if(actor)assert.ok(!workspaceDirectoryFor(actor).flatMap(a=>a.links).some(x=>x.href===methodologyHref));
 }
});
test('group-name suggestions are conservative and explicit application preserves themes',()=>{
 assert.equal(groupMethodologyAge('U8 Lions'),'U8');assert.equal(groupMethodologyAge('u12 - Lions'),'U12');
 assert.equal(groupMethodologyAge('U8 / U8'),'U8');
 for(const name of ['2018 Lions','U8/U10','U8/U9','U10 U11','U12 / U13','U12/U15','U80','U11','', 'AU8B'])assert.equal(groupMethodologyAge(name),null);
 assert.equal(selectedMethodology([methodTheme('U8'),methodTheme('U10')]),null);
 assert.deepEqual(applyMethodTheme(['Πάσα',methodTheme('U8')],'U12'),['Πάσα',methodTheme('U12')]);
 assert.equal(selectedMethodology(['Πάσα',methodTheme('U12')]),'U12');
 assert.equal(applyMethodTheme(Array.from({length:12},(_,i)=>'topic'+i),'U8'),null);
});
const row=(category,duration_minutes,age_band='u6-u8')=>({category,duration_minutes,age_band});
test('phase inspection respects exact boundaries, game category, age band and total',()=>{
 assert.equal(inspectMethodologySequence('U8',60,[row('game',15),row('technical',20),row('game',25)]).matches,true);
 assert.equal(inspectMethodologySequence('U8',60,[row('game',7),row('game',8),row('technical',10),row('tactical',10),row('game',12),row('game',13)]).matches,true);
 assert.equal(inspectMethodologySequence('U10',60,[row('game',15,'u9-u11'),row('technical',20,'u9-u11'),row('game',25,'all')]).matches,true);
 assert.equal(inspectMethodologySequence('U12',70,[row('game',15,'u12-u14'),row('technical',10,'u12-u14'),row('tactical',20,'u12-u14'),row('game',25,'u12-u14')]).matches,true);
 for(const sequence of [[row('game',10),row('technical',25),row('game',25)],[row('technical',15),row('technical',20),row('game',25)],[row('game',15),row('technical',20),row('technical',25)],[row('game',15),row('technical',20,'u15-u18'),row('game',25)],[row('game',15),row('technical',20),row('game',24)],[],[row('game',NaN)]])assert.equal(inspectMethodologySequence('U8',60,sequence).matches,false);
 assert.equal(inspectMethodologySequence('U18',80,[row('technical',30,'u15-u18'),row('game',50,'u15-u18')]).matches,true);
});
test('guide and integrated staff surfaces compile without changing existing training approval or School entry',()=>{
 for(const path of ['src/routes/admin/academy/methodology/+page.svelte','src/lib/admin/AdminFrame.svelte','src/lib/admin/AdminAcademyTrainingPlans.svelte','src/lib/admin/AdminTrainingDrillBuilder.svelte','src/lib/admin/AdminGroupWorkspace.svelte','src/routes/admin/schedule/+page.svelte','src/routes/admin/drills/+page.svelte']){
  assert.ok(compile(read(path),{filename:path,generate:'server'}).js.code.length>0,path);
 }
 const page=read('src/routes/admin/academy/methodology/+page.svelte');
 assert.match(page,/canReadCoachingMethodology/);assert.match(page,/academy-methodology-denied/);
 const planner=read('src/lib/admin/AdminAcademyTrainingPlans.svelte');
 assert.ok(planner.includes('applyMethodTheme(form.themes??[],methodAge)'));assert.ok(planner.includes('matchingTrainingMetadata(payload,body)'));
 const builder=read('src/lib/admin/AdminTrainingDrillBuilder.svelte');
 assert.ok(builder.includes('inspectMethodologySequence(methodAge,plan.duration_minutes,sequence)'));
 assert.ok(builder.includes('deliveryMode?completeTrainingSession(sequence,plan.duration_minutes):validTrainingDrillSequence(sequence,plan.duration_minutes)'));
 assert.doesNotMatch(read('src/lib/admin/coaching-methodology.ts'),/\/admin\/hub|drill_source_key|learner_units/);
});

test('new-draft age suggestion and explicit application do not rewrite an existing plan',()=>{
 const planner=read('src/lib/admin/AdminAcademyTrainingPlans.svelte');
 const start=planner.indexOf('  function reset(){'),end=planner.indexOf("  const base=",start);
 const applyStart=planner.indexOf('  function applyMethod(){'),applyEnd=planner.indexOf('  let form=',applyStart);
 assert.ok(start>=0&&end>start&&applyStart>=0&&applyEnd>applyStart);
 const handlers=(planner.slice(start,end)+planner.slice(applyStart,applyEnd)).replace('row:TrainingPlanDraft','row');
 const factory=new Function('groupName','groupMethodologyAge','recommendedMinutes','selectedMethodology','applyMethodTheme','coachingMethod',`
   let themeText='',editing=null,editorOpen=false,archiveConfirmed=false,reviewConfirmed=null,publishConfirmed=false,preview=null,notice='',error='',cancellationTarget=null,cancellationConfirmed=false,cancellationReason='',methodAge='',form={},seriesOpen=false,allowed=true,canWrite=true,saving=false;
   const from='2027-01-01',emptyTrainingMetadata=()=>({intensity:'',arrival_time:'',themes:[]}),coachEditable=()=>true;
   ${handlers.replace('if(!method||','if(!coachingMethod(methodAge)||')}
   return {reset,edit,applyMethod,snapshot:()=>({form:structuredClone(form),methodAge}),choose:age=>{methodAge=age;}};
 `);
 const create=name=>factory(name,groupMethodologyAge,recommendedMinutes,selectedMethodology,applyMethodTheme,age=>methodologyAges.includes(age));
 for(const [name,age,duration] of [['U8 Lions','U8',60],['U10','U10',60],['U12','U12',70],['U8/U9','',75]]){
   const h=create(name);h.reset();assert.equal(h.snapshot().methodAge,age);assert.equal(h.snapshot().form.duration_minutes,duration);assert.deepEqual(h.snapshot().form.themes,[]);
 }
 const h=create('U8 Lions'),existing={status:'draft',day:'2027-01-03',start_time:'17:00',duration_minutes:80,title:'Existing',location:'Field',notes:'Original',themes:['Πάσα']};
 h.edit(existing);assert.equal(h.snapshot().form.duration_minutes,80);assert.deepEqual(h.snapshot().form.themes,['Πάσα']);
 h.choose('U12');assert.equal(h.snapshot().form.duration_minutes,80);h.applyMethod();assert.equal(h.snapshot().form.duration_minutes,70);assert.deepEqual(h.snapshot().form.themes,['Πάσα',methodTheme('U12')]);
 assert.equal(existing.duration_minutes,80);assert.deepEqual(existing.themes,['Πάσα']);
});
