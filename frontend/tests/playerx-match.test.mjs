import test from 'node:test';
import assert from 'node:assert/strict';
import {Vector3} from 'three';
import {BALL_RADIUS as R} from '../src/lib/football/ball-size.ts';
import {BallPhysics,STEP} from '../src/lib/playerx/match/BallPhysics.js';
import {fieldFor,formation,steer,gap} from '../src/lib/playerx/match/TeamAI.js';
import {advance,createMatch,statistics,DURATION} from '../src/lib/playerx/match/Match.js';
import {parseHumanoid} from '../src/lib/playerx/match/HumanoidLoader.js';

const idle={x:0,z:0,sprint:false};
function play(m,n,move=idle){for(let i=0;i<n;i++)advance(m,move);}
function loose(m,x,z,vx,vz){
  m.ball.reset(x,z);m.ball.vel.set(vx,0,vz);m.carrier=null;m.receiver=null;
}

for(const size of [5,7,9,11]){
  test(size+' per team, two keepers, all roles and live shifts with the ball',()=>{
    const m=createMatch(size);
    for(const s of [-1,1]){
      const team=m.players.filter(p=>p.side===s);
      assert.equal(team.length,size);
      assert.equal(new Set(team.map(p=>p.number)).size,size);
      assert.equal(new Set(team.map(p=>p.role)).size,4);
      assert.equal(team.filter(p=>p.role==='keeper').length,1);
      const q=team.find(p=>p.role==='midfielder'),keeper=team[0];
      m.ball.pos.z=-m.field.z*.6;
      const left=formation(m,q,null,new Vector3());
      assert.ok(formation(m,keeper,null,new Vector3()).z<0);
      m.ball.pos.z=m.field.z*.6;
      assert.ok(formation(m,q,null,new Vector3()).z>left.z);
      assert.ok(formation(m,keeper,null,new Vector3()).z>0);
    }
  });
  test(size+' a side, pass and curved cross arrive on both wings without a forced recipient',()=>{
    for(const action of ['pass','cross'])for(const target of [7,11]){
      const m=createMatch(size);
      advance(m,{...idle,action,target});
      assert.equal(m.carrier,null);
      assert.equal(m.receiver.number,target);
      assert.equal(m.control.number,target);
      let high=0;
      for(let i=0;i<220&&!m.carrier;i++){
        advance(m,idle);high=Math.max(high,m.ball.pos.y);
      }
      assert.equal(m.carrier?.number,target);
      assert.equal(m.carrier.side,1);
      if(action==='cross')assert.ok(high>.5);
      else assert.equal(high,R);
    }
  });
  test(size+' a side completes three minutes with two-way possession and no stuck players',()=>{
    const m=createMatch(size);
    let kicks=0,shots=0,dives=0;
    for(let i=0;i<=DURATION/STEP;i++){
      advance(m,idle,true);
      if(m.last.kickAt===m.time){kicks++;if(m.last.kick==='shot')shots++;}
      if(m.players.some(p=>p.diveAt===m.time))dives++;
      if(i%40===0){
        assert.ok(m.ball.pos.toArray().every(Number.isFinite));
        for(const p of m.players)assert.ok(Math.abs(p.pos.x)<=m.field.x&&Math.abs(p.pos.z)<=m.field.z);
      }
    }
    assert.equal(statistics(m).clock,'03:00');
    assert.ok(statistics(m).finished);
    assert.ok(m.possession.every(t=>t>2));
    assert.ok(kicks>8&&shots&&dives);
    const before=statistics(m);play(m,50);
    assert.deepEqual(statistics(m),before);
  });
}

test('air drag, Magnus bend, damped bounce and finite rolling stop',()=>{
  const field=fieldFor(11),a=new BallPhysics(),b=new BallPhysics();
  a.kick(1,0,13,5,21);b.kick(1,0,13,5,-21);
  for(let i=0;i<52;i++){a.step(field);b.step(field);}
  assert.ok(a.pos.y>1&&a.vel.x<13);
  assert.ok(a.pos.z<0&&Math.abs(a.pos.z+b.pos.z)<1e-8);
  let impact=false;
  for(let i=0;i<1100;i++){
    const vy=a.vel.y;
    a.step(field);
    if(vy<0&&a.vel.y>0){assert.ok(a.vel.y<Math.abs(vy));impact=true;}
    assert.ok(a.pos.y>=R);
  }
  assert.ok(impact);
  assert.equal(a.vel.length(),0);
});

test('both posts and bar rebound, the whole ball must cross, a central shot is a goal',()=>{
  for(const size of [5,7,9,11])for(const s of [-1,1]){
    const f=fieldFor(size);
    const b=new BallPhysics();
    b.reset(s*(f.x-.1),0);b.kick(s,0,18);
    assert.equal(b.step(f),null);
    assert.equal(b.step(f)?.kind,'goal');
    for(const z of [-f.goal,f.goal,0])for(const offset of [.17,.18,.23])for(const speed of [18,20,29]){
      b.reset(s*(f.x-offset),z);if(z===0)b.pos.y=f.bar;
      b.kick(s,0,speed);
      assert.equal(b.step(f),null);
      assert.ok(b.vel.x*s<0&&s*b.pos.x<f.x);
    }
    b.reset(s*(f.x-.03),0);b.pos.y=f.bar+.5;b.kick(s,0,20);
    assert.equal(b.step(f)?.kind,'end');
  }
});

