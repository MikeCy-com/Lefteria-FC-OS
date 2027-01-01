import test from 'node:test';
import assert from 'node:assert/strict';
import {engineeringBoard,engineeringInspection,engineeringChecks,mainCommitLink,pullLink,checkLink,checksSummary,engineeringTriage,engineeringSourceLink,engineeringSourceCommand,engineeringSourceExcerpt,engineeringSourceReadable,engineeringDiagnosticCommand,engineeringDiagnostic,engineeringDiagnosticHints,engineeringJobLink,engineeringRepairFindings,engineeringRepairAllowed,engineeringRepairCommand,engineeringRepairDraft,engineeringPatchBundle} from '../src/lib/admin/zev-engineering.ts';
const id='11111111-2222-4333-8444-555555555555',at='2026-12-31T12:00:00Z',sha='a'.repeat(40);
const checks=()=>({total:4,observed:4,success:1,failure:1,pending:1,other:1});
const pull=()=>({number:1078,title:'Synthetic PR',head_sha:sha,draft:true,created_at:at,updated_at:at,checks:checks()});
const result=()=>({id,state:'completed',requested_at:at,finished_at:at,main_sha:sha,pulls:[pull()]});
test('engineering validates exact SHA, bounded checks and explicit unknown state',()=>{
  assert.ok(engineeringInspection(result()));
  assert.ok(engineeringChecks({total:0,observed:0,success:0,failure:0,pending:0,other:0}));
  assert.match(checksSummary(null),/δεν επιβεβαιώθηκαν/);
  const partial={total:21,observed:20,success:20,failure:0,pending:0,other:0};
  assert.ok(engineeringChecks(partial));assert.match(checksSummary(partial),/Μερική εικόνα/);
  for(const mutate of [r=>r.main_sha='main',r=>r.pulls[0].head_sha='https://example.invalid',
    r=>r.pulls[0].checks.success=5,r=>r.pulls[0].checks.total=6,r=>r.pulls[0].body='unexpected',
    r=>r.pulls.push(pull()),r=>r.pulls[0].updated_at='2025-01-01',r=>r.state='reserved']){
    const r=result();mutate(r);assert.equal(engineeringInspection(r),null);
  }
  assert.ok(engineeringInspection({...result(),pulls:[{...pull(),checks:null}]}));
});
test('history and links are fixed to authorized repository and exact identifiers',()=>{
  assert.ok(engineeringBoard({enabled:false,total:1,inspections:[result()],source_enabled:false,diagnostics_enabled:false,ai_review_enabled:false,repair_enabled:false}));
  assert.equal(engineeringBoard({enabled:true,total:2,inspections:[result(),result()],source_enabled:false,diagnostics_enabled:false,ai_review_enabled:false,repair_enabled:false}),null);
  assert.equal(mainCommitLink(sha),'https://github.com/MikeCy-com/Lefteria-FC-OS/commit/'+sha);
  assert.equal(checkLink(sha),'https://github.com/MikeCy-com/Lefteria-FC-OS/commit/'+sha+'/checks');
  assert.equal(pullLink(1078),'https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1078');
  assert.equal(pullLink('1078'),null);assert.equal(mainCommitLink('main'),null);assert.equal(checkLink('../main'),null);
});

test('triage treats failures, incomplete evidence and release review distinctly',()=>{
  const counts=(success,failure,pending,other,total=success+failure+pending+other)=>({
    total,observed:success+failure+pending+other,success,failure,pending,other});
  const classify=(checks,draft=false)=>engineeringTriage({checks,draft}).kind;
  assert.equal(classify(null),'unknown');
  assert.equal(classify(counts(0,0,0,0)),'unknown');
  assert.equal(classify(counts(5,1,1,13,25),true),'failed');
  assert.equal(classify(counts(20,0,0,0,25)),'partial');
  assert.equal(classify(counts(1,0,1,0)),'pending');
  assert.equal(classify(counts(1,0,0,1)),'other');
  assert.equal(classify(counts(2,0,0,0),true),'draft');
  assert.equal(classify(counts(2,0,0,0)),'review');
  assert.equal(classify(counts(21,0,0,0)),'unknown');
  assert.match(engineeringTriage({checks:counts(2,0,0,0),draft:false}).next,/δεν επιτρέπει merge/);
});

