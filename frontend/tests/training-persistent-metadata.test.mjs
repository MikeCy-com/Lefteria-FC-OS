import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validTrainingPlanForm,validTrainingPlanDraft,matchingTrainingMetadata} from '../src/lib/admin/academy-training-plans.ts';
import {trainingSeries,seriesPlanStatus} from '../src/lib/admin/academy-training-series.ts';
const form={day:'2027-01-04',start_time:'17:00',duration_minutes:60,title:'Training',location:'Pitch',notes:'',intensity:'medium',arrival_time:'16:45',themes:['Passing','First touch']};
test('draft metadata validates intensity, arrival time and themes, while accepting older drafts',()=>{
  assert.equal(validTrainingPlanForm(form),true);
  for(const change of [{intensity:'extreme'},{arrival_time:'17:01'},{arrival_time:'24:00'},{themes:['Passing','Passing']},{themes:['']},{themes:[' leading']},{themes:['x'.repeat(81)]},{themes:Array.from({length:13},(_,i)=>'topic '+i)}])assert.equal(validTrainingPlanForm({...form,...change}),false);
  const draft={...form,id:'12345678-1234-1234-1234-123456789abc',organization_id:'lefteria_fc_academy',group_id:'g',status:'draft',version:1};
  assert.equal(validTrainingPlanDraft(draft,'g'),true);
  const {intensity,arrival_time,themes,...legacy}=draft;
  assert.equal(validTrainingPlanDraft(legacy,'g'),true);
  assert.equal(matchingTrainingMetadata(draft,form),true);
  assert.equal(matchingTrainingMetadata({...draft,arrival_time:'16:40'},form),false);
  assert.equal(matchingTrainingMetadata({...draft,themes:[]},form),false);
  assert.equal(matchingTrainingMetadata({arrival_time:null},{arrival_time:''}),true);
});
test('recurring sessions keep the metadata and reject late arrivals or mismatched existing drafts',()=>{
  const input={start:'2027-01-04',end:'2027-01-10',title:form.title,location:form.location,notes:'',intensity:form.intensity,themes:form.themes,slots:[{weekday:1,start_time:'17:00',duration_minutes:60,arrival_time:'16:45'},{weekday:3,start_time:'18:00',duration_minutes:70,arrival_time:'17:45'}]};
  const rows=trainingSeries(input);
  assert.deepEqual(rows?.map(({intensity,arrival_time,themes})=>({intensity,arrival_time,themes})),[{intensity:'medium',arrival_time:'16:45',themes:form.themes},{intensity:'medium',arrival_time:'17:45',themes:form.themes}]);
  assert.equal(seriesPlanStatus(rows[0],[{...rows[0],status:'draft'}]),'existing');
  assert.equal(seriesPlanStatus(rows[0],[{...rows[0],status:'draft',intensity:'low'}]),'conflict');
  assert.equal(trainingSeries({...input,slots:[{...input.slots[0],arrival_time:'17:01'}]}),null);
});
test('both existing editors compile and verify saved metadata',()=>{
  for(const name of ['AdminAcademyTrainingPlans','AdminTrainingSeriesPanel']){
    const source=readFileSync(new URL('../src/lib/admin/'+name+'.svelte',import.meta.url),'utf8');
    assert.match(source,/matchingTrainingMetadata/);
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  }
  const api=readFileSync(new URL('../../backend/src/LefteriaFc.Api/Attendance/AdminAcademyTrainingPlanEndpoints.cs',import.meta.url),'utf8');
  assert.match(api,/write_admin_academy_training_plan_metadata/);
  assert.match(api,/body.Themes.Length>12/);
  assert.match(api,/arrivalTime>start/);
});
