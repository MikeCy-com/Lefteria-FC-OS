import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {schoolPlayerCalendarHistoryUrl,readSchoolPlayerCalendarHistory} from '../src/lib/admin/training-school-player-calendar-history.ts';

const player='canonical-personal-calendar',initial={mode:'normal',not_before:null};
const values=revision=>revision%3===0?{...initial}:revision%3===1?{mode:'paused',not_before:null}:
  {mode:'not_before',not_before:'2025-07-20T08:00:00Z'};
function fixture(latest=0,cursor=null){
  const first=Math.min(latest,cursor===null?latest:cursor-1),count=Math.min(25,first),last=first-count+1;
  return {organization_id:'lefteria_fc_academy',can_view_reasons:true,player_id:player,latest_revision:latest,
    initial_values:{...initial},next_before_revision:count&&last>1?last:null,
    entries:Array.from({length:count},(_,index)=>{const revision=first-index;return {revision,
      recorded_at:revision%2?'2026-12-14T12:00:00Z':'2026-12-13T12:00:00Z',reason:'Synthetic recorded personal decision '+revision,
      before:values(revision-1),after:values(revision)};})};
}
const read=(value,cursor=null)=>readSchoolPlayerCalendarHistory(value,player,true,cursor);

test('personal history keeps baseline and recorded reset distinct without inventing an expiry event',()=>{
  assert.deepEqual(read(fixture()),fixture());
  assert.deepEqual(read(fixture(3)),fixture(3));
  const page=read(fixture(3));
  assert.equal(page.entries[0].after.mode,'normal');assert.equal(page.entries[0].revision,3);
  assert.equal(page.entries[1].after.not_before,'2025-07-20T08:00:00Z');
  assert.equal(page.entries.length,3);assert.deepEqual(page.entries[2].before,initial);
});

test('bounded revision pages replace one another and allow a new live head between reads',()=>{
  const first=fixture(27),older=fixture(28,3);
  assert.deepEqual(read(first),first);assert.equal(first.entries.length,25);assert.equal(first.next_before_revision,3);
  assert.deepEqual(read(older,3),older);assert.deepEqual(older.entries.map(row=>row.revision),[2,1]);
  assert.equal(older.latest_revision,28);assert.equal(older.next_before_revision,null);
  assert.deepEqual(read(fixture(28,1),1),fixture(28,1));
  assert.equal(read(fixture(28,1)),null,'An exhausted older page is not a valid newest page');
  assert.deepEqual(read(fixture(2,2147483646),2147483646),fixture(2,2147483646));
  assert.deepEqual(read(fixture(2147483646)),fixture(2147483646));
});

test('history URLs encode one canonical player and only the permitted exclusive cursor',()=>{
  const base=schoolPlayerCalendarHistoryUrl('player & /2');
  assert.equal(base,'/api/admin/hub/players/player%20%26%20%2F2/school-calendar-history');
  assert.equal(schoolPlayerCalendarHistoryUrl(player,1),'/api/admin/hub/players/'+player+'/school-calendar-history?before_revision=1');
  assert.equal(new URL(schoolPlayerCalendarHistoryUrl(player,2147483646),'https://isolated.invalid').searchParams.get('before_revision'),'2147483646');
  for(const cursor of [0,-1,1.5,2147483647,'1','01','+1',NaN,Infinity])assert.equal(schoolPlayerCalendarHistoryUrl(player,cursor),null);
  for(const id of ['',' player','player\n','x'.repeat(129)])assert.equal(schoolPlayerCalendarHistoryUrl(id),null);
});

test('only the exact seven-root Super Admin player projection can become history state',()=>{
  const page=fixture(2);
  for(const permission of [false,null,1,'true'])assert.equal(readSchoolPlayerCalendarHistory(page,player,permission),null);
  assert.equal(readSchoolPlayerCalendarHistory(page,'other-player',true),null);
  for(const value of [null,[],{}, {...page,organization_id:'lefteria_fc'},{...page,can_view_reasons:false},{...page,player_id:'other-player'},
    {...page,can_edit:true},{...page,evaluated_at:'2026-12-14T12:00:00Z'},{...page,learner_id:'private'},
    {...page,initial_values:{mode:'paused',not_before:null}},{...page,initial_values:{...initial,scope:'all'}},
    ...[-1,0.5,'2',2147483647].map(latest_revision=>({...page,latest_revision}))])assert.equal(read(value),null);
});