test('failure evidence is exact, bounded and only links to safe relative paths on the observed SHA',()=>{
  const location={path:'backend/Foo.cs',start_line:12,end_line:13,level:'failure'};
  const detail={check_id:'9223372036854775807',name:'Build',conclusion:'failure',locations:[location]};
  const full={...checks(),failure_details:[detail]};
  assert.ok(engineeringChecks(full));
  assert.ok(engineeringChecks({...checks(),failure_details:null}));
  assert.ok(engineeringChecks({...checks(),failure_details:[{...detail,locations:null}]}));
  assert.equal(engineeringSourceLink(sha,location),'https://github.com/MikeCy-com/Lefteria-FC-OS/blob/'+sha+'/backend/Foo.cs#L12-L13');
  for(const path of ['../secret','/absolute','backend//file','backend/./file','backend/../file','https://foreign.test/file','backend/%2e%2e/file']){
    const bad={...location,path};
    assert.equal(engineeringSourceLink(sha,bad),null);
    assert.equal(engineeringChecks({...full,failure_details:[{...detail,locations:[bad]}]}),null);
  }
  assert.equal(engineeringSourceLink('main',location),null);
  assert.equal(engineeringChecks({...full,failure_details:[]}),null);
  assert.equal(engineeringChecks({...full,failure_details:[{...detail,check_id:'9223372036854775808'}]}),null);
  assert.equal(engineeringChecks({...full,failure_details:[{...detail,conclusion:'success'}]}),null);
  assert.equal(engineeringChecks({...full,failure_details:[{...detail,locations:[location,location]}]}),null);
  assert.equal(engineeringChecks({...full,failure_details:[{...detail,message:'unexpected'}]}),null);
});

test('source preview uses only observed locations, exact commits and bounded inert text',()=>{
  const location={path:'backend/src/Foo.cs',start_line:12,end_line:13,level:'failure'};
  const detail={check_id:'2',name:'Build',conclusion:'failure',locations:[location]};
  const p={...pull(),checks:{...checks(),failure_details:[detail]}};
  const receipt={...result(),pulls:[p]};
  assert.deepEqual(engineeringSourceCommand(receipt,p,detail,0),{inspection_id:id,pull_number:1078,check_id:'2',location_index:0});
  assert.equal(engineeringSourceCommand(receipt,{...p,head_sha:'b'.repeat(40)},detail,0),null);
  assert.equal(engineeringSourceCommand(receipt,p,{...detail,check_id:'3'},0),null);
  assert.equal(engineeringSourceCommand(receipt,p,detail,1),null);
  for(const path of ['backend/src/.env.ts','frontend/src/Secret.ts','backend/src/../Other.cs','backend/src/config.json','docs/Foo.cs','backend/src/AuthToken.cs']){
    assert.equal(engineeringSourceReadable(path),false);
  }
  const excerpt={head_sha:sha,path:location.path,start_line:2,lines:Array.from({length:15},(_,i)=>'line '+i)};
  assert.ok(engineeringSourceExcerpt(excerpt,sha,location));
  for(const bad of [{...excerpt,head_sha:'b'.repeat(40)},{...excerpt,path:'backend/src/Other.cs'},
    {...excerpt,start_line:3},{...excerpt,lines:['x']},{...excerpt,lines:Array(32).fill('x')},
    {...excerpt,lines:Array(15).fill('x'.repeat(501))},{...excerpt,lines:Array(15).fill('x\u202e')}]){
    assert.equal(engineeringSourceExcerpt(bad,sha,location),null);
  }
  assert.equal(engineeringBoard({enabled:false,total:0,inspections:[],source_enabled:true,diagnostics_enabled:false,ai_review_enabled:false,repair_enabled:false}),null);
});

