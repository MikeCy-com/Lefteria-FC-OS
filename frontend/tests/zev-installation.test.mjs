import assert from 'node:assert/strict';
import test from 'node:test';
import {AccessChanged} from '../src/lib/admin/assistant-knowledge.ts';
import {connectedRequest} from '../src/lib/admin/zev-connected.ts';
import {runConnection,confirmConnection} from '../src/lib/admin/zev-connected-api.ts';
import {newsArticle,saveNewsArticle} from '../src/lib/admin/zev-news.ts';
import {capabilityStatus} from '../src/lib/admin/zev-capability-status.ts';

const question='Have you inspect you code, and fix it and evolve it to be better?';
const host='Do you have access to my vpn and can you controll it?';
const command='Monitor all 3 projects';
const signal=()=>new AbortController().signal;
const send=(data,status=200)=>Response.json(data,{status});
function setup(t,callback){
  for(const [key,value] of Object.entries({location:{origin:'https://test.invalid'},document:{hidden:false},fetch:callback})){
    const old=Object.getOwnPropertyDescriptor(globalThis,key);
    Object.defineProperty(globalThis,key,{configurable:true,value});
    t.after(()=>{if(old)Object.defineProperty(globalThis,key,old);else delete globalThis[key];});
  }
}

test('direct installation questions never become general chat, public topics or write plans',()=>{
  for(const [text,kind] of [[question,'evolution'],[host,'platform'],['Can you control my VPS?','platform'],
    [command,'sites'],['Improve the site performance','sites'],['Monitor PlayerX and FootVers','sites'],
    ['Έχεις ελέγξει τον κώδικά σου;','evolution'],['Έχεις πρόσβαση στο VPS;','platform']]){
    assert.equal(connectedRequest(text)?.kind,kind,text);
    assert.equal(connectedRequest(text)?.query,undefined);
  }
  assert.equal(connectedRequest('New task: '+question).kind,'assign');
  assert.equal(connectedRequest('Remember that the VPN is down').kind,'teach');
});

test('read-only diagnostics start together, time out independently and never invent a release',async t=>{
  const pending=new Map();
  setup(t,request=>new Promise(resolve=>{
    assert.equal(request.method,'GET');
    assert.equal(request.cache,'no-store');
    assert.equal(request.credentials,'same-origin');
    const url=new URL(request.url);
    assert.equal(url.origin,'https://test.invalid');
    assert.ok(!url.search.includes('vpn'));
    pending.set(url.pathname,resolve);
  }));
  const outcome=runConnection(connectedRequest(command),signal());
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(pending.size,6);
  for(const [path,resolve] of pending){
    if(path==='/api/admin/health')resolve(send({status:'ready'}));
    else resolve(send({},503));
  }
  const answer=await outcome;
  assert.match(answer.text,/OS · verified.*PlayerX · unconfirmed.*FootVers · unconfirmed/);
  assert.match(answer.details,/worker unavailable/);
  assert.ok(!answer.review);
});

test('inspection distinguishes current source checks, available patches and deployment',async t=>{
  setup(t,async request=>request.url.endsWith('/self-check')?
    send({file_count:3,checks:[{passed:true},{passed:false}],revision:'a'.repeat(40)}):
    send({items:[],failed:[],next_run:null,status:'off'}));
  const result=await runConnection(connectedRequest(question),signal());
  assert.match(result.text,/3 backend files.*1 of 2.*no verified patch.*reviewed release/);
  assert.match(result.details,/disabled on this server/);
  assert.equal(result.review,undefined);
});

const capabilityIds=['private_voice','web_research','public_cycle','engineering','source_inspection','diagnostics',
  'local_repair','engineering_cycles','pmc_research','scheduled_research','schema_monitor','hosted_models'];
