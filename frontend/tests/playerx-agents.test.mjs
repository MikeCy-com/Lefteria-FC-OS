import test from 'node:test';
import assert from 'node:assert/strict';
import {
  agentBoard,agentTopics,draftHref,pendingRun,validAges
} from '../src/lib/admin/playerx-agents.ts';

const academy='lefteria_fc_academy',team='lefteria_fc';
const draft='11111111-2222-4333-8444-555555555555';
const run={
  run_id:'11111111-2222-4333-8444-aaaaaaaaaaaa',status:'pending',attempts:0,requested_at:'2026-12-28T10:00:00Z',
  completed_at:null,age_min:8,age_max:12,language:'el',draft_id:null
};

function state(owner=academy){
  return {
    organization_id:owner,provider_enabled:false,
    agents:Object.keys(agentTopics).filter(key=>owner===academy||!key.startsWith('passing_'))
      .map(agent=>({agent,enabled:true,revision:1,age_min:8,age_max:12,language:'el',runs:[]}))
  };
}

test('Agents follow the current school, with passing exercises only for the Academy',()=>{
  const roster=state(), club=state(team);
  assert.equal(agentBoard(roster,academy)?.agents.length,7);
  assert.equal(agentBoard(club,team)?.agents.length,5);
  assert.equal(agentBoard(roster,team),null);
  club.agents[0].agent='passing_decisions';
  assert.equal(agentBoard(club,team),null);
  for(const name of ['support','communication','__proto__','teamwork']){
    const invalid=state();
    invalid.agents[0].agent=name;
    assert.equal(agentBoard(invalid,academy),null);
  }
});

test('A pending job cannot surface a draft and only a completed scoped job can open review',()=>{
  const response=state(),agent=response.agents[0];
  agent.runs.push({...run});
  assert.equal(pendingRun(agent),true);
  assert.equal(agentBoard(response,academy),response);
  assert.equal(draftHref(academy,run),null);
  agent.runs[0].draft_id=draft;
  assert.equal(agentBoard(response,academy),null);
  agent.runs[0]={...run,status:'completed',attempts:1,completed_at:'2026-12-28T10:01:00Z',draft_id:draft};
  assert.equal(agentBoard(response,academy),response);
  assert.equal(pendingRun(agent),false);
  assert.equal(draftHref(academy,agent.runs[0]),'/admin/playerx?organization_id='+academy+'&draft_id='+draft+'#hub-library');
  assert.equal(draftHref(academy,{...agent.runs[0],draft_id:'../../settings'}),null);
  agent.runs[0].status='failed';
  assert.equal(agentBoard(response,academy),null);
});

test('The agent board rejects unsupported ages, provider details, malformed jobs and private fields',()=>{
  assert.equal(validAges(6,18),true);
  for(const bounds of [[5,10],[14,12],[8,19],[8.5,12],[undefined,10],['10',12]])
    assert.equal(validAges(...bounds),false);
  for(const change of [
    b=>{b.api_key='unexpected';}, b=>{b.agents[0].language='fr';}, b=>{b.agents[0].revision=-1;},
    b=>{b.agents[0].runs=[{...run,phone:'private'}];}, b=>{b.agents[0].runs=[{...run,attempts:4}];},
    b=>{b.agents[0].runs=[{...run,status:'invented'}];}, b=>{b.agents[0].runs=Array(6).fill(run);},
    b=>{b.agents[0].runs=[{...run,requested_at:'invalid'}];}
  ]){
    const value=state();change(value);assert.equal(agentBoard(value,academy),null);
  }
});
