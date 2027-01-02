import test from 'node:test';
import assert from 'node:assert/strict';
import {setImmediate as flush} from 'node:timers/promises';
import {forgetNativeVoice,privateVoiceHost} from '../src/lib/admin/zev-private-voice.ts';
import {createWakeDetector,forgetWake} from '../src/lib/admin/zev-wake.ts';
import {LocalVoiceSession} from '../src/lib/admin/zev-voice.ts';
import {canResumeVoice,rememberVoice,rememberedLanguage,validVoiceSession} from '../src/lib/admin/zev-auto-voice.ts';

function fixture(hz=48000){
  const track={stopped:false,stop(){this.stopped=true;}};
  const device={getTracks:()=>[track],getAudioTracks:()=>[track]};
  const calls=[],events=[],commands=[],states=[];
  const processor={connect(){},disconnect(){}};
  const player={connect(){},disconnect(){},start(){events.push('play');},stop(){events.push('stop');}};
  class AudioContext {
    sampleRate=hz;
    async resume(){}
    async close(){events.push('close');}
    createMediaStreamSource(){return {connect(){},disconnect(){}};}
    createScriptProcessor(){return processor;}
    async decodeAudioData(){return {duration:1};}
    createBufferSource(){return player;}
  }
  const media={async getUserMedia(){events.push('permission');return device;}};
  const w=Object.assign(new EventTarget(),{isSecureContext:true,document:new EventTarget(),
    navigator:{mediaDevices:media},AudioContext,location:{origin:'https://srv1649602.hstgr.cloud:8443',pathname:'/admin'}});
  w.top=w;
  const api={async respond(op){
    return op==='transcribe'?{text:' Γεια σου ' }:{audio:btoa('RIFF0000WAVE')};
  }};
  const call=async(op,payload,signal)=>{
    calls.push({op,payload,signal,micOff:track.stopped});
    return api.respond(op);
  };
  const host=privateVoiceHost(w,call);
  const session=new LocalVoiceSession(host,state=>states.push(state),text=>commands.push(text));
  function feed(level,n){
    const data=new Float32Array(2048).fill(level);
    for(let i=0;i<n;i++)processor.onaudioprocess?.({inputBuffer:{getChannelData:()=>data}});
  }
  return {w,session,track,calls,events,commands,states,media,device,processor,player,feed,api,call,host};
}

test('private voice requires secure foreground and explicit start, with no recognition API',async()=>{
  const {w,call,events,host}=fixture();
  w.isSecureContext=false;assert.equal(privateVoiceHost(w,call),null);
  w.isSecureContext=true;w.top={};assert.equal(privateVoiceHost(w,call),null);
  w.document.hidden=true;
  assert.throws(()=>host.listen('el-GR',{}));
  assert.equal(await host.available('el-GR'),'available');
  assert.deepEqual(events,[]);
});
test('avatar envelope starts only with decoded playback and clears on cancel or ended',async t=>{
  t.mock.timers.enable({apis:['setInterval']});
  const f=fixture(),envelopes=[];let complete;
  f.api.respond=()=>new Promise(resolve=>{complete=resolve;});
  const host=privateVoiceHost(f.w,f.call,undefined,undefined,()=>true,()=>true,value=>envelopes.push(value));
  const handle=host.speak('en-US','A real speech segment',{end(){},error(){}});
  await flush();assert.deepEqual(envelopes,[]);
  complete({audio:btoa('RIFF0000WAVE')});await flush();
  assert.deepEqual(envelopes,[{speaking:true,jaw:0}]);assert.ok(f.events.includes('play'));
  handle.cancel();assert.deepEqual(envelopes.at(-1),{speaking:false,jaw:0});
  const count=envelopes.length;t.mock.timers.tick(1000);assert.equal(envelopes.length,count);
  f.api.respond=async()=>({audio:btoa('RIFF0000WAVE')});
  host.speak('en-US','Next actual speech',{end(){},error(){}});await flush();
  f.player.onended();assert.deepEqual(envelopes.at(-1),{speaking:false,jaw:0});host.stop();
});

