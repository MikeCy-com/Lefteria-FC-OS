import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');
const monthly=read('PotmBallot'),match=read('FanMatchBallot');
const prediction=read('MatchSavedPrediction'),awards=read('MatchdayAwards');

test('matchday journeys stay inside their existing role- and fixture-scoped entry points',()=>{
  const app=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
  assert.match(app,/activeTab === 'potm' && role === 'fan'/);
  assert.match(app,/role==='fan' && user\.current_role_available && entry==='mvp'/);
  assert.match(app,/#key user\.id\+':'\+fixture\.id\}\s*<MobileFanMatchBallot/);
  for(const component of [monthly,match,prediction,awards]){
    assert.deepEqual(compile(component,{generate:'client'}).warnings,[]);
    assert.doesNotMatch(component,/fetch\(|localStorage|sessionStorage|@html/);
  }
});

test('candidate filtering leaves the confirmed monthly vote separate from the pending change',()=>{
  assert.match(monthly,/const selected=\$derived\(candidates\.find/);
  assert.match(monthly,/each visible as player \(player\.id\)/);
  assert.match(monthly,/draft!==ballot\.my_vote_player_id/);
  assert.match(monthly,/if\(!ballot\?\.voting_open\|\|busy\|\|!confirmation\)return/);
  assert.match(monthly,/controller\.savePotmBallot\(previous,choice\)/);
  assert.match(monthly,/activation\?\.focus\(\)/);
  assert.match(monthly,/ballot=null;candidates=\[\];draft=null;/);
});

test('match ballots retain deadline checks and the recap only displays a locked personal prediction',()=>{
  assert.match(match,/ballot\.players\.some\(player => player\.id === playerId\)/);
  assert.match(match,/if \(deadlineReached\(ballot\)\)/);
  assert.match(match,/controller\.castFanMatchVote\(fixtureId, playerId\)/);
  assert.match(match,/aria-pressed=\{ballot\.my_vote_player_id===player\.id\}/);
  assert.match(prediction,/fixture\?\.fixture_id===fixtureId && fixture\.locked && fixture\.my_prediction/);
  assert.doesNotMatch(prediction,/submit|castFanMatchVote|type="number"/);
});

test('match search stays clearable when a vote returns a shorter candidate list',()=>{
  assert.ok(match.includes('{#if ballot.players.length>6||search}'));
  assert.ok(match.includes("onclick={()=>search=''}>Καθαρισμός"));
});

test('award filtering and keyboard detail return use only the verified collection',()=>{
  assert.match(awards,/collection\.filter\(award=>filter==='all'\|\|award\.earned===\(filter==='earned'\)\)/);
  assert.match(awards,/each visible as award \(collectionKey\(award\)\)/);
  assert.match(awards,/selected\?\.organization_id===award\.organization_id/);
  assert.match(awards,/origin\?\.isConnected/);
  assert.equal(awards.match(/onclick=\{closeDetail\}/g)?.length,3);
  assert.match(awards,/if\(!alive\|\|sequence!==generation\)return/);
});
