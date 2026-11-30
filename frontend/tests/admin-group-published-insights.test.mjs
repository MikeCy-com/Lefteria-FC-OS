import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {scopedGroupInsights,publishedStat,summarizePublishedGroupMatches} from '../src/lib/admin/group-published-insights.ts';
const club='lefteria_fc',academy='lefteria_fc_academy';
const player=(id,organization_id,team_id,academy_group_ids=[])=>({id,name:id,organization_id,team_id,academy_group_ids,statistics:null});
const photo=(id,organization_id,team_id,academy_group_id=null)=>({id,title:id,organization_id,team_id,academy_group_id,description:null,image_url:'/photos/'+id+'.jpg'});
test('club statistics and gallery require exact team and organization',()=>{
  const result=scopedGroupInsights({organization_id:club,
    players:[player('mine',club,'a'),player('other',club,'b'),player('cross',academy,'a')],
    gallery:[photo('mine',club,'a'),photo('other',club,'b'),photo('cross',academy,'a'),photo('unassigned',club,null),photo('conflict',club,'a','u12')]},club,'a');
  assert.deepEqual(result.players.map(x=>x.id),['mine']);
  assert.deepEqual(result.gallery.map(x=>x.id),['mine']);
});
test('academy uses explicit group membership and rejects other group photos',()=>{
  const result=scopedGroupInsights({organization_id:academy,
    players:[player('mine',academy,null,['a','b']),player('other',academy,null,['b']),player('cross',club,null,['a'])],
    gallery:[photo('mine',academy,null,'a'),photo('other',academy,null,'b'),photo('unassigned',academy,null),photo('conflict',academy,'club','a')]},academy,'a');
  assert.deepEqual(result.players.map(x=>x.id),['mine']);
  assert.deepEqual(result.gallery.map(x=>x.id),['mine']);
});
test('malformed projections and duplicate IDs cannot be displayed',()=>{
  assert.equal(scopedGroupInsights({organization_id:club,players:[],gallery:[]},academy,'a'),null);
  const a=player('mine',club,'a');
  assert.equal(scopedGroupInsights({organization_id:club,players:[a,a],gallery:[]},club,'a'),null);
  assert.equal(scopedGroupInsights({organization_id:club,players:[],gallery:[{...photo('bad',club,'a'),image_url:'javascript:alert(1)'}]},club,'a'),null);
  for(const x of [null,undefined,'',-1,'-1','abc',1.2])assert.equal(publishedStat(x),null);
  assert.equal(publishedStat(0),0);assert.equal(publishedStat('12'),12);
});
test('group workspace embeds the real published insights panel',()=>{
  const read=path=>readFileSync(new URL('../src/lib/admin/'+path,import.meta.url),'utf8');
  const panel=read('AdminGroupPublishedInsights.svelte'),workspace=read('AdminGroupWorkspace.svelte');
  for(const [name,source] of [['panel',panel],['workspace',workspace]])assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  assert.match(workspace,/admin-group-insights-link/);
  assert.match(workspace,/<AdminGroupPublishedInsights \{organization\} groupId=\{group\.id\} actorId=\{user\.id\}/);
  assert.match(panel,/\/api\/public\/sections\?organization_id=/);
  assert.match(panel,/scopedGroupInsights\(await res\.json\(\),owner,id\)/);
  assert.match(panel,/controller\.abort\(\)/);
});

const fixture=(id,overrides={})=>({id,organization_id:academy,academy_group_id:'a',team_id:null,status:'Completed',home_team:'Λευτεριά 2024',away_team:'Opponent',home_score:2,away_score:1,...overrides});
test('published match totals include only completed exact-group fixtures with a known club side',()=>{
  const fixtures=[
    fixture('home'),
    fixture('away',{home_team:'Opponent',away_team:'LEFTERIA',home_score:3,away_score:1}),
    fixture('draw',{status:'FT',home_score:'0',away_score:0}),
    fixture('missing',{home_score:null}),
    fixture('ambiguous',{away_team:'ΛΕΥΤΕΡΙΑ U11'}),
    fixture('unknown',{home_team:'Team A',away_team:'Team B'}),
    fixture('future',{status:'Scheduled'}),
    fixture('cancelled',{status:'Cancelled'}),
    fixture('other-group',{academy_group_id:'b'}),
    fixture('other-org',{organization_id:club}),
    fixture('conflicting',{team_id:'a'})
  ];
  const raw={organization_id:academy,fixtures,players:[],gallery:[]};
  const expected={played:6,wins:1,draws:1,losses:1,goalsFor:3,goalsAgainst:4,unrecorded:3};
  assert.deepEqual(summarizePublishedGroupMatches(raw,academy,'a'),expected);
  assert.deepEqual(scopedGroupInsights(raw,academy,'a').matchRecord,expected);
  assert.equal(summarizePublishedGroupMatches(raw,club,'a'),null);
});
test('club match record rejects Academy and duplicate rows, and missing data is distinct from zero',()=>{
  const valid=fixture('club',{organization_id:club,academy_group_id:null,team_id:'first',home_score:0,away_score:0});
  const raw={organization_id:club,fixtures:[valid,fixture('academy'),{...valid,id:'conflicting',academy_group_id:'a'}]};
  assert.deepEqual(summarizePublishedGroupMatches(raw,club,'first'),{played:1,wins:0,draws:1,losses:0,goalsFor:0,goalsAgainst:0,unrecorded:0});
  assert.equal(summarizePublishedGroupMatches({...raw,fixtures:[valid,valid]},club,'first'),null);
  assert.equal(summarizePublishedGroupMatches({organization_id:club},club,'first'),null);
  assert.deepEqual(summarizePublishedGroupMatches({...raw,fixtures:[]},club,'first'),{played:0,wins:0,draws:0,losses:0,goalsFor:0,goalsAgainst:0,unrecorded:0});
});