test('mono PCM16 LE speech followed by silence closes mic before a single request and WAV reply',async t=>{
  const f=fixture();t.after(()=>f.session.stop());
  f.session.start('el-GR',true);await flush();
  f.feed(.25,5);f.feed(0,20);await flush();
  assert.equal(f.calls.length,1);
  const {op,payload,micOff}=f.calls[0];
  assert.equal(op,'transcribe');assert.equal(micOff,true);assert.equal(payload.language,'el-GR');
  const bytes=Buffer.from(payload.audio,'base64');
  assert.equal(bytes.length,Math.floor(25*2048/3)*2);assert.equal(bytes.readInt16LE(0),8192);
  assert.deepEqual(f.commands,['Γεια σου']);
  f.session.reply('Καλημέρα','result',true);await flush();
  assert.deepEqual(f.calls[1].payload,{language:'el-GR',text:'Καλημέρα'});
  assert.deepEqual(f.events,['permission','play']);assert.equal(f.processor.onaudioprocess,null);
  f.player.onended();await new Promise(resolve=>setTimeout(resolve,350));
  assert.deepEqual(f.events,['permission','play','stop','permission']);
});

test('discarding old waiting silence preserves the complete submitted utterance at every supported microphone rate',async t=>{
  for(const hz of [16000,44100,48000,192000]){
    const f=fixture(hz);t.after(()=>f.session.stop());
    const quiet=Math.ceil(hz*5.7/2048),voice=Math.ceil(hz*.65/2048),tail=Math.ceil(hz*.85/2048);
    f.session.start('el-GR',true);await flush();
    f.feed(0,quiet);f.feed(.25,voice);f.feed(0,tail);await flush();
    assert.equal(f.calls.length,1);assert.equal(f.calls[0].op,'transcribe');
    const first=Math.floor((quiet*2048-Math.round(hz*.3))*16000/hz);
    const last=Math.floor((quiet+voice+tail)*2048*16000/hz);
    const expected=Buffer.alloc((last-first)*2);
    for(let sample=first;sample<last;sample++){
      const start=Math.floor(sample*hz/16000),end=Math.floor((sample+1)*hz/16000);
      const voiced=Math.max(0,Math.min(end,(quiet+voice)*2048)-Math.max(start,quiet*2048));
      expected.writeInt16LE(Math.round(voiced*.25*32768/(end-start)),(sample-first)*2);
    }
    assert.deepEqual(Buffer.from(f.calls[0].payload.audio,'base64'),expected);
    assert.deepEqual(f.commands,['Γεια σου']);f.session.stop();
  }
});

test('only standalone Zev prompts by name, then one command before rearming',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const f=fixture();t.after(()=>f.session.stop());
  const texts=['Hey Zev','Zev update','Zevo','Zev!','my question','more speech'];
  f.api.respond=async op=>op==='transcribe'?{text:texts.shift()}:{audio:btoa('RIFF0000WAVE')};
  const say=async(n=5)=>{f.feed(.25,n);f.feed(0,20);await flush();};
  const resume=async()=>{t.mock.timers.tick(300);await flush();};
  f.session.start('en-US',true,{greetingName:' Malin '});await flush();
  await say(70);assert.deepEqual(f.calls,[]);await resume();
  for(let i=0;i<3;i++){await say();await resume();}
  assert.deepEqual(f.events.filter(e=>e==='play'),[]);
  await say();
  assert.deepEqual(f.calls.at(-1).payload,{language:'en-US',text:'Hey Malin, tell me what you need?'});
  assert.deepEqual(f.commands,[]);assert.equal(f.processor.onaudioprocess,null);
  t.mock.timers.tick(21000);f.player.onended();await resume();
  await say(70);assert.deepEqual(f.commands,['my question']);
  f.session.reply('answer','result',true);await flush();f.player.onended();await resume();
  await say();assert.deepEqual(f.commands,['my question']);assert.deepEqual(texts,[]);
});