for(const size of [5,7,9,11])test(size+' per team, 2 cm of clearance avoids a phantom frame rebound',()=>{
  const f=fieldFor(size),b=new BallPhysics();
  for(const side of [-1,1])for(const edge of [-1,0,1]){
    b.reset(side*(f.x-.2),edge*(f.goal-R-.02));
    if(edge===0)b.pos.y=f.bar-R-.02;
    b.kick(side,0,20);
    assert.equal(b.step(f),null);
    assert.equal(b.step(f)?.kind,'goal');
    assert.ok(b.vel.x*side>19,'A clean shot keeps its forward speed');
    assert.equal(b.vel.z,0,'No post deflection');
    assert.ok(Math.abs(b.vel.y)<.25,'No crossbar deflection');
  }
});

test('goal counted once, possession excludes dead time and the other team kicks off',()=>{
  const m=createMatch(7);
  assert.equal(statistics(m).percent,null);
  play(m,15);
  assert.equal(statistics(m).percent,100);
  loose(m,m.field.x-.03,0,20,0);
  advance(m,idle);
  assert.deepEqual(m.score,[1,0]);
  const before=m.possession.slice();
  play(m,125);assert.deepEqual(m.possession,before);
  play(m,60);assert.equal(m.carrier.side,-1);
  assert.deepEqual(m.score,[1,0]);
  assert.ok(Math.abs(m.ball.pos.x)<.2);
});

test('throw, corner and goal kick respect last touch, and restart on the field',()=>{
  for(const [x,z,vx,vz,reason,side] of [[3,12,0,16,'throw',-1],[-20,4,-16,0,'corner',-1],[20,4,16,0,'goalKick',-1]]){
    const m=createMatch(5);
    loose(m,x,z,vx,vz);advance(m,idle);
    assert.equal(m.restart.reason,reason);
    assert.equal(m.restart.side,side);
    play(m,103);
    assert.equal(m.phase,'playing');assert.equal(m.carrier?.side,side);
    assert.ok(Math.abs(m.ball.pos.x)<20&&Math.abs(m.ball.pos.z)<12);
  }
});

test('stride touches are discrete, momentum survives reversal and the ball can escape',()=>{
  const m=createMatch(11),p=m.control,seen=new Set();
  for(let i=0;i<90;i++){
    advance(m,{x:1,z:0,sprint:true});
    seen.add(m.touchAt);
  }
  assert.ok(seen.size>2&&seen.size<20);
  assert.ok(p.vel.x>5);
  steer(m,p,-6,0,STEP);assert.ok(p.vel.x>4);
  m.ball.pos.set(p.pos.x,p.pos.y+R,p.pos.z+1.6);
  advance(m,idle);
  assert.equal(m.carrier,null);
  assert.ok(gap(p,m.ball.pos)>1);
});

test('an invalid pass cannot redirect, and a defender can cut out a valid pass',()=>{
  const m=createMatch(7);
  advance(m,{...idle,action:'pass',target:99});
  assert.equal(m.carrier,m.control);
  const marker=m.players.find(p=>p.side===-1&&p.number===4);
  const target=m.players.find(p=>p.number===7);
  marker.pos.copy(target.pos).multiplyScalar(.28);
  advance(m,{...idle,action:'pass',target:7});
  for(let i=0;i<80&&!m.carrier;i++)advance(m,idle);
  assert.equal(m.carrier?.side,-1);
  assert.equal(m.receiver,null);
});

test('a facing challenge reaches the ball with the boot, a shoulder alone does not win it',()=>{
  const m=createMatch(7),defender=m.control;
  const attacker=m.players.find(p=>p.number===9&&p.side===-1);
  m.last=m.carrier=attacker;
  defender.pos.set(-.86,0,0);attacker.pos.set(.4,0,0);
  defender.heading=Math.PI/2;
  advance(m,{...idle,action:'tackle'});
  assert.equal(m.carrier,attacker);
  play(m,12);
  assert.equal(m.event,'Τάκλιν');
  assert.equal(m.last.side,1);
});

test('an unrigged glTF is rejected before kickoff',async()=>{
  const file=JSON.stringify({asset:{version:'2.0'},scene:0,scenes:[{nodes:[]}]});
  await assert.rejects(parseHumanoid(new TextEncoder().encode(file).buffer,{}),/Incomplete PlayerX rig/);
  assert.throws(()=>createMatch(6),/5, 7, 9 or 11/);
});

test('a late dive can parry a high shot without assigning a distant keeper possession',()=>{
  const m=createMatch(11);
  const keeper=m.players.find(p=>p.side===-1&&p.role==='keeper');
  keeper.pos.set(m.field.x-1,0,0);
  loose(m,keeper.pos.x-.15,1.18,13,0);
  m.ball.pos.y=1.77;m.time=1;keeper.diveAt=.74;keeper.diveSide=1;
  advance(m,idle);
  assert.equal(m.event,'Απόκρουση');
  assert.equal(m.carrier,null);
  assert.ok(m.ball.vel.x<0&&m.ball.vel.y>0);
  assert.equal(m.last,keeper);
});

test('the match and drill stay within the same school grant and session boundary',async()=>{
  const {readFileSync}=await import('node:fs');
  const {schoolOpen}=await import('../src/lib/playerx/access.ts');
  const page=readFileSync(new URL('../src/routes/playerx/+page.svelte',import.meta.url),'utf8');
  assert.match(page,/controller&&identity&&canStudy[\s\S]+playerx-match-open[\s\S]+\{#key session\}<MatchPitch onExit=\{exitPractice\}/);
  const fan={role:'fan',expires_at:'2099-01-01T00:00:00Z'};
  const paid={status:'active',currency:'EUR',expires_at:fan.expires_at};
  assert.equal(schoolOpen(null,paid),false);
  assert.equal(schoolOpen(fan,{...paid,status:'refunded'}),false);
  assert.equal(schoolOpen({...fan,expires_at:'2000-01-01T00:00:00Z'},paid),false);
  assert.equal(schoolOpen(fan,paid),true);
  assert.equal(schoolOpen({...fan,role:'player'},null),true);
});