test('missing, duplicated, reordered or oversized pages and incorrect next cursors fail as a whole',()=>{
  const page=fixture(27);
  for(const entries of [page.entries.slice(1),[page.entries[0],...page.entries], [...page.entries].reverse(),
    page.entries.map((entry,index)=>index===4?page.entries[3]:entry),page.entries.map((entry,index)=>index===24?{...entry,revision:1}:entry)])
    assert.equal(read({...page,entries}),null);
  for(const next_before_revision of [null,0,1,2,4,27,'3'])assert.equal(read({...page,next_before_revision}),null);
  assert.equal(read({...fixture(2),next_before_revision:1}),null);
  assert.equal(read(fixture(27,3),4),null,'The parser must bind the page to the requested exclusive cursor');
});

test('before/after comparisons require the true baseline and adjacent values at timestamp precision',()=>{
  const badBaseline=fixture(1);badBaseline.entries[0].before={mode:'paused',not_before:null};assert.equal(read(badBaseline),null);
  const broken=fixture(3);broken.entries[0].before={...initial};assert.equal(read(broken),null);
  const precise=fixture(3);
  precise.entries[0].before.not_before='2025-07-20T08:00:00.0000001Z';
  precise.entries[1].after.not_before='2025-07-20T10:00:00.0000001+02:00';
  assert.deepEqual(read(precise),precise,'Equivalent UTC instants are the same saved value');
  precise.entries[1].after.not_before='2025-07-20T10:00:00.0000002+02:00';assert.equal(read(precise),null);
});

test('revisions govern order while equal/backward times and original historical dates are accepted',()=>{
  assert.deepEqual(read(fixture(5)),fixture(5));
  const equal=fixture(5);equal.entries.forEach(entry=>{entry.recorded_at='2026-12-14T12:00:00.1234567Z';});
  assert.deepEqual(read(equal),equal);
  for(const timestamp of ['invalid','2026-12-14T12:00:00','2026-02-30T12:00:00Z','2026-12-14T24:00:00Z',
    '2026-12-14T12:00:60Z','0000-12-14T12:00:00Z','2026-12-14T12:00:00+15:00','2026-12-14T12:00:00.12345678Z']){
    const page=fixture(3);page.entries[1].recorded_at=timestamp;assert.equal(read(page),null);
  }
});

test('a malformed nonfirst entry cannot expose partial decisions or private metadata',()=>{
  for(const change of [{actor_id:'private'},{request_id:'private'},{player_name:'private'},
    {reason:null},{reason:'short'},{reason:' padded reason'},{reason:'Synthetic\nreason'},
    {after:{mode:'normal',not_before:'2026-12-20T10:00:00Z'}},{after:{mode:'not_before',not_before:null}},
    {after:{mode:'unknown',not_before:null}},{before:{mode:'paused',not_before:null,not_before_local:null}}]){
    const page=fixture(3);page.entries[1]={...page.entries[1],...change};assert.equal(read(page),null);
  }
});

test('history compiles inside the independent calendar with start-generation invalidation and parent busy blocking',()=>{
  const source=name=>readFileSync(new URL('../src/lib/admin/'+name,import.meta.url),'utf8');
  const history=source('AdminTrainingSchoolPlayerCalendarHistory.svelte'),parent=source('AdminTrainingSchoolPlayerCalendar.svelte');
  assert.ok(compile(history,{filename:'AdminTrainingSchoolPlayerCalendarHistory.svelte',generate:'client'}).js.code.length>100);
  assert.ok(compile(parent,{filename:'AdminTrainingSchoolPlayerCalendar.svelte',generate:'client'}).js.code.length>100);
  assert.match(parent,/let epoch=\$state\(0\)/);
  assert.match(parent,/<\/fieldset>\s*\{\/if\}\s*<AdminTrainingSchoolPlayerCalendarHistory/);
  assert.match(parent,/canView=\{canEdit&&!busy\} contextRevision=\{epoch\}/);
  assert.doesNotMatch(history,/timingAllowed|training-progress|onEditState|localStorage|sessionStorage|method:'POST'/);
});