function configuredProfile(){
  return {deployment_profile:'full-local',capabilities:capabilityIds.map(id=>({id,requested:id!=='hosted_models',
    configured:id==='public_cycle'?null:!['local_repair','hosted_models'].includes(id),
    runtime_state:id==='local_repair'?'blocked':'unknown',verification:'unverified',
    reason_code:id==='hosted_models'?'hosted_not_selected':id==='local_repair'?'configuration_missing':
      id==='public_cycle'?'worker_configuration_unverified':'runtime_unverified',
    evidence_scope:'configuration_only',evidence_revision:null,observed_at:null,expires_at:null}))};
}
test('configuration presentation separates requested, blocked and unverified capabilities in both languages',()=>{
  const report=configuredProfile(),en=capabilityStatus(report,false),el=capabilityStatus(report,true);
  assert.match(en.summary,/Full local profile.*9 of 11.*Runtime is unverified/);
  assert.match(en.details,/Local code repair · Blocked: Required settings are missing/);
  assert.match(en.details,/Idle research and improvement · Worker configuration is unverified/);
  assert.match(en.details,/Hosted models · Not selected/);
  assert.match(el.summary,/Πλήρες τοπικό προφίλ.*9 από 11/);
  assert.match(el.details,/Τοπική διόρθωση κώδικα · Δεν ενεργοποιείται/);
  assert.doesNotMatch(en.summary+en.details,/\bready\b|\bverified\b/i);
});
test('missing, forged or partial evidence never becomes runtime readiness',()=>{
  assert.equal(capabilityStatus({},false),null);
  for(const mutate of [v=>v.capabilities.pop(),v=>v.capabilities[1]=v.capabilities[0],
    v=>v.capabilities[0].runtime_state='ready',v=>v.capabilities[0].verification='verified',
    v=>v.capabilities[0].observed_at='2027-01-02T00:00:00Z',v=>v.capabilities[0].evidence_revision='a'.repeat(40),
    v=>v.capabilities[0].evidence_scope='runtime',v=>v.capabilities[0].reason_code='private-token-value',
    v=>v.capabilities[0].requested=false,v=>v.capabilities.at(-1).requested=true,
    v=>v.deployment_profile=['full-local']]){
    const report=configuredProfile();mutate(report);assert.equal(capabilityStatus(report,false),null,String(mutate));
  }
});
test('capability questions read configuration only and do not wake a model or dispatch work',async t=>{
  let calls=0;
  setup(t,async request=>{
    calls++;
    assert.equal(request.method,'GET');
    assert.equal(new URL(request.url).pathname,'/api/admin/zev/self-check');
    return send({...configuredProfile(),revision:'a'.repeat(40),file_count:3,line_count:130,
      checks:[{file:'Test.cs',code:'test',passed:true}],proposals:[],research_enabled:true,
      repair_enabled:false,private_voice_enabled:true,web_search_enabled:true});
  });
  for(const question of ['What can you do?','Τι μπορείς να κάνεις;']){
    const reply=await runConnection(connectedRequest(question),signal());
    assert.match(reply.details,/9 (of|από) 11/);
    assert.equal(reply.review,undefined);
  }
  assert.equal(calls,2);
});

test('one denied project read suppresses all other results',async t=>{
  setup(t,async request=>request.url.includes('footvers')?send({},403):send({status:'ready'}));
  await assert.rejects(runConnection(connectedRequest(command),signal()),AccessChanged);
});

const item={kind:'improvement',title:'Article · PlayerX · Decision making',sources:['https://example.org/study'],
  body:'See more\nDraft · Look over both shoulders.\nReview before use · Verify this with a coach.'};
