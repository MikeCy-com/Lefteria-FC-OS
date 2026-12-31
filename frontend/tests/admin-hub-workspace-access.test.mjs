import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile,parse} from 'svelte/compiler';
import {hubEditorialOrganizations,schoolManagementOrganizations,trainingHubOrganizations,hubOrganizationHint} from '../src/lib/admin/hub-workspace-access.ts';
import {resolveWorkspaceSection} from '../src/lib/admin/workspace-sections.ts';

const academy='lefteria_fc_academy',first='lefteria_fc';
const user=(role,permissions,owners=[academy])=>({role,permissions,organizations:owners.map(id=>({id,name:id}))});
const read=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
const page=read('routes/admin/hub/+page.svelte');
const school=read('lib/admin/AdminTrainingSchoolSettings.svelte');

test('Academy School entry does not depend on editorial news access',()=>{
  for(const role of ['manager','super_admin']){
    const actor=user(role,['academy:read'],[first,academy]);
    assert.deepEqual(schoolManagementOrganizations(actor),[academy]);
    assert.deepEqual(hubEditorialOrganizations(actor),[]);
    assert.deepEqual(trainingHubOrganizations(actor),[academy]);
    assert.equal(resolveWorkspaceSection('#hub-library',['hub-settings'],'hub-settings'),'hub-settings');
    assert.equal(resolveWorkspaceSection('',['hub-settings'],'hub-settings'),'hub-settings');
  }
});

test('editorial access retains its exact roles, news capability and organization grants',()=>{
  for(const role of ['manager','super_admin','editor']){
    const actor=user(role,['news:read'],[first,academy]);
    assert.deepEqual(hubEditorialOrganizations(actor),[first,academy]);
    assert.deepEqual(schoolManagementOrganizations(actor),[]);
    assert.deepEqual(trainingHubOrganizations(actor),[first,academy]);
    assert.deepEqual(hubEditorialOrganizations(user(role,['news:write'])),[]);
  }
  for(const role of ['marketing','coach','matchday_editor','accountant','cashier','unknown']){
    const actor=user(role,['*:*'],[first,academy]);
    assert.deepEqual(hubEditorialOrganizations(actor),[]);
    assert.deepEqual(schoolManagementOrganizations(actor),[]);
    assert.deepEqual(trainingHubOrganizations(actor),[]);
  }
  assert.deepEqual(schoolManagementOrganizations(user('editor',['*:*'])),[]);
});

test('union keeps user organization order and deduplicates without adding a grant',()=>{
  for(const owners of [[first,academy],[academy,first]]){
    const actor=user('manager',['news:*','academy:read'],[...owners,owners[0],'unrelated']);
    assert.deepEqual(trainingHubOrganizations(actor),owners);
    assert.deepEqual(schoolManagementOrganizations(actor),[academy]);
  }
  for(const actor of [null,user('super_admin',['*:*'],[]),user('manager',[],[academy]),user('manager',['academy:read'],[first])]){
    assert.deepEqual(trainingHubOrganizations(actor),[]);
  }
  assert.deepEqual(trainingHubOrganizations(user('super_admin',['*:*'],[first])),[first]);
  assert.deepEqual(schoolManagementOrganizations(user('super_admin',['*:*'],[first])),[]);
});

