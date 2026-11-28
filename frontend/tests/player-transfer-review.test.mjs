import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {assignmentDelta,assignmentReviewKey,readGroupPlacements} from '../src/lib/admin/player-transfer-review.ts';
test('exact membership review distinguishes removal, addition and retention and invalidates on actor/player/change',()=>{
 const delta=assignmentDelta(['old','keep','old'],['new','keep']);
 assert.deepEqual(delta,{added:['new'],removed:['old'],retained:['keep']});
 const key=assignmentReviewKey('academy','staff','child',delta);
 assert.notEqual(key,assignmentReviewKey('academy','other','child',delta));
 assert.notEqual(key,assignmentReviewKey('academy','staff','other',delta));
 assert.notEqual(key,assignmentReviewKey('academy','staff','child',assignmentDelta(['old','keep'],['new'])));
});
test('territory labels are accepted only from authorized consistent active directory rows',()=>{
 const raw={organization_id:'lefteria_fc_academy',cities:[{id:'a',name:'Limassol',is_active:true},{id:'b',name:'Nicosia',is_active:true}],
 locations:[{id:'site',name:'Pitch',city_id:'a',is_active:true}],groups:[
 {id:'good',city_id:'a',location_id:'site'},{id:'wrong',city_id:'b',location_id:'site'},{id:'hidden',city_id:'a',location_id:'site'}]};
 const result=readGroupPlacements(raw,['good','wrong']);
 assert.deepEqual(Object.keys(result),['good']);assert.equal(result.good.cityName,'Limassol');
 assert.equal(readGroupPlacements({...raw,organization_id:'lefteria_fc'},['good']),null);
});
test('transfer review reuses protected optimistic membership write',()=>{
 const panel=readFileSync(new URL('../src/lib/admin/AdminRosterPlayersPanel.svelte',import.meta.url),'utf8');
 assert.doesNotThrow(()=>compile(panel,{filename:'AdminRosterPlayersPanel.svelte',generate:'server'}));
 for(const marker of ['admin-player360-transfer','admin-player-transfer-review','expected_group_ids:previous,group_ids:desired','transferConfirmed!==assignmentReviewKey','editing!==player.id','requestedPlayerId!==null'])assert.ok(panel.includes(marker),marker);
});