const owner='lefteria_fc_academy';
test('English and Greek article requests require a public preview, then offer a private draft without writing',async t=>{
  let requests=0;
  setup(t,async request=>{
    if(request.url.endsWith('/self-check'))return send({web_search_enabled:true,research_enabled:true,repair_enabled:false,
      file_count:3,line_count:130,checks:[{file:'Test.cs',code:'test',passed:true}],proposals:[]});
    assert.ok(request.url.endsWith('/brain/web'));
    const body=await request.json();
    assert.equal(body.confirm_public,true);
    assert.equal(body.format,'custom');
    const answer=body.language==='el-GR'?'Πάσα\nΠροσχέδιο · Σήκωσε το κεφάλι.\nΈλεγχος πριν από τη χρήση · Έλεγξε το κείμενο.':item.body;
    requests++;
    return send({request_id:body.request_id,text:answer+' [1]',searched_at:'2027-01-01T10:00:00Z',
      citations:[{url:item.sources[0],start:answer.length+1,end:answer.length+4}]});
  });
  for(const [command,query,title] of [
    ['Can you write a website article about passing?','Website article about passing?','See more'],
    ['Γράψε ένα άρθρο για πάσες','Άρθρο ιστοσελίδας για πάσες','Πάσα']]){
    const before=requests;
    const {review}=await runConnection(connectedRequest(command),signal());
    assert.equal(review.query,query);
    assert.equal(requests,before);
    const answer=await confirmConnection(review,signal());
    assert.equal(requests,before+1);
    assert.equal(newsArticle(answer.article).title,title);
    assert.equal(answer.lesson,undefined);
  }
});

test('only article text goes into a private, explicitly scoped CMS draft and a repeat does not post again',async t=>{
  let writes=0,existing=[];
  setup(t,async request=>{
    const url=new URL(request.url);
    assert.equal(url.pathname,'/api/admin/website/news-drafts');
    assert.equal(url.searchParams.get('organization_id'),owner);
    if(request.method==='GET')return send({organization_id:owner,drafts:existing});
    assert.equal(request.method,'POST');
    assert.equal(request.headers.get('x-lefteria-admin'),'1');
    const {article}=await request.json();
    assert.deepEqual(article,{title:'See more',content:'Look over both shoulders.',category:'Νέα',audience:'both',
      is_featured:false,excerpt:'',image_url:null});
    writes++;
    existing=[{status:'draft',id:'draft_'+'a'.repeat(32),organization_id:owner,article,version:1}];
    return send(existing[0]);
  });
  assert.equal(await saveNewsArticle(item,owner,signal(),()=>true),'created');
  assert.equal(await saveNewsArticle(item,owner,signal(),()=>true),'existing');
  assert.equal(writes,1);
});
test('concurrent article saves serialize the recent-draft check across tabs and recheck the session',async t=>{
  let next=Promise.resolve(),drafts=[],writes=0,live=true;
  const locks={request(key,options,fn){
    assert.equal(key,'zev-news-'+owner);
    assert.equal(options.mode,'exclusive');
    return next=next.then(fn);
  }};
  const previous=Object.getOwnPropertyDescriptor(globalThis,'window');
  Object.defineProperty(globalThis,'window',{configurable:true,value:{navigator:{locks}}});
  t.after(()=>{if(previous)Object.defineProperty(globalThis,'window',previous);else delete globalThis.window;});
  setup(t,async request=>{
    if(request.method==='GET')return send({organization_id:owner,drafts});
    const {article}=await request.json();
    writes++;
    drafts=[{status:'draft',id:'draft_'+'a'.repeat(32),organization_id:owner,article,version:1}];
    return send(drafts[0]);
  });
  const save=()=>saveNewsArticle(item,owner,signal(),()=>live);
  assert.deepEqual(await Promise.all([save(),save()]),['created','existing']);
  const queued=save();
  live=false;
  await assert.rejects(queued,AccessChanged);
  assert.equal(writes,1);
});
test('never copy arbitrary creations, unsafe markup or a stale session into news',async t=>{
  for(const patch of [{title:'Review · FootVers · Speed'},{kind:'lesson'},{sources:[]},{body:'Unstructured'},
    {body:item.body.replace('both','<b>both</b>')}])assert.equal(newsArticle({...item,...patch}),null);
  let live=true;
  setup(t,async request=>{
    assert.equal(request.method,'GET');
    live=false;
    return send({drafts:[],organization_id:owner});
  });
  await assert.rejects(saveNewsArticle(item,owner,signal(),()=>live),AccessChanged);
});
