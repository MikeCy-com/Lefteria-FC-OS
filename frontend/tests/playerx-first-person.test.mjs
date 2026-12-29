import test from 'node:test';
import assert from 'node:assert/strict';
import {bindField} from '../src/lib/mobile/football-iq-direct-input.ts';
import {PerspectiveCamera,Vector3} from 'three';
import {practiceCameraPose,scenarioToWorld} from '../src/lib/mobile/football-iq-input.ts';
import {trainingHit} from '../src/lib/mobile/football-iq-picking.ts';
import {lookDelta,turnYaw,faceGoal,radarHit} from '../src/lib/mobile/football-iq-practice-view.ts';
import {tapCommand} from '../src/lib/mobile/football-iq-gesture.ts';
import {practiceScenario,createFootballPractice} from '../src/lib/mobile/football-iq-practice.ts';

const pitch=practiceScenario(),team=[9,7,10,11];
function harness(t){
  const before={window:globalThis.window,Element:globalThis.Element};
  t.after(()=>Object.assign(globalThis,before));
  class Field{
    held=new Set();events=new Map();
    getBoundingClientRect(){return {left:20,top:30,width:390,height:700};}
    closest(){return this;}
    focus(){}
    setPointerCapture(id){this.held.add(id);}
    hasPointerCapture(id){return this.held.has(id);}
    releasePointerCapture(id){this.held.delete(id);}
    addEventListener(name,fn){this.events.set(name,fn);}
    removeEventListener(name){this.events.delete(name);}
  }
  globalThis.window={setTimeout};globalThis.Element=Field;
  const node=new Field(),map=new Field(),moves=[],turns=[],actions=[],go=[];
  map.closest=s=>s.includes('data-radar-target')?map:null;
  const state={camera:'player',controlled:9,carrier:9,enabled:true,
    basis:{forward:{x:1,y:0},right:{x:0,y:1}},hit:null,map:null};
  const controller=bindField(node,{team,read:()=>state,hit:()=>state.hit,radarHit:()=>state.map,
    turn:angle=>turns.push(angle),move:drive=>moves.push(drive),go:p=>go.push(p),
    pass:cmd=>actions.push(cmd),feedback(){},cancelSwitch(){}});
  t.after(()=>controller.destroy());
  function send(type,x,y=200,id=1,target=node){
    node.events.get('pointer'+type)({type:'pointer'+type,button:0,target,pointerId:id,clientX:x,clientY:y,
      pointerType:id===2?'mouse':'touch',preventDefault(){},stopPropagation(){}});
  }
  return {send,node,map,moves,turns,actions,go,state,controller};
}
test('first-person touch and mouse turn both ways without moving, switching or kicking',t=>{
  const {send,turns,moves,actions,go,state,node}=harness(t);
  for(const hit of [null,{kind:'player',id:7},{kind:'goal',y:1040},{kind:'ground',point:{x:2800,y:900}}]){
    state.hit=hit;
    send('down',160);send('move',240,198);send('up',240,198);
    send('down',240,200,2);send('up',160,200,2);
    assert.ok(turns.at(-2)>0&&turns.at(-1)<0);
    assert.ok(Math.abs(turns.at(-2)+turns.at(-1))<1e-8);
  }
  assert.deepEqual([actions,moves,go],[[],[],[]]);assert.equal(node.held.size,0);
});
test('a forward drag follows the new heading and a second finger can still kick',t=>{
  const {send,actions,state,moves,turns}=harness(t);
  state.basis={forward:{x:0,y:1},right:{x:-1,y:0}};
  send('down',100);send('move',100,105);send('move',210,120);
  assert.equal(moves[0].direction.y,1);
  state.hit={kind:'player',id:11};send('down',300,210,3);send('up',300,210,3);
  assert.equal(actions[0].action,'pass');assert.equal(actions[0].target,11);
  assert.deepEqual(turns,[]);
});
test('looking around keeps the flight, taps, hold and cancellation paths separate',t=>{
  const {send,node,controller,state,actions,moves,turns}=harness(t);
  state.carrier=null;send('down',140);send('move',220);controller.clear();send('up',240);
  assert.equal(node.held.size,0);assert.equal(turns.length,1);assert.deepEqual(moves,[]);
  state.carrier=9;state.hit={kind:'goal',y:992};send('down',100);send('up',103);
  assert.equal(actions[0].action,'shoot');assert.equal(actions[0].aim,992);
  state.hit={kind:'player',id:10};send('down',10);send('cancel',10);send('up',10);
  assert.equal(actions.length,1);
});
test('radar target taps use the regular command path, including while steering',t=>{
  const {send,map,state,actions,moves}=harness(t);
  send('down',150);send('move',150,95);
  state.map={kind:'player',id:7};send('down',251,400,3,map);send('up',251,400,3,map);
  assert.deepEqual(actions[0],tapCommand(state.map,10,9,9,team));
  state.map={kind:'goal',y:1130};send('down',320,400,2,map);send('up',320,400,2,map);
  assert.equal(actions[1].action,'shoot');assert.equal(actions[1].aim,1130);
  const n=moves.length;state.map={kind:'player',id:10};
  send('down',310,300,3,map);send('move',340,300,3,map);send('up',340,300,3,map);
  assert.equal(actions.length,2);assert.equal(moves.length,n);
  send('down',250,400,3,map);state.carrier=null;send('up',250,400,3,map);
  assert.equal(actions.length,2);
});

