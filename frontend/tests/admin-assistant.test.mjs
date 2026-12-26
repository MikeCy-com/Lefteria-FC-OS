import test from 'node:test';
import assert from 'node:assert/strict';
import {answerAssistant,AccessChanged,localIntent} from '../src/lib/admin/assistant-knowledge.ts';
import {assistantTokens} from '../src/lib/admin/assistant-vocabulary.ts';
import {academyCoachWeek} from '../src/lib/admin/academy-schedule.ts';
import {createApiClient} from '../src/lib/api/client.ts';

const academy='lefteria_fc_academy',team='lefteria_fc';
const admin={id:'synthetic',name:'Staff',username:'test',role:'super_admin',permissions:['*:*'],
  organizations:[{id:academy,name:'Academy'},{id:team,name:'First team'}]};
const coach={...admin,role:'coach',permissions:['training:read_assigned','training:write_assigned','academy:read_assigned','fixtures:read'],
  organizations:admin.organizations.slice(0,1)};
const today=academyCoachWeek().start;
const verified=(fn)=>createApiClient({baseUrl:'https://example.invalid',fetch:fn});
const noCalls=verified(()=>{throw Error('unexpected network request')});
const ask=(user,prompt,api=noCalls,previous={},inbox=async()=>null)=>answerAssistant(user,prompt,previous,new AbortController().signal,inbox,api);
test('Greek and English commands only open a permitted review, including the reported wording',async()=>{
  for(const [prompt,action] of [
    ['create me next game for this team','match'],['Δημιούργησε αγώνα με την Κ12','match'],
    ['cansec the today training sessions for that team','cancel'],['Ακύρωσε τη σημερινή προπόνηση','cancel'],
    ['Νέα προπόνηση','training']
  ]){
    assert.equal(localIntent(prompt),action);
    const reply=await ask(admin,prompt);
    assert.equal(reply.action,action);
    assert.equal((await ask(coach,prompt)).action,action==='training'?'training':undefined);
  }
  assert.equal((await ask(admin,'cancel first team training today')).action,undefined);
  assert.equal((await ask(coach,'Νέα προπόνηση πρώτης ομάδας')).action,undefined);
  assert.equal(localIntent('Was training cancelled today?'),'today');
  assert.equal(localIntent('Ποιες προπονήσεις είναι προγραμματισμένες σήμερα;'),'today');
  assert.equal(localIntent('Ακύρωσε και δημιούργησε προπόνηση'),'unknown');
  assert.equal(localIntent('Do not cancel today’s training'),'unknown');
});
test('an optional provider only receives controlled terms, and cannot choose a write even on a negation',async()=>{
  const text='do not cancel training for Maria U12 maria@example.org 99999999';
  let calls=0;
  const reply=await ask(admin,text,verified(async req=>{
    calls++;
    assert.equal(new URL(req.url).pathname,'/api/admin/assistant/intent');
    const body=await req.json();
    assert.deepEqual(body,{language:'en',tokens:assistantTokens(text)});
    assert.doesNotMatch(JSON.stringify(body),/Maria|U12|99999999|@|synthetic/i);
    assert.equal(req.headers.get('x-lefteria-admin'),'1');
    return Response.json({intent:'cancel'});
  }));
  assert.equal(calls,1);
  assert.equal(reply.action,undefined);
  assert.ok(assistantTokens('Προπόνηση σήμερα για Κ12').includes('today'));
  assert.equal(assistantTokens('today '.repeat(30)).length,0);
});
test('current session, source owner, group and date bound the answer and follow-up',async()=>{
  const api=verified(async req=>{
    const url=new URL(req.url);
    assert.equal(url.searchParams.get('organization_id'),academy);
    assert.equal(req.method,'GET');
    return Response.json({organization_id:academy,month:today.slice(0,7),
      events:['Κ12','Κ14'].map((name,index)=>({id:String(index),day:today,end_day:today,title:'Practice '+name,
        groups:[{name,id:name}],is_cancelled:false,location:'A',kind:'training',time:'15:00'}))});
  });
  const reply=await ask(coach,'Τι έχω σήμερα για Κ12;',api);
  assert.match(reply.text,/Practice Κ12/);
  assert.doesNotMatch(reply.text,/Κ14/);
  assert.equal(reply.context.group,'Κ12');
  const next=await ask(coach,'και σήμερα;',api,reply.context);
  assert.doesNotMatch(next.text,/Κ14/);
  await assert.rejects(ask(coach,'today',verified(async()=>Response.json({organization_id:team,events:[],month:today.slice(0,7)}))),/invalid/);
  await assert.rejects(ask(coach,'today',verified(async()=>Response.json({},{status:403}))),AccessChanged);
});
test('pending answers expose only scoped counts and review links, never bodies',async()=>{
  const snapshot=async()=>[{owner:academy,source:'contact',limited:true,unavailable:false,
    entries:[{id:'one',href:'/admin/communications',message:{body:'private body'}}]}];
  const reply=await ask(admin,'Μηνύματα Ακαδημίας',noCalls,{},snapshot);
  assert.equal(reply.links.length,1);
  assert.equal(reply.links[0].href,'/admin/marketing/contact-inbox?organization_id='+academy);
  assert.match(reply.text,/τουλάχιστον 1/);
  assert.doesNotMatch(JSON.stringify(reply),/private body/);
  const combined=await ask(admin,'Website messages',noCalls,{},async()=>[
    ...await snapshot(),{owner:team,source:'contact',entries:[{id:'two'}],limited:false,unavailable:false}]);
  assert.equal(combined.links.length,1);
  assert.equal(combined.links[0].href,'/admin/marketing/contact-inbox');
  assert.match(combined.text,/τουλάχιστον 2/);
  assert.doesNotMatch(JSON.stringify(combined),/private body|\/admin\/communications/);
  const partial=await ask(admin,'Website messages',noCalls,{},snapshot);
  assert.match(partial.text,/μερικά στοιχεία/);
  assert.equal((await ask(coach,'messages',noCalls,{},snapshot)).links,undefined);
  const sales=unassigned=>async()=>[{owner:academy,source:'orders',unassigned,limited:true,unavailable:false,entries:[]}];
  assert.match((await ask(admin,'Academy orders',noCalls,{},sales(true))).text,/δεν έχει ανατεθεί/);
  assert.match((await ask(admin,'Academy orders',noCalls,{},sales(false))).text,/πρόσφατες εγγραφές/);
});
test('club knowledge reads current approved organization data; unrelated accounts see no profile',async()=>{
  const api=verified(async req=>{
    const owner=new URL(req.url).searchParams.get('organization_id');
    return Response.json({version:1,club:{id:'one',organization_id:owner,name:'Synthetic FC',social_links:{},founded:2024,city:'Limassol'}});
  });
  assert.match((await ask(admin,'Tell me about my club',api)).text,/Synthetic FC.*2024.*Limassol/);
  assert.doesNotMatch((await ask(coach,'Tell me about my club',api)).text,/Synthetic FC/);
});
