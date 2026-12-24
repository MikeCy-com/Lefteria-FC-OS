import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';
import {createMobileSessionStorage} from '../src/lib/mobile/session.ts';
import {readFanSocialPost,readFanSocialPage,readFanTarget,readFanSocialComment,readFanSocialMedia,fanSocialFileError,FAN_VIDEO_OUTPUT_BYTES,FAN_IMAGE_OUTPUT_BYTES} from '../src/lib/mobile/fan-social.ts';
import {selectFanRecordingType,startFanCapture} from '../src/lib/mobile/fan-media-capture.ts';
import {projectFanPublications} from '../src/lib/mobile/fan-club-publications.ts';
import {mixFanFeed} from '../src/lib/mobile/fan-social-feed.ts';

const id='11111111-1111-4111-8111-111111111111',other='22222222-2222-4222-8222-222222222222',videoId='33333333-3333-4333-8333-333333333333';
const time='2026-12-19T10:00:00Z';
const post=(changes={})=>({id,body:'Η στιγμή μας',tags:[],revision:1,created_at:time,changed_at:time,audience:'private',state:'draft',published_at:null,own:true,
  author:{member_id:id,handle:'lefteriafan',display_name:'Φίλαθλος',avatar_url:null},images:[],video:null,likes_count:0,comments_count:0,liked:false,...changes});
const video={id:videoId,state:'ready',mime_type:'video/mp4',duration_ms:2000,width:1280,height:720,bytes:1024};
const member=(changes={})=>({kind:'fan',id:other,handle:'friend',display_name:'Φίλος',bio:'',avatar_url:null,organization_id:null,member_id:other,relationship:'none',can_follow:true,can_message:false,...changes});

test('social reads retain private drafts for the owner and reject leaked unapproved or processing posts',()=>{
  assert.equal(readFanSocialPost(post()).audience,'private');
  for(const extra of [{own:false},{own:false,audience:'public',state:'pending'},
    {own:false,audience:'public',state:'published',video:{...video,state:'processing'}},
    {images:[1,1]},{revision:0},{video:{...video,bytes:FAN_VIDEO_OUTPUT_BYTES+1}},
    {video:{...video,duration_ms:60001}},{video:{...video,mime_type:'video/webm'}}])assert.throws(()=>readFanSocialPost(post(extra)));
  assert.equal(readFanSocialPost(post({own:false,state:'published',audience:'friends',video})).video.width,1280,'Lower-resolution real media is not relabeled or upscaled');
  assert.equal(readFanSocialPost(post({own:false,state:'pending',audience:'public'}),true).state,'pending','Explicit moderator decoder can read its queue');
  assert.throws(()=>readFanSocialPage({items:Array.from({length:31},()=>post()),next_offset:null}));
});

test('target and comment decoders reject hidden states and unsupported official targets',()=>{
  assert.equal(readFanTarget(member()).can_message,false);
  assert.equal(readFanTarget(member({kind:'player',id:'public-player',display_name:'Π'.repeat(200)})).display_name.length,200,'Published player names use the roster source bound');
  assert.throws(()=>readFanTarget(member({kind:'player',id:'public-player',display_name:'Π'.repeat(201)})));
  assert.throws(()=>readFanTarget(member({kind:'official',id:'private_academy_classroom'})));
  const comment={id,body:'Πάμε!',parent_id:null,author_name:'Φίλος',own:true,state:'pending',created_at:time};
  assert.equal(readFanSocialComment(comment).state,'pending');
  assert.throws(()=>readFanSocialComment({...comment,own:false}));
  assert.equal(readFanSocialComment({...comment,own:false},true).state,'pending');
  assert.throws(()=>readFanSocialComment({...comment,parent_id:'broken'}));
});

