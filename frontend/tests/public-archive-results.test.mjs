import test from 'node:test';
import assert from 'node:assert/strict';
import { archiveResults } from '../src/lib/public/archive-results.ts';

const row=(id,home_team,away_team,home_score,away_score,extra={})=>({
  id,home_team,away_team,home_score,away_score,status:'Completed',match_date:'2026-03-01',match_time:null,...extra
});
const archive=fixtures=>({organization_id:'lefteria_fc',fixtures,player_stats:[]});
test('season totals isolate Club results from unrelated league results and reverse the away score',()=>{
  const data=archive([
    row('a','LEFTERIA FC','Opponent','3',1), row('b','Opponent','Λευτεριά FC',1,1),
    row('c','Opponent','Current club name',3,2), row('d','Other A','Other B',0,0),
    row('e','LEFTERIA FC','Future',null,null,{status:'Scheduled'}),
    row('f','LEFTERIA FC Reserves','Other A',2,1)
  ]);
  const r=archiveResults(data,'Current club name');
  assert.deepEqual([r.matches,r.wins,r.draws,r.losses,r.missingScores,r.completed.length],[3,1,1,1,0,5]);
});
test('missing scores stay unknown, and scorer ranking does not change the published roster order',()=>{
  const data=archive([row('a','Opponent','LEFTERIA FC',null,0)]);
  data.player_stats=[{name:'One',statistics:{goals:'1'}},{name:'Two',statistics:{goals:2}},{name:'Zero',statistics:{goals:null}}];
  const r=archiveResults(data);
  assert.equal(r.missingScores,1);
  assert.equal(r.draws,0);
  assert.deepEqual(r.scorers.map(p=>p.name),['Two','One']);
  assert.deepEqual(data.player_stats.map(p=>p.name),['One','Two','Zero']);
});
