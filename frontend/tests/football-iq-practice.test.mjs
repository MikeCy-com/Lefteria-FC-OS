import test from 'node:test';
import assert from 'node:assert/strict';
import {PRACTICE_STEP_MS,createFootballPractice,practiceScenario} from '../src/lib/mobile/football-iq-practice.ts';
import {BALL_RADIUS} from '../src/lib/football/ball-size.ts';
import {footballGoal} from '../src/lib/football/pitch-goal.ts';

const position=(frame,id)=>frame.actors.find(p=>p.id===id).position;
const gap=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
const right={x:1,y:0};
function strike(game,command,held={}){
  const frames=[game.step(command)];
  while(!frames.at(-1).finished&&frames.at(-1).carrier===null){
    assert.ok(frames.length<100,'flight must resolve');
    frames.push(game.step(held));
  }
  return frames;
}

test('the initial shape is safe to inspect, detached, local and restartable',()=>{
  const pitch=practiceScenario(),game=createFootballPractice(pitch);
  const opening=structuredClone(game.initial);
  assert.equal(PRACTICE_STEP_MS,50);
  assert.equal(opening.practice.controlled,9);
  assert.equal(opening.carrier,9);
  assert.deepEqual(opening.ball,position(opening,9));
  assert.deepEqual(Object.keys(opening).sort(),['actors','ball','carrier','finished','practice','tick']);
  pitch.actors[0].start.x=0;
  position(game.initial,9).x=0;
  game.initial.ball.y=0;
  for(let i=1;i<=240;i++)assert.deepEqual(game.step(),{...opening,tick:i});
  game.step({gait:'sprint',close:true,action:'cross'});
  assert.deepEqual(game.reset(),opening);
});

test('each gait accelerates over time, brakes with momentum and caps close dribbling',()=>{
  for(const [gait,maximum,close=false] of [['walk',155],['jog',315],['run',510],['sprint',750],['sprint',430,true]]){
    const game=createFootballPractice();
    let frame=game.initial,previous=0;
    for(let i=0;i<21;i++){
      const next=game.step({move:right,gait,close});
      const speed=(next.ball.x-frame.ball.x)*1000/PRACTICE_STEP_MS;
      assert.ok(speed>=previous-1e-6&&speed-previous<=40.5+1e-6);
      previous=speed;frame=next;
    }
    assert.ok(Math.abs(previous-maximum)<1e-6);
    const braking=game.step({move:{x:-1,y:0}});
    assert.ok(braking.ball.x>frame.ball.x);
    assert.ok(braking.ball.x-frame.ball.x<maximum*PRACTICE_STEP_MS/1000);
  }
});

test('one release and one reception frame, with independent direction and close first touch',()=>{
  const displacement=close=>{
    const game=createFootballPractice();
    const frames=strike(game,{action:'pass',close},{move:{x:0,y:-4},action:'shoot'});
    const first=frames[0],last=frames.at(-1);
    assert.equal(first.tick,1);
    assert.equal(first.practice.event,'pass');
    assert.deepEqual(first.ball,position(game.initial,9));
    assert.ok(first.practice.direction.x>0&&first.practice.direction.y<0);
    for(const frame of frames){
      assert.equal(frame.practice.height,BALL_RADIUS);
      assert.equal(frame.practice.from,9);
      assert.equal(frame.practice.target,11);
      assert.equal(frame.practice.controlled,11);
      assert.deepEqual(position(frame,11),position(game.initial,11));
      if(frame!==last)assert.equal(frame.carrier,null);
      if(frame!==first&&frame!==last)assert.equal(frame.practice.event,null);
    }
    assert.equal(last.carrier,11);
    assert.deepEqual(last.ball,position(last,11));
    assert.equal(last.practice.event,'first-touch');
    assert.deepEqual(last.practice.direction,{x:0,y:-1});
    const next=game.step();
    assert.equal(next.practice.event,null);
    assert.equal(next.practice.from,null);
    assert.equal(next.practice.target,null);
    return last.ball.y-next.ball.y;
  };
  const tight=displacement(true);
  assert.ok(tight>0&&tight<displacement(false));
});