test('CI diagnostics bind to recorded failed checks and reject mismatched or unsafe evidence',()=>{
  const failure={check_id:'2',name:'Build',conclusion:'failure',locations:null};
  const p={...pull(),checks:{...checks(),failure_details:[failure]}};
  const receipt={...result(),pulls:[p]};
  assert.deepEqual(engineeringDiagnosticCommand(receipt,p,failure),{inspection_id:id,pull_number:1078,check_id:'2',ai_review:false});
  assert.equal(engineeringDiagnosticCommand(receipt,p,{...failure,check_id:'3'}),null);
  assert.equal(engineeringDiagnosticCommand(receipt,p,{...failure,conclusion:'timed_out'}),null);
  const d={head_sha:sha,check_id:'2',run_id:'30',job_id:'40',job_name:'Build',conclusion:'failure',
    failed_steps:[{number:8,name:'Build tests',conclusion:'failure'}],steps_truncated:false,error_codes:['CS0712','TS2322'],analysis_mode:'local',priority_code:null};
  assert.ok(engineeringDiagnostic(d,sha,failure));
  assert.deepEqual(engineeringDiagnosticCommand(receipt,p,failure,true),{inspection_id:id,pull_number:1078,check_id:'2',ai_review:true});
  assert.equal(engineeringRepairFindings(d)[0].code,'CS0712');
  assert.match(engineeringRepairFindings(d)[0].cause,/στατικής/);
  const ranked={...d,analysis_mode:'ai_prioritized',priority_code:'TS2322'};
  assert.ok(engineeringDiagnostic(ranked,sha,failure));
  assert.equal(engineeringRepairFindings(ranked)[0].code,'TS2322');
  assert.equal(engineeringRepairFindings(ranked)[0].prioritized,true);
  assert.ok(engineeringDiagnostic({...d,analysis_mode:'ai_inconclusive'},sha,failure));
  assert.ok(engineeringDiagnostic({...d,analysis_mode:'ai_unavailable'},sha,failure));
  assert.equal(engineeringDiagnostic({...ranked,priority_code:'CS9999'},sha,failure),null);
  assert.equal(engineeringDiagnostic({...ranked,error_codes:['TS2322']},sha,failure),null);
  assert.equal(engineeringDiagnostic({...d,priority_code:'CS0712'},sha,failure),null);
  assert.equal(engineeringRepairFindings({...d,error_codes:['CS9999']})[0].known,false);
  assert.deepEqual(engineeringRepairFindings({...d,error_codes:null}),[]);
  assert.ok(engineeringDiagnostic({...d,error_codes:null},sha,failure));
  assert.equal(engineeringJobLink('30','40'),'https://github.com/MikeCy-com/Lefteria-FC-OS/actions/runs/30/job/40');
  assert.equal(engineeringJobLink('../30','40'),null);
  assert.equal(engineeringDiagnosticHints(d.error_codes).length,2);
  assert.deepEqual(engineeringDiagnosticHints(null),[]);
  for(const bad of [{...d,head_sha:'b'.repeat(40)},{...d,job_id:'../40'},{...d,check_id:'3'},
    {...d,conclusion:'success'},{...d,error_codes:['arbitrary message']},{...d,error_codes:['CS0712','CS0712']},
    {...d,job_name:'x\u202e'},{...d,steps_truncated:true},{...d,failed_steps:[...d.failed_steps,...d.failed_steps]},
    {...d,log:'untrusted raw output'}])assert.equal(engineeringDiagnostic(bad,sha,failure),null);
  assert.equal(engineeringBoard({enabled:false,total:0,inspections:[],source_enabled:false,diagnostics_enabled:true,ai_review_enabled:false,repair_enabled:false}),null);
});

