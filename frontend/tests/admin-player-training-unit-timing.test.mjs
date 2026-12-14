import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {playerTrainingUnitTimingUrl,readPlayerTrainingUnitTiming} from '../src/lib/admin/player-training-unit-timing.ts';

const player='fixture-player',released='2026-03-27T09:10:11.1234567Z';
function after(hours){return new Date(Date.parse(released)+hours*3600000).toISOString().replace('.123Z','.1234567Z');}
function record(){return {organization_id:'lefteria_fc_academy',player_id:player,evaluated_at:'2026-05-01T10:00:00Z',status:'recorded',unit:{
  unit_number:3,released_at:released,lesson_completed:true,assessment_completed:false,practice_at:after(48),quiz_at:after(96),next_at:after(168),
  cadence:{next_hours:168,practice_hours:48,band:null,all_revision:0,band_revision:0},
  assessment:{quiz_hours:96,band:null,all_revision:0,band_revision:0}}};}
function rejected(change){const row=record();change(row);assert.equal(readPlayerTrainingUnitTiming(row,player),null);}

test('unit timing accepts only the selected Academy player and closed recorded projection',()=>{
  const row=record();assert.deepEqual(readPlayerTrainingUnitTiming(row,player),row);
  assert.notEqual(readPlayerTrainingUnitTiming(row,player),row);
  for(const value of [null,[],{}, {...row,organization_id:'lefteria_fc'},{...row,player_id:'another-player'},
    {...row,learner_id:'private'},{...row,status:'available'},{...row,unit:null}])assert.equal(readPlayerTrainingUnitTiming(value,player),null);
  for(const field of ['assignment_id','unit_version_id','title','body','score','answers','quiz_ready','next_ready'])
    rejected(row=>{row.unit[field]='private';});
  rejected(row=>{row.unit.cadence.reason='private decision';});
  rejected(row=>{row.unit.assessment.actor_id='private actor';});
});

test('empty native states carry no unit or inferred legacy/hold diagnosis',()=>{
  const {unit,...root}=record();
  for(const status of ['not_enrolled','not_assigned']){
    const row={...root,status,unit:null};assert.deepEqual(readPlayerTrainingUnitTiming(row,player),row);
    assert.equal(readPlayerTrainingUnitTiming({...row,unit},player),null);
  }
  for(const status of ['on_hold','ready','paused','not_started','legacy_only'])
    assert.equal(readPlayerTrainingUnitTiming({...root,status,unit:null},player),null);
});

test('timing route safely encodes canonical player text without query or write parameters',()=>{
  assert.equal(playerTrainingUnitTimingUrl(player),'/api/admin/hub/players/fixture-player/training-unit-timing');
  assert.equal(playerTrainingUnitTimingUrl('παίκτης+1'),'/api/admin/hub/players/'+encodeURIComponent('παίκτης+1')+'/training-unit-timing');
  for(const value of ['', ' '+player,player+' ',player+'\n',player+'\u007f','a'.repeat(129)]){
    assert.equal(playerTrainingUnitTimingUrl(value),null);assert.equal(readPlayerTrainingUnitTiming(record(),value),null);
  }
});

test('cadence and assessment preserve independent saved bands and reset revisions',()=>{
  const row=record();row.unit.cadence={next_hours:336,practice_hours:72,band:'U10',all_revision:2,band_revision:4};
  row.unit.assessment={quiz_hours:240,band:'U12',all_revision:7,band_revision:1};
  row.unit.practice_at=after(72);row.unit.quiz_at=after(240);row.unit.next_at=after(336);
  assert.deepEqual(readPlayerTrainingUnitTiming(row,player),row);
  const reset=record();reset.unit.cadence.band='U10';reset.unit.cadence.all_revision=9;
  reset.unit.assessment.band='U14';reset.unit.assessment.band_revision=12;
  assert.deepEqual(readPlayerTrainingUnitTiming(reset,player),reset);
  for(const family of ['cadence','assessment']){
    rejected(row=>{row.unit[family].band='U12';});
    rejected(row=>{row.unit[family].all_revision=1;});
    rejected(row=>{row.unit[family].band='U20';row.unit[family].all_revision=1;});
    for(const revision of [-1,0.5,2147483647,'1',null])rejected(row=>{row.unit[family].all_revision=revision;});
  }
  rejected(row=>{row.unit.cadence.next_hours=192;row.unit.next_at=after(192);});
  rejected(row=>{row.unit.assessment.quiz_hours=120;row.unit.quiz_at=after(120);});
});