test('the media contract accepts supported file inputs and bounds decoded streaming output before buffering',async()=>{
  for(const type of ['video/mp4','video/webm','video/quicktime','image/jpeg','image/webp','image/png'])assert.equal(fanSocialFileError({type,size:1024}),null);
  assert.ok(fanSocialFileError({type:'video/mp4',size:50*1024*1024+1}));
  assert.ok(fanSocialFileError({type:'image/svg+xml',size:128}));
  assert.ok(fanSocialFileError({type:'video/webm',size:0}));
  const jpeg=new Uint8Array(20);jpeg[0]=255;jpeg[1]=216;
  assert.equal((await readFanSocialMedia(new Response(jpeg,{headers:{'content-type':'image/jpeg'}}),'image')).size,20);
  const mp4=new Uint8Array(20);mp4.set([102,116,121,112],4);
  assert.equal((await readFanSocialMedia(new Response(mp4,{headers:{'content-type':'video/mp4'}}),'video')).type,'video/mp4');
  await assert.rejects(readFanSocialMedia(new Response(mp4,{headers:{'content-type':'video/webm'}}),'video'));
  await assert.rejects(readFanSocialMedia(new Response(mp4,{headers:{'content-type':'video/mp4','content-length':String(FAN_VIDEO_OUTPUT_BYTES+1)}}),'video'));
  let cancelled=false;
  const oversized=new ReadableStream({pull(controller){controller.enqueue(new Uint8Array(FAN_IMAGE_OUTPUT_BYTES+1));},cancel(){cancelled=true;}});
  await assert.rejects(readFanSocialMedia(new Response(oversized,{headers:{'content-type':'image/jpeg'}}),'image'));
  assert.equal(cancelled,true,'An oversized streaming response must be cancelled');
  await assert.rejects(readFanSocialMedia(new Response(new Uint8Array(20),{headers:{'content-type':'video/mp4'}}),'video'));
});

function client(handler){
  const values=new Map([['mobile_token','fan-a']]);let role='fan';
  const storage=createMobileSessionStorage({getItem:key=>values.get(key)??null,setItem:(key,value)=>values.set(key,value),removeItem:key=>values.delete(key)});
  const controller=createMobileAuthController({baseUrl:'https://club.example',storage,fetch:async(input,init)=>{
    const request=new Request(input,init),url=new URL(request.url);
    if(url.pathname.endsWith('/auth/me'))return Response.json({id:values.get('mobile_token')==='fan-a'?id:other,role,available_roles:[role],current_role_available:true,phone:'+35799123456',name:'Φίλαθλος',platform:'Web/PWA',created_at:time});
    return handler(request,url);
  }});
  return {controller,values,setRole:value=>role=value};
}

test('social creation, explicit publication and raw video upload use actual versioned endpoints and receipts',async()=>{
  const requests=[];let version=1;
  const {controller}=client(async(request,url)=>{
    assert.equal(request.headers.get('authorization'),'Bearer fan-a');assert.equal(request.cache,'no-store');requests.push([request.method,url.pathname]);
    if(url.pathname.endsWith('/publication')){const body=await request.json();assert.deepEqual(body,{audience:'public',expected_version:version});return Response.json(post({audience:'public',state:'pending',revision:++version}));}
    if(url.pathname.includes('/video/')){assert.equal(request.headers.get('content-type'),'video/webm');assert.equal(url.searchParams.get('version'),String(version));assert.equal((await request.arrayBuffer()).byteLength,20);return Response.json(post({revision:++version,video:{...video,state:'quarantined',mime_type:null,width:null,height:null,duration_ms:null,bytes:null}}),{status:202});}
    const body=await request.json();assert.deepEqual(body,{body:'',expected_version:0});return Response.json(post({body:''}));
  });
  await controller.bootstrap();assert.equal((await controller.saveFanSocialPost(id,'',0)).body,'');
  assert.equal((await controller.uploadFanSocialVideo(id,videoId,version,new File([new Uint8Array(20)],'camera.webm',{type:'video/webm'}))).video.state,'quarantined');
  assert.equal((await controller.publishFanSocialPost(id,'public',version)).state,'pending','Submission is not falsely shown as published');
  assert.deepEqual(requests.map(row=>row[0]),['PUT','PUT','POST']);controller.logout();
});

