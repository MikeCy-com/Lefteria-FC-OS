import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {asCatalog,countFor,schoolDraft,schoolOperator,takeSchoolDraft} from '../src/lib/admin/playerx-catalog.ts';
import {directory,profile,pageProgress,unitProgress} from '../src/lib/admin/playerx-learners.ts';
const academy='lefteria_fc_academy',team='lefteria_fc';
const id='5e5506a6-42bb-44f9-843d-bb7cd67811ee';
const owner={role:'school_manager',permissions:['playerx:read','playerx:write'],organizations:[{id:academy}]};
const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');

test('PlayerX control panel requires current school grants and an exact role',()=>{
  assert.equal(schoolOperator(owner,academy),true);
  assert.equal(schoolOperator({...owner,role:'super_admin',permissions:['*:*']},academy),true);
  assert.equal(schoolOperator(owner,team),false);
  assert.equal(schoolOperator({...owner,permissions:['playerx:write']},academy),false);
  for(const role of ['coach','manager','editor','accountant','marketing'])
    assert.equal(schoolOperator({...owner,role,permissions:['*:*']},academy),false);
  assert.equal(schoolOperator(null,academy),false);
});

test('direct review links require one organization and exactly one draft UUID',()=>{
  const params='organization_id='+academy+'&draft_id='+id;
  assert.equal(schoolDraft(new URLSearchParams(params),academy),id);
  assert.equal(schoolDraft(new URLSearchParams(params),team),null);
  for(const invalid of ['draft_id='+id,params+'&draft_id='+id,params+'&organization_id='+team,params+'%2Fedit'])
    assert.equal(schoolDraft(new URLSearchParams(invalid),academy),null);
});

test('a consumed assistant link cannot override the next overview selection or reopen on library return',()=>{
  const incoming=new URL('https://club.example.invalid/admin/playerx?organization_id='+academy+'&draft_id='+id+'&q=pass#hub-library');
  assert.equal(takeSchoolDraft(incoming,team),null);
  const first=takeSchoolDraft(incoming,academy);
  assert.equal(first.id,id);
  assert.equal(first.clean.search,'?organization_id='+academy+'&q=pass');
  assert.equal(first.clean.hash,'#hub-library');
  const current=first.clean;
  current.hash='px-overview';
  const second='70f062cf-6076-4b1c-b9a2-242e15f32dca';
  current.hash='hub-library';
  assert.equal(takeSchoolDraft(current,academy)?.id??second,second);
  current.hash='px-agents';
  current.hash='hub-library';
  assert.equal(takeSchoolDraft(current,academy),null);
  assert.equal(takeSchoolDraft(incoming,academy).id,id);
  const page=read('frontend/src/routes/admin/hub/+page.svelte');
  assert.ok(page.includes('goto(link.clean,{state:page.state,replace:true,reset:false})'));
});

test('catalog rejects incomplete or overlapping pages, wrong audience and wrong scope',()=>{
  const query={q:'',organization_id:academy,status:'review_required',kind:'course',audience:'player',offset:100};
  const item={id,organization_id:academy,kind:'course',status:'review_required',title:'Πρώτη επαφή',
    version:1,provenance:'human',audience_player:true,audience_parent:false,age_min:null,age_max:null};
  const page={organization_id:academy,offset:100,total:105,drafts:4,review:101,approved:0,published:0,rejected:0,items:[item]};
  assert.equal(asCatalog(page,query),page);
  assert.equal(countFor(page,'ai_draft'),4);
  for(const invalid of [{total:106},{offset:0},{items:[]},{organization_id:team},{items:[{...item,organization_id:team}]},
    {items:[{...item,audience_player:false,audience_parent:true}]},{items:[{...item,kind:'visual'}]},
    {items:[{...item,status:'published'}]},{items:[item,item],total:106,review:102}])
    assert.equal(asCatalog({...page,...invalid},query),null);
});

