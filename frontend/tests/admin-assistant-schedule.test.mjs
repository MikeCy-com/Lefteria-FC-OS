import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {academyCoachWeek} from '../src/lib/admin/academy-schedule.ts';
import {
  assistantScheduleIntents,promptChoice,promptGroup,scheduleHints,scheduleGroups,matchCatalog,
  cancellationChoices,scheduleReview,scheduleCheckLink,executeSchedule
} from '../src/lib/admin/assistant-schedule.ts';

const academy='lefteria_fc_academy',team='lefteria_fc',day='2099-03-01';
const user={id:'a',role:'manager',permissions:['academy:*','teams:*','training:*'],organizations:[{id:academy},{id:team}]};
const coach={...user,role:'coach',permissions:['training:read_assigned','training:write_assigned']};
const group={id:'u12',owner:academy,name:'U12'};
const signal=new AbortController().signal;
const uuid=n=>'00000000-0000-4000-8000-'+String(n).padStart(12,'0');
const plan=(n=1)=>({id:uuid(n),organization_id:academy,group_id:group.id,day,start_time:n===1?'17:00':'18:00',
  duration_minutes:60,title:'Test',location:'A',notes:'',version:1,status:'draft'});
const pub=row=>({id:row.id,event_id:'os-training-'+row.id,published_version:row.version,is_cancelled:false,cancel_reason:null});
const reason='Ακατάλληλος αγωνιστικός χώρος';
const cancel=(plans=[plan()])=>scheduleReview(user,group,day,{intent:'cancel',plans,reason});
const match=catalog=>({intent:'match',catalog,time:'17:00',opponent:uuid(11),field:uuid(12),home:true,type:'friendly'});
const base='/api/admin/academy/training/plans/';
function stub(t){
  const host={id:group.id,name:group.name,kind:'academy_group',active_players:4};
  const item={organization_id:academy,scope_id:'s',is_active:true};
  const directory={
    organization_id:academy,groups:[{id:group.id,scope_id:'s',location_id:'l'}],
    scopes:[{id:'s',organization_id:academy,can_write_catalog:false}],
    locations:[{id:'l',can_manage:true}],opponents:[{...item,id:uuid(11),name:'Test FC'}],
    playing_fields:[{...item,id:uuid(12),name:'Field A'},{...item,id:uuid(13),name:'Other',scope_id:'t'}],
    match_drafts:[]
  };
  const ctx={session:user,hosts:[host],plans:[plan()],directory,posts:[],gets:[],publicationRows:null};
  t.mock.method(globalThis,'fetch',async(path,options)=>{
    assert.match(path,/^\/api\/admin\//);
    assert.equal(options.credentials,'same-origin');
    assert.equal(options.cache,'no-store');
    if(options.method==='POST'){
      assert.equal(options.headers['X-Lefteria-Admin'],'1');
      const body=JSON.parse(options.body);
      ctx.posts.push({path,body});
      if(ctx.write)return ctx.write(path,body);
      if(path.includes('/cancel?')){
        const row=ctx.plans.find(item=>path.includes('/'+item.id+'/'));
        return Response.json({id:row.id,organization_id:academy,event_id:'os-training-'+row.id,
          published_version:row.version,cancelled:true,cancel_reason:body.reason,notifications_sent:false});
      }
      if(path.startsWith(base))return Response.json({...plan(),...body});
      const saved={id:uuid(20),organization_id:ctx.directory.organization_id,kind:'match_draft'};
      ctx.directory.match_drafts.push({...body.data,...saved,status:'draft',
        academy_group_id:body.data.group_id,academy_location_id:body.data.location_id,
        club_team_id:ctx.directory.scopes[0].team_id});
      return Response.json(saved);
    }
    ctx.gets.push(path);
    if(path==='/api/admin/auth/me')return Response.json({user:ctx.session});
    const url=new URL(path,'https://synthetic.invalid');
    const owner=url.searchParams.get('organization_id');
    if(url.pathname.endsWith('/audiences')||url.pathname.endsWith('/assigned-groups'))
      return Response.json({organization_id:owner,ready:true,groups:owner===academy?ctx.hosts:[{id:'first',kind:'team',name:'First'}]});
    if(url.pathname.endsWith('/territories'))return Response.json(ctx.directory);
    const envelope={group_id:group.id,organization_id:owner,from:day,to:day};
    if(url.pathname===base)return Response.json({...envelope,plans:ctx.plans,total:ctx.plans.length});
    if(url.pathname===base+'publications')return Response.json({...envelope,publications:ctx.publicationRows??ctx.plans.map(pub)});
    throw Error('Unexpected request');
  });
  return ctx;
}

test('actions are limited to existing roles, owner grants and permissions',async t=>{
  const ctx=stub(t);
  assert.deepEqual(assistantScheduleIntents(user),['match','cancel','training']);
  assert.deepEqual(assistantScheduleIntents({...user,organizations:[{id:team}]}),['match']);
  assert.deepEqual(assistantScheduleIntents(coach),['training']);
  assert.deepEqual(assistantScheduleIntents({...user,permissions:['teams:read','academy:read','training:read']}),[]);
  assert.deepEqual(assistantScheduleIntents({...user,organizations:[]}),[]);
  for(const role of ['editor','marketing','accountant','cashier','matchday_editor','unknown'])
    assert.deepEqual(assistantScheduleIntents({...user,role,permissions:['*:*']}),[]);
  assert.deepEqual(await scheduleGroups(coach,'cancel',signal),[]);
  assert.equal(ctx.gets.length,0);
  assert.throws(()=>scheduleReview(coach,group,day,{intent:'cancel',reason,plans:[plan()]}));
  assert.deepEqual(await scheduleGroups(coach,'training',signal),[group]);
  assert.match(ctx.gets[0],/assigned-groups/);
});

test('local interpretation uses Cyprus dates, exact words and no ambiguous target',()=>{
  const now=new Date('2026-03-31T21:15:00Z');
  assert.equal(scheduleHints('Cancel today’s training',now).day,'2026-04-01');
  assert.equal(scheduleHints('Ακύρωσε τη σημερινή προπόνηση',now).day,'2026-04-01');
  assert.equal(scheduleHints('Προπόνηση αύριο στις 9:05',now).day,'2026-04-02');
  assert.equal(scheduleHints('Προπόνηση αύριο στις 9:05',now).time,'09:05');
  assert.equal(scheduleHints('Training at 6pm',now).time,'18:00');
  assert.equal(scheduleHints('12:15 am',now).time,'00:15');
  assert.equal(scheduleHints('today or tomorrow',now).day,'');
  assert.equal(scheduleHints('31/02/2026 at 17:00 or 18:00',now).time,'');
  assert.equal(scheduleHints('31/02/2026',now).day,'');
  assert.equal(promptChoice('Cancel U12 training',[group]),group);
  assert.equal(promptChoice('Cancel U120 training',[group]),undefined);
  assert.equal(promptChoice('U12',[group,{...group,id:'other'}]),undefined);
  assert.equal(promptGroup('Ακύρωσε τη σημερινή προπόνηση Κ12',[group]),group);
  assert.equal(promptGroup('U12 and U13',[group]),undefined);
  assert.equal(promptGroup('Κ12',[group,{...group,id:'other',name:'U12 B'}]),undefined);
  assert.equal(promptGroup('U12',[group,{...group,id:'other',name:'U12 B'}]),undefined);
});

test('an explicit age suffix must match the selected group across Greek and English',()=>{
  const a={...group,name:'Κ12 Α'},b={...group,id:'b',name:'U12 B'};
  assert.equal(promptGroup('Cancel training for U12 A today',[b]),undefined);
  assert.equal(promptGroup('Ακύρωσε την προπόνηση Κ12 Β',[a]),undefined);
  assert.equal(promptGroup('Cancel U12A today',[group]),undefined);
  assert.equal(promptGroup('Cancel training for U12 A today Κ12',[a,b]),a);
  assert.equal(promptGroup('Ακύρωσε τη σημερινή προπόνηση Κ12 Β',[a,b]),b);
  assert.equal(promptGroup('U12 A and U12 B',[a,b]),undefined);
});

test('an explicit host limits directory reads and cannot be changed during review or confirmation',async t=>{
  const ctx=stub(t);
  const first=await scheduleGroups(user,'match',signal,team);
  assert.deepEqual(first,[{id:'first',owner:team,name:'First'}]);
  assert.deepEqual(ctx.gets,['/api/admin/football/audiences?organization_id='+team]);
  assert.deepEqual(await scheduleGroups(coach,'training',signal,team),[]);
  assert.throws(()=>scheduleReview(user,group,day,{intent:'cancel',reason,plans:[plan()]},team),{denied:true});
  await assert.rejects(executeSchedule({...cancel(),owner:team},signal),{denied:true});
  assert.equal(ctx.posts.length,0);
});

test('match requires current site and active same-scope opponent and field, and creates only one private draft',async t=>{
  const ctx=stub(t);
  const catalog=await matchCatalog(group,signal);
  assert.deepEqual(catalog.fields,[{id:uuid(12),name:'Field A'}]);
  const review=scheduleReview(user,group,day,match(catalog));
  assert.equal(ctx.posts.length,0);
  const write=executeSchedule(review,signal);
  await assert.rejects(executeSchedule(review,signal));
  await write;
  assert.equal(ctx.posts.length,1);
  const {path,body}=ctx.posts[0];
  assert.equal(path,'/api/admin/football/territories?organization_id='+academy);
  assert.equal(body.kind,'match_draft');
  assert.equal(body.data.group_id,group.id);
  assert.equal(body.data.location_id,'l');
  assert.equal(body.data.scope_id,'s');
});

test('changed match assignment, deactivated opponents and collisions stop writes',async t=>{
  const ctx=stub(t);
  const catalog=await matchCatalog(group,signal);
  const run=()=>executeSchedule(scheduleReview(user,group,day,match(catalog)),signal);
  ctx.directory.locations[0].can_manage=false;
  await assert.rejects(run());
  ctx.directory.locations[0].can_manage=true;
  ctx.directory.opponents[0].is_active=false;
  await assert.rejects(run());
  ctx.directory.opponents[0].is_active=true;
  ctx.directory.match_drafts.push({id:'m',scope_id:'s',organization_id:academy,academy_group_id:group.id,match_date:day,kickoff_local:'17:00'});
  await assert.rejects(run());
  assert.equal(ctx.posts.length,0);
});

test('First Team match uses only its writable team scope and omits Academy identifiers',async t=>{
  const ctx=stub(t);
  const first={id:'first',owner:team,name:'First'};
  ctx.directory.organization_id=team;
  ctx.directory.scopes=[{id:'s',team_id:first.id,organization_id:team,can_write_catalog:true}];
  for(const entry of [...ctx.directory.opponents,...ctx.directory.playing_fields])entry.organization_id=team;
  const catalog=await matchCatalog(first,signal);
  await executeSchedule(scheduleReview(user,first,day,match(catalog),team),signal);
  assert.equal(ctx.gets.some(path=>path.includes(academy)),false);
  assert.equal(ctx.posts.length,1);
  assert.equal(ctx.posts[0].path,'/api/admin/football/territories?organization_id='+team);
  assert.equal(ctx.posts[0].body.data.scope_id,'s');
  assert.ok(!('group_id' in ctx.posts[0].body.data));
  assert.ok(!('location_id' in ctx.posts[0].body.data));
  ctx.directory.scopes[0].can_write_catalog=false;
  await assert.rejects(matchCatalog(first,signal));
});

test('a malformed match id or missing scoped readback cannot produce a success message',async t=>{
  const ctx=stub(t);
  const catalog=await matchCatalog(group,signal);
  for(const id of ['wrong',uuid(20)]){
    ctx.write=()=>Response.json({kind:'match_draft',organization_id:academy,id});
    const review=scheduleReview(user,group,day,match(catalog));
    await assert.rejects(executeSchedule(review,signal),{uncertain:true});
    assert.equal(scheduleCheckLink(review).href,'/admin/groups?organization_id='+academy+'&group_id=u12');
  }
  assert.equal(scheduleCheckLink(cancel()).href,'/admin/schedule?group_id=u12&view=plans');
  assert.equal(ctx.posts.length,2);
});

test('only native current publications are cancellable, with exact versions and a reason',async t=>{
  const ctx=stub(t);
  ctx.publicationRows=[];
  assert.deepEqual(await cancellationChoices(group,day,signal),[]);
  ctx.publicationRows=[{...pub(plan()),is_cancelled:true,cancel_reason:reason}];
  assert.deepEqual(await cancellationChoices(group,day,signal),[]);
  ctx.publicationRows=[{...pub(plan()),event_id:'imported'}];
  await assert.rejects(cancellationChoices(group,day,signal));
  ctx.publicationRows=null;
  assert.throws(()=>scheduleReview(user,group,day,{intent:'cancel',reason:'short',plans:[plan()]}));
  assert.throws(()=>cancel([plan(),plan()]));
  const review=cancel(await cancellationChoices(group,day,signal));
  assert.equal(ctx.posts.length,0);
  await executeSchedule(review,signal);
  assert.deepEqual(ctx.posts,[{path:base+plan().id+'/cancel?organization_id='+academy,
    body:{expected_version:1,reason,confirm_cancellation:true}}]);
});

test('stale versions, date changes, withdrawn group, actor changes and aborted work block cancellation',async t=>{
  const ctx=stub(t);
  const run=()=>executeSchedule(cancel(),signal);
  ctx.plans[0].version=2;
  await assert.rejects(run());
  ctx.plans[0]={...plan(),day:'2099-03-02'};
  await assert.rejects(run());
  ctx.plans=[plan()];ctx.hosts=[];
  await assert.rejects(run());
  ctx.session={...user,id:'other'};
  await assert.rejects(run(),{denied:true});
  await assert.rejects(executeSchedule(cancel(),AbortSignal.abort()));
  assert.equal(ctx.posts.length,0);
});

test('a conflict reports confirmed partial progress, stops the batch and blocks replay',async t=>{
  const ctx=stub(t);
  ctx.plans=[plan(),plan(2),{...plan(3),start_time:'19:00'}];
  ctx.write=()=>ctx.posts.length===1?Response.json({...pub(plan()),organization_id:academy,cancelled:true,
    cancel_reason:reason,notifications_sent:false}):new Response(null,{status:409});
  const review=cancel(ctx.plans);
  await assert.rejects(executeSchedule(review,signal),{completed:1,uncertain:false});
  await assert.rejects(executeSchedule(review,signal));
  assert.equal(ctx.posts.length,2);
});

test('unverified responses are not reported as success or automatically retried',async t=>{
  const ctx=stub(t);
  ctx.write=()=>Response.json({cancelled:true});
  await assert.rejects(executeSchedule(cancel(),signal),{completed:0,uncertain:true});
  assert.equal(ctx.posts.length,1);
});

test('assigned coach saves an Academy training draft with no approval, publication or notifications',async t=>{
  const ctx=stub(t);
  ctx.session=coach;
  const review=scheduleReview(coach,group,academyCoachWeek().end,{intent:'training',title:'Test',time:'17:00',location:'A',minutes:60});
  await executeSchedule(review,signal);
  assert.equal(ctx.posts.length,1);
  assert.equal(ctx.posts[0].path,base+'?organization_id='+academy);
  assert.equal(ctx.posts[0].body.expected_version,0);
  assert.equal(ctx.posts[0].body.archive,false);
  assert.equal(ctx.posts[0].body.group_id,group.id);
});

test('coach review and confirmation enforce the same rolling Cyprus week as the training API',async t=>{
  const ctx=stub(t);
  ctx.session=coach;
  const form={intent:'training',title:'Test',time:'17:00',location:'A',minutes:60};
  const week=academyCoachWeek();
  const next=new Date(week.end);next.setUTCDate(next.getUTCDate()+1);
  const outside=next.toISOString().slice(0,10);
  assert.throws(()=>scheduleReview(coach,group,outside,form),/επταήμερο/);
  assert.equal(scheduleReview(user,group,outside,form).day,outside);
  const review=scheduleReview(coach,group,week.start,form);
  await assert.rejects(executeSchedule({...review,day:outside,form:{...review.form,day:outside}},signal),/επταήμερο/);
  assert.equal(ctx.posts.length,0);
});

test('the panel separates preview and confirmation and prevents dismissal during execution',()=>{
  const panel=readFileSync(new URL('../src/lib/admin/AdminAssistantSchedule.svelte',import.meta.url),'utf8');
  assert.deepEqual(compile(panel,{generate:'client'}).warnings,[]);
  for(const id of ['assistant-review','assistant-confirm','assistant-ack','assistant-dismiss'])
    assert.ok(panel.includes('data-testid="'+id+'"'));
  assert.match(panel,/disabled=\{busy\} onclick=\{onDismiss\}/);
  assert.match(panel,/min=\{week.start\} max=\{lastDay\}/);
  assert.match(panel,/if\(busy\)navigation\.cancel\(\)/);
});
