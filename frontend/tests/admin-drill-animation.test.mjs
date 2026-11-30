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

test('training snapshots preserve the exact approved animation and never accept a changed response',async()=>{
 const {snapshotDrill,drillSelections,validTrainingDrillSnapshot,matchingTrainingDrillSave,matchingTrainingDeliverySave}=await import('../src/lib/admin/academy-training-drills.ts');
 const animation=emptyAnimation();
 const drill={id:'11111111-1111-1111-1111-111111111111',version:2,title:'Passing',category:'technical',age_band:'all',duration_minutes:15,objective:'Pass',instructions:'Pass safely',coaching_content:{animation}};
 const row=snapshotDrill(drill);
 assert.equal(validTrainingDrillSnapshot(row),true);
 assert.deepEqual(drillSelections([row]),[{drill_id:drill.id,drill_version:2,duration_minutes:15}]);
 animation.frames[0].positions[0].x=0;
 assert.equal(row.animation.frames[0].positions[0].x,50);
 const plan={id:'22222222-2222-2222-2222-222222222222',organization_id:'lefteria_fc_academy',group_id:'group',version:1,status:'draft',duration_minutes:60};
 const response={...plan,version:2,drills:[row]};
 assert.equal(matchingTrainingDrillSave(response,plan,[row]),true);
 assert.equal(matchingTrainingDrillSave({...response,drills:[{...row,animation}]},plan,[row]),false);
 assert.equal(matchingTrainingDeliverySave({...plan,sequence_version:1,drills:[row]},plan,0,[row]),true);
});

test('tactical camera projects height, depth and two distinct viewing angles without changing keyframes',async()=>{
 const {projectPitch,cameraObjects,pitchLine,groundCircle}=await import('../src/lib/admin/drill-perspective.ts');
 const position={x:70,y:70},ground=projectPitch({...position,z:0},'sideline'),head=projectPitch({...position,z:1.8},'sideline');
 assert.ok(head.y<ground.y);
 assert.ok(head.scale>ground.scale);
 assert.notDeepEqual(projectPitch({...position,z:0},'diagonal'),ground);
 const objects=cameraObjects([{x:50,y:90},{x:50,y:10}],'sideline');
 assert.deepEqual(objects.map(x=>x.index),[1,0]);
 assert.ok(!pitchLine(groundCircle(50,50,9),'diagonal').includes('NaN'));
 const component=readFileSync(new URL('../src/lib/admin/DrillPerspectivePitch.svelte',import.meta.url),'utf8');
 assert.ok(compile(component,{filename:'DrillPerspectivePitch.svelte',generate:'server'}).js.code.length>100);
});
