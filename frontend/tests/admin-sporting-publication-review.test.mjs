import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validSportingPublicationReview,sportingPublicationDecision} from '../src/lib/admin/sporting-publication-review.ts';

const player='academy-player-fixture',consent='11111111-2222-4333-8444-555555555555',request='22222222-3333-4444-8555-666666666666';
const empty={player_id:player,organization_id:'lefteria_fc_academy',policy_version:1,revision:0,consent_revision:null,
  approved:false,has_recorded_approval:false,can_approve:false,publication_eligible:false};
const pending={...empty,consent_revision:consent,can_approve:true};
const approved={...pending,revision:1,approved:true,has_recorded_approval:true,can_approve:false};
const stale={...approved,approved:false,consent_revision:null};
const validate=value=>validSportingPublicationReview(value,player);

test('staff receives only the current exact player permission and separate publication eligibility',()=>{
  for(const record of [empty,pending,approved,stale,{...approved,publication_eligible:true}])assert.equal(validate(record),true);
  for(const bad of [
    null,[],{}, {...pending,player_id:'another-player'}, {...pending,organization_id:'lefteria_fc'},
    {...pending,guardian_phone:'private'}, {...pending,policy_version:2},
    {...pending,revision:-1},{...pending,revision:'0'}, {...pending,consent_revision:'invalid'},
    {...empty,can_approve:true}, {...empty,approved:true}, {...empty,has_recorded_approval:true},
    {...pending,publication_eligible:true}, {...approved,consent_revision:null},
    {...approved,has_recorded_approval:false}, {...approved,can_approve:true},
    {...pending,revision:2147483646}
  ])assert.equal(validate(bad),false);
  assert.equal(validSportingPublicationReview(pending,'other'),false);
});

test('confirmed staff decisions bind exact guardian and revision and permit withdrawal during closed intake',()=>{
  assert.equal(sportingPublicationDecision(empty,'approve',true,request),null);
  assert.equal(sportingPublicationDecision(pending,'approve',false,request),null);
  assert.equal(sportingPublicationDecision({...pending,can_approve:false},'approve',true,request),null);
  assert.equal(sportingPublicationDecision(pending,'approve',true,'bad'),null);
  assert.deepEqual(sportingPublicationDecision(pending,'approve',true,request),
    {operation:'approve',revision:0,consent_revision:consent,request_id:request,policy_version:1,confirmed:true});
  assert.equal(sportingPublicationDecision(approved,'approve',true,request),null);
  assert.equal(sportingPublicationDecision(empty,'withdraw',true,request),null);
  assert.equal(sportingPublicationDecision(stale,'withdraw',false,request),null);
  assert.deepEqual(sportingPublicationDecision(stale,'withdraw',true,request),
    {operation:'withdraw',revision:1,consent_revision:null,request_id:request,policy_version:1,confirmed:true});
});

test('Player 360 mounts a separate private, confirmed publication review for the authorized guardian workspace',()=>{
  const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
  const panel=read('AdminSportingPublicationReview.svelte'),parent=read('AdminPlayerPrivateProfilePanel.svelte');
  assert.ok(compile(panel,{filename:'AdminSportingPublicationReview.svelte',generate:'client'}).js.code.length>100);
  assert.match(parent,/\{#if \(section==='all'\|\|section==='guardians'\)&&allowGuardianReview\}\s*\{#key JSON\.stringify\(\[actorId,playerId\]\)\}\s*<AdminSportingPublicationReview/);
  assert.match(panel,/credentials:'same-origin',cache:'no-store'/);
  assert.match(panel,/validSportingPublicationReview\(value,player\)/);
  assert.match(panel,/document\.visibilityState==='visible'/);
  assert.match(panel,/Ανάκληση έγκρισης/);
  assert.match(panel,/Δεν επιβεβαιώνει ενεργή δημοσίευση/);
  assert.doesNotMatch(panel,/localStorage|sessionStorage/);
});
