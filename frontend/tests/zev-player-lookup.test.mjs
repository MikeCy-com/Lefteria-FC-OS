import test from 'node:test';
import assert from 'node:assert/strict';
import {AccessChanged} from '../src/lib/admin/assistant-knowledge.ts';
import {connectedRequest} from '../src/lib/admin/zev-connected.ts';
import {runConnection} from '../src/lib/admin/zev-connected-api.ts';
import {lookupPlayers,playerLookupRequest} from '../src/lib/admin/zev-player-lookup.ts';

const academy='lefteria_fc_academy',team='lefteria_fc';
const admin={id:'test-actor',role:'super_admin',permissions:['*:*'],organizations:[{id:team},{id:academy}]};
const find='Can you find me Carlos?';
const player={id:'test:1+2',name:'Carlos Example',team_id:null,academy_group_ids:[]};
const page=(owner,players=[])=>({organization_id:owner,ready:true,offset:0,limit:3,total:players.length,players});

function fixture(t,respond){
  const doc=Object.assign(new EventTarget(),{hidden:false});
  const saved=globalThis.document;
  globalThis.document=doc;
  t.after(()=>{if(saved===undefined)delete globalThis.document;else globalThis.document=saved;});
  const calls=[];
  const controller=new AbortController();
  let current=true;
  t.mock.method(globalThis,'fetch',async(url,init)=>{
    const body=JSON.parse(init.body);
    calls.push({url,init,body});
    return respond(body.organization_id,calls.length);
  });
  return {
    calls,controller,doc,revoke(){current=false;},
    run(question=find,user=structuredClone(admin)){
      const request=connectedRequest(question);
      assert.equal(request?.kind,'player');
      return lookupPlayers(request.lookup,user,controller.signal,()=>current);
    }
  };
}

test('English and Greek private lookup preserve accents, hyphens, apostrophes and exact owner',()=>{
  assert.deepEqual(playerLookupRequest(find),{el:false,search:'Carlos'});
  assert.deepEqual(playerLookupRequest('Hey Zev, please find the academy player María-José O’Neil.'),
    {el:false,search:'María-José O’Neil',owner:academy});
  assert.deepEqual(playerLookupRequest('Ζεβ, μπορείς να μου βρεις τον Κάρλος;'),{el:true,search:'Κάρλος'});
  assert.deepEqual(playerLookupRequest('Βρες μου τον παίκτη Κώστα της ακαδημίας'),
    {el:true,search:'Κώστα',owner:academy});
  assert.deepEqual(playerLookupRequest('Ψάξε την Μαρία στην πρώτη ομάδα.'),
    {el:true,search:'Μαρία',owner:team});
  assert.deepEqual(playerLookupRequest('Look up Carlos in the first team'),{el:false,search:'Carlos',owner:team});
  for(const prompt of ['Search online for team drills','Ψάξε στο διαδίκτυο για ασκήσεις','Find me a training session',
    'Create a lesson','Check the server','Find sources online for passing'])assert.equal(playerLookupRequest(prompt),null);
});

test('missing, ambiguous and malformed private searches cannot become broad queries or public requests',async t=>{
  const f=fixture(t,()=>Response.json(page(academy)));
  for(const q of ['Find me','Find player','Find all players','Find me %','Find me A','Βρες μου τον παίκτη',
    'Find Carlos and Maria','Find Carlos\nExample','Find me https://example.invalid','Find player '+'a'.repeat(101)]){
    const answer=await f.run(q);
    assert.match(answer.text,/name|όνομα/);
    assert.equal(answer.links,undefined);
  }
  assert.equal(f.calls.length,0);
});

test('one verified academy result uses a private POST for each owner and speaks no name or identifier',async t=>{
  const f=fixture(t,owner=>Response.json(page(owner,owner===academy?[{...player,academy_group_ids:['private-group']}]:[])));
  const answer=await f.run();
  assert.deepEqual(f.calls.map(c=>c.body.organization_id),[academy,team]);
  for(const {url,init,body} of f.calls){
    assert.equal(url,'/api/admin/football/players/search');
    assert.equal(init.method,'POST');
    assert.equal(init.headers['X-Lefteria-Admin'],'1');
    assert.equal(init.headers['Content-Type'],'application/json');
    assert.equal(init.credentials,'same-origin');
    assert.equal(init.mode,'same-origin');
    assert.equal(init.cache,'no-store');
    assert.equal(init.redirect,'error');
    assert.ok(init.signal instanceof AbortSignal);
    assert.deepEqual(body,{organization_id:body.organization_id,offset:0,limit:3,search:'Carlos',exact_group_id:null,filter_group_id:null});
  }
  assert.match(answer.text,/one matching active player/);
  assert.doesNotMatch(answer.text,/Carlos|Example|test:|private-group/i);
  assert.equal(answer.links.length,1);
  assert.match(answer.links[0].name,/Carlos Example.*Player 360/);
  assert.equal(answer.links[0].href,'/admin/groups?organization_id=lefteria_fc_academy&view=players&player_id=test%3A1%2B2');
  assert.doesNotMatch(JSON.stringify(answer),/private-group/);
});

test('the connected assistant refuses missing session proof and keeps a failed lookup local',async t=>{
  const saved=globalThis.location;
  globalThis.location=new URL('https://admin.example.invalid/admin/zev');
  t.after(()=>{if(saved===undefined)delete globalThis.location;else globalThis.location=saved;});
  const f=fixture(t,()=>new Response('private failure',{status:503}));
  const request=connectedRequest(find,'research');
  assert.equal(request.kind,'player');
  await assert.rejects(runConnection(request,f.controller.signal,admin),AccessChanged);
  assert.equal(f.calls.length,0);
  const answer=await runConnection(request,f.controller.signal,admin,()=>true);
  assert.match(answer.text,/couldn’t verify/);
  assert.deepEqual(Object.keys(answer),['text']);
  assert.deepEqual(f.calls.map(c=>c.url),Array(2).fill('/api/admin/football/players/search'));
});

