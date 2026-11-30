import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validDrillAnimation,emptyAnimation,addObject,removeObject,addFrame,moveObject,animationAt,animationSeconds} from '../src/lib/admin/drill-animation.ts';
import {validDrillCoachingContent,normalizeDrillContent} from '../src/lib/admin/drill-coaching-content.ts';
test('animation frames preserve object alignment and interpolate exact movement',()=>{
 let a=addObject(emptyAnimation(),'ball',{x:10,y:20});
 a=addFrame(a,0);
 a=moveObject(a,1,1,{x:40,y:20});
 assert.equal(validDrillAnimation(a),true);
 assert.equal(animationSeconds(a),6);
 assert.deepEqual(animationAt(a,1.5)[1],{x:25,y:20});
 assert.deepEqual(animationAt(a,6)[1],{x:40,y:20});
 assert.deepEqual(a.frames[0].positions[1],{x:10,y:20});
 a=removeObject(a,0);
 assert.equal(a.frames.every(f=>f.positions.length===1),true);
 assert.deepEqual(normalizeDrillContent({animation:a}).animation,a);
 assert.equal(validDrillCoachingContent({animation:a}),true);
});
test('reject invalid coordinates, arbitrary object types, excessive sizes and misaligned frames',()=>{
 const a=emptyAnimation();
 for(const bad of [{...a,objects:['script']},{...a,objects:Array(17).fill('ball')},{...a,frames:Array(13).fill(a.frames[0])},{...a,frames:[{seconds:0,positions:[{x:50,y:50}]}]},{...a,frames:[{seconds:3,positions:[{x:101,y:0}]}]},{...a,frames:[{seconds:3,positions:[]}]},{...a,player_id:'private'}]){
  assert.equal(validDrillAnimation(bad),false);
  assert.equal(validDrillCoachingContent({animation:bad}),false);
 }
});
test('real library editor and preview compile and share versioned content',()=>{
 const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
 const component=read('src/lib/admin/AdminDrillAnimation.svelte'),page=read('src/routes/admin/drills/+page.svelte');
 for(const [name,source] of [['animation',component],['library',page]])assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
 assert.match(page,/bind:animation=\{coachingContent.animation\}/);
 assert.match(page,/animation=\{row.coaching_content.animation\} readonly/);
 assert.match(page,/coaching_content_json:JSON.stringify\(normalizedContent\)/);
});