test('publication receipts accept automatic checking and clean publication without changing the selected audience',async()=>{
  let audience='public',receipt={state:'published',published_at:time,moderation:{status:'clean',reason_codes:[],checked_at:time}};
  const {controller}=client(async(request,url)=>{
    assert.equal(request.method,'POST');assert.equal(url.pathname,'/api/mobile/fan-community/social/posts/'+id+'/publication');
    assert.deepEqual(await request.json(),{audience,expected_version:1});
    return Response.json(post({audience,revision:2,...receipt}));
  });
  await controller.bootstrap();
  for(audience of ['public','followers','friends'])assert.equal((await controller.publishFanSocialPost(id,audience,1)).state,'published');
  for(const status of ['queued','processing','retry','unavailable']){
    receipt={state:'checking',published_at:null,moderation:{status,reason_codes:status==='unavailable'?['provider_unavailable']:[],checked_at:null}};
    assert.equal((await controller.publishFanSocialPost(id,audience,1)).moderation.status,status);
  }
  receipt={state:'pending',published_at:null,moderation:{status:'flagged',reason_codes:['word_filter'],checked_at:time}};
  assert.equal((await controller.publishFanSocialPost(id,audience,1)).state,'pending');
  for(const state of ['draft','rejected']){
    receipt={state,published_at:null};await assert.rejects(controller.publishFanSocialPost(id,audience,1));
  }
  receipt={state:'published',published_at:time,audience:'public'};await assert.rejects(controller.publishFanSocialPost(id,audience,1));
  receipt={state:'published',published_at:time,id:other};await assert.rejects(controller.publishFanSocialPost(id,audience,1));
  receipt={state:'published',published_at:time,own:false};await assert.rejects(controller.publishFanSocialPost(id,audience,1));
  audience='private';receipt={state:'draft',published_at:null};assert.equal((await controller.publishFanSocialPost(id,audience,1)).state,'draft');
  receipt={state:'published',published_at:time};await assert.rejects(controller.publishFanSocialPost(id,audience,1));
  controller.logout();
});

test('moderation receipts remain bounded owner or moderator details and checking never leaks to another fan',()=>{
  const assessment={status:'queued',reason_codes:[],checked_at:null};
  const checking=post({state:'checking',audience:'public',moderation:assessment});
  assert.deepEqual(readFanSocialPost(checking).moderation,assessment);
  assert.throws(()=>readFanSocialPost({...checking,own:false}));
  assert.throws(()=>readFanSocialPost(post({own:false,state:'published',audience:'public',moderation:{status:'clean',reason_codes:[],checked_at:time}})));
  const flagged={status:'flagged',reason_codes:['word_filter','harassment'],checked_at:time};
  assert.deepEqual(readFanSocialPost(post({own:false,state:'pending',audience:'public',moderation:flagged}),true).moderation,flagged);
  for(const moderation of [{...assessment,status:'approved'},{...assessment,reason_codes:Array(33).fill('word_filter')},
    {...assessment,reason_codes:['x'.repeat(81)]},{...assessment,reason_codes:['']},{...assessment,reason_codes:['line\nbreak']},
    {...assessment,checked_at:'invalid'}])assert.throws(()=>readFanSocialPost({...checking,moderation}));
  assert.equal(readFanSocialPost(post({state:'published',audience:'public',published_at:time})).state,'published','An explicit legacy publication receipt does not fabricate an assessment');
});