test('first team lookup stays in the requested roster without a bogus academy detail deep link',async t=>{
  const f=fixture(t,owner=>Response.json(page(owner,[{...player,name:'Κάρλος Δείγμα',team_id:'private-team'}])));
  const answer=await f.run('Βρες τον Κάρλος στην πρώτη ομάδα');
  assert.deepEqual(f.calls.map(c=>c.body.organization_id),[team]);
  assert.match(answer.text,/μία αντιστοιχία/);
  assert.doesNotMatch(answer.text,/Κάρλος/);
  assert.equal(answer.links[0].href,'/admin/groups?organization_id=lefteria_fc&view=players');
  assert.doesNotMatch(JSON.stringify(answer),/private-team|test:/);
});

test('ambiguous and truncated results ask for a narrower name without disclosing records',async t=>{
  const f=fixture(t,(owner,call)=>Response.json(call<=2?page(owner,[player]):
    {...page(owner,[player,{...player,id:'b'},{...player,id:'c'}]),total:4}));
  for(const q of [find,'Find the academy player Carlos']){
    const answer=await f.run(q);
    assert.match(answer.text,/narrow/);
    assert.doesNotMatch(JSON.stringify(answer),/Carlos|Example|test:/);
    assert.equal(answer.links,undefined);
  }
});

test('empty scope and an identifier-only SQL match never imply global absence or expose an unrelated name',async t=>{
  const f=fixture(t,owner=>Response.json(page(owner,owner===team?[{...player,id:'id-carlos',name:'Other Person'}]:[])));
  const answer=await f.run();
  assert.match(answer.text,/active players you can access/);
  assert.doesNotMatch(JSON.stringify(answer),/Other Person|id-carlos/);
  assert.equal(answer.links,undefined);
});

test('wrong role, missing organization, stale generation and absent permission deny before the first read',async t=>{
  const f=fixture(t,owner=>Response.json(page(owner)));
  for(const changes of [{role:'manager'},{role:'coach'},{organizations:[{id:academy}]},{permissions:['academy:write']},{id:''}]){
    await assert.rejects(f.run(find,{...admin,...changes}),AccessChanged);
  }
  f.revoke();
  await assert.rejects(f.run(),AccessChanged);
  assert.equal(f.calls.length,0);
});

test('server denials discard previous matches and signal a session change',async t=>{
  const f=fixture(t,(owner,call)=>owner===academy?Response.json(page(owner,[player])):
    new Response('untrusted error',{status:call===2?401:403}));
  await assert.rejects(f.run(),AccessChanged);
  await assert.rejects(f.run(),AccessChanged);
});

test('failed or malformed second owner invalidates the entire lookup',async t=>{
  const bad=[()=>{throw Error('private network detail');},()=>new Response('private error',{status:503}),
    ()=>new Response('{'),()=>Response.json(page(academy)),()=>Response.json({...page(team),ready:false}),
    ()=>Response.json({...page(team),limit:50}),()=>Response.json({...page(team),total:1}),
    ()=>Response.json(page(team,[player,player])),()=>Response.json(page(team,[{...player,academy_group_ids:['x']}])),
    ()=>Response.json(page(team,[{...player,id:'../escape'}])),()=>Response.json(page(team,[{...player,name:'<img>'}])),
    ()=>Response.json(page(team,[{...player,href:'https://example.invalid'}]))];
  const f=fixture(t,owner=>owner===academy?Response.json(page(owner,[player])):bad.shift()());
  while(bad.length){
    const answer=await f.run();
    assert.match(answer.text,/couldn’t verify/);
    assert.doesNotMatch(JSON.stringify(answer),/private|Carlos|Example|test:/);
    assert.equal(answer.links,undefined);
  }
});

test('both authorized searches start together and a delayed denial overrides an ordinary failure',async t=>{
  const second=Promise.withResolvers();
  const f=fixture(t,owner=>owner===team?second.promise:new Response('private failure',{status:503}));
  const pending=f.run();
  assert.equal(f.calls.length,2);
  second.resolve(new Response('access changed',{status:403}));
  await assert.rejects(pending,AccessChanged);
});

test('revocation while parsing one roster discards both responses',async t=>{
  const f=fixture(t,owner=>({status:200,json:async()=>{f.revoke();return page(owner,[player]);}}));
  await assert.rejects(f.run(),AccessChanged);
  assert.equal(f.calls.length,2);
  assert.ok(f.calls.every(c=>c.init.signal.aborted));
});

test('a late response after abort never surfaces even when fetch ignores cancellation',async t=>{
  const f=fixture(t,owner=>{
    if(owner===team)f.controller.abort();
    return Response.json(page(owner,owner===academy?[player]:[]));
  });
  await assert.rejects(f.run(),{name:'AbortError'});
  assert.equal(f.calls.length,2);
});

test('brief tab hiding during the second search invalidates the whole lookup',async t=>{
  const f=fixture(t,owner=>{
    if(owner===team){
      f.doc.hidden=true;
      f.doc.dispatchEvent(new Event('visibilitychange'));
      f.doc.hidden=false;
    }
    return Response.json(page(owner,owner===academy?[player]:[]));
  });
  await assert.rejects(f.run(),{name:'AbortError'});
  assert.equal(f.calls[1].init.signal.aborted,true);
});