test('AI repair drafts require consent, exact observed failure range and bounded replacement',()=>{
  const location={path:'backend/src/Foo.cs',start_line:12,end_line:13,level:'failure'};
  const detail={check_id:'2',name:'Build',conclusion:'failure',locations:[location]};
  const p={...pull(),checks:{...checks(),failure_details:[detail]}};
  const receipt={...result(),pulls:[p]};
  assert.equal(engineeringRepairCommand(receipt,p,detail,0,false),null);
  assert.deepEqual(engineeringRepairCommand(receipt,p,detail,0,true),{inspection_id:id,pull_number:1078,check_id:'2',location_index:0,consent:true});
  assert.equal(engineeringRepairCommand(receipt,p,detail,1,true),null);
  assert.equal(engineeringRepairCommand(receipt,p,{...detail,conclusion:'timed_out'},0,true),null);
  for(const path of ['backend/src/Auth/Foo.cs','backend/src/Payment.cs','frontend/src/lib/api/schema.ts','backend/src/ZevFoo.cs','frontend/src/../Other.ts']){
    assert.equal(engineeringRepairAllowed({...location,path}),false);
  }
  assert.equal(engineeringRepairAllowed({...location,end_line:17}),false);
  const draft={head_sha:sha,check_id:'2',path:location.path,start_line:12,original_lines:['old','line'],
    replacement_lines:['new line'],error_codes:['CS0712'],state:'proposal',reason:'Use instance type.'};
  assert.ok(engineeringRepairDraft(draft,sha,detail,location));
  assert.ok(engineeringRepairDraft({...draft,state:'inconclusive',replacement_lines:[]},sha,detail,location));
  for(const bad of [{...draft,head_sha:'b'.repeat(40)},{...draft,start_line:13},{...draft,path:'backend/src/Other.cs'},
    {...draft,original_lines:['old']},{...draft,replacement_lines:['old','line']},{...draft,replacement_lines:[]},
    {...draft,replacement_lines:Array(11).fill('new')},{...draft,replacement_lines:['a\nb']},
    {...draft,replacement_lines:['password = "example"']},{...draft,error_codes:['TS2322']},
    {...draft,error_codes:['CS9999']},{...draft,error_codes:['CS0712','CS0712']},{...draft,state:'inconclusive'},
    {...draft,reason:''},{...draft,approved:true}])assert.equal(engineeringRepairDraft(bad,sha,detail,location),null);
  assert.equal(engineeringBoard({enabled:true,total:0,inspections:[],source_enabled:false,diagnostics_enabled:false,ai_review_enabled:false,repair_enabled:true}),null);
  const local={enabled:true,total:0,inspections:[],source_enabled:true,diagnostics_enabled:true,ai_review_enabled:false,repair_enabled:true,repair_provider:'local'};
  assert.equal(engineeringBoard(local).repair_provider,'local');
  assert.equal(engineeringBoard({...local,repair_enabled:false}),null);
  assert.equal(engineeringBoard({...local,repair_provider:'unknown'}),null);
});

test('patch bundle exports only verified proposal fields without approval authority',()=>{
  const location={path:'backend/src/Foo.cs',start_line:12,end_line:13,level:'failure'};
  const detail={check_id:'2',name:'Build',conclusion:'failure',locations:[location]};
  const draft={head_sha:sha,check_id:'2',path:location.path,start_line:12,original_lines:['old','line'],
    replacement_lines:['new line'],error_codes:['CS0712'],state:'proposal',reason:'Use instance type.'};
  const bundle=engineeringPatchBundle(draft,sha,detail,location);
  assert.deepEqual(bundle,{schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:sha,check_id:'2',path:location.path,
    start_line:12,original_lines:['old','line'],replacement_lines:['new line'],error_codes:['CS0712']});
  assert.equal(engineeringPatchBundle({...draft,state:'inconclusive',replacement_lines:[]},sha,detail,location),null);
  assert.equal(engineeringPatchBundle({...draft,approved:true},sha,detail,location),null);
  assert.equal(engineeringPatchBundle(draft,'b'.repeat(40),detail,location),null);
  draft.replacement_lines.push('changed later');
  assert.deepEqual(bundle.replacement_lines,['new line']);
});
