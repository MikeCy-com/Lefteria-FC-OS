import test from 'node:test';
import {readFileSync} from 'node:fs';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {bindField} from '../src/lib/mobile/football-iq-direct-input.ts';
import {saveTuning,readTuning,holdTime,tapCommand,driveFromDrag,travelRadius,diagramHit,steerPlayer} from '../src/lib/mobile/football-iq-gesture.ts';
import {practiceCameraPose,scenarioToWorld} from '../src/lib/mobile/football-iq-input.ts';
import {trainingHit} from '../src/lib/mobile/football-iq-picking.ts';
import {createFootballPractice,practiceScenario,PRACTICE_STEP_MS} from '../src/lib/mobile/football-iq-practice.ts';
import {createFootballFilm,sampleFilm} from '../src/lib/mobile/football-iq-film.ts';
import {practiceExample,momentsOf} from '../src/lib/mobile/football-iq-rehearsal.ts';
import {adjacentSample,directReplay,contactWindow} from '../src/lib/mobile/football-iq-director.ts';
import {createFootballPlayback} from '../src/lib/mobile/football-iq-playback.ts';

const team=[9,7,10,11],pitch=practiceScenario(),basis={right:{x:1,y:0},forward:{x:0,y:-1}};
const player=id=>({kind:'player',id});
test('four analog pace bands, small dribble touches and braking use the active camera axes',()=>{
  for(const [w,h] of [[390,655],[810,315],[1400,800]]){
    const r=travelRadius(w,h);
    const moves=[.25,.42,.67,.95].map(k=>driveFromDrag(0,-k*r,r,basis));
    assert.deepEqual(moves.map(m=>m.gait),['walk','jog','run','sprint']);
    assert.deepEqual(moves.map(m=>m.close),[true,true,false,false]);
    assert.deepEqual(moves[0].direction,{x:0,y:-1});
    assert.equal(driveFromDrag(1,1,r,basis).direction,null);
    assert.deepEqual(driveFromDrag(0,-50,r,{right:{x:0,y:1},forward:{x:1,y:0}}).direction,{x:1,y:0});
  }
});
test('tap, long press, drags and requests use team identity and actual possession',()=>{
  const tap=(id,ms,controlled=9,carrier=9)=>tapCommand(player(id),ms,controlled,carrier,team);
  assert.equal(tap(11,70).action,'pass');assert.equal(tap(11,470).action,'cross');
  assert.equal(tap(11,470,9,null),null);assert.equal(tap(4,120),null);assert.equal(tap(9,65),null);
  assert.equal(steerPlayer(player(7),9,9,team),7);assert.equal(steerPlayer(player(4),9,9,team),null);
  assert.equal(tap(9,33,7).action,'call');assert.equal(tap(11,33,7).action,'switch');
  const goal={kind:'goal',y:1020},shoot=t=>tapCommand(goal,t,9,9,team);
  assert.equal(shoot(30).aim,1020);assert.ok(shoot(480).power>shoot(30).power);
  assert.equal(shoot(2300).power,1);assert.equal(tapCommand(goal,900,11,9,team),null);
});
test('hit tests recover goal and numbered shirts in both orientations with page offsets',()=>{
  const models=pitch.actors.map(actor=>({actor,group:{visible:true,position:new THREE.Vector3(actor.start.x/100-16,0,actor.start.y/100-10.5)}}));
  const initial=createFootballPractice().initial;
  for(const [width,height] of [[368,660],[812,284],[1304,780],[1050,610]]){
    const rect={left:40,top:65,width,height};
    const view=practiceCameraPose('broadcast',pitch,initial.ball,width/height);
    const cam=new THREE.PerspectiveCamera(view.fov,width/height,.065,800);
    cam.position.copy(view.position);cam.lookAt(new THREE.Vector3().copy(view.target));cam.updateMatrixWorld();
    function hit(x,y,z){
      const p=new THREE.Vector3(x,y,z).project(cam);
      return trainingHit(rect.left+(1+p.x)*width/2,rect.top+(1-p.y)*height/2,rect,cam,models,pitch);
    }
    for(const a of initial.actors){
      const p=scenarioToWorld(a.position,pitch);
      assert.deepEqual(hit(p.x,.92,p.z),player(a.id));
      assert.deepEqual(diagramHit(a.position,initial.actors,3200,2100,140),player(a.id));
    }
    const shot=hit(15.73,1,-.8);
    assert.equal(shot?.kind,'goal');assert.ok(Math.abs(shot.y-970)<1e-4);
  }
  assert.equal(diagramHit({x:3170,y:1050},initial.actors,3200,2100,140).kind,'goal');
});
test('the same captured pointer controller supports mouse and touch, cancellation and a second finger',t=>{
  const saved={window:globalThis.window,Element:globalThis.Element};
  t.after(()=>Object.assign(globalThis,saved));
  class Surface{
    held=new Set();events=new Map();
    getBoundingClientRect(){return {left:20,top:30,width:380,height:530};}
    closest(){return this;}
    focus(){this.focused=true;}
    setPointerCapture(id){this.held.add(id);}
    hasPointerCapture(id){return this.held.has(id);}
    releasePointerCapture(id){this.held.delete(id);}
    addEventListener(name,fn){this.events.set(name,fn);}
    removeEventListener(name){this.events.delete(name);}
  }
  Object.assign(globalThis,{Element:Surface,window:globalThis});
  const node=new Surface(),actions=[],moves=[],feedback=[];
  const h={controlled:9,carrier:9,enabled:true,camera:'broadcast',basis};
  let pick=player(9);
  let pending;
  const control=bindField(node,{team,read:()=>h,hit:()=>pick,move:(d,b)=>moves.push([d?.gait,b]),
    pass:c=>{actions.push(c);pending??=c;},cancelSwitch:c=>{if(pending===c)pending=undefined;},
    go(){},feedback:f=>feedback.push(f)});
  function send(type,id,x=60){
    node.events.get('pointer'+type)({type:'pointer'+type,button:0,target:node,pointerId:id,clientX:x,clientY:100,
      pointerType:id===1?'mouse':'touch',preventDefault(){},stopPropagation(){}});
  }
  send('down',1);send('move',1,166);assert.equal(moves.at(-1)[0],'sprint');
  assert.equal(node.focused,true);
  send('cancel',1);assert.equal(node.held.size,0);assert.deepEqual(moves.at(-1),[undefined,false]);
  send('down',5);send('move',5,115);pick=player(11);send('down',7);send('up',7);
  assert.deepEqual(actions.map(a=>a.action),['pass']);assert.equal(node.held.size,0);
  send('up',5);send('down',8);control.clear();send('up',8);assert.equal(actions.length,1);
  send('down',5);node.events.get('lostpointercapture')({pointerId:5,type:'lostpointercapture',stopPropagation(){}});
  send('up',5);assert.equal(actions.length,1);
  h.carrier=null;send('down',4);send('move',4,170);send('up',4,170);
  assert.deepEqual(moves.at(-1),[undefined,true]);assert.equal(actions.length,1);
  h.camera='touchline';h.carrier=9;pick={kind:'ground',point:{x:1,y:1}};
  send('down',6);assert.equal(node.held.size,0,'unclaimed ground stays available to orbit');
  h.camera='broadcast';pick=player(11);
  const earlier=pending;
  assert.equal(earlier.action,'pass');
  send('down',8);send('move',8,130);send('cancel',8);
  assert.equal(pending,earlier,'a rejected switch cannot cancel an earlier pass');
  pending=undefined;
  send('down',8);send('move',8,130);
  assert.deepEqual(pending,{action:'switch',target:11});
  send('cancel',8);assert.equal(pending,undefined);
  send('down',8);send('move',8,130);
  node.events.get('lostpointercapture')({pointerId:8,type:'lostpointercapture',stopPropagation(){}});
  assert.equal(pending,undefined);
  send('down',8);send('move',8,130);send('up',8,130);
  assert.deepEqual(pending,{action:'switch',target:11},'a committed flick survives until the next tick');
  pending=undefined;
  send('down',8);send('move',8,130);
  const next={...pending};pending=next;
  send('cancel',8);assert.equal(pending,next,'a consumed switch cannot cancel a later identical command');
  pending=undefined;
  send('down',8);send('move',8,130);pick=player(7);send('down',9);send('up',9);
  assert.equal(pending.action,'pass');assert.equal(pending.target,7);
  assert.equal(node.held.size,0);
  const old=globalThis.performance;let time=0,refresh;
  t.after(()=>{globalThis.performance=old;});
  globalThis.performance={now:()=>time};
  globalThis.window={setTimeout:fn=>{refresh=fn;return 0;}};
  for(const [hold,ms] of [['quick',230],['normal',340],['patient',530]]){
    assert.equal(holdTime(hold),ms);
    for(const delta of [-1,0]){
      h.tuning={hold,travel:'short'};
      pick=player(9);send('down',5);send('move',5,120);
      assert.equal(moves.at(-1)[0],'sprint');
      pick=player(11);send('down',7);
      h.tuning={hold:hold==='quick'?'patient':'quick',travel:'long'};
      time+=ms+delta;send('move',5,121);refresh();
      assert.equal(moves.at(-1)[0],'sprint');
      const expected=delta?'pass':'cross';
      assert.equal(feedback.at(-1).preview.action,expected);
      assert.equal(feedback.at(-1).hold,(ms+delta)/ms);
      send('up',7);
      assert.equal(actions.at(-1).action,expected);
      assert.equal(node.held.size,0);
    }
  }
  control.destroy();assert.equal(node.events.size,0);
});
test('a moving runner calls into space and receives the pass on the chosen side',()=>{
  const g=createFootballPractice(),dir={x:-1,y:0};
  g.step({action:'switch',target:7});
  for(let i=0;i<9;i++)g.step({gait:'run',move:dir});
  let f=g.step({action:'call'});const x=f.actors.find(a=>a.id===7).position.x;
  assert.equal(f.practice.from,9);
  while(!f.finished&&f.carrier===null)f=g.step({move:{x:0,y:-1}});
  assert.equal(f.practice.event,'first-touch');assert.ok(f.ball.x<x-65);
  assert.equal(f.carrier,7);assert.equal(f.practice.direction.y,-1);
});
test('the demo has four paces, a cut, two directed receptions and a scored finish',()=>{
  const film=practiceExample(),events=momentsOf(film);
  assert.deepEqual(events.map(e=>e.action),['pass','first-touch','cross','first-touch','shot','goal']);
  assert.equal(new Set(film.map(f=>f.frame.practice.gait)).size,4);
  assert.ok(film.some(f=>f.poses[0].work.load>.35));
  assert.ok(film.some(f=>f.poses.some(p=>Math.abs(p.work.scan)>.08)));
  for(const e of events.slice(0,-1)){
    const plan=directReplay(events,e.at);
    assert.ok(plan.speed<=.32);assert.equal(plan.camera,'touchline');
    const before=structuredClone(sampleFilm(film,e.at+17));
    sampleFilm(film,frameEnd(film));sampleFilm(film,134);
    assert.deepEqual(sampleFilm(film,e.at+17),before);
  }
  assert.equal(directReplay(events,frameEnd(film)).camera,'goal');
  assert.equal(directReplay(events,0).speed,1);
  function frameEnd(frames){return frames.at(-1).at;}
});
test('replay labels keep their intrinsic width in a scrollable row on short and narrow screens',()=>{
  const pitch=readFileSync(new URL('../src/lib/playerx/PracticePitch.svelte',import.meta.url),'utf8');
  const css=pitch.split('<style>')[1].replace(/\s+/g,' ');
  assert.match(css,/\.events\s*\{[^}]*overflow-x:\s*auto/);
  assert.match(css,/\.events button\s*\{[^}]*flex:\s*0 0 auto/);
  const landscape=css.slice(css.indexOf('@media(max-height:520px)'));
  assert.match(landscape,/\.review\s*\{[^}]*grid-template-columns:\s*minmax\(0,\s*1fr\) auto/);
  assert.match(landscape,/\.events\s*\{[^}]*grid-column:\s*1\s*\/\s*-1/);
});
test('contact loops and frame stepping use absolute source time even after buffer rollover',()=>{
  const g=createFootballPractice(),film=createFootballFilm(pitch,PRACTICE_STEP_MS,481);
  film.append(g.initial);
  for(let i=0;i<600;i++)film.append(g.step());
  const first=film.frames[0].at,end=film.frames.at(-1).at;
  assert.equal(end-first,24000);assert.equal(first,6000);
  for(const [at,n,expected] of [[6000,-1,6000],[6011,1,6050],[6090,-1,6050],[6100,-1,6050],[end,1,end]]){
    assert.equal(adjacentSample(at,first,end,50,n),expected);
  }
  assert.deepEqual(contactWindow(6010,first,end),{from:first,to:6690});
  assert.deepEqual(contactWindow(end,first,end),{from:end-740,to:end});
});
test('playback speed changes only elapsed source time and stop clears the one clock',t=>{
  const old={requestAnimationFrame:globalThis.requestAnimationFrame,cancelAnimationFrame:globalThis.cancelAnimationFrame,document:globalThis.document};
  t.after(()=>Object.assign(globalThis,old));
  let draw,ended=0;const frames=[];
  Object.assign(globalThis,{document:{visibilityState:'visible'},requestAnimationFrame:fn=>{draw=fn;return 7;},cancelAnimationFrame:()=>draw=null});
  const player=createFootballPlayback(time=>frames.push(time),()=>ended++);
  for(const speed of [.125,.25,.5,1]){
    player.play(800,1200,()=>speed);
    const now=performance.now();draw(now+150);
    assert.equal(frames.at(-1),800+100*speed);
    player.stop();assert.equal(draw,null);
  }
  player.play(800,850,()=>1);draw(performance.now()+200);
  assert.equal(frames.at(-1),850);assert.equal(ended,1);
});

test('touch and mouse settings retain only the selected distances and delays, including restricted storage',()=>{
  const memory=new Map(),storage={getItem:k=>memory.get(k),setItem:(k,v)=>memory.set(k,v)};
  const normal={travel:'normal',hold:'normal'},custom={travel:'long',hold:'patient'};
  const blocked={getItem(){throw Error();},setItem(){throw Error();}};
  assert.deepEqual(readTuning(blocked),normal);
  assert.equal(saveTuning(custom,blocked),false);
  assert.equal(saveTuning(custom,storage),true);
  assert.deepEqual([...memory.values()],['long|patient']);
  assert.deepEqual(readTuning(storage),custom);
  assert.deepEqual(readTuning({getItem:()=>'short|constructor'}),normal);
  assert.equal(saveTuning(normal,storage),true);
  assert.deepEqual(readTuning(storage),normal);
  const gait=mode=>driveFromDrag(0,-62,travelRadius(390,640,mode),basis).gait;
  assert.deepEqual(['short','normal','long'].map(gait),['sprint','run','jog']);
});
