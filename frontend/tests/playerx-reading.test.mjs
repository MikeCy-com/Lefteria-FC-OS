import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {readLessons,readFeedback,answerFor,afterAnswer,nextLesson,scanOrder,readBoard} from '../src/lib/playerx/reading.ts';

const owner='lefteria_fc_academy';
const sample=()=>({
  topic:'shoulder_check',category:'scan',title:'Βλέπω πριν υποδεχτώ',position:'Μέσος',objective:'Βρες χώρο.',
  scene:'Έρχεται η πάσα.',question:'Τι βλέπεις;',term:'Σκανάρισμα',definition:'Κοιτάζω γύρω μου.',
  ball:4,markers:[8,9,4,11,12].map((number,i)=>({number,kind:['self','opponent','teammate','opponent','space'][i],
    x:12+i*16,y:30+i*5,label:'Σημείο '+number,cue:'Πού κοιτάζει;'})),
  choices:['a','b','c'].map(id=>({id,label:'Επιλογή '+id})),
  attempts:0,review_at:null,review_due:false,reminder:null,last_correct:null,revision:1,version:1
});
const cue={correct:false,explanation:'Κοίτα πού είναι ο 9.',reminder:'Σήκωσε το κεφάλι.',reflection:'Τι αλλάζει;',target:12};
const answer={...cue,topic:'shoulder_check',attempts:1,review_at:'2026-12-30T14:00:00Z',review_due:false};
const board=()=>{
  const preview={...sample(),revision:0};
  const {topic,title,objective}=preview;
  return {organization_id:owner,topics:[{topic,title,objective,enabled:false,revision:0,learners:null,attempts:null,
    preview,outcomes:preview.choices.map(c=>({...c,...cue,correct:c.id==='b'}))}]};
};

test('a learner sees approved scenes only, with distinct shirts and no coaching key',()=>{
  const s=sample();
  assert.deepEqual(readLessons({lessons:[]}),[]);
  assert.deepEqual(readLessons({lessons:[s]}),[s]);
  assert.deepEqual(scanOrder(s).map(m=>m.number),[8,4,9,11,12]);
  assert.deepEqual(scanOrder({...s,ball:8}).map(m=>m.number),[8,9,4,11,12]);
  for(const edit of [
    x=>x.markers[0].number=4,x=>x.markers[2].x=-1,x=>x.markers[3].kind='self',
    x=>x.ball=12,x=>x.ball=5,x=>x.category='unknown',x=>x.revision=0,x=>x.position='',
    x=>x.choices.pop(),x=>x.choices[0].correct=true,x=>x.choices[1].id='a',
    x=>x.reminder='premature',x=>x.review_due=true,x=>x.attempts=1,x=>x.last_correct=false,
    x=>x.user_id='other',x=>x.outcomes=[],x=>x.review_at='2026-12-30T14:00:00Z'
  ]){
    const changed=sample();edit(changed);assert.equal(readLessons({lessons:[changed]}),null);
  }
  assert.equal(readLessons({lessons:[s,s]}),null);
  assert.equal(readLessons({lessons:[s],phone:'other'}),null);
});

test('one learner decision carries the displayed revision and binds feedback to the next attempt',()=>{
  const s=sample();
  assert.deepEqual(answerFor(s,'a'),{topic:s.topic,choice_id:'a',expected_attempts:0,revision:1,version:1});
  assert.throws(()=>answerFor(s,'other'));
  assert.equal(readFeedback(answer,s),answer);
  for(const patch of [{topic:'changed'},{target:7},{attempts:2},{correct:0},{review_at:null},{reflection:''},{correct_id:'b'}])
    assert.equal(readFeedback({...answer,...patch},s),null);
  const updated=afterAnswer(s,answer);
  assert.equal(readLessons({lessons:[updated]})[0].last_correct,false);
  assert.equal(answerFor(updated,'b').expected_attempts,1);
  assert.equal(readFeedback(answer,updated),null);
});

test('the review queue uses server deadlines, then untried phases in another theme, without mutating the catalog',()=>{
  const done=afterAnswer(sample(),answer);
  const due={...done,review_due:true,topic:'review'};
  const earlier={...due,review_at:'2026-12-29T13:00:00Z',topic:'earlier'};
  const unseen={...sample(),topic:'different'};
  const switchPlay={...sample(),topic:'switch_play',category:'switch'};
  const list=[unseen,due,earlier,done];
  assert.equal(nextLesson(list),earlier);
  assert.equal(nextLesson(list,earlier),due);
  assert.equal(nextLesson([done,unseen,switchPlay],done),switchPlay);
  assert.equal(nextLesson([done,unseen]),unseen);
  assert.equal(nextLesson([done],done),undefined);
  assert.equal(nextLesson([]),undefined);
  assert.equal(list[0],unseen);
});

