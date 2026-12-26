import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {entryRouteGroups} from '../../deploy/preview/generate-edge.mjs';

const read = path => readFileSync(new URL(path,import.meta.url),'utf8');
const contract = JSON.parse(read('../../contracts/openapi.json'));
const routes = new Map(entryRouteGroups(contract).map(({method,expression}) => [method,new RegExp(expression)]));

test('Academy collection requests use the paths accepted by the preview edge',()=>{
  const paths = [
    ['routes/admin/drills/+page.svelte','drills',['GET','POST']],
    ['routes/admin/attendance/+page.svelte','training',['GET']],
    ['lib/admin/AdminGroupAttendancePanel.svelte','training',['GET']],
    ['lib/admin/AdminGroupCalendar.svelte','training',['GET']],
    ['lib/admin/AdminAcademyTrainingPlans.svelte','training/plans',['GET','POST']],
    ['lib/admin/AdminTrainingSeriesPanel.svelte','training/plans',['GET','POST']]
  ];
  for(const [file,collection,methods] of paths){
    const source=read('../src/'+file);
    const base=source.match(/const base='([^']+)'/)?.[1];
    assert.equal(base,'/api/admin/academy/'+collection,file);
    assert.ok(source.includes("base+'?"),file);
    assert.ok(!source.includes("/?"),file);
    for(const method of methods){
      assert.match(base,routes.get(method),file+' '+method);
      assert.doesNotMatch(base+'/',routes.get(method),file+' trailing slash');
    }
  }
});

test('the Academy registrations list and dashboard use the exact CRM collection route',()=>{
  const path='/api/admin/crm/academy/leads';
  assert.match(path,routes.get('GET'));
  assert.doesNotMatch(path+'/',routes.get('GET'));
  for(const file of ['routes/admin/leads/+page.svelte','lib/admin/AdminClubMetrics.svelte']){
    const source=read('../src/'+file);
    assert.ok(source.includes(path+'?'),file);
    assert.ok(!source.includes(path+'/?'),file);
  }
});

test('update and review requests retain a separator before every Academy child resource',()=>{
  const plans=read('../src/lib/admin/AdminAcademyTrainingPlans.svelte');
  const drills=read('../src/routes/admin/drills/+page.svelte');
  for(const source of [plans,drills]){
    assert.ok(source.includes("base+'/'+encodeURIComponent("));
    assert.ok(!source.includes('base+encodeURIComponent('));
  }
  assert.ok(plans.includes("base+'/approvals?'"));
  assert.ok(plans.includes("base+'/publications?'"));
  assert.ok(drills.includes("base+'/proposals/'"));
});
