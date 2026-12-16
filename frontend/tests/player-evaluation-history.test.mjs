import test from 'node:test';
import assert from 'node:assert/strict';
import {execFileSync} from 'node:child_process';
import {buildEvaluationHistory} from '../src/lib/admin/player-evaluation-history.ts';

const evaluation = (id,created_at,extra={}) => ({
  id,created_at,revision:1,summary:'Αξιολόγηση '+id,notes:null,
  technical:{},tactical:{},physical:{},character:{},overall:{},...extra
});
const freeze = value => {
  for (const child of Object.values(value)) if (child && typeof child==='object') freeze(child);
  return Object.freeze(value);
};

test('history orders recorded instants deterministically without mutating authorized records',()=>{
  const source=freeze([
    evaluation('b','2026-12-15T12:00:00+02:00'),
    evaluation('old','2026-12-14T21:00:00Z'),
    evaluation('a','2026-12-15T10:00:00Z',{revision:3}),
    evaluation('undated','invalid'),
    evaluation('new','2026-12-16T08:30:00Z')
  ]);
  const before=JSON.stringify(source);
  const result=buildEvaluationHistory(source);
  assert.deepEqual(result.entries.map(row=>row.id),['new','a','b','old','undated']);
  assert.deepEqual(result.visibleEntries,result.entries);
  assert.equal(result.entries[1].evaluation,source[2],'Keep the canonical record and revision');
  assert.equal(result.entries[1].evaluation.revision,3);
  assert.deepEqual([result.total,result.filteredCount],[5,5]);
  assert.equal(JSON.stringify(source),before);
  assert.deepEqual(buildEvaluationHistory([...source].reverse()).entries.map(row=>row.id),
    result.entries.map(row=>row.id),'Equal timestamps do not depend on response ordering');
});

test('recording-date filters match the displayed Cyprus day across winter and summer midnight',()=>{
  const source=[
    evaluation('winter-before','2026-12-15T21:59:59Z'),
    evaluation('winter-after','2026-12-15T22:00:00Z'),
    evaluation('summer-before','2026-06-15T20:59:59Z'),
    evaluation('summer-after','2026-06-15T21:00:00Z')
  ];
  const winter=buildEvaluationHistory(source,'','2026-12-16');
  assert.deepEqual(winter.visibleEntries.map(row=>row.id),['winter-after']);
  assert.equal(winter.visibleEntries[0].recordedDay,'2026-12-16');
  assert.match(winter.visibleEntries[0].recordedLabel,/16\/12\/2026/);
  assert.match(winter.visibleEntries[0].recordedLabel,/00:00/);
  const summer=buildEvaluationHistory(source,'','2026-06-16');
  assert.deepEqual(summer.visibleEntries.map(row=>row.id),['summer-after']);
  assert.match(summer.visibleEntries[0].recordedLabel,/16\/06\/2026/);
  assert.match(summer.visibleEntries[0].recordedLabel,/00:00/);
  assert.deepEqual([summer.total,summer.filteredCount],[4,1]);
  assert.equal(buildEvaluationHistory(source,'','2026-12-17').filteredCount,0);
});

test('daylight-saving gaps and repeated clock times retain true recording order',()=>{
  const spring=buildEvaluationHistory([
    evaluation('before','2026-03-29T00:59:00Z'),
    evaluation('after','2026-03-29T01:00:00Z')
  ],'','2026-03-29');
  assert.deepEqual(spring.visibleEntries.map(row=>row.id),['after','before']);
  assert.match(spring.entries[0].recordedLabel,/04:00/);
  assert.match(spring.entries[1].recordedLabel,/02:59/);
  const autumn=buildEvaluationHistory([
    evaluation('earlier','2026-10-25T00:30:00Z'),
    evaluation('later','2026-10-25T01:30:00Z')
  ],'','2026-10-25');
  assert.deepEqual(autumn.visibleEntries.map(row=>row.id),['later','earlier']);
  assert.equal(autumn.entries[0].recordedLabel,autumn.entries[1].recordedLabel);
  assert.equal(autumn.entries[0].epoch-autumn.entries[1].epoch,3600000);
});