test('Greek wake, unnamed greeting, timed rearm and hiding during delayed playback',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const f=fixture();t.after(()=>f.session.stop());
  const texts=['ΖΈΒ.','ignored','Ζεβ'];
  f.api.respond=async op=>op==='transcribe'?{text:texts.shift()}:{audio:btoa('RIFF0000WAVE')};
  const say=async()=>{f.feed(.25,5);f.feed(0,20);await flush();};
  f.session.start('el-GR',true,{greetingName:''});await flush();await say();
  assert.deepEqual(f.calls.at(-1).payload,{language:'en-US',text:'Hey, tell me what you need?'});
  f.player.onended();t.mock.timers.tick(300);await flush();
  t.mock.timers.tick(20000);t.mock.timers.tick(300);await flush();await say();
  assert.deepEqual(f.commands,[]);t.mock.timers.tick(300);await flush();await say();
  const late=f.player.onended;
  f.w.document.hidden=true;f.w.document.dispatchEvent(new Event('visibilitychange'));
  late();t.mock.timers.tick(300);await flush();
  assert.equal(f.states.at(-1).active,false);assert.equal(f.events.at(-1),'close');
});

test('cancel while permission is pending releases late mic and never submits audio',async()=>{
  const f=fixture();const pending=Promise.withResolvers();
  f.media.getUserMedia=()=>pending.promise;
  f.session.start('el-GR',true);f.session.stop();pending.resolve(f.device);await flush();
  assert.equal(f.track.stopped,true);assert.equal(f.calls.length,0);assert.deepEqual(f.events,['close']);
});

test('foreground exit aborts transcription and discards late text',async t=>{
  const f=fixture();t.after(()=>f.session.stop());
  const pending=Promise.withResolvers();f.api.respond=()=>pending.promise;
  f.session.start('el-GR',true);await flush();f.feed(-.25,4);f.feed(0,20);
  f.w.document.hidden=true;f.w.document.dispatchEvent(new Event('visibilitychange'));
  assert.equal(f.calls[0].signal.aborted,true);
  pending.resolve({text:'stale'});await flush();
  assert.deepEqual(f.commands,[]);assert.equal(f.events.at(-1),'close');
});

test('silence and an overlong unfinished command never upload audio',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  for(const level of [0,.5]){
    const f=fixture();t.after(()=>f.session.stop());
    f.session.start('en-US',true);await flush();f.feed(level,6);t.mock.timers.tick(20000);
    assert.equal(f.track.stopped,true);assert.equal(f.calls.length,0);
    if(level)assert.equal(f.states.at(-1).phase,'error');
    f.session.stop();
  }
});

test('permission denial and invalid WAV stop the session instead of silently resuming',async t=>{
  const f=fixture();t.after(()=>f.session.stop());
  f.media.getUserMedia=async()=>{throw Error('denied');};
  f.session.start('el-GR',true);await flush();assert.equal(f.states.at(-1).phase,'error');
  f.media.getUserMedia=async()=>f.device;f.session.start('el-GR',true);await flush();
  f.feed(.1,5);f.feed(0,20);await flush();f.api.respond=async()=>({audio:'YQ=='});
  f.session.reply('hello','result',true);await flush();
  assert.equal(f.states.at(-1).phase,'error');assert.ok(!f.events.includes('play'));
});

test('preview APK requires a matching native consent message and tears down on native interruption',async t=>{
  const f=fixture(),messages=[],states=[];
  f.w.LefteriaZev={};assert.equal(privateVoiceHost(f.w,f.call),null);
  f.w.crypto=crypto;
  const bridge=f.w.LefteriaZevPrivate={postMessage:value=>messages.push(value)};
  const session=new LocalVoiceSession(privateVoiceHost(f.w,f.call),state=>states.push(state),()=>{});
  t.after(()=>session.stop());
  session.start('el-GR',true);await flush();
  assert.equal(messages.length,1);assert.deepEqual(f.events,[]);
  bridge.onmessage({data:'stale'});await flush();assert.deepEqual(f.events,[]);
  bridge.onmessage({data:messages[0]});await flush();assert.deepEqual(f.events,['permission']);
  bridge.onmessage({data:'stop:'+messages[0]});await flush();
  assert.equal(f.track.stopped,true);assert.equal(states.at(-1).active,false);
  assert.equal(messages[1],'stop');assert.equal(bridge.onmessage,null);
});

test('stopping while native consent is pending ignores a late permission result',async()=>{
  const f=fixture(),messages=[];
  f.w.crypto=crypto;
  const bridge=f.w.LefteriaZevPrivate={postMessage:value=>messages.push(value)};
  const session=new LocalVoiceSession(privateVoiceHost(f.w,f.call),()=>{},()=>{});
  session.start('el-GR',true);
  const receive=bridge.onmessage;
  session.stop();
  receive({data:messages[0]});await flush();
  assert.deepEqual(f.events,['close']);assert.equal(f.calls.length,0);
});

