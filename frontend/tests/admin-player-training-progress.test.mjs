import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validPlayerTrainingProgress} from '../src/lib/admin/player-training-progress.ts';
import {educationalCatalog} from '../src/lib/mobile/training-achievements.ts';
const projection={organization_id:'lefteria_fc_academy',player_id:'fixture-player',status:'available',catalog_version:1,
  items:educationalCatalog.map((b,i)=>({code:b.code,target:b.target,progress:i===0?1:0,earned:i===0}))};
test('educational progress accepts only the exact player and bounded catalog',()=>{
  assert.equal(validPlayerTrainingProgress(projection,'fixture-player'),true);
  assert.equal(validPlayerTrainingProgress({...projection,status:'not_enrolled',items:[]},'fixture-player'),true);
  for(const value of [null,{...projection,player_id:'another-player'},{...projection,organization_id:'lefteria_fc'},
    {...projection,learner_id:'private'},{...projection,status:'not_enrolled'},
    {...projection,items:[...projection.items].reverse()},
    {...projection,items:projection.items.map((b,i)=>i===0?{...b,score:100}:b)}])
    assert.equal(validPlayerTrainingProgress(value,'fixture-player'),false);
});
test('dedicated training tab is isolated, keyed to the actor and selected player',()=>{
  const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
  const panel=read('AdminPlayerTrainingProgress.svelte'),roster=read('AdminRosterPlayersPanel.svelte');
  assert.ok(compile(panel,{filename:'AdminPlayerTrainingProgress.svelte',generate:'server'}).js.code.length>100);
  assert.ok(compile(roster,{filename:'AdminRosterPlayersPanel.svelte',generate:'server'}).js.code.length>100);
  assert.ok(roster.includes("player360Tab==='training'&&allowTrainingProgress&&owner==='lefteria_fc_academy'"));
  assert.ok(roster.includes("{#key owner+':'+actorId+':'+player.id}"));
  assert.match(panel,/validPlayerTrainingProgress\(data,player\)/);
  assert.match(panel,/request\?\.abort\(\)/);
  assert.match(panel,/document\.hidden/);
  assert.match(panel,/cache:'no-store'/);
  assert.match(panel,/playerId===player&&actorId===actor/);
  assert.match(read('AdminGroupWorkspace.svelte'),/allowTrainingProgress=\{organization==='lefteria_fc_academy'&&user.role==='super_admin'\}/);
});