test('turn, pick a runner behind the starting player and re-centre the real camera on goal',()=>{
  const models=pitch.actors.map(actor=>({actor,group:{visible:actor.id!==9,position:{y:0,...scenarioToWorld(actor.start,pitch)}}}));
  const focus=pitch.actors.find(a=>a.id===9).start;
  const back=pitch.actors.find(a=>a.id===10).start;
  for(const [width,height] of [[390,740],[844,390],[1600,900]]){
    const lens=(position,yaw)=>{
      const p=practiceCameraPose('player',pitch,position,width/height,yaw);
      const c=new PerspectiveCamera(p.fov,width/height,.05,160);
      c.position.copy(p.position);c.lookAt(new Vector3().copy(p.target));c.updateMatrixWorld();
      return c;
    };
    const rect={left:0,top:0,width,height};
    const toward=Math.atan2(back.y-focus.y,back.x-focus.x);
    const dx=toward/lookDelta(1,width);
    const yaw=turnYaw(2*Math.PI,lookDelta(dx,width));
    assert.ok(Math.abs(yaw-toward)<1e-8);
    const c=lens(focus,yaw),v=new Vector3().copy(models.find(m=>m.actor.id===10).group.position);
    v.y=.9;v.project(c);
    assert.ok(Math.abs(v.x)<.001&&Math.abs(v.y)<1);
    assert.deepEqual(trainingHit(width/2,(1-v.y)*height/2,rect,c,models,pitch),{kind:'player',id:10});
    const reset=lens(back,faceGoal(back,pitch));
    const goal=new Vector3(pitch.width/200-.27,1,0).project(reset);
    assert.ok(Math.abs(goal.x)<.001&&Math.abs(goal.y)<1);
    const hit=trainingHit(width/2,(1-goal.y)*height/2,rect,reset,[],pitch);
    assert.equal(hit.kind,'goal');assert.ok(Math.abs(hit.y-pitch.height/2)<.01);
  }
  assert.equal(lookDelta(10,0),0);assert.equal(turnYaw(.2,NaN),.2);
});
test('radar routes pass, cross, call and aimed shots through the simulation and rejects invalid targets',()=>{
  const rect={top:100,height:32};
  const command=(key,y=116,held=0,who=9)=>tapCommand(radarHit(key,y,rect,pitch),held,who,9,team);
  assert.equal(command('4'),null);
  assert.equal(command('9',116,0,10).action,'call');
  assert.equal(command('goal',116,0,10),null);
  for(const [held,event] of [[0,'pass'],[380,'cross']]){
    const f=createFootballPractice(pitch).step(command('10',116,held));
    assert.equal(f.practice.event,event);assert.equal(f.practice.target,10);
  }
  for(const [y,aim] of [[100,810],[116,1050],[132,1290]]){
    const cmd=command('goal',y);
    assert.equal(cmd.aim,aim);
    const f=createFootballPractice(pitch).step({...cmd,aim:{x:pitch.width,y:aim}});
    assert.equal(f.practice.event,'shot');
  }
  assert.equal(radarHit('',116,rect,pitch),null);
  assert.equal(radarHit('goal',116,{top:100,height:0},pitch),null);
});

test('a second thumb turns a held run without switching, passing or losing steering',t=>{
  const {send,controller,state,node,turns,actions}=harness(t);
  send('down',100);send('move',100,98);
  assert.equal(controller.heldDrive(state.basis).direction.x,1);
  state.hit={kind:'player',id:10};
  send('down',180,400,3);send('move',260,400,3);send('up',260,400,3);
  assert.equal(turns.length,1);assert.deepEqual(actions,[]);
  const yaw=turns[0],x=Math.cos(yaw),y=Math.sin(yaw);
  state.basis={forward:{x,y},right:{x:-y,y:x}};
  const run=controller.heldDrive(state.basis);
  assert.ok(Math.abs(run.direction.x-x)<1e-8&&Math.abs(run.direction.y-y)<1e-8);
  assert.equal(node.held.size,1);
  state.hit=null;
  send('down',220,410,3);send('up',190,410,3);
  assert.equal(turns.length,2);assert.ok(turns[1]<0);
  send('up',100,98);assert.equal(controller.heldDrive(state.basis),null);
  assert.equal(node.held.size,0);assert.deepEqual(actions,[]);
});
