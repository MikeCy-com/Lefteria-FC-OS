import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {positions,readGuided,orderedLessons,focusFor,matchesLesson} from '../src/lib/playerx/guided.ts';
import {allowedClip,maxBytes,playable,locate,clock,setFreeze} from '../src/lib/playerx/film.ts';

test('the compiled learner sign-in pattern accepts exactly six SMS digits',()=>{
  const signIn=readFileSync(new URL('../src/lib/playerx/PlayerXSignIn.svelte',import.meta.url),'utf8');
  assert.match(signIn,/<VerificationCode[^>]+bind:value=\{code\}/);
  const filename=new URL('../src/lib/ui/VerificationCode.svelte',import.meta.url);
  const {js}=compile(readFileSync(filename,'utf8'),{filename:filename.pathname,generate:'client'});
  const pattern=js.code.match(/['"]pattern['"],\s*['"]([^'"]+)['"]/)?.[1];
  assert.ok(pattern);
  const accepted=new RegExp('^(?:'+pattern+')$');
  assert.ok(accepted.test('036475'));
  for(const incorrect of ['16','12345','1234567','12345a'])assert.ok(!accepted.test(incorrect));
});

function lesson(topic,category) {
  return {topic,category,title:'Η πρώτη ματιά',position:'Μέσος',objective:'Βρες χώρο.',scene:'Η πρώτη πάσα.',
    question:'Τι βλέπεις;',term:'Σκανάρισμα',definition:'Κοιτάζω γύρω μου.',ball:2,
    markers:['self','teammate','opponent','space','teammate'].map((kind,i)=>({
      number:i+1,kind,x:10+i*20,y:33,label:'Σημείο '+i,cue:'Δες τον χώρο.'
    })),choices:['a','b','c'].map(id=>({id,label:id})),attempts:0,review_at:null,review_due:false,
    reminder:null,last_correct:null,revision:23,version:1};
}
function sample(){
  const lessons=[lesson('one','scan'),lesson('two','support'),lesson('three','transition'),lesson('four','scan')];
  for(let i=1;i<4;i++)Object.assign(lessons[i],{
    review_at:'2026-12-30T12:15:00Z',review_due:i===1,attempts:2,reminder:'Σήκωσε το κεφάλι.',last_correct:i===2
  });
  const steps=lessons.map(({topic,revision,attempts,version},i)=>({
    topic,revision,version,attempts,core:i<2,priority:['new','due','practice','retry'][i],
    reason:'Κοίτα πάλι.',observe:'Δες τον 2.',question:'Τι άλλαξε;',challenge:'Τι θα έκανες;',video_prompt:'Πάγωσε τη φάση.'
  }));
  return {lessons,plan:{tracks:positions.map((position,i)=>({position,title:'Ακαδημία '+i,focus:'Στόχος',
    steps:structuredClone([steps[1],steps[0],steps[3],steps[2]])}))}};
}

test('each position only presents the full authorised set in the order sent for that player',()=>{
  const page=sample(),track=page.plan.tracks[0];
  assert.equal(readGuided(page),page);
  assert.deepEqual(orderedLessons(track,page.lessons).map(s=>s.topic),['two','one','four','three']);
  assert.equal(focusFor(page.lessons,track),'support');
  assert.equal(focusFor(page.lessons.map(l=>({...l,last_correct:true})),track),undefined);
  assert.deepEqual(page.lessons.map(s=>s.topic),['one','two','three','four']);
  page.lessons=[];for(const t of page.plan.tracks)t.steps=[];
  assert.equal(readGuided(page),page);
});

test('reject mixed revisions, duplicate and unapproved topics, inconsistent plans and extra private data',()=>{
  for(const mutate of [
    (v,t)=>t.steps[0].revision++,(v,t)=>t.steps[1].version++,(v,t)=>t.steps[0].attempts++,
    (v,t)=>t.steps.pop(),(v,t)=>t.steps[0].topic='unknown',(v,t)=>t.steps[1]=t.steps[2],
    (v,t)=>t.steps[1].core='true',(v,t)=>t.steps[0].priority='retry',(v,t)=>t.steps[1].priority='due',
    (v,t)=>t.steps[0].video_prompt=' ',(v,t)=>t.steps[2].solution='b',(v,t)=>t.steps[2].challenge=null,
    (v,t)=>t.position='forward',v=>v.plan.tracks.pop(),v=>v.plan.tracks[3].focus='',
    v=>v.plan.tracks[3].id='someone',v=>v.plan.member_id='other',v=>v.lessons[2].choices[0].correct=true,
    v=>v.video='https://invalid.example'
  ]){
    const value=sample();mutate(value,value.plan.tracks[0]);
    assert.equal(readGuided(value),null,String(mutate));
  }
});

test('a returning picker needs an unchanged topic while an answer needs exactly the confirmed attempt',()=>{
  const [original]=sample().lessons;
  assert.ok(matchesLesson(original,{...original}));
  assert.ok(matchesLesson(original,{...original,attempts:1},1));
  assert.ok(!matchesLesson(original,undefined));
  for(const patch of [{topic:'another'},{version:2},{revision:24},{attempts:1}]){
    assert.ok(!matchesLesson(original,{...original,...patch}));
  }
  assert.ok(!matchesLesson(original,{...original,attempts:2},1));
});

test('local clips must be bounded MP4 files with finite playable video dimensions',async()=>{
  const header=new Uint8Array([0,0,0,24,102,116,121,112,105,115,111,109,0,0,0,1]);
  const mp4=parts=>new Blob(parts,{type:'video/mp4'});
  assert.ok(await allowedClip(mp4([header])));
  assert.ok(!await allowedClip(new Blob([header],{type:'text/plain'})));
  assert.ok(!await allowedClip(mp4(['#EXTM3U\nhttps://invalid.example'])));
  assert.ok(!await allowedClip(mp4(['ftyp'])));
  assert.ok(!await allowedClip({type:'video/mp4',size:maxBytes+1,slice(){assert.fail('read oversize file');}}));
  assert.ok(playable(180,720,1280));
  for(const length of [0,-1,181,NaN,Infinity])assert.ok(!playable(length,100,100));
  assert.ok(!playable(45,0,0));
});

test('the three freeze frames are ordered, editable and bounded without altering previous points',()=>{
  const freeze=(time)=>({x:20,y:80,time});
  const first=setFreeze([],0,freeze(0),100);
  const two=setFreeze(first,1,freeze(14.1),100);
  const three=setFreeze(two,2,freeze(14.2),100);
  assert.deepEqual(three.map(x=>x.time),[0,14.1,14.2]);
  assert.equal(setFreeze(three,1,freeze(5),100)[1].time,5);
  assert.equal(three[1].time,14.1);
  assert.equal(first.length,1);
  assert.deepEqual(locate(-40,120),{x:3,y:97});
  assert.equal(clock(82.399),'01:22.3');
  for(const [i,t] of [[-1,2],[0,14.1],[0,14.05],[1,14.3],[2,11],[2,101],[3,15],[0,NaN]]){
    assert.equal(setFreeze(three,i,freeze(t),100),null);
  }
  assert.equal(setFreeze([],2,freeze(8),100),null);
});

test('video controls have no upload, persistent storage, remote playback or camera dependency',()=>{
  const read=p=>readFileSync(new URL('../src/lib/playerx/'+p,import.meta.url),'utf8');
  const film=read('MatchFilm.svelte'),school=read('ReadingSchool.svelte');
  assert.doesNotMatch(film+read('film.ts'),/fetch\(|FormData|XMLHttpRequest|getUserMedia|api\.|[sS]torage|indexedDB|https?:|\.name\b/);
  assert.match(film,/URL\.createObjectURL\(selected\)/);
  assert.match(film,/URL\.revokeObjectURL\(source\)/);
  assert.match(film,/disableremoteplayback/);
  assert.doesNotMatch(film,/<video\b[^>]*\s(?:autoplay|muted)\b|\.muted\s*=/);
  assert.match(school,/if\(document\.hidden\)\{clear\(\)/);
  assert.match(school,/api\.GET\('\/api\/playerx\/reading\/guided'/);
  assert.match(school,/matchesLesson\(scene,anchor\)/);
  assert.match(school,/matchesLesson\(scene,fresh,result.attempts\)/);
  assert.match(school,/body:answerFor\(scene,choice\)/);
  assert.doesNotMatch(school,/\bbody:.*(?:file|frames|clip|position|track)\b/i);
});
