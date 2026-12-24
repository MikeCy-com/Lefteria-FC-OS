import test from 'node:test';
import assert from 'node:assert/strict';
import {mappedDrillPreview} from '../src/lib/football/match-drill-preview.ts';
import {validDrillAnimation,animationAt,animationSeconds} from '../src/lib/admin/drill-animation.ts';

const fixture=()=>({corners:[{x:.1,y:.1},{x:.9,y:.1},{x:.9,y:.9},{x:.1,y:.9}],origin:{x:.3,y:.3},target:{x:.7,y:.7}});
test('mapped evidence opens the canonical drill format without inferring identity or measured time',()=>{
 const draft=fixture(),before=structuredClone(draft);
 const animation=mappedDrillPreview(draft,'ball',4);
 assert.ok(validDrillAnimation(animation));
 assert.deepEqual(animation,{version:1,objects:['ball'],frames:[{seconds:4,positions:[{x:25,y:25}]},{seconds:1,positions:[{x:75,y:75}]}]});
 assert.equal(animationSeconds(animation),5);
 assert.deepEqual(animationAt(animation,2),[{x:50,y:50}]);
 assert.deepEqual(animationAt(animation,4),[{x:75,y:75}]);
 assert.deepEqual(draft,before);
 const player=mappedDrillPreview(draft,'player',2);
 assert.deepEqual(player.objects,['player']);
 assert.equal(player.frames[0].seconds,2);
 animation.frames[0].positions[0].x=0;
 assert.deepEqual(draft,before);
});
test('draft conversion refuses missing targets, invalid mapping, arbitrary objects and timing',()=>{
 const valid=fixture();
 for(const draft of [{...valid,target:null},{...valid,origin:null},{...valid,corners:valid.corners.slice(0,3)},{...valid,target:{x:1,y:1}},{...valid,target:{x:.30001,y:.30001}}]){
  assert.equal(mappedDrillPreview(draft,'ball',3),null);
 }
 for(const time of [0,11,1.5,NaN,Infinity])assert.equal(mappedDrillPreview(valid,'ball',time),null);
 assert.equal(mappedDrillPreview(valid,'opponent',3),null);
});
