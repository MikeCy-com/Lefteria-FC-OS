import test from 'node:test';
import assert from 'node:assert/strict';
import {createPracticeTake,decisionPoint} from '../src/lib/mobile/football-iq-take.ts';
import {practiceDemonstration,momentsOf} from '../src/lib/mobile/football-iq-rehearsal.ts';
import {createFootballFilm} from '../src/lib/mobile/football-iq-film.ts';
import {practiceScenario} from '../src/lib/mobile/football-iq-practice.ts';

test('a contact takes over before the kick, a receiver takes over in flight and scrubbing uses complete ticks',()=>{
  const take=practiceDemonstration(),film=take.frames;
  for(const e of momentsOf(film)){
    const at=decisionPoint(film,e.at,e.at);
    const attempt=take.fork(at);
    assert.ok(at<e.at&&!attempt.current.finished);
    if(e.action==='first-touch'){
      assert.equal(at,e.at-300);
      assert.equal(attempt.current.carrier,null);
      assert.equal(attempt.current.practice.target,attempt.current.practice.controlled);
    }else{
      assert.equal(attempt.current.carrier,attempt.current.practice.controlled);
      assert.equal(at,(e.action==='goal'?5700:e.at)-250);
    }
  }
  assert.equal(decisionPoint(film,2929,null),2900);
  assert.equal(decisionPoint(film,5775,null),5450);
  for(const time of [-50,NaN,Infinity,6001])assert.equal(decisionPoint(film,time,null),null);
  assert.equal(decisionPoint([],0,null),null);
  assert.equal(take.fork(6000),null);
  assert.equal(take.fork(2912),null);
});

test('both flight and body continue exactly on a ground pass, a driven cross and a moving call',()=>{
  for(const kind of ['pass','cross','call']){
    const take=createPracticeTake();
    if(kind==='call'){
      take.advance({action:'switch',target:11});
      for(let i=0;i<5;i++)take.advance({gait:'run',move:{x:-.4,y:1}});
    }
    take.advance({action:kind,target:11,power:.65});
    take.advance();
    const at=take.current.tick*50;
    const originalPose=structuredClone(take.frames.at(-1)),attempt=take.fork(at);
    assert.deepEqual(attempt.current,take.current);
    assert.deepEqual(attempt.frames[0],originalPose);
    assert.notEqual(attempt.frames[0],take.frames.at(-1));
    let received=false;
    for(let i=0;i<55&&!take.current.finished;i++){
      const cmd={move:{x:.5,y:1},gait:'run'};
      assert.deepEqual(attempt.advance(cmd),take.advance(cmd));
      assert.deepEqual(attempt.frames.at(-1),take.frames.at(-1));
      if(take.current.carrier===11)received=true;
    }
    assert.ok(received,kind);
    assert.deepEqual(take.fork(at).frames[0],originalPose);
  }
});

test('a new decision discards the old wind-up and cannot write through to the reference replay',()=>{
  const demo=practiceDemonstration(),copy=structuredClone(demo.frames);
  const old=demo.frames.find(t=>t.at===5600).poses.find(p=>p.id===7);
  assert.equal(old.work.backswing,1);
  const alt=demo.fork(5600);
  assert.ok(!alt.frames[0].poses.find(p=>p.id===7).work.backswing);
  alt.advance({action:'pass',target:9});
  assert.equal(alt.current.practice.event,'pass');
  assert.equal(alt.current.practice.target,9);
  alt.advance();
  alt.frames[0].frame.ball.x=0;
  assert.deepEqual(demo.frames,copy);
  assert.notEqual(demo.fork(5600).frames[0].frame.ball.x,0);
});

test('an alternate first touch steers the receiver, never the incoming flight',()=>{
  const demo=practiceDemonstration(),left=demo.fork(5050),right=demo.fork(5050);
  for(let i=0;i<5;i++){
    left.advance({move:{x:0,y:-1},close:true});
    right.advance({move:{x:0,y:1},close:true});
    assert.deepEqual(left.current.ball,right.current.ball);
  }
  assert.equal(left.current.practice.event,'first-touch');
  assert.equal(left.current.carrier,7);
  left.advance();right.advance();
  assert.ok(left.current.ball.y<right.current.ball.y);
});

test('the 24 second boundary preserves momentum, pressure and spin without retaining old decisions',()=>{
  const take=createPracticeTake();
  for(let i=0;i<595;i++)take.advance();
  for(let i=0;i<10;i++)take.advance({move:{x:1,y:.3},gait:'sprint'});
  assert.equal(take.frames.length,481);
  const oldest=take.frames[0].at;
  assert.equal(take.fork(oldest-50),null);
  assert.equal(decisionPoint(take.frames,oldest-1,null),null);
  const branch=take.fork(oldest);
  assert.deepEqual(branch.frames[0],take.frames[0]);
  const attempt=take.fork(take.current.tick*50);
  for(let i=0;i<19;i++){
    const cmd={move:{x:.1,y:-1},gait:'sprint'};
    assert.deepEqual(attempt.advance(cmd),take.advance(cmd));
    assert.deepEqual(attempt.frames.at(-1),take.frames.at(-1));
  }
  assert.equal(take.fork(oldest),null);
  const demo=practiceDemonstration();
  assert.equal(decisionPoint(demo.frames.filter(f=>f.at>=5700),6000,6000),null);
  assert.equal(decisionPoint(demo.frames.filter(f=>f.at>=5300),5300,5300),null);
  assert.throws(()=>createFootballFilm(practiceScenario(),50).checkpoint(),/Free practice/);
});

import {updateNotices,readNotices} from '../src/lib/playerx/practice-notices.ts';

test('practice notices jump to exact contacts and read state stays with the take',()=>{
  const take=practiceDemonstration();
  let items=[];
  for(const sample of take.frames)items=updateNotices(items,0,sample.at,sample.frame.practice.event);
  assert.deepEqual(items.map(({at,label})=>({at,label})),momentsOf(take.frames).reverse().map(({at,label})=>({at,label})));
  const read=readNotices(items,items[0].at);
  assert.equal(read.filter(n=>n.read).length,1);
  assert.ok(items.every(n=>!n.read));
  assert.ok(readNotices(read).every(n=>n.read));
  assert.deepEqual(updateNotices([],1000,1000,'pass'),[]);
  assert.deepEqual(updateNotices([],1000,1050,'switch'),[]);
  assert.deepEqual(updateNotices(read,read[0].at+50,read[0].at+100,null),[]);
  let many=[];
  for(let i=1;i<=20;i++)many=updateNotices(many,0,i*50,'pass');
  assert.equal(many.length,12);
  assert.equal(many[0].at,1000);
  assert.equal(updateNotices(many,0,1000,'pass'),many);
});
