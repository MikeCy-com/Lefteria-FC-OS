import test from 'node:test';
import assert from 'node:assert/strict';
import {readPredictionBoard,readPredictionFixtures,validScore} from '../src/lib/mobile/fan-predictions.ts';
import {readMatchBallot} from '../src/lib/mobile/fan-match-ballot.ts';
import {readClubHome} from '../src/lib/mobile/club-home.ts';

const game={fixture_id:'club-13',organization_id:'lefteria_fc',home_team:'Λευτεριά',away_team:'Αετός',
  match_date:'2027-01-10',match_time:'15:00',venue:null,competition:null,locked:false,my_prediction:null};

test('accepts the first-team prediction schedule and refuses ambiguous or out-of-scope picks',()=>{
  assert.deepEqual(readPredictionFixtures([game]),[game]);
  assert.throws(()=>readPredictionFixtures([game,game]));
  assert.throws(()=>readPredictionFixtures([{...game,organization_id:'lefteria_fc_academy'}]));
  assert.throws(()=>readPredictionFixtures([{...game,my_prediction:{home_score:2.5,away_score:1}}]));
  for(const value of [-1,21,'2',NaN,undefined]) assert.equal(validScore(value),false);
  for(const value of [0,2,20]) assert.equal(validScore(value),true);
});

test('the board preserves tied ranks and distinguishes an unranked viewer from first place',()=>{
  const row={rank:1,name:'Κερκίδα',points:5,predictions:1,exacts:1};
  const board={leaderboard:[row,{...row,name:'Φίλαθλος'}],my_rank:null};
  assert.deepEqual(readPredictionBoard(board),board);
  assert.throws(()=>readPredictionBoard({...board,my_rank:0}));
  assert.throws(()=>readPredictionBoard({leaderboard:[{...row,exacts:2}],my_rank:1}));
});

test('the next-match card retains its verified public selector',()=>{
  const fixture={...game,status:'Scheduled',public_slug:'lefteria-aetos'};
  const preview=readClubHome({organization_id:'lefteria_fc',fixtures:[fixture],news:[]},'2026-12-01');
  assert.equal(preview.next.slug,'lefteria-aetos');
});

test('a match ballot belongs to its selected fixture and only reveals a winner after closing',()=>{
  const player={id:'published-player',name:'Δοκιμή'};
  const ballot={fixture_id:'match-1',players:[player],voting_open:true,closes_at:'2027-01-12T17:00:00Z',
    my_vote_player_id:null,total_votes:0,winner:null};
  assert.deepEqual(readMatchBallot(ballot,'match-1'),ballot);
  assert.throws(()=>readMatchBallot(ballot,'match-2'));
  assert.throws(()=>readMatchBallot({...ballot,players:[player,player]},'match-1'));
  assert.throws(()=>readMatchBallot({...ballot,winner:{...player,votes:0}},'match-1'));
  const closed={...ballot,voting_open:false,my_vote_player_id:player.id,total_votes:1,winner:{...player,votes:1}};
  assert.deepEqual(readMatchBallot(closed,'match-1'),closed);
});