test('follow, player linking and delete require server acknowledgements; non-fans never reach the social API',async()=>{
  let acknowledged=false,calls=0;
  const {controller,setRole,values}=client(async()=>{calls++;return Response.json(acknowledged?{updated:true,deleted:true}:{});});
  await controller.bootstrap();
  await assert.rejects(controller.changeFanSocialFollow('official','lefteria_fc','follow'));
  await assert.rejects(controller.setFanSocialPlayerLink('public-player',true));
  await assert.rejects(controller.removeFanSocialPost(id,1));
  acknowledged=true;await controller.changeFanSocialFollow('official','lefteria_fc','follow');await controller.removeFanSocialPost(id,1);
  const before=calls;controller.logout();setRole('parent');values.set('mobile_token','parent');await controller.bootstrap();
  await assert.rejects(controller.getFanSocialFeed());await assert.rejects(controller.saveFanSocialPost(id,'private',0));await assert.rejects(controller.getFanSocialVideo(id,videoId));assert.equal(calls,before);controller.logout();
});

test('capabilities require an explicit boolean and the agreed media limits; owner and author feeds reject a mismatched scope',async()=>{
  let response={video_upload_enabled:false,max_video_bytes:52428800,max_video_seconds:60};
  const {controller}=client(async()=>Response.json(response));await controller.bootstrap();
  assert.equal((await controller.getFanSocialCapabilities()).video_upload_enabled,false);
  response={...response,video_upload_enabled:true};assert.equal((await controller.getFanSocialCapabilities()).video_upload_enabled,true);
  response={...response,max_video_bytes:1000000000};await assert.rejects(controller.getFanSocialCapabilities());
  response={items:[post({own:false,audience:'public',state:'published'})],next_offset:null};await assert.rejects(controller.getFanSocialFeed('mine'));
  response={items:[post()],next_offset:null};await assert.rejects(controller.getFanSocialFeed('for-you',0,other));controller.logout();
});

test('an authorized media stream is discarded when another identity replaces its session during decoding',async()=>{
  const began=Promise.withResolvers(),release=Promise.withResolvers();
  const {controller,values}=client(async()=>new Response(new ReadableStream({async start(target){began.resolve();await release.promise;const data=new Uint8Array(16);data.set([102,116,121,112],4);target.enqueue(data);target.close();}}),{headers:{'content-type':'video/mp4'}}));
  await controller.bootstrap();const pending=controller.getFanSocialVideo(id,videoId);await began.promise;
  controller.logout();values.set('mobile_token','fan-b');await controller.bootstrap();release.resolve();
  await assert.rejects(pending,error=>error.status===401);controller.logout();
});

test('following and author feeds filter real official sources while keeping private history owner-only',()=>{
  const publications=[{owner:'lefteria_fc',kind:'product',id:'kit',title:'Επίσημη εμφάνιση',summary:'',image:null,date:null,website:null,priceEur:35,inStock:true},
    {owner:'lefteria_fc_academy',kind:'event',id:'event',title:'Εκδήλωση',summary:'',image:null,date:time,website:null}];
  const input={posts:[post({audience:'public',state:'published'})],publications,reels:[],preview:null,view:'following',followedOfficials:['lefteria_fc']};
  const mixed=mixFanFeed(input);assert.ok(mixed.some(row=>row.kind==='publication'&&row.publication.kind==='product'));
  assert.equal(mixed.some(row=>row.kind==='publication'&&row.publication.owner==='lefteria_fc_academy'),false);
  assert.deepEqual(mixFanFeed({...input,view:'mine'}).map(row=>row.kind),['creator']);
  assert.deepEqual(mixFanFeed({...input,author:id}).map(row=>row.kind),['creator']);
  assert.equal(mixFanFeed({...input,official:'lefteria_fc'}).some(row=>row.kind==='creator'),false);
});

