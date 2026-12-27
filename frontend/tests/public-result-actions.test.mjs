import test from 'node:test';
import assert from 'node:assert/strict';
import {openMatchBallot} from '../src/lib/public/fan-match-entry.ts';
import {publishedReport} from '../src/lib/server/match-report.ts';

const organization_id='lefteria_fc',academy='lefteria_fc_academy';
const team={id:'first',organization_id,level:'First Team'};
const final={id:'result',organization_id,team_id:team.id,public_slug:'final-one',status:'Completed',
  mvp_closes_at:'2026-12-28T15:00:00Z'};
test('only an explicitly open First Team deadline offers a direct vote',()=>{
  const now=Date.parse(final.mvp_closes_at)-1000;
  assert.equal(openMatchBallot(final,[team],now),true);
  for(const clock of [null,NaN,now+1000,now+3000,now-48*3600000])assert.equal(openMatchBallot(final,[team],clock),false);
  for(const diff of [{status:'Cancelled'},{status:'Scheduled'},{organization_id:academy},{academy_group_id:'u10'},
    {team_id:'not-published'},{public_slug:''},{mvp_closes_at:null},{mvp_closes_at:'2026-12-28T15:00:00'}])
    assert.equal(openMatchBallot({...final,...diff},[team],now),false);
});
test('report links require one final and a currently available approved article from the same club',async()=>{
  const row={organization_id,slug:'canonical-home-sections',page:{native_sections:{
    match_report:{fixture_slug:final.public_slug,article_slug:'match-story'}}}};
  const value={organization_id,public_slug:'match-story'};
  const read=async(owner,slug)=>{
    assert.deepEqual([owner,slug],[organization_id,value.public_slug]);return {status:200,value};
  };
  assert.deepEqual(await publishedReport([row],[final],read),{fixture:final.id,href:'/news/match-story?organization_id=lefteria_fc'});
  const untouched=()=>assert.fail('wrong fixture queried an article');
  for(const games of [[],[final,final],[{...final,status:'Live'}],[{...final,organization_id:academy}],
    [{...final,academy_group_id:'academy'}],[{...final,public_slug:'another'}]])
    assert.equal(await publishedReport([row],games,untouched),null);
  assert.equal(await publishedReport([{...row,organization_id:academy}],[final],untouched),null);
  for(const response of [{status:404,value},{status:503,value:null},{status:200,value:{...value,organization_id:academy}},
    {status:200,value:{...value,public_slug:'replacement'}}])
    assert.equal(await publishedReport([row],[final],async()=>response),null);
});