test('only an explicitly saved language for the current authorized account can resume',async()=>{
  const {w}=fixture(),store=new Map();
  w.localStorage={getItem:k=>store.get(k),setItem:(k,v)=>store.set(k,v),removeItem:k=>store.delete(k)};
  assert.equal(rememberedLanguage(w,'owner'),null);
  assert.ok(rememberVoice(w,'owner','en-US'));
  assert.equal(rememberedLanguage(w,'owner'),'en-US');
  assert.equal(rememberedLanguage(w,'other'),null);
  assert.ok(rememberVoice(w,'owner',null));
  assert.equal(rememberedLanguage(w,'owner'),null);
  Object.defineProperty(w,'localStorage',{get:()=>{throw Error('disabled');}});
  assert.equal(rememberedLanguage(w,'owner'),null);
  assert.equal(rememberVoice(w,'owner','el-GR'),false);
  const session={expires_at:'2090-01-01T12:00:00Z',user:{id:'owner',role:'super_admin',permissions:['*:*'],
    organizations:[{id:'lefteria_fc'},{id:'lefteria_fc_academy'}]}};
  assert.ok(validVoiceSession('owner',session));
  assert.equal(validVoiceSession('other',session),false);
  assert.equal(validVoiceSession('owner',session,Date.parse(session.expires_at)),false);
  session.user.permissions=[];
  assert.equal(validVoiceSession('owner',session),false);
});

test('auto restore never asks for a fresh microphone grant',async()=>{
  const {w,events}=fixture();
  assert.equal(await canResumeVoice(w),false);
  let state='prompt';
  w.navigator.permissions={query:async()=>({state})};
  assert.equal(await canResumeVoice(w),false);
  state='denied';assert.equal(await canResumeVoice(w),false);
  state='granted';assert.equal(await canResumeVoice(w),true);
  w.document.hidden=true;assert.equal(await canResumeVoice(w),false);
  w.document.hidden=false;w.LefteriaZev={};assert.equal(await canResumeVoice(w),false);
  assert.deepEqual(events,[]);
});

test('spoken stop revokes remembered choice, backgrounding only pauses',async t=>{
  const f=fixture(),messages=[];
  f.w.crypto=crypto;
  const bridge=f.w.LefteriaZevAuto={postMessage:value=>messages.push(value)};
  const userId=crypto.randomUUID();
  let saved=0;
  function start(restoring){
    const host=privateVoiceHost(f.w,f.call,{userId,restoring,ready:()=>saved++});
    const session=new LocalVoiceSession(host,()=>{},()=>assert.fail('stop was dispatched'),()=>forgetNativeVoice(f.w,userId));
    t.after(()=>session.stop());
    session.start('en-US',true);
    const [mode,user,id]=messages.at(-1).split(':');
    assert.equal(mode,restoring?'resume':'remember');assert.equal(user,userId);
    bridge.onmessage({data:id});
  }
  start(false);assert.equal(saved,0);await flush();assert.equal(saved,1);
  f.w.document.hidden=true;f.w.document.dispatchEvent(new Event('visibilitychange'));
  assert.equal(messages.at(-1),'stop');
  f.w.document.hidden=false;start(true);await flush();
  f.api.respond=async()=>({text:'Stop listening.'});
  f.feed(.25,5);f.feed(0,20);await flush();
  assert.equal(messages.at(-1),'forget:'+userId);
});

test('a suspended audio context times out promptly and releases the mic without saving consent',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const f=fixture();
  f.w.AudioContext=class extends f.w.AudioContext {state='suspended';resume(){return new Promise(()=>{});}};
  const host=privateVoiceHost(f.w,f.call,{userId:'owner',restoring:true,ready:()=>assert.fail('silent capture')});
  const session=new LocalVoiceSession(host,s=>f.states.push(s),()=>assert.fail('unexpected turn'));
  session.start('en-US',true);await flush();t.mock.timers.tick(2500);
  assert.equal(f.states.at(-1).phase,'error');assert.equal(f.track.stopped,true);
  assert.equal(f.calls.length,0);
});

