import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const root=new URL('../../docs/content-library/football-school-2027/',import.meta.url);
const read=name=>JSON.parse(readFileSync(new URL(name,root),'utf8'));
const blocks=[1,2,3,4].map(n=>({
 days:read('quarter-0'+n+'-days.json'),
 packs:read('quarter-0'+n+'-packs.json'),
 assessments:read('quarter-0'+n+'-assessments.json')
}));
const days=blocks.flatMap(b=>b.days),packs=blocks.flatMap(b=>b.packs),assessments=blocks.flatMap(b=>b.assessments);
const bands=['U6','U8','U10','U12','U14','U16','U18'];
const dayMap=new Map(days.map(d=>[d.source_key,d]));
const quizMap=new Map(assessments.map(q=>[q.source_key,q]));
const forbidden=/(?:drill_source_key|format_key|lesson_drill|training_session_id|play.practice.play|correct_index|private_scoring_key)/i;
test('independent School has exact 365-day coverage, original lesson bodies and age guidance',()=>{
 assert.deepEqual(blocks.map(b=>b.days.length),[91,91,91,92]);
 assert.equal(dayMap.size,365);
 const required=days.filter(d=>d.kind==='required_lesson');
 assert.equal(required.length,208);
 assert.equal(new Set(required.map(x=>x.body_text)).size,208);
 assert.equal(days.filter(d=>d.kind==='optional_analysis').length,52);
 assert.equal(days.filter(d=>d.kind==='optional_reflection').length,52);
 assert.equal(days.filter(d=>d.kind==='annual_reflection').length,1);
 for(const [i,d] of days.entries()){
  assert.equal(d.day_number,i+1);
  assert.equal(d.illustrative_date,new Date(Date.UTC(2027,0,i+1)).toISOString().slice(0,10));
  assert.equal(d.locale,'el');assert.equal(d.review_state,'editorial_review_required');
  assert.equal(d.delivery_enabled,false);assert.equal(d.requires_physical_activity,false);
  assert.ok(d.title.length>0&&d.body_text.length>80);
  assert.doesNotMatch(JSON.stringify(d),forbidden);
  if(d.kind!=='weekly_assessment'){
   assert.deepEqual(d.age_variants.map(a=>a.age_band),bands);
   assert.ok(d.age_variants.every(a=>a.estimated_minutes>0&&a.discussion_prompt&&a.reading_support));
  }
 }
});
test('all 52 weekly packages cover exactly four conceptual lessons, with private examinations and a delivery hold',()=>{
 assert.equal(packs.length,52);assert.equal(quizMap.size,52);
 assert.equal(new Set(packs.map(p=>p.source_key)).size,52);
 assert.equal(assessments.reduce((n,q)=>n+q.questions.length,0),260);
 for(const [i,p] of packs.entries()){
  assert.equal(p.unit_number,i+1);assert.equal(p.minimum_assessment_elapsed_hours,96);
  assert.equal(p.release_cadence,'administrator_configured');assert.equal(p.delivery_enabled,false);
  assert.deepEqual(p.age_bands,bands);
  assert.deepEqual(p.required_lessons.map(l=>l.discipline),['technical','technical','tactical','physical']);
  const keys=p.required_lessons.map(l=>l.lesson_source_key);
  assert.equal(new Set(keys).size,4);
  for(const [j,l] of p.required_lessons.entries()){
   assert.equal(l.sequence,j+1);const d=dayMap.get(l.lesson_source_key);
   assert.equal(d.kind,'required_lesson');assert.equal(d.week_number,p.unit_number);
   assert.equal(d.discipline,l.discipline);assert.equal(d.required_for_capstone,true);
  }
  for(const k of p.optional_activity_keys)assert.equal(dayMap.get(k).required_for_capstone,false);
  const assessmentDay=days.find(d=>d.assessment_source_key===p.assessment_source_key);
  assert.equal(assessmentDay.kind,'weekly_assessment');
  assert.equal(assessmentDay.minimum_assessment_elapsed_hours,96);
  assert.deepEqual(assessmentDay.required_lesson_keys,keys);
  const q=quizMap.get(p.assessment_source_key);
  assert.equal(q.week_number,p.unit_number);assert.equal(q.delivery_enabled,false);
  assert.equal(q.review_state,'editorial_review_required');assert.equal(q.private_scoring_key,true);
  assert.deepEqual(q.age_bands,bands);assert.equal(q.questions.length,5);
  for(const [j,x] of q.questions.entries()){
   assert.equal(x.sequence,j+1);assert.equal(x.choices.length,4);assert.equal(new Set(x.choices).size,4);
   assert.ok(Number.isInteger(x.correct_index)&&x.correct_index>=0&&x.correct_index<4);
   assert.ok(x.explanation&&x.covered_lesson_keys.length>0&&x.covered_lesson_keys.every(k=>keys.includes(k)));
  }
  for(const k of keys)assert.ok(q.questions.some(x=>x.covered_lesson_keys.includes(k)));
 }
});

test('capstone prompts are distinct from rehearsal text and avoid the previous cyclic answer pattern',()=>{
 const normalize=s=>s.normalize('NFC').toLocaleLowerCase('el').replace(/\s+/g,' ').trim();
 const texts=days.map(d=>normalize(d.body_text));
 const prompts=assessments.flatMap(q=>q.questions.map(x=>normalize(x.prompt)));
 assert.equal(prompts.length,260);assert.equal(new Set(prompts).size,260);
 for(const p of prompts)assert.ok(!texts.some(body=>body.includes(p)),'Assessment prompt duplicates learner text: '+p);
 const sequences=assessments.map(q=>q.questions.map(x=>x.correct_index).join(''));
 assert.ok(new Set(sequences).size>=40,'Too few answer-order sequences');
 assert.ok(sequences.filter(p=>['03210','10321','21032','32103'].includes(p)).length<=4,'Previous cyclic answer pattern reintroduced');
 const indices=assessments.flatMap(q=>q.questions.map(x=>x.correct_index));
 for(let i=0;i<4;i++)assert.ok(indices.filter(n=>n===i).length>=40,'Insufficient representation of choice '+i);
});
