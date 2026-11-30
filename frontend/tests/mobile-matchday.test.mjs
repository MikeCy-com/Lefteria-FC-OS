import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validMatchday,validMatchdayWindow,validMatchdayStats} from '../src/lib/mobile/matchday.ts';
const day={match_id:'m',organization_id:'lefteria_fc_academy',closes_at:'2026-12-01T10:00:00Z',open:true,duration_minutes:60,own_player_ids:['kid'],candidates:[{id:'kid',name:'Child',number:9},{id:'peer',name:'Peer',number:7}],reports:[],my_vote_player_id:null,winners:[]};
test('only exact match, owned attended players and bounded report data are accepted',()=>{
  assert.equal(validMatchday(day,'m','lefteria_fc_academy'),true);
  assert.equal(validMatchday({...day,own_player_ids:['other']},'m','lefteria_fc_academy'),false);
  assert.equal(validMatchday({...day,winners:[{player_id:'kid',votes:1}]},'m','lefteria_fc_academy'),false);
  assert.equal(validMatchday({...day,open:false,winners:[{player_id:'kid',votes:1}]},'m','lefteria_fc_academy'),true);
  assert.equal(validMatchdayStats(60,0,0,60),true);
  assert.equal(validMatchdayStats(61,0,0,60),false);
  assert.equal(validMatchdayStats(0,1,0,60),false);
  assert.equal(validMatchdayWindow({match_id:'m',finished_at:'2026-11-29T10:00:00Z',closes_at:day.closes_at},'m'),true);
});
test('member matchday component compiles and uses authenticated calendar controller',()=>{
  const read=name=>readFileSync(new URL('../src/lib/mobile/components/'+name+'.svelte',import.meta.url),'utf8');
  assert.match(read('MobileCalendar'),/<MobileMatchday controller=\{matchController\}/);
  assert.ok(compile(read('MobileMatchday'),{filename:'MobileMatchday.svelte',generate:'server'}).js.code.length>100);
});
