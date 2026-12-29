import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';
import { websiteHealth, mediaCheckLimit } from '../src/lib/admin/website-health.ts';

const club='lefteria_fc', academy='lefteria_fc_academy';
const origin='https://fixture.invalid';
const path='/api/media/12345678-1234-1234-1234-123456789abc/large';
const season={organization_id:club,id:'current',name:'Current',is_current:true,is_archived:false,
  start_date:'2026-07-01',end_date:'2027-06-30',competitions:['Cup']};
const game={id:'match',organization_id:club,status:'Scheduled',match_date:'2026-12-27',
  match_time:'14:30',kickoff_at:'2026-12-27T12:30:00Z',home_team:'Team',away_team:'Other'};
const source={organization_id:club,time_zone:'Asia/Nicosia',generated_at:'2026-12-27T22:30:00Z',
  modules:['season','fixture'].map(id=>({organization_id:club,id,status:'ready',quarantined_count:0})),
  seasons:[season],fixtures:[game]};
const page=(slug,params={})=>({slug,organization_id:club,published_at:'2026-12-15T12:00:00Z',
  published:{title:slug,blocks:[],...params}});
const image=url=>({type:'image',url,text:'Title'});
const window={starts_on:'2026-12-01',ends_on:'2026-12-27'};
const run=async (records=[],data=source,head=()=>new Response(null,{status:200,headers:{'content-type':'image/jpeg'}}))=>{
  const requests=[];
  const report=await websiteHealth(club,records,new AbortController().signal,origin,async input=>{
    const request=new Request(input);
    requests.push(request);
    if(request.method==='GET'){
      assert.equal(request.url,origin+'/api/public/sections?organization_id='+club);
      return data ? Response.json(data) : Response.json({code:'unavailable'},{status:503});
    }
    return head(request);
  });
  return {report,requests};
};

test('season and overdue fixtures use the scoped public snapshot, without guessing scores or ambiguous kickoffs',async()=>{
  const {report}=await run([],{...source,fixtures:[game,{...game,id:'live',status:'Live'},
    {...game,id:'done',status:'Completed'},{...game,id:'missing',kickoff_at:null,match_date:'2026-12-28'}]});
  assert.equal(report.today,'2026-12-28');
  assert.equal(report.fixtures.count,1);
  assert.equal(report.fixtures.uncertain,1);
  assert.deepEqual(report.season,{label:'Current',notes:[]});
  assert.equal((await run([],{...source,seasons:[]})).report.season.notes.length,1);
  assert.equal((await run([],{...source,seasons:[season,{...season,id:'duplicate'}]})).report.season.notes.length,1);
  assert.equal((await run([],{...source,seasons:[{...season,competitions:[],end_date:null}]})).report.season.notes.length,2);
});

test('outages, incomplete modules, cross-owner payloads and absent clocks cannot assert missing or elapsed records',async()=>{
  for(const feed of [null,{...source,organization_id:academy},{...source,modules:[]},
    {...source,modules:source.modules.map(item=>({...item,status:'partial'}))},
    {...source,seasons:[{...season,organization_id:academy}],fixtures:[{...game,organization_id:academy}]}]){
    const {report}=await run([],feed);
    assert.equal(report.fixtures,null);
    assert.equal(report.season,null);
  }
  const {report}=await run([page('homepage-hero-first-team',{hero_window:window})],{...source,time_zone:'UTC'});
  assert.equal(report.today,null);
  assert.equal(report.fixtures,null);
  assert.deepEqual(report.expired,[]);
});

test('campaign end days are inclusive in Cyprus, scoped to approved hero and shop revisions', async()=>{
  const records=[page('homepage-hero-first-team',{hero_window:window}),
    page('canonical-home-sections',{native_sections:{shop_window:window}}),
    page('draft-only',{hero_window:window,blocks:[image(path)]}),
    {...page('homepage-hero-academy',{hero_window:window,blocks:[image(path)]}),organization_id:academy},
    {...page('homepage-hero-first-team'),published:null,draft:{hero_window:window,blocks:[image(path)]}}];
  records[2].published_at=null;
  const {report,requests}=await run(records);
  assert.equal(requests.length,1);
  assert.equal(report.pages,2);
  assert.match(report.media[0].reason,/κεντρική εικόνα/);
  assert.deepEqual(report.expired.map(issue=>issue.slug),['homepage-hero-first-team','canonical-home-sections']);
  assert.deepEqual((await run(records,{...source,generated_at:'2026-12-27T21:59:59Z'})).report.expired,[]);
});

test('only approved anonymous media targets receive bounded HEADs and unavailability is distinguished from 404',async()=>{
  const urls=[path,path,'/api/uploads/gallery/photo.jpg',null,'https://cdn.invalid/file.jpg',
    '//bad.invalid/image.jpg','/admin/accounts','/api/uploads/avatars/private.jpg',
    '/api/uploads/news/../../secret.jpg','/api/media/bad/large','/api/uploads/gallery/file.jpg?private=true'];
  const {report,requests}=await run([page('about',{blocks:urls.map(image)})],source,
    request=>new Response(null,{status:request.url.endsWith('/large')?404:503}));
  const reads=requests.filter(request=>request.method==='HEAD');
  assert.deepEqual(reads.map(request=>request.url),[origin+path,origin+'/api/uploads/gallery/photo.jpg']);
  for(const request of requests){
    assert.equal(request.mode,'same-origin');
    assert.equal(request.redirect,'error');
    assert.equal(request.credentials,'omit');
    assert.equal(request.cache,'no-store');
  }
  assert.equal(report.checked,1);
  assert.equal(report.uncertain,1);
  assert.ok(report.media.filter(issue=>issue.reason.includes('Δεν επιστρέφει')).length===2);
  assert.ok(report.media.some(issue=>issue.reason.includes('Λείπει έγκυρη')));
  const many=Array.from({length:25},(_,i)=>image('/api/uploads/news/picture-'+i+'.jpg'));
  const limited=await run([page('many',{blocks:many})]);
  assert.equal(limited.requests.length,mediaCheckLimit+1);
  assert.equal(limited.report.skipped,25-mediaCheckLimit);
});

test('website console confines the check to authorized editors and preserves the existing draft guard',()=>{
  const file=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
  const panel=file('lib/admin/WebsiteHealth.svelte');
  const editor=file('routes/admin/website-pages/+page.svelte');
  assert.doesNotThrow(()=>compile(panel,{filename:'WebsiteHealth.svelte',generate:'server'}));
  assert.match(editor,/onOpen=\{canWrite && !saving \? openPage : undefined\}/);
  assert.match(panel,/news:read/);
  assert.match(panel,/news:write/);
  assert.match(panel,/teams:read/);
  assert.match(panel,/academy:read/);
  assert.match(panel,/adminSectionsFor\(user\)/);
  assert.match(panel,/controller\.abort\(\)/);
  assert.match(panel,/report\?\.owner === organization/);
});