test('one local wake example persists only features for that account and is forgotten on disable',()=>{
  const values=new Map();
  const w={localStorage:{getItem:k=>values.get(k),setItem:(k,v)=>values.set(k,v),removeItem:k=>values.delete(k)}};
  const hints=[],open=(user,restore)=>createWakeDetector(w,user,restore,s=>hints.push(s));
  const tone=(frequency,volume)=>Float32Array.from({length:6400},(_,i)=>volume*Math.sin(i*frequency));
  const train=open('a',false);
  assert.equal(train(new Float32Array(4000),16000),false);
  assert.equal(train(new Float32Array(40000).fill(.2),16000),false);
  assert.equal(values.size,0);
  assert.equal(train(tone(.19,.2),16000),true);
  assert.equal(hints.at(-1),'');
  assert.equal(values.size,1);
  assert.equal(JSON.parse([...values.values()][0])[0].length,20);
  assert.equal(open('b',true),null);
  const match=open('a',true);
  assert.equal(match(tone(1.8,.15),16000),false);
  assert.equal(match(tone(.19,.08),16000),true);
  assert.ok(forgetWake(w,'a'));
  assert.equal(open('a',true),null);
  values.set('zev.wake.v1.a','[{}]');
  assert.equal(open('a',true),null);
});

test('waiting for the device wake pattern never transcribes nearby speech',async t=>{
  const f=fixture();
  let matched=false;
  const host=privateVoiceHost(f.w,f.call,undefined,()=>matched);
  const session=new LocalVoiceSession(host,()=>{},()=>assert.fail('pre-wake command'));
  t.after(()=>session.stop());
  session.start('el-GR',true,{greetingName:'Malin'});await flush();
  f.feed(.25,7);f.feed(0,20);await flush();
  assert.equal(f.calls.length,0);
  session.stop();
  matched=true;
  const second=new LocalVoiceSession(privateVoiceHost(f.w,f.call,undefined,()=>matched),()=>{},()=>assert.fail('wake was dispatched'));
  t.after(()=>second.stop());
  second.start('el-GR',true,{greetingName:'Malin'});await flush();
  f.feed(.25,7);f.feed(0,20);await flush();
  assert.deepEqual(f.calls.map(x=>[x.op,x.payload.language,x.payload.text]),[['speak','en-US','Hey Malin, tell me what you need?']]);
});

test('a canceled first sample cannot arm automatic resumption',async t=>{
  const f=fixture();
  let granted=0;
  const auto={userId:'owner',restoring:false,ready:()=>granted++};
  const host=privateVoiceHost(f.w,f.call,auto,()=>true);
  const session=new LocalVoiceSession(host,()=>{},()=>assert.fail('pre-wake command'));
  t.after(()=>session.stop());
  session.start('el-GR',true,{greetingName:'Malin'});await flush();
  assert.equal(granted,0);
  f.feed(.25,7);
  f.w.document.hidden=true;f.w.document.dispatchEvent(new Event('visibilitychange'));
  f.feed(0,20);await flush();
  assert.equal(granted,0);
  assert.equal(f.calls.length,0);
});

async function localWakeTurn(t,followUps=true){
  const f=fixture();
  let wake=true;
  const host=privateVoiceHost(f.w,f.call,undefined,()=>wake);
  const session=new LocalVoiceSession(host,state=>f.states.push(state),text=>{
    session.beginTurn();session.setBlocked(true);
    f.commands.push(text);
  });
  t.after(()=>session.stop());
  const say=async()=>{f.feed(.25,7);f.feed(0,20);await flush();};
  const resume=async()=>{t.mock.timers.tick(300);await flush();};
  const answer=async(kind='result')=>{
    session.reply('Απάντηση',kind,true);session.setBlocked(false);await flush();
    assert.equal(f.processor.onaudioprocess,null);
    assert.equal(f.states.at(-1).following,false);
    f.player.onended();await resume();
  };
  session.start('el-GR',true,{greetingName:'Malin'});await flush();
  assert.equal(f.states.at(-1).followUps,false);
  if(followUps)session.setFollowUps(true);
  await say();wake=false;
  assert.deepEqual(f.calls.map(c=>c.op),['speak']);
  f.player.onended();await resume();
  assert.equal(f.states.at(-1).following,false);
  await say();
  assert.deepEqual(f.commands,['Γεια σου']);
  return {...f,session,say,resume,answer};
}

