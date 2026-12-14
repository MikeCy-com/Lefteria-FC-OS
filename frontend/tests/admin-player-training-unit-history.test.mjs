import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {playerTrainingUnitHistoryUrl,readPlayerTrainingUnitHistory} from '../src/lib/admin/player-training-unit-history.ts';

const player='fixture-player',released='2026-03-27T09:10:11.1234567Z';
const row=(unit_number,attempt=0,assessment=null)=>({unit_number,attempt,released_at:released,lesson_completed:assessment!==null,assessment});
const page=(entries=[row(7,1),row(7,0,{score:0,total:3}),row(4,0,{score:20,total:20})],next_before=null)=>({
  organization_id:'lefteria_fc_academy',player_id:player,evaluated_at:'2026-12-14T12:00:00Z',status:'recorded',next_before,entries});
const many=()=>Array.from({length:25},(_,index)=>row(40-index));
const rejected=change=>{const value=page();change(value);assert.equal(readPlayerTrainingUnitHistory(value,player),null);};

test('history accepts only an exact selected-player native projection and sanitizes records',()=>{
  const value=page(),result=readPlayerTrainingUnitHistory(value,player);
  assert.deepEqual(result,value);assert.notEqual(result,value);assert.notEqual(result.entries,value.entries);
  assert.notEqual(result.entries[1].assessment,value.entries[1].assessment);
  for(const candidate of [null,[],{}, {...value,organization_id:'lefteria_fc'},{...value,player_id:'another-player'},
    {...value,learner_id:'private'},{...value,status:'available'},{...value,entries:null}])assert.equal(readPlayerTrainingUnitHistory(candidate,player),null);
  for(const field of ['assignment_id','unit_version_id','title','answers','completed_at','submitted_at','replacement_recorded_at','practice_score','quiz_ready'])
    rejected(value=>{value.entries[0][field]='private';});
  rejected(value=>{value.entries[1].assessment.answer_digest='private';});
});

test('native empty states differ from exhausted older history without inventing legacy status',()=>{
  for(const status of ['not_enrolled','not_assigned']){
    const value={...page([]),status};assert.deepEqual(readPlayerTrainingUnitHistory(value,player),value);
    assert.deepEqual(readPlayerTrainingUnitHistory(value,player,{unit_number:7,attempt:0}),value);
    assert.equal(readPlayerTrainingUnitHistory({...value,entries:[row(4)]},player),null);
    assert.equal(readPlayerTrainingUnitHistory({...value,next_before:{unit_number:4,attempt:0}},player),null);
  }
  const exhausted=page([]);assert.equal(readPlayerTrainingUnitHistory(exhausted,player),null);
  assert.deepEqual(readPlayerTrainingUnitHistory(exhausted,player,{unit_number:1,attempt:0}),exhausted);
  for(const status of ['on_hold','ready','paused','not_started','legacy_only'])assert.equal(readPlayerTrainingUnitHistory({...page([]),status},player),null);
});

test('cursor URLs use an exclusive canonical pair and the full stored integer bounds',()=>{
  const route='/api/admin/hub/players/fixture-player/training-unit-history';
  assert.equal(playerTrainingUnitHistoryUrl(player),route);
  assert.equal(playerTrainingUnitHistoryUrl(player,{unit_number:1,attempt:0}),route+'?before_unit_number=1&before_attempt=0');
  assert.equal(playerTrainingUnitHistoryUrl(player,{unit_number:520,attempt:2147483647}),route+'?before_unit_number=520&before_attempt=2147483647');
  assert.equal(playerTrainingUnitHistoryUrl('παίκτης+1'),'/api/admin/hub/players/'+encodeURIComponent('παίκτης+1')+'/training-unit-history');
  for(const value of ['',player+' ',player+'\n',player+'\u007f','a'.repeat(129)])assert.equal(playerTrainingUnitHistoryUrl(value),null);
  for(const before of [{unit_number:1},{attempt:0},{unit_number:0,attempt:0},{unit_number:521,attempt:0},
    {unit_number:1,attempt:-1},{unit_number:1,attempt:2147483648},{unit_number:1,attempt:0.5},
    {unit_number:'1',attempt:0},{unit_number:1,attempt:'0'},{unit_number:1,attempt:0,limit:25},[]]){
    assert.equal(playerTrainingUnitHistoryUrl(player,before),null);assert.equal(readPlayerTrainingUnitHistory(page(),player,before),null);
  }
});

test('history preserves original and replacement evidence, gaps and split chains',()=>{
  const value=page();assert.deepEqual(readPlayerTrainingUnitHistory(value,player),value);
  assert.equal(value.entries[0].lesson_completed,false);assert.equal(value.entries[0].assessment,null);
  assert.deepEqual(readPlayerTrainingUnitHistory(value,player).entries[1].assessment,{score:0,total:3});
  const older=page([row(7,0,{score:2,total:3}),row(4)]);
  assert.deepEqual(readPlayerTrainingUnitHistory(older,player,{unit_number:7,attempt:1}),older);
  // A cursor need not identify a stored record, and native cutover need not begin at unit 1.
  const cutover=page([row(12),row(7),row(4)]);
  assert.deepEqual(readPlayerTrainingUnitHistory(cutover,player,{unit_number:20,attempt:0}),cutover);
  assert.deepEqual(readPlayerTrainingUnitHistory(cutover,player,{unit_number:520,attempt:2147483647}),cutover);
  const sameInstant=page();sameInstant.entries[1].released_at=released.replace('Z','+00:00');
  assert.deepEqual(readPlayerTrainingUnitHistory(sameInstant,player),sameInstant);
  rejected(value=>{value.entries[1].released_at='2026-03-28T09:10:11.1234567Z';});
});