test('the same lane can be intercepted on the ground and cleared by a lofted cross',()=>{
  const pitch=practiceScenario();
  pitch.actors.find(p=>p.id===2).start={x:1960,y:815};
  const game=createFootballPractice(pitch);
  const lost=strike(game,{action:'pass'}).at(-1);
  assert.equal(lost.practice.event,'intercept');
  assert.equal(lost.carrier,2);
  assert.deepEqual(lost.ball,position(lost,2));
  assert.ok(lost.finished);
  assert.deepEqual(game.step({action:'shoot'}),lost);
  assert.deepEqual(game.reset(),game.initial);
  const frames=strike(game,{action:'cross'});
  assert.equal(frames[0].practice.event,'cross');
  assert.ok(Math.max(...frames.map(f=>f.practice.height))>2);
  assert.equal(frames.at(-1).practice.height,BALL_RADIUS);
  assert.equal(frames.at(-1).practice.event,'receive');
  assert.equal(frames.at(-1).carrier,11);
});

test('shots respect the shared goal mouth, physical ball radius, aim and power',()=>{
  const pitch=practiceScenario(),goal=footballGoal(pitch.width/100,pitch.height/100);
  const shoot=input=>strike(createFootballPractice(),{action:'shoot',...input});
  const normal=shoot(),last=normal.at(-1);
  assert.equal(normal[0].practice.event,'shot');
  assert.equal(last.practice.event,'goal');
  assert.equal(last.carrier,null);
  assert.ok(last.finished);
  assert.ok(Math.abs((last.ball.x-pitch.width/2)/100-goal.line-BALL_RADIUS)<1e-6);
  assert.ok(Math.abs(last.ball.y-pitch.height/2)/100+BALL_RADIUS<goal.width/2);
  assert.ok(last.practice.height+BALL_RADIUS<goal.height);
  assert.equal(shoot({aim:{x:0,y:80}}).at(-1).practice.event,'miss');
  const hard=shoot({power:1}),soft=shoot({power:0});
  assert.ok(hard.length<soft.length);
  assert.ok(hard.at(-1).practice.height>soft.at(-1).practice.height);
});

test('switching and running off the ball never fakes a kick, calling requests a real pass',()=>{
  const game=createFootballPractice();
  assert.equal(game.step({action:'switch',target:2}).practice.controlled,9);
  assert.equal(game.step({action:'cross',target:4}).carrier,9);
  const switched=game.step({action:'switch',target:7});
  assert.equal(switched.practice.event,'switch');
  assert.equal(switched.practice.from,null);
  assert.equal(switched.carrier,9);
  for(let i=0;i<8;i++){
    const run=game.step({move:{x:-1,y:0},action:'shoot'});
    assert.ok(position(run,7).x<position(switched,7).x);
    assert.deepEqual(run.ball,switched.ball);
  }
  const frames=strike(game,{action:'call'});
  assert.equal(frames[0].practice.event,'pass');
  assert.equal(frames[0].practice.from,9);
  assert.equal(frames[0].practice.target,7);
  assert.equal(frames.at(-1).carrier,7);
});

test('support checks into space and a deeper defender covers across during flight',()=>{
  const game=createFootballPractice(),start=game.initial;
  const frames=strike(game,{action:'cross'});
  const arrival=frames.at(-1);
  assert.ok(position(arrival,7).x>position(start,7).x);
  assert.ok(position(arrival,4).y<position(start,4).y);
  for(const f of frames)assert.ok(gap(f.ball,position(f,4))>460);
  for(let i=0;i<50;i++)assert.equal(game.step().carrier,11);
});

test('repeatable multi-directional play keeps all bodies apart and inside the pitch',()=>{
  const pitch=practiceScenario(),a=createFootballPractice(pitch),b=createFootballPractice(pitch);
  const r=pitch.contact_radius;
  let losses=0;
  for(let i=0;i<600;i++){
    const angle=Math.floor(i/65)*Math.PI/3;
    const input={move:{x:Math.cos(angle),y:Math.sin(angle)},gait:'sprint',close:i%100<32};
    const frame=a.step(input);
    assert.deepEqual(frame,b.step(input));
    for(const {id,position:p} of frame.actors){
      assert.ok(p.x>=r&&p.y>=r&&p.x<=pitch.width-r&&p.y<=pitch.height-r);
      for(const other of frame.actors)if(other.id>id)assert.ok(gap(p,other.position)>=2*r-1e-6);
    }
    if(frame.finished){
      assert.equal(frame.practice.event,'intercept');
      losses++;a.reset();b.reset();
    }
  }
  assert.ok(losses>0);
});