test('a successful spoken answer opens one opt-in follow-up at a time, silence returns to local wake',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const f=await localWakeTurn(t);
  await f.answer();
  assert.equal(f.states.at(-1).following,true);
  await f.say();
  assert.deepEqual(f.commands,['Γεια σου','Γεια σου']);
  await f.answer();
  assert.equal(f.states.at(-1).following,true);
  t.mock.timers.tick(10000);await f.resume();
  assert.equal(f.states.at(-1).followUps,false);
  assert.equal(f.states.at(-1).following,false);
  assert.equal(f.states.at(-1).phase,'listening');
  await f.say();
  assert.deepEqual(f.calls.map(c=>c.op),['speak','transcribe','speak','transcribe','speak']);
});

test('saved wake alone, typed results, reviews and errors never open a private follow-up',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  for(const kind of ['default','typed','error','review']){
    const f=await localWakeTurn(t,kind!=='default');
    if(kind==='typed')f.session.beginTurn();
    await f.answer(kind==='default'||kind==='typed'?'result':kind);
    assert.equal(f.states.at(-1).following,false);
    await f.say();
    assert.deepEqual(f.calls.map(c=>c.op),['speak','transcribe','speak']);
    f.session.stop();
  }
});

test('revocation, hiding, timeout or Stop discards incomplete follow-up speech without replay',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  for(const action of ['revoke','hide','timeout','stop']){
    const f=await localWakeTurn(t);
    await f.answer();
    f.feed(.25,7);
    if(action==='revoke')f.session.setFollowUps(false);
    if(action==='hide'){f.w.document.hidden=true;f.w.document.dispatchEvent(new Event('visibilitychange'));}
    if(action==='timeout')t.mock.timers.tick(10000);
    if(action==='stop')f.session.stop();
    f.feed(0,20);await f.resume();
    assert.equal(f.states.at(-1).followUps,false);
    assert.equal(f.states.at(-1).active,action==='revoke'||action==='timeout');
    assert.deepEqual(f.calls.map(c=>c.op),['speak','transcribe','speak']);
    f.session.stop();
  }
});

test('the five-minute follow-up grant expires even while waiting for an answer',async t=>{
  t.mock.timers.enable({apis:['setTimeout']});
  const f=await localWakeTurn(t);
  t.mock.timers.tick(300000);
  assert.equal(f.states.at(-1).followUps,false);
  await f.answer();await f.say();
  assert.deepEqual(f.calls.map(c=>c.op),['speak','transcribe','speak']);
});

test('a delayed audio callback cannot submit after the reply deadline even before the timer runs',async t=>{
  t.mock.timers.enable({apis:['setTimeout','Date']});
  const f=await localWakeTurn(t);
  await f.answer();
  t.mock.timers.setTime(Date.now()+10001);
  await f.say();
  assert.equal(f.states.at(-1).followUps,false);
  assert.deepEqual(f.calls.map(c=>c.op),['speak','transcribe','speak']);
});

test('loss of eligibility while recording closes the microphone before a private upload',async t=>{
  const f=fixture();
  let allowed=true;
  const host=privateVoiceHost(f.w,f.call,undefined,undefined,()=>allowed);
  const session=new LocalVoiceSession(host,state=>f.states.push(state),()=>assert.fail('stale command'));
  t.after(()=>session.stop());
  session.start('en-US',true);await flush();
  f.feed(.25,7);allowed=false;f.feed(0,20);await flush();
  assert.equal(f.track.stopped,true);
  assert.equal(f.states.at(-1).active,false);
  assert.deepEqual(f.calls,[]);
  assert.throws(()=>host.listen('en-US',{}));
});

test('sentence playback starts before preparing the whole response and has only one lookahead',async()=>{
  const f=fixture(),done=[];
  const sentence='This sentence explains the documented method with a complete and useful example.';
  const text=Array(8).fill(sentence).join(' ');
  const turn=f.host.speak('en-US',text,{end:()=>done.push('end'),error:()=>done.push('error')});
  try{
    await flush();
    assert.equal(f.events.filter(x=>x==='play').length,1);
    assert.equal(f.calls.length,2,'only the current and one following chunk are requested');
    assert.ok(f.calls[0].payload.text.length<=220);
    assert.ok(f.calls[0].payload.text.length<text.length);
    assert.deepEqual(done,[]);
    for(let i=0;i<10&&!done.length;i++){f.player.onended();await flush();}
    assert.deepEqual(done,['end']);
    assert.equal(f.calls.map(c=>c.payload.text).join(' '),text);
    assert.equal(f.events.filter(x=>x==='play').length,f.calls.length);
  }finally{turn.cancel();f.host.stop();}
});

