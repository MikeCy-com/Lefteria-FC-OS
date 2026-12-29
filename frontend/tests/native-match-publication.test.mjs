import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validMatchPublication,validMatchScore,allowedMatchPublicationAction,matchesPublicationWrite} from '../src/lib/admin/match-publication.ts';
const id='12345678-1234-1234-1234-123456789abc',owner='lefteria_fc_academy';
const scheduled={fixture_id:'os-match-'+id,version:1,status:'Scheduled',home_score:null,away_score:null};
const finished={...scheduled,version:2,status:'Completed',home_score:0,away_score:0};
test('publication state machine preserves zero scores, exact fixture identity and current version',()=>{
  assert.equal(allowedMatchPublicationAction(null,'publish'),true);
  assert.equal(allowedMatchPublicationAction(undefined,'publish'),false);
  assert.equal(allowedMatchPublicationAction(scheduled,'publish'),false);
  assert.equal(allowedMatchPublicationAction(scheduled,'cancel'),true);
  assert.equal(allowedMatchPublicationAction(finished,'cancel'),false);
  assert.equal(allowedMatchPublicationAction(finished,'score'),true);
  assert.equal(allowedMatchPublicationAction({...scheduled,status:'Cancelled'},'score'),false);
  assert.equal(validMatchPublication(finished,id),true);
  for(const n of [null,undefined,-1,100,1.5,'0',Infinity])assert.equal(validMatchScore(n),false);
  assert.equal(validMatchPublication({...finished,home_score:null},id),false);
  assert.equal(validMatchPublication({...finished,fixture_id:'other'},id),false);
  assert.equal(validMatchPublication({...scheduled,home_score:0},id),false);
  const response={...finished,id,organization_id:owner,notifications_sent:false};
  assert.equal(matchesPublicationWrite(response,owner,id,1,'score',0,0),true);
  assert.equal(matchesPublicationWrite(response,'lefteria_fc',id,1,'score',0,0),false);
  assert.equal(matchesPublicationWrite(response,owner,id,2,'score',0,0),false);
  assert.equal(matchesPublicationWrite(response,owner,id,1,'score',0,1),false);
  assert.equal(matchesPublicationWrite({...response,notifications_sent:true},owner,id,1,'score',0,0),false);
});
test('existing group workspace exposes real scoped publication controls and refreshes the public projection',()=>{
  const read=name=>readFileSync(new URL('../src/lib/admin/'+name+'.svelte',import.meta.url),'utf8');
  for(const name of ['AdminGroupMatchDraftPanel','AdminGroupPublishedFixtures','AdminGroupWorkspace'])
    assert.ok(compile(read(name),{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  const source=read('AdminGroupMatchDraftPanel');
  assert.match(source,/kind:'match_publication'/);
  assert.match(source,/expected_version:request.version/);
  assert.match(source,/matchesPublicationWrite\(raw,owner,request.id,request.version/);
  assert.match(source,/!publicationConfirmed/);
  assert.match(read('AdminGroupWorkspace'),/onPublished=\{\(\)=>\{matchRevision\+\+;publicationChanged\(\);\}\}/);
  assert.match(read('AdminGroupPublishedFixtures'),/void publicationRevision/);
});

test('private score staging and publication use the same versioned state',()=>{
  const staged={...finished,status:'PrivateResult',version:1};
  const cleared={...scheduled,status:'PrivatePending',version:2};
  assert.equal(allowedMatchPublicationAction(null,'stage_score'),true);
  assert.equal(validMatchPublication(staged,id),true);
  assert.equal(allowedMatchPublicationAction(staged,'publish_result'),true);
  assert.equal(allowedMatchPublicationAction(staged,'stage_score'),true);
  assert.equal(allowedMatchPublicationAction(staged,'clear_private'),true);
  assert.equal(allowedMatchPublicationAction(staged,'publish'),false);
  assert.equal(allowedMatchPublicationAction(staged,'score'),false);
  assert.equal(allowedMatchPublicationAction(finished,'stage_score'),false);
  assert.equal(allowedMatchPublicationAction(cleared,'publish'),true);
  assert.equal(allowedMatchPublicationAction(cleared,'publish_result'),false);
  const raw={...finished,id,organization_id:owner,notifications_sent:false};
  assert.equal(matchesPublicationWrite(raw,owner,id,1,'publish_result',0,0),true);
  assert.equal(matchesPublicationWrite(raw,owner,id,1,'publish_result',1,0),false);
});
