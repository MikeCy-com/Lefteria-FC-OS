import test from 'node:test';
import {readFileSync} from 'node:fs';
import assert from 'node:assert/strict';
import {PerspectiveCamera,Vector3} from 'three';
import {footballCameraPose,practiceCameraPose,scenarioToWorld} from '../src/lib/mobile/football-iq-input.ts';
import {createFootballPractice,practiceScenario} from '../src/lib/mobile/football-iq-practice.ts';
import {trainingHit} from '../src/lib/mobile/football-iq-picking.ts';
import {guardTouchline} from '../src/lib/mobile/football-iq-tracking.ts';
import {practiceDemonstration} from '../src/lib/mobile/football-iq-rehearsal.ts';

const pitch=practiceScenario(),initial=createFootballPractice().initial;
const screens=[[320,464],[360,696],[390,740],[390,844],[412,621],[768,874],[714,612],
  [915,680],[1150,594],[568,320],[844,390],[844,295],[915,412],[932,260]];
const models=pitch.actors.map(actor=>({actor,group:{visible:true,position:new Vector3().copy({...scenarioToWorld(actor.start,pitch),y:0})}}));
function lens([width,height],zoom=1,focus=initial.ball){
  const rect={width,height,top:51,left:10};
  const pose=practiceCameraPose('broadcast',pitch,focus,width/height,0,0,zoom);
  const camera=new PerspectiveCamera(pose.fov,width/height,.065,800);
  const look=new Vector3().copy(pose.target);
  camera.position.copy(pose.position);
  camera.lookAt(look);camera.updateMatrixWorld();
  const project=(x,y,z)=>new Vector3(x,y,z).project(camera);
  function hit(x,y,z){
    const p=project(x,y,z);
    return trainingHit(rect.left+(p.x+1)*width/2,rect.top+(1-p.y)*height/2,rect,camera,models,pitch);
  }
  const size=(project(-.5,1.8,0).y-project(-.5,0,0).y)*height/2;
  return {hit,project,size,camera,look};
}

test('the opening TV shot keeps all seven players selectable, including wide passing options',()=>{
  for(const screen of screens){
    const {hit}=lens(screen);
    for(const {actor,group:{position:p}} of models){
      assert.deepEqual(hit(p.x,.92,p.z),{kind:'player',id:actor.id},screen+' shirt '+actor.id);
    }
    assert.equal(hit(15.73,1,-.8)?.kind,'goal',String(screen));
  }
});

test('phone players stay readable, desktop TV and all other camera modes keep their framing',()=>{
  assert.ok(lens([390,740]).size>=40);
  assert.ok(lens([844,390]).size>=26);
  for(const mode of ['broadcast','touchline','tactical','player','follow','goal']){
    const args=[mode,pitch,initial.ball,1150/594,.6,.1];
    assert.deepEqual(practiceCameraPose(...args,mode==='broadcast'?1:1.5),footballCameraPose(...args));
  }
});

test('manual zoom brings the carrier closer, keeps shooting possible and resets precisely',()=>{
  for(const screen of [[390,740],[844,390],[1150,594],[360,696]]){
    const normal=lens(screen),near=lens(screen,1.25),close=lens(screen,1.5);
    assert.ok(near.size>normal.size*1.14&&close.size>near.size*1.1,String(screen));
    for(const {hit} of [near,close]){
      assert.deepEqual(hit(-.5,.9,0),{kind:'player',id:9});
      assert.equal(hit(15.73,1,-.8)?.kind,'goal',String(screen));
    }
    assert.equal(lens(screen,NaN).size,normal.size);
    assert.equal(lens(screen,1).size,normal.size);
  }
});

test('ball remains on screen through the pass, cross, reception and finish in the replay',()=>{
  const take=practiceDemonstration();
  for(const screen of [[390,644],[844,295],[390,844],[844,390]])for(const zoom of [1,1.25,1.5]){
    for(const sample of take.frames){
      const f=sample.frame;
      const focus=f.carrier===null?f.ball:f.actors.find(a=>a.id===sample.focus).position;
      const {camera,look}=lens(screen,zoom,focus);
      const ball=new Vector3().copy({...scenarioToWorld(f.ball,pitch),y:sample.height});
      guardTouchline(camera.position,look,ball,camera.aspect,camera.fov);
      camera.lookAt(look);camera.updateMatrixWorld();
      const p=ball.project(camera);
      assert.ok(Math.max(Math.abs(p.x),Math.abs(p.y))<1,screen+' zoom '+zoom+' at '+sample.at);
    }
  }
});

test('the game fits its viewport and each overlay stays scrollable inside the field',()=>{
  const pitch=readFileSync(new URL('../src/lib/playerx/PracticePitch.svelte',import.meta.url),'utf8');
  const css=pitch.split('<style>')[1].replace(/\s+/g,' ');
  assert.match(css,/\.practice\s*\{[^}]*height:100dvh/);
  assert.match(css,/\.field :global\(\.scene-shell\.practice \.surface\)\s*\{[^}]*height:100%/);
  assert.match(css,/\.field\s*\{[^}]*min-height:0[^}]*position:relative/);
  const overlay=css.match(/ article\s*\{([^}]+)\}/)?.[1]??'';
  for(const property of ['position:absolute','max-height:calc(100% - 16px)','overflow:auto','overscroll-behavior:contain']){
    assert.ok(overlay.includes(property),property);
  }
  assert.match(css,/article \.row\s*\{[^}]*flex-wrap:wrap/);
  assert.match(css,/button:focus-visible[^{]*\{[^}]*outline:2px/);
  assert.match(css,/@media\(max-height:520px\) and \(orientation:landscape\)[\s\S]*article\s*\{[^}]*max-height:calc\(100% - 104px\)/);
  assert.doesNotMatch(css,/65svh/);
});