test('cancel or hide aborts lookahead and late audio can never start another playback',async()=>{
  for(const action of ['cancel','hide']){
    const f=fixture(),pending=Promise.withResolvers(),done=[];
    f.api.respond=async()=>f.calls.length===1?{audio:btoa('RIFF0000WAVE')}:pending.promise;
    const turn=f.host.speak('en-US',('A complete sentence for the private voice to speak without clipping. ').repeat(8),
      {end:()=>done.push('end'),error:()=>done.push('error')});
    await flush();assert.equal(f.calls.length,2);assert.equal(f.events.filter(x=>x==='play').length,1);
    if(action==='cancel')turn.cancel();
    else{f.w.document.hidden=true;f.w.document.dispatchEvent(new Event('visibilitychange'));}
    assert.ok(f.calls.every(c=>c.signal.aborted));
    pending.resolve({audio:btoa('RIFF0000WAVE')});await flush();
    assert.equal(f.events.filter(x=>x==='play').length,1);assert.deepEqual(done,[]);
    f.host.stop();
  }
});

test('review speech is allowed while capture is blocked, but expired session prevents prefetched playback',async()=>{
  const f=fixture(),done=[];
  let eligible=true;
  const host=privateVoiceHost(f.w,f.call,undefined,undefined,()=>false,()=>eligible);
  const turn=host.speak('en-US',('Please review the details before confirming the pending operation. ').repeat(8),
    {end:()=>done.push('end'),error:()=>done.push('error')});
  await flush();assert.equal(f.calls.length,2);assert.equal(f.events.filter(x=>x==='play').length,1);
  eligible=false;f.player.onended();await flush();
  assert.deepEqual(done,['error']);assert.equal(f.events.filter(x=>x==='play').length,1);
  assert.ok(f.calls.every(c=>c.signal.aborted));turn.cancel();host.stop();
});

test('every injected native bridge keeps private and automatic voice on exact approved routes',async()=>{
  for(const pathname of ['/admin','/admin/','/admin/zev','/admin/zev/','/admin/zev/settings','/admin/zev-extra','/admin/%7Aev','/app']){
    for(const injected of ['LefteriaZev','LefteriaZevPrivate','LefteriaZevAuto']){
      const f=fixture();f.w.location.pathname=pathname;
      f.w[injected]={postMessage(){}};
      const allowed=['/admin','/admin/','/admin/zev','/admin/zev/'].includes(pathname);
      const auto={userId:'owner',restoring:true,ready(){}};
      const manual=privateVoiceHost(f.w,f.call);
      const automatic=privateVoiceHost(f.w,f.call,auto);
      assert.equal(!!manual,allowed&&injected==='LefteriaZevPrivate',pathname+' '+injected+' manual');
      assert.equal(!!automatic,allowed&&injected==='LefteriaZevAuto',pathname+' '+injected+' automatic');
      assert.equal(await canResumeVoice(f.w),allowed&&injected==='LefteriaZevAuto',pathname+' '+injected+' restore');
      manual?.stop();automatic?.stop();
    }
  }
});

test('native private voice rechecks the route on late permission and before playback',async()=>{
  const f=fixture(),messages=[];f.w.crypto=crypto;
  f.w.LefteriaZevPrivate={postMessage:value=>messages.push(value)};
  const host=privateVoiceHost(f.w,f.call);let failed=0;
  host.listen('en-US',{result(){},end(){},error(){failed++;}});
  const requestId=messages[0];
  f.w.location.pathname='/admin/zev/settings';
  f.w.LefteriaZevPrivate.onmessage({data:requestId});await flush();
  assert.equal(failed,1);assert.equal(f.events.includes('permission'),false);
  assert.throws(()=>host.speak('en-US','Private answer',{end(){},error(){}}));
  host.stop();
});
