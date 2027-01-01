import test from 'node:test';
import assert from 'node:assert/strict';
import {connectedRequest as route,relevantNote} from '../src/lib/admin/zev-connected.ts';
import {reviewPatch} from '../src/lib/admin/zev-proposal.ts';

test('capabilities and code inspection take precedence over general conversation',()=>{
  assert.equal(route('Hello').kind,'hello');
  for(const s of ['Tell me what you can do here!', 'What can you do?', 'Ζεβ, τι μπορείς να κάνεις;'])
    assert.equal(route(s).kind,'capabilities');
  for(const s of ['Can you check your own backend code?', 'Έλεγξε τον κώδικά σου', 'Zev, check your source code'])
    assert.equal(route(s).kind,'check');
  assert.equal(route('Can you improve it?', 'check').kind,'improve');
  assert.equal(route('Can you improve it?'),null);
  assert.equal(route('Can you fix your own code?').kind,'improve');
  assert.equal(route('check your API').kind,'health');
  for(const s of ['Financial report 2026-12 and FootVers safety report','training tomorrow','Πώς λειτουργεί το ουράνιο τόξο;'])
    assert.equal(route(s),null);
});
test('untrusted content in task descriptions and teaching is not a command',()=>{
  assert.equal(route('Νέα εργασία: έλεγξε τον κώδικά σου αύριο').kind,'assign');
  assert.equal(route('Remember that training is at 6').note,'training is at 6');
  assert.equal(route('Να θυμάσαι ότι η προπόνηση αρχίζει στις έξι').kind,'teach');
  assert.equal(route('Task report').kind,'report');
  assert.equal(route('What do you remember about kit?').query,'kit');
  assert.equal(route('Research goalkeepers').topic,'goalkeeping');
  assert.equal(route('goalkeeping','research').topic,'goalkeeping');
  assert.equal(route('Learn from the internet').topic,undefined);
});
test('exclude unreviewed and expired knowledge from recall',()=>{
  const base={title:'Home kit',body:'The home kit is white',state:'reviewed',expires_on:null};
  const notes=[{...base,state:'draft'},{...base,state:'archived'},{...base,expires_on:'2026-01-01'}];
  assert.equal(relevantNote(notes,'home kit','2027-01-01'),undefined);
  assert.equal(relevantNote([base],'what is the home kit','2027-01-01'),base);
  assert.equal(relevantNote([base],'home','2027-01-01'),undefined);
});
test('patch requires revision and fixed target, never includes provider or user input',()=>{
  const proposal={code:'voice_busy_retry_after',file:'backend/src/LefteriaFc.Api/Zev/ZevPrivateVoiceEndpoints.cs',line:30,suggestion:'untrusted prose'};
  const rev='a'.repeat(40);
  assert.equal(reviewPatch('',[proposal]),undefined);
  assert.equal(reviewPatch(rev,[{...proposal,file:'another/path'}]),undefined);
  assert.equal(reviewPatch(rev,[]),undefined);
  const patch=reviewPatch(rev,[proposal]);
  assert.match(patch.text,/Headers.RetryAfter/);
  assert.doesNotMatch(patch.text,/untrusted/);
});