test('strict tuple order rejects duplicates, ascending records and a cursor repeated in the page',()=>{
  rejected(value=>{value.entries=[value.entries[0],value.entries[0]];});
  rejected(value=>{value.entries.reverse();});
  rejected(value=>{value.entries[1].attempt=2;});
  assert.equal(readPlayerTrainingUnitHistory(page(),player,{unit_number:7,attempt:1}),null);
  assert.equal(readPlayerTrainingUnitHistory(page(),player,{unit_number:4,attempt:0}),null);
  for(const number of [0,521,1.5,'7',null])rejected(value=>{value.entries[0].unit_number=number;});
  for(const attempt of [-1,2147483648,1.5,'0',null])rejected(value=>{value.entries[0].attempt=attempt;});
});

test('fixed pages accept a terminal25 and require a matching last-row cursor only when more exists',()=>{
  const entries=many(),next={unit_number:16,attempt:0};
  assert.deepEqual(readPlayerTrainingUnitHistory(page(entries,next),player),page(entries,next));
  assert.deepEqual(readPlayerTrainingUnitHistory(page(entries),player),page(entries));
  for(const value of [page([...entries,row(15)],next),page(entries,{unit_number:17,attempt:0}),
    page(entries,{unit_number:16,attempt:1}),page(entries,{...next,extra:true}),page(entries.slice(0,24),{unit_number:17,attempt:0}),
    page([],{unit_number:1,attempt:0}),page(entries,{}),{...page(entries),next_before:undefined}]){
    assert.equal(readPlayerTrainingUnitHistory(value,player),null);
  }
  const oldest=Array.from({length:25},(_,index)=>row(25-index));
  assert.equal(readPlayerTrainingUnitHistory(page(oldest,{unit_number:1,attempt:0}),player),null);
  assert.deepEqual(readPlayerTrainingUnitHistory(page(oldest),player),page(oldest));
});

test('zero and maximum assessed grades remain exact, with no fabricated result for incomplete work',()=>{
  for(const grade of [{score:0,total:3},{score:20,total:20},{score:3,total:20}])assert.deepEqual(
    readPlayerTrainingUnitHistory(page([row(7,0,grade)]),player)?.entries[0].assessment,grade);
  for(const grade of [{score:-1,total:3},{score:4,total:3},{score:0,total:2},{score:0,total:21},{score:0.5,total:3},
    {score:'0',total:3},{score:0,total:3.5},{score:0,total:3,passed:false},[],{},0])
    assert.equal(readPlayerTrainingUnitHistory(page([row(7,0,grade)]),player),null);
  rejected(value=>{value.entries[1].lesson_completed=false;});
  for(const value of [0,1,'true',null])rejected(page=>{page.entries[0].lesson_completed=value;});
});

test('UTC release instants cannot exceed evaluation time and malformed non-first evidence rejects the entire page',()=>{
  const value=page([row(7)]);value.evaluated_at=released;assert.ok(readPlayerTrainingUnitHistory(value,player));
  value.evaluated_at=released.replace('1234567','1234566');assert.equal(readPlayerTrainingUnitHistory(value,player),null);
  for(const instant of ['2026-02-30T10:00:00Z','2026-05-01T24:00:00Z','2026-05-01','2026-05-01T10:00:00',
    '2026-05-01T10:00:00+02:00','0000-01-01T00:00:00Z','infinity','2026-05-01T10:00:00.12345678Z']){
    rejected(value=>{value.entries[2].released_at=instant;});rejected(value=>{value.evaluated_at=instant;});
  }
  rejected(value=>{value.entries[2].assessment={score:21,total:20};});
});

test('the real history component compiles and shares denial invalidation while both siblings stay stable',()=>{
  const source=readFileSync(new URL('../src/lib/admin/AdminPlayerTrainingUnitHistory.svelte',import.meta.url),'utf8');
  const parent=readFileSync(new URL('../src/lib/admin/AdminPlayerTrainingProgress.svelte',import.meta.url),'utf8');
  for(const [filename,content] of [['AdminPlayerTrainingUnitHistory.svelte',source],['AdminPlayerTrainingProgress.svelte',parent]])
    assert.ok(compile(content,{filename,generate:'server'}).js.code.length>100);
  assert.match(source,/readPlayerTrainingUnitHistory\(raw,player,cursor\)/);
  assert.match(source,/method:'GET',credentials:'same-origin',cache:'no-store'/);
  assert.match(source,/playerId===player&&actorId===actor&&contextRevision===context&&pageCursor===cursor/);
  assert.match(source,/request\?\.abort\(\)/);assert.match(source,/pagehide/);assert.match(source,/visibilitychange/);
  assert.match(source,/response.status===403\)\{close\(\);onRevoked\(\)/);
  assert.match(source,/entry.assessment!==null/);assert.match(source,/Αντικατάσταση ενότητας #/);
  assert.match(source,/δεν μετρά προσπάθειες αξιολόγησης/);
  for(const component of ['AdminPlayerTrainingUnitTiming','AdminPlayerTrainingUnitHistory']){
    assert.ok(parent.indexOf('<'+component)>parent.lastIndexOf('{/if}'));
    assert.ok(parent.includes('<'+component+' {playerId} {actorId} canView={timingAllowed} contextRevision={timingContextRevision} onExpired={expired} onRevoked={deny}/>'));
  }
  assert.match(parent,/timingAllowed=false;timingContextRevision\+\+/);assert.match(parent,/setInterval\(focus,30000\)/);
  assert.doesNotMatch(source,/quiz_ready|next_ready|method:'POST'/);
});