test('School deep link accepts one already-permitted organization and survives explicit switching',()=>{
  const permitted=trainingHubOrganizations(user('manager',['news:*','academy:read'],[first,academy]));
  const url=new URL('https://fixture.invalid/admin/hub?organization_id='+academy+'#hub-settings');
  assert.equal(hubOrganizationHint(url.searchParams,permitted),academy);
  url.searchParams.set('organization_id',first);
  assert.equal(hubOrganizationHint(url.searchParams,permitted),first);
  assert.equal(url.hash,'#hub-settings');
  for(const query of ['', 'organization_id=unknown', 'organization_id=',
    'organization_id='+first+'&organization_id='+academy,
    'organization_id='+academy+'&organization_id='+academy])
    assert.equal(hubOrganizationHint(new URLSearchParams(query),permitted),null);
  assert.equal(hubOrganizationHint(new URLSearchParams('organization_id='+academy),[first]),null);
  assert.equal(hubOrganizationHint(new URLSearchParams('organization_id='+first),[]),null);
  assert.match(page,/hubOrganizationHint\(page\.url\.searchParams,permitted\)/);
  assert.match(page,/hintedOrganization\?\?scopedAdminOrganization/);
  assert.match(page,/destination\.searchParams\.set\('organization_id',next\)/);
  assert.match(page,/destination\.hash=sectionHash/);
  assert.match(page,/await goto\(destination,\{reset:false\}\)/);
  assert.match(page,/permitted\.includes\(next\)/);
  assert.match(page,/window\.addEventListener\('popstate',sync\)/);
});

function elements(source){
  const found=[];
  const visit=(node,guards=[])=>{
    if(Array.isArray(node)){for(const child of node)visit(child,guards);return;}
    if(!node||typeof node!=='object')return;
    if(node.type==='IfBlock'){
      visit(node.consequent,[...guards,source.slice(node.test.start,node.test.end)]);
      visit(node.alternate,guards);
      return;
    }
    if(node.type==='RegularElement'||node.type==='Component')found.push({node,guards});
    for(const child of Object.values(node))if(child&&typeof child==='object')visit(child,guards);
  };
  visit(parse(source,{modern:true}).fragment);
  return found;
}
function attribute(node,name){
  const value=node.attributes?.find(item=>item.type==='Attribute'&&item.name===name)?.value;
  return Array.isArray(value)&&value.every(item=>item.type==='Text')?value.map(item=>item.data).join(''):null;
}

