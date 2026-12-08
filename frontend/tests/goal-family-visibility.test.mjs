import test from 'node:test';
import assert from 'node:assert/strict';
import {readFamilyVisibility,confirmedFamilyVisibility} from '../src/lib/admin/goal-family-visibility.ts';

const goal='11111111-1111-4111-8111-111111111111', player='training-player';
const list={organization_id:'lefteria_fc_academy',player_id:player,shares:[]};
const row={goal_id:goal,goal_version:2,sharing_version:3,shared:false};

test('sharing preview distinguishes unpublished, withdrawn and a new staff revision',()=>{
  assert.deepEqual(readFamilyVisibility(list,player,goal,2),{shared:false,sharingVersion:0,stale:false});
  const existing={...list,shares:[row]};
  assert.deepEqual(readFamilyVisibility(existing,player,goal,2),{shared:false,sharingVersion:3,stale:false});
  assert.equal(readFamilyVisibility(existing,player,goal,1).stale,true);
  assert.throws(()=>readFamilyVisibility(existing,'sibling',goal,2));
  for (const shares of [[null],[row,row],[{...row,shared:'false'}],[{...row,sharing_version:-1}]]) {
    assert.throws(()=>readFamilyVisibility({...list,shares},player,goal,2));
  }
});

test('sharing success requires receipt for this player, goal, revision and decision',()=>{
  const receipt={organization_id:list.organization_id,player_id:player,...row};
  const accepted=value=>confirmedFamilyVisibility(value,player,goal,2,2,false);
  assert.equal(accepted(receipt),true);
  for(const change of [{player_id:'sibling'},{goal_id:'other'},{organization_id:'lefteria_fc'},
    {goal_version:1},{sharing_version:2},{shared:true}]) assert.equal(accepted({...receipt,...change}),false);
});