test('valid independent thresholds may place practice after assessment or assessment after successor time',()=>{
  const practiceLater=record();practiceLater.unit.cadence={next_hours:168,practice_hours:168,band:'U12',all_revision:1,band_revision:0};
  practiceLater.unit.practice_at=after(168);assert.deepEqual(readPlayerTrainingUnitTiming(practiceLater,player),practiceLater);
  const assessmentLater=record();assessmentLater.unit.assessment={quiz_hours:672,band:'U10',all_revision:0,band_revision:3};
  assessmentLater.unit.quiz_at=after(672);assert.deepEqual(readPlayerTrainingUnitTiming(assessmentLater,player),assessmentLater);
  const limits=record();limits.unit.unit_number=520;limits.unit.cadence={next_hours:672,practice_hours:168,band:'U18',all_revision:2147483646,band_revision:0};
  limits.unit.practice_at=after(168);limits.unit.next_at=after(672);assert.deepEqual(readPlayerTrainingUnitTiming(limits,player),limits);
});

test('bounds and each exact elapsed pin reject fabricated dates, including sub-millisecond changes',()=>{
  for(const [family,key,values] of [['cadence','next_hours',[167,169,673]],['cadence','practice_hours',[47,169,48.5]],['assessment','quiz_hours',[95,673,96.5]]])
    for(const value of values)rejected(row=>{row.unit[family][key]=value;row.unit[family].band='U12';row.unit[family].all_revision=1;});
  for(const key of ['practice_at','quiz_at','next_at']){
    rejected(row=>{row.unit[key]=row.unit.released_at;});
    rejected(row=>{row.unit[key]=row.unit[key].replace('1234567','1234568');});
  }
  for(const value of [0,521,1.5,'1',NaN])rejected(row=>{row.unit.unit_number=value;});
});

test('only real UTC instants are accepted, and Cyprus DST does not change elapsed hours',()=>{
  const row=record();row.evaluated_at=row.evaluated_at.replace('Z','+00:00');
  row.unit.released_at=row.unit.released_at.replace('Z','+00:00');
  assert.deepEqual(readPlayerTrainingUnitTiming(row,player),row);
  const cyprus=new Intl.DateTimeFormat('en-GB',{timeZone:'Asia/Nicosia',hour:'2-digit',minute:'2-digit',hourCycle:'h23'});
  assert.equal(cyprus.format(new Date(released)),'11:10');assert.equal(cyprus.format(new Date(after(96))),'12:10');
  for(const value of ['2026-02-30T10:00:00Z','2026-05-01T24:00:00Z','2026-05-01','2026-05-01T10:00:00',
    '2026-05-01T10:00:00+02:00','0000-01-01T00:00:00Z','infinity','2026-05-01T10:00:00.12345678Z'])rejected(row=>{row.evaluated_at=value;});
  rejected(row=>{row.evaluated_at='2026-03-27T09:10:11.1234566Z';});
});

test('completion facts remain booleans and cannot claim assessment before its pinned threshold',()=>{
  const complete=record();complete.unit.assessment_completed=true;assert.ok(readPlayerTrainingUnitTiming(complete,player));
  rejected(row=>{row.unit.lesson_completed=false;row.unit.assessment_completed=true;});
  rejected(row=>{row.unit.assessment_completed=true;row.evaluated_at=row.unit.released_at;});
  for(const value of [0,1,'true',null])for(const field of ['lesson_completed','assessment_completed'])rejected(row=>{row.unit[field]=value;});
});

test('real card compiles, clears context and remains outside routine achievement loading branches',()=>{
  const source=readFileSync(new URL('../src/lib/admin/AdminPlayerTrainingUnitTiming.svelte',import.meta.url),'utf8');
  const parent=readFileSync(new URL('../src/lib/admin/AdminPlayerTrainingProgress.svelte',import.meta.url),'utf8');
  for(const [filename,content] of [['AdminPlayerTrainingUnitTiming.svelte',source],['AdminPlayerTrainingProgress.svelte',parent]])
    assert.ok(compile(content,{filename,generate:'server'}).js.code.length>100);
  assert.match(source,/readPlayerTrainingUnitTiming\(raw,player\)/);
  assert.match(source,/method:'GET',credentials:'same-origin',cache:'no-store'/);
  assert.match(source,/playerId===player&&actorId===actor&&contextRevision===context/);
  assert.match(source,/request\?\.abort\(\)/);assert.match(source,/pagehide/);assert.match(source,/visibilitychange/);
  assert.match(source,/response.status===403\)\{close\(\);onRevoked\(\)/);
  assert.match(parent,/timingAllowed=false;timingContextRevision\+\+/);
  assert.match(parent,/response.status===403\)\{deny\(\)/);
  assert.match(parent,/progress=data;timingAllowed=true/);
  assert.match(parent,/setInterval\(focus,30000\)/);
  assert.ok(parent.indexOf('<AdminPlayerTrainingUnitTiming')>parent.lastIndexOf('{/if}'));
  assert.doesNotMatch(source,/quiz_ready|next_ready|method:'POST'/);
});
