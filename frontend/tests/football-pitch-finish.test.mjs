import test from 'node:test';
import assert from 'node:assert/strict';
import * as THREE from 'three';
import {footballGoal} from '../src/lib/football/pitch-goal.ts';
import {createFootballEnvironment} from '../src/lib/football/environment.ts';
import {createFootballResources} from '../src/lib/football/resources.ts';

const near=(a,b)=>assert.ok(Math.abs(a-b)<1e-5,`${a} vs ${b}`);
const scenario={width:3200,height:2100};
const goal=footballGoal(scenario.width/100,scenario.height/100);

test('the training goal scales down on narrow pitches and retains its real height',()=>{
  assert.deepEqual(goal,{line:15.73,width:5.2,height:2.05});
  const narrow=footballGoal(12,8);
  near(narrow.width,2.64);near(narrow.height,2.05);near(narrow.line,5.73);
});

test('the actual end lines, goal frames, penalty spots and world-space turf agree on the training pitch',()=>{
  const original=globalThis.Image;
  globalThis.Image=class {removeAttribute(){}};
  const r=createFootballResources({capabilities:{getMaxAnisotropy:()=>1}});
  const scene=new THREE.Scene();
  // Use real Three geometry, batching and shader hooks. No GPU or bitmap load.
  r.canvasMap=(width,height)=>({canvas:{width,height},context:{},map:r.texture(new THREE.Texture())});
  try{
    createFootballEnvironment(scene,r,scenario);
    const goals=scene.children.filter(g=>g.name==='football-goal');
    assert.equal(goals.length,2);
    const lines=scene.getObjectByName('football-pitch-markings');
    const coords=lines.geometry.getAttribute('position');
    for(let i=0;i<coords.count;i++){
      assert.ok(Number.isFinite(coords.getX(i)+coords.getY(i)+coords.getZ(i)));
    }
    for(const frame of goals){
      near(Math.abs(frame.position.x),goal.line);
      const posts=frame.children.find(m=>m.material===lines.material);
      posts.geometry.computeBoundingBox();
      const box=posts.geometry.boundingBox;
      near(box.max.z,goal.width/2+.045);near(box.min.z,-goal.width/2-.045);
      near(box.max.y,goal.height+.045);
      const sign=Math.sign(frame.position.x);
      const edge=Array.from(coords.array).filter((x,i)=>i%3===0&&Math.abs(coords.array[i+2])>9&&x*sign>0);
      near(Math.max(...edge.map(Math.abs)),goal.line+.089/2);
    }
    const marks=scene.children.filter(m=>m.geometry?.type==='CircleGeometry'&&m.material===lines.material);
    assert.equal(marks.length,3);assert.equal(new Set(marks.map(m=>m.geometry)).size,1);
    const surface=scene.getObjectByName('football-playing-surface');
    assert.ok(surface.receiveShadow&&surface.material.map&&surface.material.normalMap);
    const {vertexShader,fragmentShader}=THREE.ShaderLib.physical;
    const shader={vertexShader,fragmentShader,uniforms:{}};
    surface.material.onBeforeCompile(shader);
    const cut=shader.uniforms.pitchCut.value,wear=shader.uniforms.pitchWear.value;
    near(cut.x,goal.line);near(wear.y,goal.width/2);
    near(cut.x*cut.y/Math.PI,6);
    assert.match(shader.fragmentShader,/fwidth\(row\)/);
    const spots=marks.map(m=>m.position.x).sort((a,b)=>a-b);
    near(spots[0],-wear.x);near(spots[1],0);near(spots[2],wear.x);
    assert.ok(wear.x<goal.line&&wear.x>goal.line-32*.16);
  }finally{
    r.dispose();
    if(original===undefined)delete globalThis.Image;else globalThis.Image=original;
  }
});