test('School-only page never mounts editorial panels or quiz navigation',()=>{
  assert.ok(compile(page,{filename:'routes/admin/hub/+page.svelte',generate:'client'}).js.code.length>0);
  const nodes=elements(page);
  const panels=['hub-library','hub-create','hub-ai','hub-review','hub-adult','hub-curriculum','hub-fans'];
  for(const id of panels){
    const panel=nodes.find(item=>attribute(item.node,'id')===id);
    assert.ok(panel,id);
    assert.ok(panel.guards.includes('canReadEditorial'),id+' must be unmounted without editorial access');
  }
  const quiz=nodes.find(({node})=>node.name==='a'&&page.slice(node.start,node.end).includes("href={quizPath+'?organization_id='+organization}"));
  assert.ok(quiz?.guards.includes('canReadEditorial'));
  const settings=nodes.find(item=>item.node.name==='AdminTrainingSchoolSettings');
  assert.ok(settings);
  assert.ok(!settings.guards.includes('canReadEditorial'));
  assert.ok(settings.guards.some(guard=>guard.includes('canSchoolSettings')));
  assert.match(page,/canReadContent=\{canReadEditorial\}/);
  assert.match(page,/if\(!browser\|\|!owner\|\|!editorialOrganizations\.includes\(owner\)\)return/);
  assert.match(page,/canWrite=\$derived\(canReadEditorial&&/);
  assert.match(page,/resolveWorkspaceSection\(sectionHash,sections,canReadEditorial\?'hub-library':'hub-settings'\)/);
});

test('Review and curriculum defer their requests until visited, independently of the library',()=>{
  const nodes=elements(page);
  for(const [name,id] of [['AdminTrainingReview','hub-review'],['AdminClassroomCurriculum','hub-curriculum']]){
    const component=nodes.find(item=>item.node.name===name);
    assert.ok(component.guards.includes('canReadEditorial'));
    assert.ok(component.guards.includes("opened['"+id+"']"),name);
    assert.ok(component.guards.some(guard=>guard.includes('super_admin')));
  }
  assert.match(page,/void scopeKey;\s*opened=\{\}/);
  assert.match(page,/opened\[activeSection\]=true/);
});

test('The Hub distinguishes inaccessible or failed lists from empty and filtered results',()=>{
  const nodes=elements(page);
  const state=id=>nodes.find(item=>attribute(item.node,'data-testid')===id);
  for(const id of ['hub-library-denied','hub-library-error','hub-library-empty','hub-library-filtered']){
    assert.ok(state(id)?.guards.includes('canReadEditorial'),id);
  }
  assert.match(page,/response\.status===403\)\{listIssue='denied';void auth\.bootstrap/);
  assert.match(page,/if\(!abort\.signal\.aborted\)listIssue='failed'/);
  assert.match(page,/onclick=\{\(\)=>statusFilter='all'\}/);
  assert.match(page,/const selected=invalidOwner\?null:hintedOrganization/);
  assert.match(page,/\{#if permitted\.length&&invalidOwner\}/);
  assert.match(page,/if\(!owner\|\|!canReadEditorial\|\|item\.organization_id!==owner\|\|busy\)return/);
});

test('School child retains write guards while editorial navigation defaults to hidden',()=>{
  assert.ok(compile(school,{filename:'AdminTrainingSchoolSettings.svelte',generate:'client'}).js.code.length>0);
  assert.match(school,/canReadContent=false/);
  for(const item of elements(school).filter(item=>attribute(item.node,'href')))
    assert.ok(item.guards.includes('canReadContent'),attribute(item.node,'href'));
  assert.match(page,/canEdit=\{canReviewAcademy\|\|schoolWriter\}/);
  assert.match(page,/canReview=\{canReviewAcademy\}/);
  assert.match(school,/\{#if canEdit&&!schoolManager\}<AdminTrainingSchoolGroupCalendar/);
  assert.match(school,/<AdminTrainingSchoolCadence \{actorId\} \{canEdit\}/);
  assert.match(school,/<AdminTrainingSchoolAssessment \{actorId\} \{canEdit\}/);
});

test('editorial changes guard links, history, tab close and explicit logout only while authenticated',()=>{
  assert.match(page,/const revisionDirty=\$derived\(textDirty\|\|imageDirty\)/);
  assert.match(page,/const imageDirty=\$derived\(imageFile!==null\|\|!!imageAlt\)/);
  assert.match(page,/const humanDirty=\$derived\(!!humanTitle\|\|!!humanBody\|\|humanKind!==draftDefaults\.kind\|\|\s*humanParent!==draftDefaults\.parent\|\|humanPlayer!==draftDefaults\.player\|\|humanAgeRestricted\)/);
  assert.match(page,/const hasUnsavedWork=\$derived\(\$auth\.status==='authenticated'&&canWrite&&\(revisionDirty\|\|humanDirty\|\|agentDirty\|\|readingPanel\?\.editing\(\)\|\|studioPanel\?\.editing\(\)\)\)/);
  assert.match(page,/activeSection==='px-reading'&&section!==activeSection&&readingPanel\?\.editing\(\)&&\s*!window\.confirm/);
  assert.ok(page.includes('agentPanel?.hasUnsavedSettings()===true'));
  assert.match(page,/\{#if activeSection==='px-agents'\|\|agentDirty\}\s*<div hidden=\{activeSection!=='px-agents'\}>\s*<PlayerXAgents bind:this=\{agentPanel\}/);
  assert.match(page,/const mayLeaveHub=\(\)=>!hasUnsavedWork\|\|window\.confirm/);
  const guard=page.slice(page.indexOf('beforeNavigate(navigation=>'),page.indexOf('function resetHumanDraft()'));
  assert.match(guard,/if\(!browser\|\|!hasUnsavedWork\)return/);
  assert.match(guard,/if\(navigation.type==='leave'\)\{navigation.cancel\(\);return;\}/);
  assert.match(guard,/if\(!mayLeaveHub\(\)\)navigation.cancel\(\)/);
  assert.match(page,/onLogout=\{\(\)=>\{if\(mayLeaveHub\(\)\)void auth.logout\(\);\}\}/);
  assert.match(page,/\$auth.status==='anonymous'\)void goto\('\/admin\/login'/);
});

test('same-owner Hub links preserve work and selector approval applies to one exact destination',()=>{
  assert.match(page,/!navigation.willUnload&&target\?\.pathname===page.url.pathname/);
  assert.match(page,/target.searchParams.has\('organization_id'\)\s*\?hubOrganizationHint\(target.searchParams,permitted\)\s*:scopedAdminOrganization\(workspaceUser,defaultOwners\)/);
  assert.match(page,/if\(owner===organization\)return/);
  assert.match(page,/!permitted.includes\(next\)\|\|!mayLeaveHub\(\)/);
  assert.match(page,/navigation.type==='goto'&&target.href===confirmedDestination/);
  assert.match(page,/confirmedDestination=destination.href;[\s\S]*?await goto\(destination,[\s\S]*?finally\{confirmedDestination=null;\}/);
});

test('in-flight editorial saves lock mutable inputs and only confirmed creation clears a new draft',()=>{
  const inputs=elements(page).filter(({node})=>['select','input','textarea'].includes(node.name)&&
    (attribute(node,'type')==='file'||node.attributes.some(a=>a.type==='BindDirective'&&/^(human|revision|image)/.test(a.expression.name))));
  assert.equal(inputs.length,12);
  for(const {node} of inputs)assert.match(page.slice(node.start,node.end),/disabled=\{busy\}/);
  const save=page.slice(page.indexOf('async function createHumanDraft()'),page.indexOf('function reviewInputValid('));
  assert.equal(save.match(/resetHumanDraft\(\)/g)?.length,1);
  assert.match(save,/response.status!==201[\s\S]*?request!==detailRequest[\s\S]*?resetHumanDraft\(\);success=/);
});

test('losing editorial access clears private state and invalidates late editorial responses',()=>{
  const before=user('manager',['academy:read','news:read','news:write']);
  const after=user('manager',['academy:read']);
  assert.deepEqual(trainingHubOrganizations(before),trainingHubOrganizations(after));
  assert.deepEqual(hubEditorialOrganizations(after),[]);
  assert.match(page,/void scopeKey;[\s\S]*?resetHumanDraft\(\);statusFilter='all'/);
  assert.match(page,/function resetHumanDraft\(\)\{\s*humanTitle='';humanBody='';humanKind=draftDefaults\.kind/);
  assert.match(page,/items=\[\];detail=null;detailRequest\+\+;inspected=\[\];showPreview=null;error=null;loading=false/);
  assert.match(page,/return\(\)=>abort\.abort\(\)/);
  for(const name of ['runAction','requestAiBrief','createHumanDraft','reviseDraft','quarantineImage','returnRejectedForRevision','rejectImage']){
    const start=page.indexOf('async function '+name+'(');
    assert.ok(start>=0,name);
    const end=page.indexOf('\n  async function ',start+1);
    const action=page.slice(start,end<0?page.indexOf('</script>',start):end);
    assert.match(action,/const request=detailRequest/,name);
    assert.match(action,/request[!=]==detailRequest/,name);
  }
  assert.doesNotMatch(page,/localStorage|sessionStorage|\{@html|innerHTML/);
});

test('school lessons default to players and the club editor keeps parent articles',()=>{
  assert.ok(page.includes("?{kind:'course' as const,parent:false,player:true}"));
  assert.ok(page.includes(":{kind:'article' as const,parent:true,player:false}"));
  assert.ok(page.includes("audience=operator?'player':'parent'"));
  assert.equal(page.split('scopedAdminOrganization(workspaceUser,defaultOwners)').length,3);
  assert.ok(page.includes("dedicated&&permitted.includes('lefteria_fc_academy')"));
  assert.ok(page.includes('workspaceUser?.organizations.map(org=>org.id),organization,dedicated'));
  const reset=page.indexOf('void scopeKey;void reload;');
  assert.ok(reset>=0&&page.indexOf('const link=takeSchoolDraft(page.url,owner)')>reset);
});
