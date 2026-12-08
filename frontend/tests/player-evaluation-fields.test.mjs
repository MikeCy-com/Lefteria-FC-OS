import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {
  buildEvaluationFields, evaluationOverallFields, evaluationScoreGroups, recordedEvaluationFields
} from '../src/lib/admin/player-evaluation-fields.ts';

const migrations = new URL('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/',import.meta.url);
const scoreGuard = readFileSync(new URL('20261110110000_AcademyPrivateRevisionGuards.cs',migrations),'utf8');
const createGuard = readFileSync(new URL('20261110140000_PrivateEvaluationCreation.cs',migrations),'utf8');
const sqlKeys = sql => [...sql.matchAll(/'([a-z_0-9]+)'/g)].map(match => match[1]);

test('every private evaluation score belongs to its exact PostgreSQL group and has its own Greek label',() => {
  const labels = new Set();
  for (const group of evaluationScoreGroups) {
    const allowed = scoreGuard.match(new RegExp(`WHEN '${group.key}' THEN ARRAY\\[([^\\]]+)\\]`));
    assert.ok(allowed);
    assert.deepEqual(group.fields.map(([key])=>key).sort(),sqlKeys(allowed[1]).sort());
    for (const [,label] of group.fields) {
      assert.match(label,/\p{Script=Greek}/u);
      assert.ok(!labels.has(label),label);
      labels.add(label);
    }
  }
  assert.equal(labels.size,28);
  const overall = createGuard.match(/kv\.key NOT IN \(([^)]+)\)/);
  assert.ok(overall);
  assert.deepEqual(evaluationOverallFields.map(([key])=>key).sort(),sqlKeys(overall[1]).sort());
});

test('an evaluation omits blank fields, keeps real zero, and round-trips all allowed scores and narratives',() => {
  const scores = Object.fromEntries(evaluationScoreGroups.flatMap(group => group.fields).map(([key],i)=>[key,String(i*3)]));
  scores.resilience = '100';
  const overall = Object.fromEntries(evaluationOverallFields.map(([key,label])=>[key,label]));
  const payload = buildEvaluationFields({...scores, unreviewed:'19'},{...overall, goal_season:'Μη χαρτογραφημένο'});
  const readout = recordedEvaluationFields(payload);
  assert.deepEqual(readout.scores.flatMap(group=>group.fields).map(field=>field.value),Object.values(scores).map(Number));
  assert.deepEqual(readout.narratives.map(field=>field.value),Object.values(overall));
  assert.equal(payload.technical.passing,0);
  assert.equal(payload.character.resilience,100);
  assert.equal('unreviewed' in payload.technical,false);
  assert.equal('goal_season' in payload.overall,false);
  assert.deepEqual(buildEvaluationFields({dribbling:''},{current_focus:'   '}),{
    technical:{},tactical:{},physical:{},character:{},overall:{}
  });
});

test('invalid or misplaced stored data is excluded and invalid drafts report their field',() => {
  for (const input of ['-1','101','7.5','2e1','x']) {
    assert.throws(()=>buildEvaluationFields({dribbling:input},{}),/Ντρίμπλα/);
  }
  assert.throws(()=>buildEvaluationFields({}, {strengths:'α'.repeat(1001)}),/Δυνατά σημεία/);
  const values = recordedEvaluationFields({
    technical:{passing:0,dribbling:'76',speed:55},tactical:{positioning:-1},
    physical:{speed:101},character:{teamwork:null},
    overall:{current_focus:'  ',strengths:{internal:'private'},goal_season:'private',goal_12_month:'Βελτίωση'}
  });
  assert.deepEqual(values.scores,[{label:'Τεχνική',fields:[{key:'passing',label:'Πάσα',value:0}]}]);
  assert.deepEqual(values.narratives,[{key:'goal_12_month',label:'Στόχος 12 μηνών',value:'Βελτίωση'}]);
});