test('invalid and ambiguous recording timestamps remain visible without inventing a day',()=>{
  const invalid=[
    '', 'not-a-date', '2026-12-15', '2026-12-15T12:00:00',
    '2026-02-30T12:00:00Z', '2025-02-29T12:00:00Z', '2026-13-01T12:00:00Z',
    '2026-12-15T24:00:00Z', '2026-12-15T12:00:60Z',
    '2026-12-15T12:00:00+25:00', '2026-12-15T12:00:00+02:99'
  ];
  const source=invalid.map((stamp,index)=>evaluation('invalid-'+index,stamp));
  const result=buildEvaluationHistory(source);
  assert.equal(result.total,invalid.length);
  assert.equal(result.filteredCount,invalid.length);
  for (const row of result.entries) {
    assert.equal(row.epoch,null);
    assert.equal(row.recordedDay,null);
    assert.equal(row.recordedLabel,'Μη διαθέσιμη ημερομηνία');
  }
  assert.equal(buildEvaluationHistory(source,'','2026-03-02').filteredCount,0,
    'An impossible February date must not be normalized into March');
  const leap=buildEvaluationHistory([evaluation('leap','2024-02-29T10:20:30.123456+02:00')]);
  assert.equal(leap.entries[0].recordedDay,'2024-02-29');
  assert.match(leap.entries[0].recordedLabel,/10:20/);
});

test('search combines title or notes with the recording-day filter and preserves empty-state counts',()=>{
  const source=[
    evaluation('title','2026-12-15T22:15:00Z',{summary:'Πρώτη επαφή'}),
    evaluation('note','2026-12-15T23:10:00Z',{summary:'Παρατήρηση',notes:'Βελτίωση στην πρώτη επαφή.'}),
    evaluation('older','2026-12-14T22:15:00Z',{summary:'Πρώτη επαφή'}),
    evaluation('other','2026-12-15T23:30:00Z',{summary:'Συνεργασία'}),
    evaluation('untitled','2026-12-15T23:35:00Z',{summary:'   '})
  ];
  const result=buildEvaluationHistory(source,'  ΠΡΩΤΗ ΕΠΑΦΗ  ','2026-12-16');
  assert.deepEqual(result.visibleEntries.map(row=>row.id),['note','title']);
  assert.deepEqual([result.total,result.filteredCount],[5,2]);
  assert.equal(buildEvaluationHistory(source,'ανύπαρκτο').filteredCount,0);
  assert.equal(buildEvaluationHistory(source,'Αξιολόγηση').visibleEntries[0].id,'untitled');
  assert.deepEqual(buildEvaluationHistory([]),{entries:[],visibleEntries:[],total:0,filteredCount:0});
});

test('recorded criteria counts preserve zero and omit invalid, misplaced and unapproved values',()=>{
  const source=evaluation('partial','2026-12-16T08:00:00Z',{
    technical:{passing:0,shooting:100,dribbling:1.5,speed:40,unapproved:99},
    tactical:{positioning:50,awareness:-1},
    physical:{speed:101,agility:'60'},
    character:{teamwork:25,effort:null},
    overall:{strengths:'Καλός έλεγχος',current_focus:' ',goal_3_month:'Πάσα',
      goal_12_month:'α'.repeat(1001),legacy_season:'Unapproved narrative'}
  });
  const [entry]=buildEvaluationHistory([source]).entries;
  assert.equal(entry.scoreCount,4,'Four recorded criteria, including zero, without assigning missing values');
  assert.equal(entry.narrativeCount,2);
  assert.equal(entry.evaluation.technical.passing,0);
  const empty=buildEvaluationHistory([evaluation('blank','2026-12-16T08:00:00Z')]).entries[0];
  assert.deepEqual([empty.scoreCount,empty.narrativeCount],[0,0]);
  assert.equal('average' in entry,false);
  assert.equal('grade' in entry,false);
});

test('recording labels and day filters do not inherit the execution host timezone',()=>{
  const helper=new URL('../src/lib/admin/player-evaluation-history.ts',import.meta.url).href;
  const source=evaluation('midnight','2026-12-15T22:30:00Z');
  const script=`import {buildEvaluationHistory} from ${JSON.stringify(helper)};
    const result=buildEvaluationHistory([${JSON.stringify(source)}],'','2026-12-16');
    process.stdout.write(JSON.stringify(result));`;
  const run=zone=>JSON.parse(execFileSync(process.execPath,['--input-type=module','-e',script],{
    encoding:'utf8',env:{...process.env,TZ:zone}
  }));
  const utc=run('UTC'),pacific=run('America/Los_Angeles');
  assert.deepEqual(pacific,utc);
  assert.equal(utc.filteredCount,1);
  assert.equal(utc.entries[0].recordedDay,'2026-12-16');
  assert.match(utc.entries[0].recordedLabel,/00:30/);
});
