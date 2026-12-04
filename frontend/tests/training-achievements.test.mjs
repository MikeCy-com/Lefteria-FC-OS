import test from 'node:test';
import assert from 'node:assert/strict';
import {educationalCatalog,validEducationalAchievements,validEducationalCelebrations} from '../src/lib/mobile/training-achievements.ts';
const collection=()=>({status:'available',catalog_version:1,items:educationalCatalog.map((x,i)=>({code:x.code,target:x.target,progress:i===0?1:0,earned:i===0}))});
test('strict ordered educational-only catalog',()=>{
 const x=collection();assert.ok(validEducationalAchievements(x));
 for(const bad of [{...x,player_id:'private'}, {...x,catalog_version:2},{...x,items:x.items.slice(1)}, {...x,items:x.items.toReversed()}, {...x,items:x.items.map((r,i)=>i===0?{...r,earned:false}:r)}, {...x,items:x.items.map((r,i)=>i===0?{...r,code:'mvp'}:r)}, {...x,items:x.items.map((r,i)=>i===0?{...r,score:100}:r)}, null])assert.equal(validEducationalAchievements(bad),false);
});

test('celebration only accepts ordered unique educational codes',()=>{
 const x={status:'available',catalog_version:1,unseen:['first_lesson','football_scholar']};
 assert.ok(validEducationalCelebrations(x));
 for(const bad of [{...x,unseen:['mvp']},{...x,unseen:['first_lesson','first_lesson']},{...x,unseen:x.unseen.toReversed()},{...x,learner_id:'private'},null])assert.equal(validEducationalCelebrations(bad),false);
});
