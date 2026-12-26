import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {parentTeamHref,parentTeamActivityHref,parentActivityReturnHref} from '../src/lib/mobile/parent-team.ts';
import {readPredictionFixtures,validScore} from '../src/lib/mobile/fan-predictions.ts';
import {memberAthleticGoals} from '../src/lib/mobile/athletic-goals.ts';

const view=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');

test('team, progress and fan screens compile without accessibility or stale binding warnings',()=>{
  for(const name of ['ParentChildProfile','ParentTeam','ParentTeamLinks','ParentTeamActivities','AthleticGoals','FanPredictions','ScoreGuess']){
    const source=view(name);
    const {warnings}=compile(source,{filename:'Mobile'+name+'.svelte',generate:'client'});
    assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')||w.code==='non_reactive_update'),[],name);
    assert.doesNotMatch(source,/sessionStorage|localStorage|fetch\(|\{@html/);
  }
});

test('team shortcuts are local focus targets and calendar links retain child, date and team',()=>{
  const team=view('ParentTeam');
  const controls=[...team.matchAll(/\['(\w+)','[^']+'\]/g)].map(match=>match[1]);
  assert.deepEqual(controls,['games','training','roster','staff','rsvps']);
  for(const id of controls)assert.ok(team.includes('id="parent-team-'+id+'" tabindex="-1"'));
  assert.match(team,/target\?\.focus\(\{preventScroll:true\}\)/);
  assert.match(view('ParentTeamActivities'),/parentTeamActivityHref\(childId, team, item\)/);
  const group={kind:'academy_group',id:'Ακαδημία Κ12'};
  const href=parentTeamActivityHref('p1',group,{kind:'match',id:'match-1',date:'2027-01-19'});
  const url=new URL(href,'https://club.invalid');
  assert.equal(url.searchParams.get('date'),'2027-01-19');
  assert.equal(parentActivityReturnHref(url.searchParams),parentTeamHref('p1',group.kind,group.id));
});

test('goal bars use verified progress and never expose a different player’s goals',()=>{
  const goal={id:'11111111-1111-4111-8111-111111111111',title:'Ακρίβεια στην πάσα',progress:60,status:'active',target_date:null};
  const data={player_id:'p1',organization_id:'lefteria_fc_academy',identity_id:'viewer',goals:[goal]};
  assert.equal(memberAthleticGoals(data,'viewer','p1')[0].progress,60);
  assert.throws(()=>memberAthleticGoals(data,'viewer','p2'));
  const goals=view('AthleticGoals');
  assert.match(goals,/!goals \|\| !session\?\.isCurrent\(\)/);
  assert.match(goals,/<progress value=\{goal\.progress\} max="100" aria-label=\{goal\.title\}/);
});

test('score restoration is local and never submits or alters the confirmed receipt',()=>{
  const source=view('ScoreGuess');
  assert.match(source,/<button type="button" disabled=\{busy\} onclick=\{restore\}/);
  const restore=source.slice(source.indexOf('function restore('),source.indexOf('function clearFeedback('));
  assert.match(restore,/saved\?\.home_score\?\?0,away:saved\?\.away_score\?\?0/);
  assert.doesNotMatch(restore,/saved\s*=|controller|submit/);
  assert.equal(source.match(/controller\.saveFanPrediction\(/g).length,1);
  assert.ok(validScore(0)&&validScore(20)&&!validScore(21));
  const game={fixture_id:'f1',organization_id:'lefteria_fc',home_team:'Λευτεριά',away_team:'Αετός',
    match_date:'2027-01-18',match_time:null,venue:null,competition:null,locked:true,my_prediction:{home_score:2,away_score:1}};
  assert.equal(readPredictionFixtures([game])[0].locked,true);
  assert.throws(()=>readPredictionFixtures([{...game,organization_id:'lefteria_fc_academy'}]));
});

test('a prediction conflict closes only its current fixture without reloading sibling drafts',()=>{
  const card=view('ScoreGuess'), parent=view('FanPredictions');
  assert.match(card,/cause\.status===409[^}]+onLocked\?\.\(fixture\)/);
  assert.match(parent,/\{#each rows as fixture \(fixture\.fixture_id\)\}<MobileScoreGuess [^>]+onLocked=\{closePrediction\}/);
  assert.match(parent,/if \(fixtures\?\.includes\(closed\)\) closed\.locked=true/);
  assert.match(parent,/rows\.filter\(row=>!row\.locked\)\.length/);
});