test('announcements come only from explicit public news categories; products retain real price/stock and events stay identifiable',async()=>{
  const owner='lefteria_fc';
  const article=(id,category)=>({id,organization_id:owner,title:id,excerpt:'Δημόσιο νέο',image_url:null,created_at:time,category,public_slug:id});
  const output=projectFanPublications([{owner,articles:[article('public-announcement','Ανακοινώσεις'),article('public-story','Αγώνες')],sections:{organization_id:owner,gallery:[],sponsors:[],
    products:[{id:'kit',organization_id:owner,name:'Επίσημη εμφάνιση',description:'Η εμφάνισή μας',image_url:'/kit.jpg',price:'35.50',in_stock:true,sizes:['S','M','L']}],
    events:[{id:'event',organization_id:owner,title:'Γιορτή ομάδας',description:'Ανοιχτή εκδήλωση',cover_image_url:null,start_at:time,location:'Γήπεδο'}]}}]);
  assert.equal(output.items.find(row=>row.id==='public-announcement').kind,'announcement');
  assert.equal(output.items.find(row=>row.id==='public-story').kind,'story');
  assert.equal(output.items.find(row=>row.id==='event').kind,'event');
  assert.deepEqual(output.items.find(row=>row.id==='kit').sizes,['S','M','L']);assert.equal(output.items.find(row=>row.id==='kit').priceEur,35.5);
  const source=await readFile(new URL('../src/lib/mobile/components/MobileFanSocial.svelte',import.meta.url),'utf8');
  assert.ok(!source.includes('/app/announcements'),'Private group/parent/player announcements are not a fan source');
});

test('camera negotiates native codecs; capture waits for final data and stops every track on success or late cancellation',async()=>{
  assert.equal(selectFanRecordingType(type=>type==='video/webm;codecs=vp8,opus'),'video/webm;codecs=vp8,opus');
  assert.equal(selectFanRecordingType(()=>false),null);
  const previous={secure:Object.getOwnPropertyDescriptor(globalThis,'isSecureContext'),devices:Object.getOwnPropertyDescriptor(navigator,'mediaDevices'),recorder:Object.getOwnPropertyDescriptor(globalThis,'MediaRecorder')};
  let stopped=0,lastRecorder,delayed=null;
  const tracks=[{stop(){stopped++;}},{stop(){stopped++;}}],stream={getTracks:()=>tracks};
  class Recorder extends EventTarget{static isTypeSupported(type){return type==='video/webm';}state='inactive';mimeType='video/webm';constructor(){super();lastRecorder=this;}start(){this.state='recording';}stop(){this.state='inactive';queueMicrotask(()=>{const event=new Event('dataavailable');event.data=new Blob(['final-recorded-chunk'],{type:'video/webm'});this.dispatchEvent(event);this.dispatchEvent(new Event('stop'));});}}
  try{
    Object.defineProperty(globalThis,'isSecureContext',{configurable:true,value:true});
    Object.defineProperty(navigator,'mediaDevices',{configurable:true,value:{getUserMedia:async()=>delayed?delayed.promise:stream}});
    Object.defineProperty(globalThis,'MediaRecorder',{configurable:true,value:Recorder});
    const capture=await startFanCapture({audio:true,facingMode:'environment',signal:new AbortController().signal,onSeconds(){}});capture.stop();
    assert.equal(await (await capture.result).text(),'final-recorded-chunk');assert.equal(stopped,2);assert.equal(lastRecorder.state,'inactive');
    delayed=Promise.withResolvers();const abort=new AbortController();const pending=startFanCapture({audio:true,facingMode:'user',signal:abort.signal,onSeconds(){}});abort.abort();delayed.resolve(stream);
    await assert.rejects(pending,error=>error.name==='AbortError');assert.equal(stopped,4,'Late camera grant after cancellation closes every track');
  }finally{
    for(const [object,key,descriptor] of [[globalThis,'isSecureContext',previous.secure],[navigator,'mediaDevices',previous.devices],[globalThis,'MediaRecorder',previous.recorder]]){if(descriptor)Object.defineProperty(object,key,descriptor);else delete object[key];}
  }
});