test('learner directory and detail never reuse a different learner, status or organization',()=>{
  const now='2026-12-28T15:00:00Z';
  const learner={organization_id:academy,learner_id:id,display_name:'PX-5E5506A642BB',kind:'academy_player',
    age_band:'U10',position:'goalkeeper',started_at:null,joined_at:now,assigned_units:2,completed_lessons:1,
    assessments:1,access:'paused',revision:1};
  const query={organization_id:academy,status:'paused',kind:'all',q:'',offset:0,limit:20};
  const page={organization_id:academy,total:3,active:2,paused:1,items:[learner]};
  assert.equal(directory(page,query),page);
  assert.equal(directory(page,{...query,q:'px5e55'}),page);
  assert.equal(directory(page,{...query,q:'PX-FFFFFFFFFFFF'}),null);
  assert.equal(directory({...page,items:[{...learner,kind:'first_team_player'}]},query),null);
  for(const patch of [{display_name:'Private name'},{position:'bad'},{organization_id:team},{access:'active'},{revision:-1}])
    assert.equal(directory({...page,items:[{...learner,...patch}]},query),null);
  const event={action:'pause',reason:'school_review',revision:1,occurred_at:now};
  const unit={unit_number:1,title:'Πάσα',lesson_count:3,completed_lessons:2,assessed:false,released_at:now};
  const detail={organization_id:academy,learner,units:[unit],history:[event]};
  assert.equal(profile(detail,academy,id),detail);
  assert.equal(profile(detail,academy,'bad'),null);
  assert.equal(profile(detail,team,id),null);
  assert.equal(profile({...detail,units:[{...unit,completed_lessons:4}]},academy,id),null);
  assert.equal(profile({...detail,history:[{...event,reason:'resolved'}]},academy,id),null);
});

test('the school shortcut points only to the configured club panel, with no request URL or cookies forwarded',()=>{
  const caddy=read('deploy/playerx/school.caddy');
  assert.match(caddy,/@staffEntry \{\s+method GET HEAD\s+path \/admin \/admin\/ \/admin\/playerx \/admin\/playerx\/\s+\}/);
  assert.ok(caddy.includes('redir @staffEntry {$PLAYERX_ADMIN_ORIGIN}/admin/playerx 302\n'));
  assert.doesNotMatch(caddy,/^\s*@(identity|school) path .*\/admin/m);
  const layout=read('frontend/src/routes/admin/playerx/+layout.svelte');
  assert.match(layout,/authenticated[\s\S]*@render children/);
  assert.match(layout,/AdminSignIn school/);
  assert.ok(layout.includes("smsPending={$auth.status==='sms'}"));
  assert.ok(layout.includes("onVerifySms={auth.verifySms} onCancelSms={auth.cancelSms}"));
  assert.doesNotMatch(layout,/FoundingAdminSetup|sessionStorage|localStorage/);
});

test('progress counts and adjacent cards follow the visible page, including empty and stale selections',()=>{
  const learner=(learner_id,assigned_units,completed_lessons,assessments)=>({learner_id,assigned_units,completed_lessons,assessments});
  const rows=[learner('a',1,0,0),learner('b',2,3,0),learner('c',0,0,0),learner('d',2,4,0),learner('e',1,1,1)];
  const page=pageProgress(rows,'studying','b');
  assert.deepEqual(page.counts,{all:5,unassigned:1,untouched:1,studying:2,assessed:1});
  assert.deepEqual(page.items,[rows[1],rows[3]]);
  assert.equal(page.previous,null);assert.equal(page.next,rows[3]);
  const last=pageProgress(rows,'studying','d');
  assert.equal(last.previous,rows[1]);assert.equal(last.next,null);
  for(const result of [pageProgress(rows,'untouched','d'),pageProgress([],'all','a')]){
    assert.equal(result.index,-1);assert.equal(result.next,null);assert.equal(result.previous,null);
  }
  assert.equal(pageProgress(rows,'unassigned').items[0],rows[2]);
  assert.deepEqual(pageProgress(rows,'all').items,rows);
});
test('unit filters preserve full lesson totals without counting empty units as completed study',()=>{
  const units=[[0,0,false],[2,5,false],[3,3,false],[1,1,true]].map(([completed_lessons,lesson_count,assessed])=>
    ({completed_lessons,lesson_count,assessed}));
  for(const [filter,index] of [['incomplete',1],['studied',2],['assessed',3]]){
    const summary=unitProgress(units,filter);
    assert.deepEqual(summary.items,[units[index]]);
    assert.deepEqual(summary.counts,{all:4,incomplete:1,studied:1,assessed:1});
    assert.equal(summary.lessons,9);assert.equal(summary.completed,6);assert.equal(summary.remaining,3);
  }
  assert.equal(unitProgress([],'studied').remaining,0);
});
