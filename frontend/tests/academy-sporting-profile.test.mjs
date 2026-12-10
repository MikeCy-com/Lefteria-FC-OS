import test from 'node:test';
import assert from 'node:assert/strict';
import { readAcademySportingProfile } from '../src/lib/public/academy-sporting-profile.ts';

const totals = {
  observed_matches: 5, verified_matches: 4, statistics_incomplete: true,
  appearances: 3, minutes_played: 100, goals: 5, assists: 2, average_minutes: 33.3,
  hat_tricks: 1, closed_award_matches: 3, player_of_the_game: 2
};
const season = {
  id: 'season-fixture', name: '2026/27',
  statistics: { observed_matches: 2, verified_matches: 2, statistics_incomplete: false,
    appearances: 2, minutes_played: 70, goals: 3, assists: 1, average_minutes: 35,
    hat_tricks: 1, closed_award_matches: 2, player_of_the_game: 1 }
};
const profile = {
  organization_id: 'lefteria_fc_academy', player_id: 'player-fixture',
  coverage: 'verified_native_official_only', all_verified: totals, current_season: season
};
const read = value => readAcademySportingProfile(value, 'player-fixture');

test('accepts only exact verified Academy totals for the resolved player', () => {
  assert.deepEqual(read(profile), profile);
  assert.notEqual(read(profile), profile);
  assert.notEqual(read(profile).all_verified, totals);
  assert.deepEqual(read({...profile,current_season:null}), {...profile,current_season:null});
  const zero = { observed_matches:1, verified_matches:1, statistics_incomplete:false,
    appearances:0, minutes_played:0, goals:0, assists:0, average_minutes:null,
    hat_tricks:0, closed_award_matches:1, player_of_the_game:0 };
  assert.deepEqual(read({...profile,all_verified:zero,current_season:null}).all_verified,zero);
  const unknown = {...zero, verified_matches:0, statistics_incomplete:true,
    appearances:null, minutes_played:null, goals:null, assists:null, hat_tricks:null,
    closed_award_matches:0, player_of_the_game:null};
  assert.deepEqual(read({...profile,all_verified:unknown,current_season:null}).all_verified,unknown);
  const half = {...totals, observed_matches:4, verified_matches:4, statistics_incomplete:false,
    appearances:4, minutes_played:13, average_minutes:3.3};
  assert.ok(read({...profile,all_verified:half,current_season:null}));
  assert.ok(read({...profile,all_verified:{...totals,closed_award_matches:0,player_of_the_game:null},current_season:null}));
});

test('rejects unknown coverage, cross-player, extra and inconsistent data', () => {
  const cases = [
    null, [], {}, {...profile,player_id:'another-player'}, {...profile,organization_id:'lefteria_fc'},
    {...profile,coverage:'career'}, {...profile,private_notes:'sentinel'},
    {...profile,current_season:undefined},
    {...profile,current_season:{...season,name:' 2026/27'}},
    {...profile,current_season:{...season,guardian_id:'private'}},
    {...profile,current_season:{...season,statistics:{...season.statistics,goals:6}}},
    ...[
      {goals:'5'}, {goals:-1}, {minutes_played:999}, {appearances:5},
      {observed_matches:1_000_001}, {observed_matches:Infinity},
      {verified_matches:6}, {statistics_incomplete:false}, {average_minutes:33.4},
      {hat_tricks:2}, {player_of_the_game:4}, {closed_award_matches:0},
      {assists:null}, {player_of_the_game:null}, {medical_notes:'private'}
    ].map(patch=>({...profile,all_verified:{...totals,...patch}}))
  ];
  for (const candidate of cases) assert.equal(read(candidate),null);
  assert.equal(readAcademySportingProfile(profile,'another-player'),null);
});
