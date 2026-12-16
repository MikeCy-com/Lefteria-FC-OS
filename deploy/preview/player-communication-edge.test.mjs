import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import test from 'node:test';
import {bearerRouteGroups,entryRouteGroups} from './generate-edge.mjs';
const contract=JSON.parse(await readFile(new URL('../../contracts/openapi.json',import.meta.url),'utf8'));
const allows=(groups,method,path)=>groups.some(g=>g.method===method&&new RegExp(g.expression).test(path));
test('own-team routes remain private read-only bearer operations',()=>{
  const routes=['/api/mobile/player/teams','/api/mobile/player/teams/academy_group/u12'];
  for(const path of routes){
    assert.equal(allows(bearerRouteGroups(contract),'GET',path),true);
    assert.equal(allows(entryRouteGroups(contract),'GET',path),false);
    for(const method of ['POST','PUT','PATCH','DELETE'])assert.equal(allows(bearerRouteGroups(contract),method,path),false);
  }
  assert.deepEqual(contract.paths['/api/mobile/player/teams'].get.security,[{Mobile:[]}]);
  assert.deepEqual(Object.keys(contract.components.schemas.PlayerTeamDetail.properties).sort(),
    ['activities','identity_id','organization_id','player_id','roster','staff','team','today','training_schedule']);
});
test('group APIs declare channel and page metadata confirms an empty stream',()=>{
  const path='/api/mobile/chat/groups/{organization}/{group}/messages';
  assert.ok(contract.paths[path].get.parameters.some(p=>p.in==='query'&&p.name==='channel'));
  assert.ok(contract.paths[path].post.parameters.some(p=>p.in==='query'&&p.name==='channel'));
  assert.ok(contract.components.schemas.MobileChatPageDto.required.includes('channel'));
  assert.ok(contract.components.schemas.MobileChatMessageDto.required.includes('channel'));
});
