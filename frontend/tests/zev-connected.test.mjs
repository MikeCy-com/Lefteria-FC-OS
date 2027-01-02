import test from 'node:test';
import assert from 'node:assert/strict';
import {connectedRequest as route,relevantNote} from '../src/lib/admin/zev-connected.ts';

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
test('Catreen addresses route to the same explicit tools without changing saved task content',()=>{
  assert.equal(route('Catreen, hello').kind,'hello');
  assert.equal(route('Κατρίν, γεια σου').kind,'hello');
  assert.equal(route('Catreen, check your source code').kind,'check');
  assert.equal(route('Catreen, search the internet for Svelte').query,'Svelte');
  assert.equal(route('Catreen, new task: Ask Catreen about the roster').note,'Ask Catreen about the roster');
  assert.equal(route('Catreen, remember that Zev is the engine').note,'Zev is the engine');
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
test('connection and self-improvement requests inspect status without using chat as search terms',()=>{
  for(const prompt of ['Zev, connect to the internet and improve yourself','Can you access the internet?',
    'Are you online?', 'Improve yourself from the web', 'Έλεγχος σύνδεσης', 'Συνδέσου στο διαδίκτυο']){
    const result=route(prompt);
    assert.equal(result.kind,'internet',prompt);
    assert.equal(result.query,undefined);
  }
  for(const prompt of ['Could you search the internet for football tactics?', 'Research online about football tactics?',
    'Find information on the web about football tactics?'])assert.deepEqual(route(prompt),{kind:'web',el:false,query:'football tactics?'});
  assert.equal(route('Κάνε έρευνα στο διαδίκτυο για πάσες').query,'πάσες');
  assert.equal(route('Remember that connect to the internet is a command').kind,'teach');
  assert.equal(route('New task: connect to the internet').kind,'assign');
});