test('manager preview binds each option, owner, revision and anonymous cohort totals',()=>{
  const page=board();
  assert.equal(readBoard(page,owner)?.length,1);
  assert.equal(readBoard(page,'lefteria_fc'),null);
  for(const edit of [
    t=>t.preview.topic='changed',t=>t.preview.revision=2,t=>t.enabled=true,t=>t.title='other',
    t=>t.outcomes[0].correct=true,t=>t.outcomes[1].id='a',t=>t.outcomes[2].target=15,
    t=>t.outcomes[0].label='changed',t=>t.outcomes[0].phone='private',t=>t.learners=7,
    t=>{t.learners=4;t.attempts=27;},t=>{t.learners=7;t.attempts=4;},t=>t.preview.attempts=3
  ]){
    const data=board();edit(data.topics[0]);assert.equal(readBoard(data,owner),null);
  }
  const topic=page.topics[0];
  topic.revision=topic.preview.revision=1;
  const [unavailable]=readBoard(page,owner);
  assert.equal(unavailable.enabled,false);
  assert.equal(unavailable.revision,1);
  assert.equal(unavailable.attempts,null);
  topic.revision=topic.preview.revision=2;
  Object.assign(topic,{enabled:true,learners:5,attempts:6});
  assert.equal(readBoard(page,owner)[0].attempts,6);
});

test('learner and manager calls use separate identities and leave school exams untouched',()=>{
  const src=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
  const app=src('lib/playerx/ReadingSchool.svelte'),staff=src('lib/admin/PlayerXReading.svelte');
  assert.match(app,/credentials:'omit'/);assert.match(app,/Authorization:'Bearer '\+session/);
  assert.match(app,/api\.POST\('\/api\/playerx\/reading\/answer'/);
  assert.doesNotMatch(app,/localStorage|sessionStorage|\/api\/admin|quiz\/submit|lessons\/complete/);
  assert.match(staff,/credentials:'same-origin'/);assert.match(staff,/'X-Lefteria-Admin':'1'/);
  assert.match(staff,/version:change\.preview\.version/);assert.match(staff,/expected_revision:change\.revision/);
  assert.match(src('routes/playerx/+page.svelte'),/controller&&identity&&canStudy[\s\S]*?<ReadingSchool/);
  assert.match(src('routes/admin/hub/+page.svelte'),/activeSection==='px-reading'&&documentVisible&&!adultSuspended[\s\S]*?<PlayerXReading/);
});

import {calendarDay,draftFrom,nextStepError,readWeek} from '../src/lib/admin/playerx-reading-weeks.ts';

test('weekly editor keeps templates intact, uses Monday dates through DST and requires authored guidance',()=>{
  const item=board().topics[0],draft=draftFrom(item);
  assert.equal(calendarDay('2027-03-22',7),'2027-03-29');
  assert.equal(calendarDay('2027-01-04',-7),'2026-12-28');
  assert.ok(nextStepError(draft,item,3));
  assert.ok(nextStepError(draft,item,4));
  draft.scene.markers[0].cue='Άλλη οδηγία';
  draft.scene.markers[0].label='Νέα λεζάντα';
  draft.scene.markers.reverse();
  draft.scene.question=draft.scene.question.replaceAll(' ','  ');
  assert.ok(nextStepError(draft,item,4));
  draft.scene.markers.reverse();
  draft.scene.markers[0].x++;
  assert.equal(item.preview.markers[0].x,12);
  assert.equal(nextStepError(draft,item,4),'');
  draft.scene.choices[0].correct=true;
  assert.ok(nextStepError(draft,item,2));
});

test('reject other schools, wrong weeks, repeated topics, broken choices and inactive weekly actions',()=>{
  const templates=board().topics,material=draftFrom(templates[0]),date='2026-12-28';
  for(const key in material.hints)material.hints[key]='Παρατήρησε τον χώρο.';
  const week={organization_id:owner,current_week:date,week_start:date,scheduled_topics:[],
    items:[{version:2,status:'submitted',can_approve:true,available:false,material}]};
  assert.equal(readWeek(week,owner,null,templates),week);
  for(const mutate of [v=>v.organization_id='other',v=>v.week_start='2027-01-04',
    v=>v.items.push(v.items[0]),v=>v.items[0].material.scene.choices.pop(),
    v=>v.items[0].material.hints.defender='',v=>v.items[0].available=true,
    v=>v.items[0].status='withdrawn',v=>v.items[0].version=1]){
    const bad=structuredClone(week);mutate(bad);assert.equal(readWeek(bad,owner,date,templates),null);
  }
});
